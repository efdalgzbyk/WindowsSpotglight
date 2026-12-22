using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using WinSpotlight.Helpers;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

/// <summary>
/// High-throughput search orchestrator using 64-bit CharMask bitwise pre-filtering and fixed Top-K selection,
/// supporting apps, files, structured/content file filters, browser bookmarks, direct Chrome search,
/// pinned Quick Access home suggestions, calculator/currency, clipboard, windows, and terminal commands.
/// </summary>
public sealed class SearchOrchestratorService
{
    private const string GenericAppGlyph =
        "M4,4 H10 V10 H4 Z M14,4 H20 V10 H14 Z M4,14 H10 V20 H4 Z M14,14 H20 V20 H14 Z";

    private const string GenericFolderGlyph =
        "M3,6 A2,2 0 0,1 5,4 H10 L12,6 H19 A2,2 0 0,1 21,8 V18 A2,2 0 0,1 19,20 H5 A2,2 0 0,1 3,18 V6 Z";

    private const string GenericFileGlyph =
        "M6,2 H14 L20,8 V20 A2,2 0 0,1 18,22 H6 A2,2 0 0,1 4,20 V4 A2,2 0 0,1 6,2 Z M13,3.5 V9 H18.5 L13,3.5 Z";

    private const long MaxContentScanFileBytes = 512 * 1024;
    private const int MaxContentScanFiles = 450;

    private readonly AppIndexerService _appIndexer;
    private readonly FileIndexerService _fileIndexer;
    private readonly BookmarkIndexerService _bookmarkIndexer;
    private readonly PinnedItemsService _pinnedItems;
    private readonly CalculatorService _calculator;
    private readonly SystemCommandService _systemCommands;
    private readonly WebSearchService _webSearch;
    private readonly ClipboardHistoryService _clipboardHistory;
    private readonly WindowSwitcherService _windowSwitcher;
    private readonly TerminalService _terminalService;
    private readonly UsageTrackerService _usageTracker;
    private readonly IconExtractorService _iconExtractor;
    private readonly SettingsService _settingsService;

    public SearchOrchestratorService(
        AppIndexerService appIndexer,
        FileIndexerService fileIndexer,
        BookmarkIndexerService bookmarkIndexer,
        PinnedItemsService pinnedItems,
        CalculatorService calculator,
        SystemCommandService systemCommands,
        WebSearchService webSearch,
        ClipboardHistoryService clipboardHistory,
        WindowSwitcherService windowSwitcher,
        TerminalService terminalService,
        UsageTrackerService usageTracker,
        IconExtractorService iconExtractor,
        SettingsService settingsService)
    {
        _appIndexer = appIndexer;
        _fileIndexer = fileIndexer;
        _bookmarkIndexer = bookmarkIndexer;
        _pinnedItems = pinnedItems;
        _calculator = calculator;
        _systemCommands = systemCommands;
        _webSearch = webSearch;
        _clipboardHistory = clipboardHistory;
        _windowSwitcher = windowSwitcher;
        _terminalService = terminalService;
        _usageTracker = usageTracker;
        _iconExtractor = iconExtractor;
        _settingsService = settingsService;
    }

    public bool TogglePin(SearchResultItem item) => _pinnedItems.TogglePin(item);

    public bool IsPinned(string id) => _pinnedItems.IsPinned(id);

    public bool TryParseContentSearch(string query, out FileQueryFilter filter)
    {
        filter = FileQueryFilter.Parse(query);
        return filter.HasContentFilter;
    }

    public List<SearchResultItem> GetHomeSuggestions()
    {
        if (!_settingsService.Current.ShowEmptyQuerySuggestions)
        {
            return [];
        }

        int maxSuggestions = Math.Min(6, Math.Clamp(_settingsService.Current.MaxVisibleResults, 4, 12));
        var results = new List<SearchResultItem>(maxSuggestions);
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        double rank = 2_000.0;
        foreach (PinnedEntry pinned in _pinnedItems.GetPinnedSnapshot())
        {
            if (results.Count >= maxSuggestions)
            {
                break;
            }

            SearchResultItem? resolved = ResolveById(pinned.Id, rank, isPinned: true)
                ?? ReconstructPinnedFallback(pinned, rank);

            if (resolved is not null && seenIds.Add(resolved.Id))
            {
                results.Add(resolved);
                rank -= 10.0;
            }
        }

        if (results.Count < maxSuggestions)
        {
            double freqRank = 1_000.0;
            foreach (string id in _usageTracker.GetTopUsedIds(maxSuggestions * 2))
            {
                if (results.Count >= maxSuggestions)
                {
                    break;
                }

                if (seenIds.Contains(id))
                {
                    continue;
                }

                SearchResultItem? resolved = ResolveById(id, freqRank, isPinned: false);
                if (resolved is not null && seenIds.Add(resolved.Id))
                {
                    results.Add(resolved);
                    freqRank -= 10.0;
                }
            }
        }

        return results;
    }

