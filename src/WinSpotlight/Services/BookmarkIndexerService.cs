using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinSpotlight.Helpers;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

/// <summary>
/// Asynchronously indexes Chromium browser bookmarks (Chrome, Edge, Brave, Vivaldi, Opera)
/// from their standard local JSON files with zero third-party dependencies and read-only file sharing.
/// </summary>
public sealed class BookmarkIndexerService
{
    private const int MaxBookmarks = 5_000;

    public const string BookmarkGlyph =
        "M6,3 H18 A1.5,1.5 0 0,1 19.5,4.5 V21 L12,16.8 L4.5,21 V4.5 A1.5,1.5 0 0,1 6,3 Z";

    private readonly SettingsService _settingsService;
    private readonly object _syncRoot = new();
    private List<IndexedBookmark> _bookmarks = [];

    public BookmarkIndexerService(SettingsService settingsService)
    {
        _settingsService = settingsService;
    }

    public int IndexedCount
    {
        get
        {
            lock (_syncRoot)
            {
                return _bookmarks.Count;
            }
        }
    }

    public IReadOnlyList<IndexedBookmark> GetBookmarksSnapshot()
    {
        lock (_syncRoot)
        {
            return _bookmarks;
        }
    }

    public Task IndexAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            if (!_settingsService.Current.IndexBrowserBookmarks)
            {
                lock (_syncRoot)
                {
                    _bookmarks = [];
                }
                return;
            }

            var results = new List<IndexedBookmark>(256);
            var seenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach ((string browserName, string bookmarkFile) in DiscoverBookmarkFiles())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (results.Count >= MaxBookmarks)
                {
                    break;
                }

