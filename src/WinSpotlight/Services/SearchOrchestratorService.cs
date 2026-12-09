using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using WinSpotlight.Helpers;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

/// <summary>
/// High-throughput search orchestrator using 64-bit CharMask bitwise pre-filtering and fixed Top-K selection.
/// Highlight indices and SearchResultItem objects are materialized ONLY for the final winning items.
/// </summary>
public sealed class SearchOrchestratorService
{
    private const string GenericAppGlyph =
        "M4,4 H10 V10 H4 Z M14,4 H20 V10 H14 Z M4,14 H10 V20 H4 Z M14,14 H20 V20 H14 Z";

    private const string GenericFolderGlyph =
        "M3,6 A2,2 0 0,1 5,4 H10 L12,6 H19 A2,2 0 0,1 21,8 V18 A2,2 0 0,1 19,20 H5 A2,2 0 0,1 3,18 V6 Z";

    private const string GenericFileGlyph =
        "M6,2 H14 L20,8 V20 A2,2 0 0,1 18,22 H6 A2,2 0 0,1 4,20 V4 A2,2 0 0,1 6,2 Z M13,3.5 V9 H18.5 L13,3.5 Z";

    private readonly AppIndexerService _appIndexer;
    private readonly FileIndexerService _fileIndexer;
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

    public List<SearchResultItem> Search(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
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

        // 5. Explicit Web Search Prefixes (g, yt, gh, wiki, tr, or user-defined)
        SearchResultItem? webPrefix = _webSearch.TryMatchPrefix(trimmed);
        if (webPrefix is not null)
        {
            return [webPrefix];
        }

        ReadOnlySpan<char> qSpan = trimmed.AsSpan();
        ulong queryMask = FuzzyMatcher.ComputeCharMask(qSpan);

        var candidates = new List<SearchResultItem>(maxResults * 2 + 4);

        // 6. Instant Calculator, Unit Converter & Live Currency Converter
        SearchResultItem? calcResult = _calculator.TryEvaluate(trimmed);
        if (calcResult is not null)
        {
            candidates.Add(calcResult);
        }

        // 7. Installed Applications (Top-K with CharMask pre-filter + frequency boost)
        SearchAppsTopK(trimmed, qSpan, queryMask, maxResults, candidates);

        // 8. Matching Open Windows (when query >= 2 chars)
        if (trimmed.Length >= 2 && _settingsService.Current.EnableWindowSwitcher)
        {
            candidates.AddRange(_windowSwitcher.Search(trimmed, listAllIfEmpty: false).Take(3));
        }

        // 9. Local Files & Folders (Top-K with O(1) CharMask rejection — zero LINQ sort over 25k files)
        SearchFilesTopK(trimmed, qSpan, queryMask, maxResults, candidates);

        // 10. Fallback Google Search when no local matches exist
        if (candidates.Count == 0)
        {
            candidates.Add(_webSearch.CreateGoogleFallback(trimmed));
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

        return candidates;
    }

    public void ExecuteItem(SearchResultItem item)
    {
        if (item.Category is ResultCategory.App or ResultCategory.File or ResultCategory.Command)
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

            double finalScore = matchScore + 120.0 + _usageTracker.GetFrequencyBoost(app.Id);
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

            results.Add(new SearchResultItem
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
                Score = finalScore,
                Icon = cachedIcon,
                ExecuteAction = () => LaunchApplication(app, elevated: false),
                RunAsAdminAction = app.IsStoreApp ? null : () => LaunchApplication(app, elevated: true)
            });
        }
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
            // O(1) 64-bit mask check skips 95-99% of non-matching files without touching strings
            if (!FuzzyMatcher.TryScore(qSpan, queryMask, file.Name, file.CharMask, out double matchScore))
            {
                continue;
            }

            double score = matchScore + (file.IsDirectory ? 12.0 : 0.0);
            if (topFiles.Count == k && score + 80.0 <= minScore)
            {
                continue;
            }

            score += _usageTracker.GetFrequencyBoost($"file:{file.FullPath}");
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

            _iconExtractor.TryGetCachedIcon(file.FullPath, file.IsDirectory, out System.Windows.Media.ImageSource? cachedIcon);

            results.Add(new SearchResultItem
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
                Icon = cachedIcon,
                ExecuteAction = () => OpenFile(file.FullPath)
            });
        }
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
}
