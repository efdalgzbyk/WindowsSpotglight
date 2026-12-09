using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using WinSpotlight.Helpers;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

/// <summary>
/// Indexes Start Menu, Desktop (.lnk / .exe), and Microsoft Store / UWP applications (shell:AppsFolder).
/// </summary>
public sealed class AppIndexerService
{
    private readonly IconExtractorService _iconExtractor;
    private readonly SettingsService _settingsService;
    private readonly object _syncRoot = new();
    private List<IndexedApp> _apps = [];

    public AppIndexerService(IconExtractorService iconExtractor, SettingsService settingsService)
    {
        _iconExtractor = iconExtractor;
        _settingsService = settingsService;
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
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var indexed = new List<IndexedApp>(256);

            foreach ((string rootPath, string sourceLabel) in sources)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath))
                {
                    continue;
                }

                ScanDirectory(rootPath, sourceLabel, seenKeys, seenNames, indexed, cancellationToken);
            }

            if (_settingsService.Current.IndexUwpApps)
            {
                ScanAppsFolder(seenNames, indexed, cancellationToken);
            }

            indexed.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));

            lock (_syncRoot)
            {
                _apps = indexed;
            }

            // Warm only the first 60 icons lazily to preserve low memory footprint
            _ = Task.Run(() => WarmIconCache(indexed, cancellationToken), cancellationToken);
        }, cancellationToken);
    }

    private static void ScanDirectory(
        string rootPath,
        string sourceLabel,
        HashSet<string> seenKeys,
        HashSet<string> seenNames,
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

                    string dedupKey = !string.IsNullOrWhiteSpace(app.TargetPath)
                        ? $"{app.Name}|{app.TargetPath}"
                        : app.Name;

                    if (seenKeys.Add(dedupKey))
                    {
                        seenNames.Add(app.Name);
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

    private static void ScanAppsFolder(
        HashSet<string> seenNames,
        List<IndexedApp> indexed,
        CancellationToken cancellationToken)
    {
        NativeMethods.IShellItem? appsFolder = null;
        NativeMethods.IEnumShellItems? enumerator = null;
        IntPtr enumPtr = IntPtr.Zero;

        try
        {
            int hr = NativeMethods.SHGetKnownFolderItem(
                NativeMethods.FolderIdAppsFolder,
                0,
                IntPtr.Zero,
                NativeMethods.ShellItemGuid,
                out appsFolder);

            if (hr != 0 || appsFolder is null)
            {
                return;
            }

            hr = appsFolder.BindToHandler(
                IntPtr.Zero,
                NativeMethods.BhidEnumItems,
                NativeMethods.EnumShellItemsGuid,
                out enumPtr);

            if (hr != 0 || enumPtr == IntPtr.Zero)
            {
                return;
            }

            enumerator = (NativeMethods.IEnumShellItems)Marshal.GetObjectForIUnknown(enumPtr);
            Marshal.Release(enumPtr);
            enumPtr = IntPtr.Zero;

            while (enumerator.Next(1, out NativeMethods.IShellItem? item, out uint fetched) == 0 && fetched == 1 && item is not null)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    string? name = GetShellDisplayName(item, NativeMethods.SIGDN.SIGDN_NORMALDISPLAY);
                    string? aumid = GetShellDisplayName(item, NativeMethods.SIGDN.SIGDN_PARENTRELATIVEPARSING);

                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(aumid))
                    {
                        continue;
                    }

                    name = name.Trim();
                    if (name.Contains("uninstall", StringComparison.OrdinalIgnoreCase) ||
                        name.StartsWith("readme", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    // Skip duplicates already indexed with a direct Win32 .lnk/.exe path
                    if (!seenNames.Add(name))
                    {
                        continue;
                    }

                    string shellUri = $"shell:AppsFolder\\{aumid}";
                    bool isUwp = aumid.Contains('!');

                    indexed.Add(new IndexedApp(
                        Id: $"uwp:{aumid}",
                        Name: name,
                        LaunchPath: shellUri,
                        TargetPath: null,
                        Arguments: null,
                        WorkingDirectory: null,
                        IconSourcePath: shellUri,
                        Description: isUwp ? "Microsoft Store App" : "Windows Application",
                        SourceLocation: "AppsFolder",
                        IsStoreApp: true,
                        CharMask: FuzzyMatcher.ComputeCharMask(name.AsSpan())));
                }
                finally
                {
                    Marshal.ReleaseComObject(item);
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // Ignore AppsFolder COM failure on restricted environments
        }
        finally
        {
            if (enumPtr != IntPtr.Zero)
            {
                Marshal.Release(enumPtr);
            }

            if (enumerator is not null)
            {
                Marshal.ReleaseComObject(enumerator);
            }

            if (appsFolder is not null)
            {
                Marshal.ReleaseComObject(appsFolder);
            }
        }
    }

    private static string? GetShellDisplayName(NativeMethods.IShellItem item, NativeMethods.SIGDN sigdn)
    {
        IntPtr ptr = IntPtr.Zero;
        try
        {
            int hr = item.GetDisplayName(sigdn, out ptr);
            return hr == 0 && ptr != IntPtr.Zero ? Marshal.PtrToStringUni(ptr) : null;
        }
        finally
        {
            if (ptr != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(ptr);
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

        if (displayName.Contains("uninstall", StringComparison.OrdinalIgnoreCase) ||
            displayName.StartsWith("readme", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            ResolvedShortcut? resolved = ShellLinkResolver.Resolve(filePath);
            string? targetPath = resolved?.TargetPath;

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

            string id = $"app:{(!string.IsNullOrWhiteSpace(targetPath) ? targetPath : filePath)}";
            return new IndexedApp(
                Id: id,
                Name: displayName,
                LaunchPath: filePath,
                TargetPath: targetPath,
                Arguments: resolved?.Arguments,
                WorkingDirectory: resolved?.WorkingDirectory,
                IconSourcePath: filePath,
                Description: resolved?.Description,
                SourceLocation: sourceLabel,
                IsStoreApp: false,
                CharMask: FuzzyMatcher.ComputeCharMask(displayName.AsSpan()));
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
            SourceLocation: sourceLabel,
            IsStoreApp: false,
            CharMask: FuzzyMatcher.ComputeCharMask(displayName.AsSpan()));
    }

    private void WarmIconCache(IReadOnlyList<IndexedApp> apps, CancellationToken cancellationToken)
    {
        // Warm only the top 18 apps to keep cold-startup RAM and disk I/O ultra-low
        foreach (IndexedApp app in apps.Take(18))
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