                ParseChromiumBookmarksFile(bookmarkFile, browserName, seenUrls, results, cancellationToken);
            }

            results.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Title, b.Title));

            lock (_syncRoot)
            {
                _bookmarks = results;
            }
        }, cancellationToken);
    }

    /// <summary>
    /// Parses a single Chromium Bookmarks JSON file (exposed for testability as well as indexing).
    /// </summary>
    public static List<IndexedBookmark> ParseBookmarksFile(string filePath, string browserName)
    {
        var results = new List<IndexedBookmark>();
        var seenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ParseChromiumBookmarksFile(filePath, browserName, seenUrls, results, CancellationToken.None);
        return results;
    }

    public void SetBookmarksForTesting(IEnumerable<IndexedBookmark> bookmarks)
    {
        lock (_syncRoot)
        {
            _bookmarks = bookmarks.ToList();
        }
    }

    public List<SearchResultItem> Search(
        string query,
        bool listAllIfEmpty,
        Func<string, double>? frequencyBoostProvider = null,
        Func<string, bool>? isPinnedProvider = null)
    {
        var matches = new List<SearchResultItem>();
        if (!_settingsService.Current.IndexBrowserBookmarks)
        {
            return matches;
        }

        IReadOnlyList<IndexedBookmark> snapshot = GetBookmarksSnapshot();
        if (snapshot.Count == 0)
        {
            return matches;
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            if (!listAllIfEmpty)
            {
                return matches;
            }

            double rank = 900.0;
            foreach (IndexedBookmark bm in snapshot.Take(40))
            {
                double boost = frequencyBoostProvider?.Invoke(bm.Id) ?? 0;
                matches.Add(ToResult(bm, rank + boost, null, isPinnedProvider?.Invoke(bm.Id) ?? false));
                rank -= 2.0;
            }

            return matches.OrderByDescending(r => r.Score).ToList();
        }

        foreach (IndexedBookmark bm in snapshot)
        {
            double boost = frequencyBoostProvider?.Invoke(bm.Id) ?? 0;
            bool pinned = isPinnedProvider?.Invoke(bm.Id) ?? false;

            if (FuzzyMatcher.TryMatch(query, bm.Title, out double titleScore, out int[] titleIndices))
            {
                matches.Add(ToResult(bm, titleScore + 75.0 + boost, titleIndices, pinned));
            }
            else if (FuzzyMatcher.TryMatch(query, bm.Host, out double hostScore, out _))
            {
                matches.Add(ToResult(bm, hostScore + 35.0 + boost, null, pinned));
            }
            else if (!string.IsNullOrEmpty(bm.FolderPath) &&
                     FuzzyMatcher.TryMatch(query, bm.FolderPath, out double folderScore, out _))
            {
                matches.Add(ToResult(bm, folderScore + 15.0 + boost, null, pinned));
            }
        }

        return matches.OrderByDescending(r => r.Score).ThenBy(r => r.Title, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static SearchResultItem ToResult(IndexedBookmark bm, double score, int[]? matchIndices, bool isPinned)
    {
        string subtitle = string.IsNullOrEmpty(bm.FolderPath)
            ? $"{bm.BrowserName} · {bm.Host}"
            : $"{bm.BrowserName} · {bm.FolderPath} · {bm.Host}";

        return new SearchResultItem
        {
            Id = bm.Id,
            Title = bm.Title,
            Subtitle = subtitle,
            Category = ResultCategory.Bookmark,
            Payload = bm.Url,
            DetailInfo = $"{bm.BrowserName} — {(string.IsNullOrEmpty(bm.FolderPath) ? "Bookmarks" : bm.FolderPath)}",
            GlyphPathData = BookmarkGlyph,
            MatchIndices = matchIndices,
            Score = score,
            IsPinned = isPinned,
            ExecuteAction = () => OpenUrl(bm.Url)
        };
    }

    private static IEnumerable<(string BrowserName, string BookmarkFile)> DiscoverBookmarkFiles()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        var multiProfileRoots = new (string Browser, string UserDataDir)[]
        {
            ("Edge", Path.Combine(localAppData, "Microsoft", "Edge", "User Data")),
            ("Chrome", Path.Combine(localAppData, "Google", "Chrome", "User Data")),
            ("Brave", Path.Combine(localAppData, "BraveSoftware", "Brave-Browser", "User Data")),
            ("Vivaldi", Path.Combine(localAppData, "Vivaldi", "User Data"))
        };

        foreach ((string browser, string userDataDir) in multiProfileRoots)
        {
            if (string.IsNullOrWhiteSpace(userDataDir) || !Directory.Exists(userDataDir))
            {
                continue;
            }

            string defaultFile = Path.Combine(userDataDir, "Default", "Bookmarks");
            if (File.Exists(defaultFile))
            {
                yield return (browser, defaultFile);
            }

            IEnumerable<string> profileDirs;
            try
            {
                profileDirs = Directory.EnumerateDirectories(userDataDir, "Profile *");
            }
            catch
            {
                continue;
            }

            foreach (string profileDir in profileDirs)
            {
                string file = Path.Combine(profileDir, "Bookmarks");
                if (File.Exists(file))
                {
                    yield return (browser, file);
                }
            }
        }

        var singleProfileFiles = new (string Browser, string FilePath)[]
        {
            ("Opera", Path.Combine(appData, "Opera Software", "Opera Stable", "Bookmarks")),
            ("Opera GX", Path.Combine(appData, "Opera Software", "Opera GX Stable", "Bookmarks"))
        };

        foreach ((string browser, string filePath) in singleProfileFiles)
        {
            if (File.Exists(filePath))
            {
                yield return (browser, filePath);
            }
        }
    }

    private static void ParseChromiumBookmarksFile(
        string filePath,
        string browserName,
        HashSet<string> seenUrls,
        List<IndexedBookmark> results,
        CancellationToken cancellationToken)
    {
        try
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using JsonDocument doc = JsonDocument.Parse(stream);

            if (!doc.RootElement.TryGetProperty("roots", out JsonElement roots) ||
                roots.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            foreach (JsonProperty rootProp in roots.EnumerateObject())
            {
                if (rootProp.Value.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                string rootLabel = rootProp.Name switch
                {
                    "bookmark_bar" => "Bookmarks Bar",
                    "other" => "Other Bookmarks",
                    "synced" => "Mobile Bookmarks",
                    _ => rootProp.Value.TryGetProperty("name", out JsonElement nameEl)
                        ? nameEl.GetString() ?? rootProp.Name
                        : rootProp.Name
                };

                TraverseNode(rootProp.Value, browserName, rootLabel, seenUrls, results, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // Browser bookmark file may be missing, locked, or malformed
        }
    }

    private static void TraverseNode(
        JsonElement node,
        string browserName,
        string currentFolder,
        HashSet<string> seenUrls,
        List<IndexedBookmark> results,
        CancellationToken cancellationToken)
    {
        if (results.Count >= MaxBookmarks)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (!node.TryGetProperty("type", out JsonElement typeEl))
        {
            return;
        }

        string? type = typeEl.GetString();
        if (string.Equals(type, "url", StringComparison.OrdinalIgnoreCase))
        {
            string title = node.TryGetProperty("name", out JsonElement nameEl) ? (nameEl.GetString() ?? string.Empty).Trim() : string.Empty;
            string url = node.TryGetProperty("url", out JsonElement urlEl) ? (urlEl.GetString() ?? string.Empty).Trim() : string.Empty;

            if (string.IsNullOrWhiteSpace(url) ||
                (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                 !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            string normalizedUrl = url.TrimEnd('/');
            if (!seenUrls.Add(normalizedUrl))
            {
                return;
            }

            string host = ExtractHost(url);
            if (string.IsNullOrWhiteSpace(title))
            {
                title = host;
            }

            results.Add(new IndexedBookmark(
                Id: $"bm:{normalizedUrl}",
                Title: title,
                Url: url,
                Host: host,
                BrowserName: browserName,
                FolderPath: currentFolder));
            return;
        }

        if (string.Equals(type, "folder", StringComparison.OrdinalIgnoreCase) &&
            node.TryGetProperty("children", out JsonElement childrenEl) &&
            childrenEl.ValueKind == JsonValueKind.Array)
        {
            string folderName = node.TryGetProperty("name", out JsonElement nameEl)
                ? (nameEl.GetString() ?? string.Empty).Trim()
                : string.Empty;

            string nextPath = string.IsNullOrEmpty(folderName) ||
                              string.Equals(folderName, currentFolder, StringComparison.OrdinalIgnoreCase)
                ? currentFolder
                : string.IsNullOrEmpty(currentFolder)
                    ? folderName
                    : $"{currentFolder} / {folderName}";

            foreach (JsonElement child in childrenEl.EnumerateArray())
            {
                if (results.Count >= MaxBookmarks)
                {
                    break;
                }

                TraverseNode(child, browserName, nextPath, seenUrls, results, cancellationToken);
            }
        }
    }

    private static string ExtractHost(string url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
            ? uri.Host.Replace("www.", string.Empty, StringComparison.OrdinalIgnoreCase)
            : "web";
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore browser launch errors
        }
    }
}
