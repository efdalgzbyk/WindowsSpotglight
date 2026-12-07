using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WinSpotlight.Helpers;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

/// <summary>
/// Indexes installed Windows applications from Start Menu and Desktop directories (.lnk and .exe).
/// </summary>
public sealed class AppIndexerService
{
    private readonly IconExtractorService _iconExtractor;
    private readonly object _syncRoot = new();
    private List<IndexedApp> _apps = [];

    public AppIndexerService(IconExtractorService iconExtractor)
    {
        _iconExtractor = iconExtractor;
    }

    public int IndexedCount
    {
        get
        {
            lock (_syncRoot)
            {
                return _apps.Count;
            }
        }
    }

    public IReadOnlyList<IndexedApp> GetAppsSnapshot()
    {
        lock (_syncRoot)
        {
            return _apps;
        }
    }

    public Task IndexAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var sources = new (string Path, string Label)[]
            {
                (Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "Start Menu"),
                (Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Start Menu"),
                (Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "Public Desktop"),
                (Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Desktop")
            };

            var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var indexed = new List<IndexedApp>(256);

            foreach ((string rootPath, string sourceLabel) in sources)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath))
                {
                    continue;
                }

                ScanDirectory(rootPath, sourceLabel, seenKeys, indexed, cancellationToken);
            }

            indexed.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));

            lock (_syncRoot)
            {
                _apps = indexed;
            }

            // Warm icon cache in the background for crisp, zero-flicker search results
            _ = Task.Run(() => WarmIconCache(indexed, cancellationToken), cancellationToken);
        }, cancellationToken);
    }

    private static void ScanDirectory(
        string rootPath,
        string sourceLabel,
        HashSet<string> seenKeys,
        List<IndexedApp> indexed,
        CancellationToken cancellationToken)
    {
        var stack = new Stack<string>();
        stack.Push(rootPath);

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string currentDir = stack.Pop();

            try
            {
                foreach (string file in Directory.EnumerateFiles(currentDir))
                {
                    string ext = Path.GetExtension(file);
                    if (!ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) &&
                        !ext.Equals(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    IndexedApp? app = BuildIndexedApp(file, ext, sourceLabel);
                    if (app is null)
                    {
                        continue;
                    }

                    // Deduplicate identical app names pointing to the same executable or shortcut name
                    string dedupKey = !string.IsNullOrWhiteSpace(app.TargetPath)
                        ? $"{app.Name}|{app.TargetPath}"
                        : app.Name;

                    if (seenKeys.Add(dedupKey))
                    {
                        indexed.Add(app);
                    }
                }
            }
            catch
            {
                // Skip unreadable folders
            }

            try
            {
                foreach (string subDir in Directory.EnumerateDirectories(currentDir))
                {
                    stack.Push(subDir);
                }
            }
            catch
            {
                // Skip restricted subdirectories
            }
        }
    }

    private static IndexedApp? BuildIndexedApp(string filePath, string ext, string sourceLabel)
    {
        string displayName = Path.GetFileNameWithoutExtension(filePath).Trim();
        if (string.IsNullOrWhiteSpace(displayName))
        {
            return null;
        }

        // Skip Windows installer/uninstaller clutter from Start Menu shortcuts
        if (displayName.Contains("uninstall", StringComparison.OrdinalIgnoreCase) ||
            displayName.StartsWith("readme", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            ResolvedShortcut? resolved = ShellLinkResolver.Resolve(filePath);
            string? targetPath = resolved?.TargetPath;

            // Skip shortcuts pointing strictly to web URLs or helper docs
            if (!string.IsNullOrWhiteSpace(targetPath))
            {
                string targetExt = Path.GetExtension(targetPath);
                if (targetExt.Equals(".chm", StringComparison.OrdinalIgnoreCase) ||
                    targetExt.Equals(".hlp", StringComparison.OrdinalIgnoreCase) ||
                    targetExt.Equals(".txt", StringComparison.OrdinalIgnoreCase) ||
                    targetExt.Equals(".html", StringComparison.OrdinalIgnoreCase) ||
                    targetExt.Equals(".url", StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }
            }

            string iconSource = !string.IsNullOrWhiteSpace(targetPath) && File.Exists(targetPath)
                ? filePath // Shell handles custom shortcut icons and targets via the .lnk cleanly
                : filePath;

            string id = $"app:{(!string.IsNullOrWhiteSpace(targetPath) ? targetPath : filePath)}";
            return new IndexedApp(
                Id: id,
                Name: displayName,
                LaunchPath: filePath,
                TargetPath: targetPath,
                Arguments: resolved?.Arguments,
                WorkingDirectory: resolved?.WorkingDirectory,
                IconSourcePath: iconSource,
                Description: resolved?.Description,
                SourceLocation: sourceLabel);
        }

        return new IndexedApp(
            Id: $"app:{filePath}",
            Name: displayName,
            LaunchPath: filePath,
            TargetPath: filePath,
            Arguments: null,
            WorkingDirectory: Path.GetDirectoryName(filePath),
            IconSourcePath: filePath,
            Description: null,
            SourceLocation: sourceLabel);
    }

    private void WarmIconCache(IReadOnlyList<IndexedApp> apps, CancellationToken cancellationToken)
    {
        foreach (IndexedApp app in apps.Take(150))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(app.IconSourcePath))
            {
                _iconExtractor.GetIcon(app.IconSourcePath, isDirectory: false);
            }
        }
    }
}
