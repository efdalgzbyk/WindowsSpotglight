using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using WinSpotlight.Helpers;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

/// <summary>
/// Aggregates and ranks results across calculator, web prefixes, system commands, apps, and indexed files.
/// </summary>
public sealed class SearchOrchestratorService
{
    public const int MaxVisibleResults = 8;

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
    private readonly UsageTrackerService _usageTracker;
    private readonly IconExtractorService _iconExtractor;

    public SearchOrchestratorService(
        AppIndexerService appIndexer,
        FileIndexerService fileIndexer,
        CalculatorService calculator,
        SystemCommandService systemCommands,
        WebSearchService webSearch,
        UsageTrackerService usageTracker,
        IconExtractorService iconExtractor)
    {
        _appIndexer = appIndexer;
        _fileIndexer = fileIndexer;
        _calculator = calculator;
        _systemCommands = systemCommands;
        _webSearch = webSearch;
        _usageTracker = usageTracker;
        _iconExtractor = iconExtractor;
    }

    public List<SearchResultItem> Search(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        string trimmed = query.Trim();

        // 1. Slash System Commands take exclusive priority when query starts with '/'
        if (trimmed.StartsWith('/'))
        {
            return _systemCommands.Match(trimmed).Take(MaxVisibleResults).ToList();
        }

        // 2. Explicit web search prefixes (g, yt, gh) show immediately at top
        SearchResultItem? webPrefix = _webSearch.TryMatchPrefix(trimmed);
        if (webPrefix is not null)
        {
            return [webPrefix];
        }

        var candidates = new List<SearchResultItem>(24);

        // 3. Instant Calculator & Unit Converter (always top item when matched)
        SearchResultItem? calcResult = _calculator.TryEvaluate(trimmed);
        if (calcResult is not null)
        {
            candidates.Add(calcResult);
        }

        // 4. Installed Applications (fuzzy score + usage frequency boost)
        SearchApps(trimmed, candidates);

        // 5. Local Files & Folders (Desktop, Documents, Downloads)
        SearchFiles(trimmed, candidates);

        // 6. Fallback Google Search when no local matches exist
        if (candidates.Count == 0)
        {
            candidates.Add(_webSearch.CreateGoogleFallback(trimmed));
            return candidates;
        }

        return candidates
            .OrderByDescending(c => c.Score)
            .ThenBy(c => c.Title, StringComparer.OrdinalIgnoreCase)
            .Take(MaxVisibleResults)
            .ToList();
    }

    public void ExecuteItem(SearchResultItem item)
    {
        if (item.Category is ResultCategory.App or ResultCategory.File or ResultCategory.Command)
        {
            _usageTracker.RecordUsage(item.Id);
        }

        item.ExecuteAction?.Invoke();
    }

    public void RevealInExplorer(SearchResultItem item)
    {
        if (string.IsNullOrWhiteSpace(item.FilePath))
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
            // Ignore explorer invocation errors
        }
    }

    private void SearchApps(string query, List<SearchResultItem> results)
    {
        IReadOnlyList<IndexedApp> apps = _appIndexer.GetAppsSnapshot();

        foreach (IndexedApp app in apps)
        {
            if (!FuzzyMatcher.TryMatch(query, app.Name, out double matchScore))
            {
                continue;
            }

            // Apps receive a slight baseline priority over files, plus launch frequency ranking
            double finalScore = matchScore + 120.0 + _usageTracker.GetFrequencyBoost(app.Id);

            string subtitle = !string.IsNullOrWhiteSpace(app.Description)
                ? app.Description
                : !string.IsNullOrWhiteSpace(app.TargetPath)
                    ? app.TargetPath
                    : app.SourceLocation;

            string? iconPath = app.IconSourcePath ?? app.LaunchPath;
            _iconExtractor.TryGetCachedIcon(iconPath, isDirectory: false, out System.Windows.Media.ImageSource? cachedIcon);

            var item = new SearchResultItem
            {
                Id = app.Id,
                Title = app.Name,
                Subtitle = subtitle,
                Category = ResultCategory.App,
                FilePath = !string.IsNullOrWhiteSpace(app.TargetPath) && File.Exists(app.TargetPath)
                    ? app.TargetPath
                    : app.LaunchPath,
                IconPath = iconPath,
                WorkingDirectory = app.WorkingDirectory,
                Arguments = app.Arguments,
                GlyphPathData = GenericAppGlyph,
                Score = finalScore,
                Icon = cachedIcon,
                ExecuteAction = () => LaunchApplication(app)
            };

            results.Add(item);
        }
    }

    private void SearchFiles(string query, List<SearchResultItem> results)
    {
        // Keep single-character searches focused on apps for snappy relevance
        if (query.Length < 2)
        {
            return;
        }

        var topFiles = new List<(IndexedFile File, double Score)>(16);

        foreach (IndexedFile file in _fileIndexer.GetFilesSnapshot())
        {
            if (!FuzzyMatcher.TryMatch(query, file.Name, out double matchScore))
            {
                continue;
            }

            double score = matchScore + _usageTracker.GetFrequencyBoost($"file:{file.FullPath}");
            if (file.IsDirectory)
            {
                score += 12.0;
            }

            topFiles.Add((file, score));
        }

        foreach ((IndexedFile file, double score) in topFiles.OrderByDescending(x => x.Score).Take(MaxVisibleResults))
        {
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
                Score = score,
                Icon = cachedIcon,
                ExecuteAction = () => OpenFile(file.FullPath)
            });
        }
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

    private static void LaunchApplication(IndexedApp app)
    {
        try
        {
            // Launching the .lnk or .exe via UseShellExecute preserves UAC manifests, MSI shortcuts, and Store apps
            var startInfo = new ProcessStartInfo
            {
                FileName = app.LaunchPath,
                UseShellExecute = true
            };

            if (!string.IsNullOrWhiteSpace(app.WorkingDirectory) && Directory.Exists(app.WorkingDirectory))
            {
                startInfo.WorkingDirectory = app.WorkingDirectory;
            }

            Process.Start(startInfo);
        }
        catch
        {
            // Fallback to resolved target executable if shortcut invocation fails
            if (!string.IsNullOrWhiteSpace(app.TargetPath) && File.Exists(app.TargetPath))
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
                    // Ignore launch failure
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
            // Ignore file open failure
        }
    }
}
