using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WinSpotlight.Helpers;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

/// <summary>
/// Asynchronously indexes Desktop, Documents, Downloads, and custom user folders with live FileSystemWatcher updates.
/// </summary>
public sealed class FileIndexerService : IDisposable
{
    private const int MaxDepth = 5;
    private const int MaxIndexedItems = 25_000;

    private static readonly HashSet<string> IgnoredDirectoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git",
        ".vs",
        ".vscode",
        ".idea",
        "node_modules",
        "bin",
        "obj",
        "packages",
        "__pycache__",
        ".venv",
        "venv",
        ".nuget",
        "$RECYCLE.BIN",
        "System Volume Information"
    };

    private static readonly HashSet<string> IgnoredFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "desktop.ini",
        "thumbs.db",
        ".ds_store"
    };

    private readonly SettingsService _settingsService;
    private readonly ConcurrentDictionary<string, IndexedFile> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly object _watcherLock = new();
    private bool _disposed;

    public FileIndexerService(SettingsService settingsService)
    {
        _settingsService = settingsService;
    }

    public int IndexedCount => _files.Count;

    public ICollection<IndexedFile> GetFilesSnapshot() => _files.Values;

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            DisposeWatchers();
            _files.Clear();

            List<string> roots = GetIndexedRoots();
            int count = 0;

            foreach (string root in roots)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!Directory.Exists(root))
                {
                    continue;
                }

                ScanRoot(root, ref count, cancellationToken);
                AttachWatcher(root);
            }
        }, cancellationToken);
    }

    private List<string> GetIndexedRoots()
    {
        var roots = new List<string>(6);

        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        string? downloads = NativeMethods.GetDownloadsFolderPath();

        if (string.IsNullOrWhiteSpace(downloads))
        {
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrWhiteSpace(userProfile))
            {
                downloads = Path.Combine(userProfile, "Downloads");
            }
        }

        AddIfUnique(roots, desktop);
        AddIfUnique(roots, documents);
        AddIfUnique(roots, downloads);

        foreach (string custom in _settingsService.Current.CustomFolders)
        {
            AddIfUnique(roots, custom);
        }

        return roots;
    }

    private static void AddIfUnique(List<string> list, string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            return;
        }

        try
        {
            string full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
            if (!list.Any(existing => existing.Equals(full, StringComparison.OrdinalIgnoreCase)))
            {
                list.Add(full);
            }
        }
        catch
        {
            // Skip invalid custom paths
        }
    }

    private void ScanRoot(string rootPath, ref int totalCount, CancellationToken cancellationToken)
    {
        var stack = new Stack<(string Path, int Depth)>();
        stack.Push((rootPath, 0));

        while (stack.Count > 0 && totalCount < MaxIndexedItems)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (string currentDir, int depth) = stack.Pop();

            try
            {
                foreach (string file in Directory.EnumerateFiles(currentDir))
                {
                    if (totalCount >= MaxIndexedItems)
                    {
                        break;
                    }

                    if (TryAddEntry(file, isDirectory: false, rootPath))
                    {
                        totalCount++;
                    }
                }
            }
            catch
            {
                // Ignore restricted directories
            }

            if (depth >= MaxDepth)
            {
                continue;
            }

            try
            {
                foreach (string dir in Directory.EnumerateDirectories(currentDir))
                {
                    if (totalCount >= MaxIndexedItems)
                    {
                        break;
                    }

                    string dirName = Path.GetFileName(dir);
                    if (ShouldSkipDirectory(dir, dirName))
                    {
                        continue;
                    }

                    if (TryAddEntry(dir, isDirectory: true, rootPath))
                    {
                        totalCount++;
                    }

                    stack.Push((dir, depth + 1));
                }
            }
            catch
            {
                // Ignore restricted directories
            }
        }
    }

    private bool TryAddEntry(string fullPath, bool isDirectory, string? rootHint = null)
    {
        string name = Path.GetFileName(fullPath);
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        if (!isDirectory)
        {
            if (IgnoredFileNames.Contains(name))
            {
                return false;
            }

            string ext = Path.GetExtension(fullPath);
            if (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(
                    Path.GetDirectoryName(fullPath)?.TrimEnd(Path.DirectorySeparatorChar),
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory).TrimEnd(Path.DirectorySeparatorChar),
                    StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }
        else if (IgnoredDirectoryNames.Contains(name))
        {
            return false;
        }

        if (IsInsideIgnoredPath(fullPath, rootHint))
        {
            return false;
        }

        string dirName = Path.GetDirectoryName(fullPath) ?? string.Empty;
        string extension = isDirectory ? string.Empty : Path.GetExtension(fullPath);

        _files[fullPath] = new IndexedFile(fullPath, name, dirName, extension, isDirectory);
        return true;
    }

    private static bool ShouldSkipDirectory(string fullPath, string dirName)
    {
        if (string.IsNullOrWhiteSpace(dirName) || dirName.StartsWith('.') || IgnoredDirectoryNames.Contains(dirName))
        {
            return true;
        }

        try
        {
            FileAttributes attrs = File.GetAttributes(fullPath);
            if ((attrs & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) != 0)
            {
                return true;
            }
        }
        catch
        {
            return true;
        }

        return false;
    }

    private static bool IsInsideIgnoredPath(string fullPath, string? rootHint)
    {
        string relative = !string.IsNullOrEmpty(rootHint) && fullPath.StartsWith(rootHint, StringComparison.OrdinalIgnoreCase)
            ? fullPath[rootHint.Length..]
            : fullPath;

        string[] segments = relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < segments.Length - 1; i++)
        {
            if (IgnoredDirectoryNames.Contains(segments[i]))
            {
                return true;
            }
        }

        return false;
    }

    private void AttachWatcher(string rootPath)
    {
        try
        {
            var watcher = new FileSystemWatcher(rootPath)
            {
                IncludeSubdirectories = true,
                InternalBufferSize = 32_768,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName
            };

            watcher.Created += (_, e) => OnFileCreated(e.FullPath, rootPath);
            watcher.Deleted += (_, e) => OnFileDeleted(e.FullPath);
            watcher.Renamed += (_, e) => OnFileRenamed(e.OldFullPath, e.FullPath, rootPath);
            watcher.Error += (_, _) => { };

            watcher.EnableRaisingEvents = true;

            lock (_watcherLock)
            {
                if (_disposed)
                {
                    watcher.Dispose();
                    return;
                }

                _watchers.Add(watcher);
            }
        }
        catch
        {
            // Unable to watch directory
        }
    }

    private void OnFileCreated(string fullPath, string rootPath)
    {
        if (_files.Count >= MaxIndexedItems)
        {
            return;
        }

        bool isDir = Directory.Exists(fullPath);
        if (!isDir && !File.Exists(fullPath))
        {
            return;
        }

        TryAddEntry(fullPath, isDir, rootPath);
    }

    private void OnFileDeleted(string fullPath)
    {
        _files.TryRemove(fullPath, out _);

        string prefix = fullPath.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        foreach (string key in _files.Keys)
        {
            if (key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                _files.TryRemove(key, out _);
            }
        }
    }

    private void OnFileRenamed(string oldFullPath, string newFullPath, string rootPath)
    {
        OnFileDeleted(oldFullPath);
        OnFileCreated(newFullPath, rootPath);
    }

    private void DisposeWatchers()
    {
        lock (_watcherLock)
        {
            foreach (FileSystemWatcher watcher in _watchers)
            {
                try
                {
                    watcher.EnableRaisingEvents = false;
                    watcher.Dispose();
                }
                catch
                {
                    // Ignore
                }
            }

            _watchers.Clear();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        DisposeWatchers();
    }
}