    public List<SearchResultItem> Search(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return GetHomeSuggestions();
        }

        int maxResults = Math.Clamp(_settingsService.Current.MaxVisibleResults, 4, 12);
        string trimmed = query.Trim();

        // 1. Quick Terminal Prefix ('> command')
        if (trimmed.StartsWith('>'))
        {
            SearchResultItem? termItem = _terminalService.TryBuildCommand(trimmed);
            return termItem is not null ? [termItem] : [];
        }

        // 2. Clipboard History ('/clip' or '/clip <filter>')
        if (trimmed.Equals("/clip", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("/clip ", StringComparison.OrdinalIgnoreCase))
        {
            string filter = trimmed.Length > 5 ? trimmed[5..].Trim() : string.Empty;
            return _clipboardHistory.Search(filter).Take(maxResults).ToList();
        }

        // 3. Slash System Commands ('/')
        if (trimmed.StartsWith('/'))
        {
            List<SearchResultItem> commands = _systemCommands.Match(trimmed);
            foreach (SearchResultItem cmd in commands)
            {
                cmd.IsPinned = _pinnedItems.IsPinned(cmd.Id);
            }

            if (trimmed == "/" && _settingsService.Current.EnableClipboardHistory)
            {
                commands.Insert(1, new SearchResultItem
                {
                    Id = "cmd:/clip",
                    Title = "/clip — Clipboard History",
                    Subtitle = $"Search recent clipboard entries ({_clipboardHistory.Count} saved)",
                    Category = ResultCategory.Clipboard,
                    Payload = "/clip ",
                    GlyphPathData = "M16,3 H14.82 C14.4,1.84 13.3,1 12,1 C10.7,1 9.6,1.84 9.18,3 H8 A2,2 0 0,0 6,5 V19 A2,2 0 0,0 8,21 H16 A2,2 0 0,0 18,19 V5 A2,2 0 0,0 16,3 Z M16,19 H8 V5 H10 V7 H14 V5 H16 V19 Z",
                    Score = 895.0
                });
            }

            return commands.Take(maxResults).ToList();
        }

        // 4. Dedicated Window Switcher Prefix ('w ' or 'w <query>')
        if ((query.Equals("w ", StringComparison.OrdinalIgnoreCase) ||
             trimmed.StartsWith("w ", StringComparison.OrdinalIgnoreCase)) &&
            _settingsService.Current.EnableWindowSwitcher)
        {
            string winQuery = trimmed.Length > 1 ? trimmed[1..].Trim() : string.Empty;
            return _windowSwitcher.Search(winQuery, listAllIfEmpty: true).Take(maxResults).ToList();
        }

        // 5. Dedicated Browser Bookmarks Prefix ('bm' or 'bm <query>')
        if ((trimmed.Equals("bm", StringComparison.OrdinalIgnoreCase) ||
             trimmed.StartsWith("bm ", StringComparison.OrdinalIgnoreCase)) &&
            _settingsService.Current.IndexBrowserBookmarks)
        {
            string bmQuery = trimmed.Length > 2 ? trimmed[2..].Trim() : string.Empty;
            List<SearchResultItem> bmResults = _bookmarkIndexer
                .Search(bmQuery, listAllIfEmpty: true, _usageTracker.GetFrequencyBoost, _pinnedItems.IsPinned)
                .Take(maxResults)
                .ToList();

            if (bmResults.Count == 0)
            {
                bmResults.Add(new SearchResultItem
                {
                    Id = "bm:empty",
                    Title = string.IsNullOrEmpty(bmQuery) ? "No browser bookmarks found" : $"No bookmarks matching '{bmQuery}'",
                    Subtitle = "Chrome, Edge, Brave, Vivaldi, and Opera bookmarks are indexed automatically",
                    Category = ResultCategory.Bookmark,
                    GlyphPathData = BookmarkIndexerService.BookmarkGlyph,
                    Score = 100.0
                });
            }

            return bmResults;
        }

        // 6. Structured File Filters (ext:, folder:, in:, type:, content:)
        FileQueryFilter fileFilter = FileQueryFilter.Parse(trimmed);
        if (fileFilter.HasAnyFilter)
        {
            if (fileFilter.HasContentFilter)
            {
                return [];
            }

            return SearchFilesWithFilter(fileFilter, maxResults);
        }

        // 7. Direct Google Chrome Prefix ('chrome <query>' exclusive, 'c <query>' prioritized)
        SearchResultItem? chromePrefix = _webSearch.TryMatchChromePrefix(trimmed, out bool isExclusiveChrome);
        if (chromePrefix is not null && isExclusiveChrome)
        {
            return [chromePrefix];
        }

        // 8. Explicit Web Search Prefixes (g, yt, gh, wiki, tr, or user-defined)
        SearchResultItem? webPrefix = _webSearch.TryMatchPrefix(trimmed);
        if (webPrefix is not null)
        {
            return [webPrefix];
        }

        ReadOnlySpan<char> qSpan = trimmed.AsSpan();
        ulong queryMask = FuzzyMatcher.ComputeCharMask(qSpan);

        var candidates = new List<SearchResultItem>(maxResults * 2 + 6);
        if (chromePrefix is not null)
        {
            candidates.Add(chromePrefix);
        }

        // 9. Instant Calculator, Unit Converter & Live Currency Converter
        SearchResultItem? calcResult = _calculator.TryEvaluate(trimmed);
        if (calcResult is not null)
        {
            candidates.Add(calcResult);
        }

        // 10. Installed Applications (Top-K with CharMask pre-filter + frequency boost)
        SearchAppsTopK(trimmed, qSpan, queryMask, maxResults, candidates);

        // 11. Matching Open Windows (when query >= 2 chars)
        if (trimmed.Length >= 2 && _settingsService.Current.EnableWindowSwitcher)
        {
            candidates.AddRange(_windowSwitcher.Search(trimmed, listAllIfEmpty: false).Take(3));
        }

        // 12. Browser Bookmarks (when query >= 2 chars)
        if (trimmed.Length >= 2 && _settingsService.Current.IndexBrowserBookmarks)
        {
            candidates.AddRange(_bookmarkIndexer
                .Search(trimmed, listAllIfEmpty: false, _usageTracker.GetFrequencyBoost, _pinnedItems.IsPinned)
                .Take(4));
        }

        // 13. Local Files & Folders (Top-K with O(1) CharMask rejection)
        SearchFilesTopK(trimmed, qSpan, queryMask, maxResults, candidates);

        // 14. Fallback or Always-Available Direct Chrome Search Option
        bool directChromeEnabled = _settingsService.Current.EnableDirectChromeSearch;
        if (candidates.Count == 0)
        {
            candidates.Add(directChromeEnabled
                ? _webSearch.CreateChromeSearchResult(trimmed, score: 100.0, isFallback: true)
                : _webSearch.CreateGoogleFallback(trimmed));
            return candidates;
        }

        candidates.Sort((a, b) =>
        {
            int cmp = b.Score.CompareTo(a.Score);
            return cmp != 0 ? cmp : StringComparer.OrdinalIgnoreCase.Compare(a.Title, b.Title);
        });

        if (candidates.Count > maxResults)
        {
            candidates.RemoveRange(maxResults, candidates.Count - maxResults);
        }

        if (directChromeEnabled &&
            trimmed.Length >= 2 &&
            chromePrefix is null &&
            !candidates.Any(r => r.Category == ResultCategory.Web))
        {
            if (candidates.Count >= maxResults)
            {
                candidates.RemoveAt(candidates.Count - 1);
            }

            candidates.Add(_webSearch.CreateChromeSearchResult(trimmed, score: -100.0, isFallback: false));
        }

        return candidates;
    }

    public Task<List<SearchResultItem>> SearchFilesByContentAsync(FileQueryFilter filter, CancellationToken cancellationToken)
    {
        int maxResults = Math.Clamp(_settingsService.Current.MaxVisibleResults, 4, 12);
        return Task.Run(() =>
        {
            var matched = new List<SearchResultItem>(maxResults);
            int scannedFiles = 0;

            foreach (IndexedFile file in _fileIndexer.GetFilesSnapshot())
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (file.IsDirectory || !QuickPreviewService.IsTextFileExtension(file.Extension))
                {
                    continue;
                }

                if (!filter.MatchesMetadata(file))
                {
                    continue;
                }

                int[]? nameIndices = null;
                double nameBonus = 0;
                if (!string.IsNullOrWhiteSpace(filter.RemainingQuery))
                {
                    if (!FuzzyMatcher.TryMatch(filter.RemainingQuery, file.Name, out nameBonus, out nameIndices))
                    {
                        continue;
                    }
                }

                scannedFiles++;
                if (scannedFiles > MaxContentScanFiles)
                {
                    break;
                }

                if (TryFindContentMatch(file.FullPath, filter.ContentTerms, cancellationToken, out string? matchedSnippet))
                {
                    string id = $"file:{file.FullPath}";
                    bool pinned = _pinnedItems.IsPinned(id);
                    double score = 500.0 + nameBonus + _usageTracker.GetFrequencyBoost(id) + (pinned ? 40.0 : 0);

                    _iconExtractor.TryGetCachedIcon(file.FullPath, isDirectory: false, out System.Windows.Media.ImageSource? cachedIcon);
                    matched.Add(new SearchResultItem
                    {
                        Id = id,
                        Title = file.Name,
                        Subtitle = $"{CompactPath(file.DirectoryName)}  ·  {matchedSnippet}",
                        DetailInfo = matchedSnippet,
                        Category = ResultCategory.File,
                        FilePath = file.FullPath,
                        IconPath = file.FullPath,
                        IsDirectory = false,
                        GlyphPathData = GenericFileGlyph,
                        MatchIndices = nameIndices,
                        Score = score,
                        IsPinned = pinned,
                        Icon = cachedIcon,
                        ExecuteAction = () => OpenFile(file.FullPath)
                    });

                    if (matched.Count >= maxResults * 2)
                    {
                        break;
                    }
                }
            }

            return matched
                .OrderByDescending(m => m.Score)
                .ThenBy(m => m.Title, StringComparer.OrdinalIgnoreCase)
                .Take(maxResults)
                .ToList();
        }, cancellationToken);
    }

    public void ExecuteItem(SearchResultItem item)
    {
        if (item.Category is ResultCategory.App or ResultCategory.File or ResultCategory.Command or ResultCategory.Bookmark)
        {
            _usageTracker.RecordUsage(item.Id);
        }

        item.ExecuteAction?.Invoke();
    }

    public void RunAsAdmin(SearchResultItem item)
    {
        if (item.Category is ResultCategory.App)
        {
            _usageTracker.RecordUsage(item.Id);
        }

        item.RunAsAdminAction?.Invoke();
    }

    public void RevealInExplorer(SearchResultItem item)
    {
        if (!item.CanRevealInExplorer || string.IsNullOrWhiteSpace(item.FilePath))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{item.FilePath}\"",
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore explorer errors
        }
    }

    private List<SearchResultItem> SearchFilesWithFilter(FileQueryFilter filter, int maxResults)
    {
        var matches = new List<(IndexedFile File, double Score, int[]? Indices)>(32);

        foreach (IndexedFile file in _fileIndexer.GetFilesSnapshot())
        {
            if (!filter.MatchesMetadata(file))
            {
                continue;
            }

            double score;
            int[]? indices = null;
            if (!string.IsNullOrWhiteSpace(filter.RemainingQuery))
            {
                if (!FuzzyMatcher.TryMatch(filter.RemainingQuery, file.Name, out double nameScore, out int[] nameIndices))
                {
                    continue;
                }

                score = nameScore;
                indices = nameIndices;
            }
            else
            {
                score = 400.0;
            }

            string id = $"file:{file.FullPath}";
            score += _usageTracker.GetFrequencyBoost(id);
            if (_pinnedItems.IsPinned(id))
            {
                score += 40.0;
            }

            if (file.IsDirectory)
            {
                score += 10.0;
            }

            matches.Add((file, score, indices));
        }

        var results = new List<SearchResultItem>(maxResults);
        foreach ((IndexedFile file, double score, int[]? indices) in matches
            .OrderByDescending(m => m.Score)
            .ThenBy(m => m.File.Name, StringComparer.OrdinalIgnoreCase)
            .Take(maxResults))
        {
            results.Add(BuildFileResult(file, score, indices, _pinnedItems.IsPinned($"file:{file.FullPath}")));
        }

        return results;
    }

    private static bool TryFindContentMatch(
        string filePath,
        List<string> terms,
        CancellationToken cancellationToken,
        out string? matchedSnippet)
    {
        matchedSnippet = null;
        try
        {
            var info = new FileInfo(filePath);
            if (!info.Exists || info.Length == 0 || info.Length > MaxContentScanFileBytes)
            {
                return false;
            }

            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

            bool[] found = new bool[terms.Count];
            int remaining = terms.Count;
            int lineNum = 0;
            string? firstSnippet = null;

            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                cancellationToken.ThrowIfCancellationRequested();
                lineNum++;

                for (int i = 0; i < terms.Count; i++)
                {
                    if (!found[i] && line.Contains(terms[i], StringComparison.OrdinalIgnoreCase))
                    {
                        found[i] = true;
                        remaining--;
                        firstSnippet ??= FormatMatchedLine(lineNum, line);
                    }
                }

                if (remaining == 0)
                {
                    matchedSnippet = firstSnippet;
                    return true;
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // Skip unreadable or locked files
        }

        return false;
    }

    private static string FormatMatchedLine(int lineNum, string line)
    {
        string clean = line.Trim();
        if (clean.Length > 72)
        {
            clean = clean[..72] + "…";
        }

        return $"L{lineNum}: {clean}";
    }

    private SearchResultItem? ResolveById(string id, double score, bool isPinned)
    {
        if (id.StartsWith("app:", StringComparison.OrdinalIgnoreCase) ||
            id.StartsWith("uwp:", StringComparison.OrdinalIgnoreCase))
        {
            foreach (IndexedApp app in _appIndexer.GetAppsSnapshot())
            {
                if (string.Equals(app.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return BuildAppResult(app, score, null, isPinned);
                }
            }

            return null;
        }

        if (id.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            string path = id[5..];
            foreach (IndexedFile file in _fileIndexer.GetFilesSnapshot())
            {
                if (string.Equals(file.FullPath, path, StringComparison.OrdinalIgnoreCase))
                {
                    return BuildFileResult(file, score, null, isPinned);
                }
            }

            if (File.Exists(path) || Directory.Exists(path))
            {
                bool isDir = Directory.Exists(path);
                string name = Path.GetFileName(path);
                var synthetic = new IndexedFile(
                    FullPath: path,
                    Name: name,
                    DirectoryName: Path.GetDirectoryName(path) ?? string.Empty,
                    IsDirectory: isDir,
                    CharMask: FuzzyMatcher.ComputeCharMask(name.AsSpan()));
                return BuildFileResult(synthetic, score, null, isPinned);
            }

            return null;
        }

        if (id.StartsWith("bm:", StringComparison.OrdinalIgnoreCase))
        {
            foreach (IndexedBookmark bm in _bookmarkIndexer.GetBookmarksSnapshot())
            {
                if (string.Equals(bm.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return BookmarkIndexerService.ToResult(bm, score, null, isPinned);
                }
            }

            return null;
        }

        if (id.StartsWith("cmd:", StringComparison.OrdinalIgnoreCase))
        {
            SearchResultItem? cmd = _systemCommands.TryGetById(id);
            if (cmd is not null)
            {
                cmd.IsPinned = isPinned;
                return cmd;
            }
        }

        return null;
    }

    private SearchResultItem? ReconstructPinnedFallback(PinnedEntry pinned, double score)
    {
        if (pinned.Category == ResultCategory.Bookmark && !string.IsNullOrWhiteSpace(pinned.Payload))
        {
            string url = pinned.Payload;
            return new SearchResultItem
            {
                Id = pinned.Id,
                Title = pinned.Title,
                Subtitle = pinned.Subtitle,
                DetailInfo = pinned.DetailInfo,
                Category = ResultCategory.Bookmark,
                Payload = url,
                GlyphPathData = BookmarkIndexerService.BookmarkGlyph,
                Score = score,
                IsPinned = true,
                ExecuteAction = () => OpenUrl(url)
            };
        }

        if (pinned.Category == ResultCategory.File && !string.IsNullOrWhiteSpace(pinned.FilePath) &&
            (File.Exists(pinned.FilePath) || Directory.Exists(pinned.FilePath)))
        {
            string path = pinned.FilePath;
            _iconExtractor.TryGetCachedIcon(path, pinned.IsDirectory, out System.Windows.Media.ImageSource? cachedIcon);
            return new SearchResultItem
            {
                Id = pinned.Id,
                Title = pinned.Title,
                Subtitle = pinned.Subtitle,
                Category = ResultCategory.File,
                FilePath = path,
                IconPath = path,
                IsDirectory = pinned.IsDirectory,
                GlyphPathData = pinned.IsDirectory ? GenericFolderGlyph : GenericFileGlyph,
                Score = score,
                IsPinned = true,
                Icon = cachedIcon,
                ExecuteAction = () => OpenFile(path)
            };
        }

        return null;
    }

    private void SearchAppsTopK(string query, ReadOnlySpan<char> qSpan, ulong queryMask, int k, List<SearchResultItem> results)
    {
        IReadOnlyList<IndexedApp> apps = _appIndexer.GetAppsSnapshot();
        var topApps = new List<(IndexedApp Item, double Score)>(k + 1);
        double minScore = double.MinValue;

        for (int i = 0; i < apps.Count; i++)
        {
            IndexedApp app = apps[i];
            if (!FuzzyMatcher.TryScore(qSpan, queryMask, app.Name, app.CharMask, out double matchScore))
            {
                continue;
            }

            double pinBonus = _pinnedItems.IsPinned(app.Id) ? 40.0 : 0.0;
            double finalScore = matchScore + 120.0 + _usageTracker.GetFrequencyBoost(app.Id) + pinBonus;
            if (topApps.Count == k && finalScore <= minScore)
            {
                continue;
            }

            InsertTopK(topApps, app, finalScore, k, out minScore);
        }

        bool highlight = _settingsService.Current.ActiveTheme.Components.HighlightMatches;
        for (int i = 0; i < topApps.Count; i++)
        {
            (IndexedApp app, double finalScore) = topApps[i];

            int[]? matchIndices = null;
            if (highlight)
            {
                FuzzyMatcher.TryMatch(query, app.Name, out _, out matchIndices);
            }

            results.Add(BuildAppResult(app, finalScore, matchIndices, _pinnedItems.IsPinned(app.Id)));
        }
    }

    private SearchResultItem BuildAppResult(IndexedApp app, double score, int[]? matchIndices, bool isPinned)
    {
        string subtitle = !string.IsNullOrWhiteSpace(app.Description)
            ? app.Description
            : !string.IsNullOrWhiteSpace(app.TargetPath)
                ? app.TargetPath
                : app.SourceLocation;

        string iconPath = app.IconSourcePath ?? app.LaunchPath;
        _iconExtractor.TryGetCachedIcon(iconPath, isDirectory: false, out System.Windows.Media.ImageSource? cachedIcon);

        string? resolvedFilePath = app.IsStoreApp
            ? null
            : (!string.IsNullOrWhiteSpace(app.TargetPath) && File.Exists(app.TargetPath)
                ? app.TargetPath
                : app.LaunchPath);

        return new SearchResultItem
        {
            Id = app.Id,
            Title = app.Name,
            Subtitle = subtitle,
            Category = ResultCategory.App,
            FilePath = resolvedFilePath,
            IconPath = iconPath,
            WorkingDirectory = app.WorkingDirectory,
            Arguments = app.Arguments,
            GlyphPathData = GenericAppGlyph,
            MatchIndices = matchIndices,
            Score = score,
            IsPinned = isPinned,
            Icon = cachedIcon,
            ExecuteAction = () => LaunchApplication(app, elevated: false),
            RunAsAdminAction = app.IsStoreApp ? null : () => LaunchApplication(app, elevated: true)
        };
    }

    private void SearchFilesTopK(string query, ReadOnlySpan<char> qSpan, ulong queryMask, int k, List<SearchResultItem> results)
    {
        if (query.Length < 2)
        {
            return;
        }

        var topFiles = new List<(IndexedFile Item, double Score)>(k + 1);
        double minScore = double.MinValue;

        foreach (IndexedFile file in _fileIndexer.GetFilesSnapshot())
        {
            if (!FuzzyMatcher.TryScore(qSpan, queryMask, file.Name, file.CharMask, out double matchScore))
            {
                continue;
            }

            double score = matchScore + (file.IsDirectory ? 12.0 : 0.0);
            if (topFiles.Count == k && score + 120.0 <= minScore)
            {
                continue;
            }

            string id = $"file:{file.FullPath}";
            score += _usageTracker.GetFrequencyBoost(id) + (_pinnedItems.IsPinned(id) ? 40.0 : 0.0);
            if (topFiles.Count == k && score <= minScore)
            {
                continue;
            }

            InsertTopK(topFiles, file, score, k, out minScore);
        }

        bool highlight = _settingsService.Current.ActiveTheme.Components.HighlightMatches;
        for (int i = 0; i < topFiles.Count; i++)
        {
            (IndexedFile file, double score) = topFiles[i];

            int[]? matchIndices = null;
            if (highlight)
            {
                FuzzyMatcher.TryMatch(query, file.Name, out _, out matchIndices);
            }

            results.Add(BuildFileResult(file, score, matchIndices, _pinnedItems.IsPinned($"file:{file.FullPath}")));
        }
    }

    private SearchResultItem BuildFileResult(IndexedFile file, double score, int[]? matchIndices, bool isPinned)
    {
        _iconExtractor.TryGetCachedIcon(file.FullPath, file.IsDirectory, out System.Windows.Media.ImageSource? cachedIcon);

        return new SearchResultItem
        {
            Id = $"file:{file.FullPath}",
            Title = file.Name,
            Subtitle = CompactPath(file.DirectoryName),
            Category = ResultCategory.File,
            FilePath = file.FullPath,
            IconPath = file.FullPath,
            IsDirectory = file.IsDirectory,
            GlyphPathData = file.IsDirectory ? GenericFolderGlyph : GenericFileGlyph,
            MatchIndices = matchIndices,
            Score = score,
            IsPinned = isPinned,
            Icon = cachedIcon,
            ExecuteAction = () => OpenFile(file.FullPath)
        };
    }

    private static void InsertTopK<T>(
        List<(T Item, double Score)> list,
        T item,
        double score,
        int k,
        out double newMinScore)
    {
        int idx = list.Count;
        while (idx > 0 && list[idx - 1].Score < score)
        {
            idx--;
        }

        list.Insert(idx, (item, score));
        if (list.Count > k)
        {
            list.RemoveAt(k);
        }

        newMinScore = list.Count == k ? list[k - 1].Score : double.MinValue;
    }

    private static string CompactPath(string path)
    {
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(userProfile) &&
            path.StartsWith(userProfile, StringComparison.OrdinalIgnoreCase))
        {
            return "~" + path[userProfile.Length..];
        }

        return path;
    }

    private static void LaunchApplication(IndexedApp app, bool elevated)
    {
        try
        {
            if (app.IsStoreApp)
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = app.LaunchPath,
                    UseShellExecute = true
                });
                return;
            }

            string target = elevated && !string.IsNullOrWhiteSpace(app.TargetPath) && File.Exists(app.TargetPath)
                ? app.TargetPath
                : app.LaunchPath;

            var startInfo = new ProcessStartInfo
            {
                FileName = target,
                Arguments = elevated ? (app.Arguments ?? string.Empty) : string.Empty,
                UseShellExecute = true
            };

            if (elevated)
            {
                startInfo.Verb = "runas";
            }

            if (!string.IsNullOrWhiteSpace(app.WorkingDirectory) && Directory.Exists(app.WorkingDirectory))
            {
                startInfo.WorkingDirectory = app.WorkingDirectory;
            }

            Process.Start(startInfo);
        }
        catch
        {
            if (!elevated && !string.IsNullOrWhiteSpace(app.TargetPath) && File.Exists(app.TargetPath))
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = app.TargetPath,
                        Arguments = app.Arguments ?? string.Empty,
                        WorkingDirectory = app.WorkingDirectory ?? Path.GetDirectoryName(app.TargetPath) ?? string.Empty,
                        UseShellExecute = true
                    });
                }
                catch
                {
                    // Ignore launch error
                }
            }
        }
    }

    private static void OpenFile(string fullPath)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = fullPath,
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore file open error
        }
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
