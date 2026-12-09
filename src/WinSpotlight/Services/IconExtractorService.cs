using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinSpotlight.Helpers;

namespace WinSpotlight.Services;

/// <summary>
/// Extracts crisp native Windows icons (including shell:AppsFolder UWP icons) into a
/// RAM-bounded LRU memory cache of frozen cross-thread BitmapSources.
/// </summary>
public sealed class IconExtractorService
{
    // 48x48 BGRA is ~9 KB per icon — crisp at 150% DPI while keeping RAM usage tiny
    private const int DesiredIconSize = 48;
    private const int MaxCachedIcons = 180;

    private readonly object _lock = new();
    private readonly Dictionary<string, LinkedListNode<CacheEntry>> _map = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<CacheEntry> _lru = new();

    private sealed record CacheEntry(string Key, ImageSource? Icon);

    public int CachedCount
    {
        get
        {
            lock (_lock)
            {
                return _map.Count;
            }
        }
    }

    public bool TryGetCachedIcon(string path, bool isDirectory, out ImageSource? icon)
    {
        string key = GetCacheKey(path, isDirectory);
        lock (_lock)
        {
            if (_map.TryGetValue(key, out LinkedListNode<CacheEntry>? node))
            {
                _lru.Remove(node);
                _lru.AddFirst(node);
                icon = node.Value.Icon;
                return true;
            }
        }

        icon = null;
        return false;
    }

    public ImageSource? GetIcon(string path, bool isDirectory = false)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        string cacheKey = GetCacheKey(path, isDirectory);
        if (TryGetCachedIcon(path, isDirectory, out ImageSource? cached))
        {
            return cached;
        }

        ImageSource? extracted = ExtractIconCore(path, isDirectory);

        lock (_lock)
        {
            if (_map.TryGetValue(cacheKey, out LinkedListNode<CacheEntry>? existing))
            {
                return existing.Value.Icon;
            }

            var node = new LinkedListNode<CacheEntry>(new CacheEntry(cacheKey, extracted));
            _lru.AddFirst(node);
            _map[cacheKey] = node;

            while (_map.Count > MaxCachedIcons && _lru.Last is not null)
            {
                LinkedListNode<CacheEntry> oldest = _lru.Last;
                _lru.RemoveLast();
                _map.Remove(oldest.Value.Key);
            }
        }

        return extracted;
    }

    public void ClearCache()
    {
        lock (_lock)
        {
            _map.Clear();
            _lru.Clear();
        }
    }

    /// <summary>
    /// Evicts least-recently-used icons down to maxEntries during idle memory trimming.
    /// </summary>
    public void TrimTo(int maxEntries)
    {
        int cap = Math.Max(0, maxEntries);
        lock (_lock)
        {
            while (_map.Count > cap && _lru.Last is not null)
            {
                LinkedListNode<CacheEntry> oldest = _lru.Last;
                _lru.RemoveLast();
                _map.Remove(oldest.Value.Key);
            }
        }
    }

    private static string GetCacheKey(string path, bool isDirectory)
    {
        if (isDirectory)
        {
            return "dir::generic";
        }

        if (path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
        {
            return "uwp::" + path;
        }

        string ext = Path.GetExtension(path);
        if (string.IsNullOrEmpty(ext))
        {
            return "file::" + path;
        }

        if (ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".ico", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".url", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".appref-ms", StringComparison.OrdinalIgnoreCase))
        {
            return "file::" + path;
        }

        return "ext::" + ext.ToLowerInvariant();
    }

    private static ImageSource? ExtractIconCore(string path, bool isDirectory)
    {
        bool isShellUri = path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase);

        if (isShellUri || File.Exists(path) || Directory.Exists(path))
        {
            ImageSource? highRes = TryExtractViaShellItemImageFactory(path);
            if (highRes is not null)
            {
                return highRes;
            }
        }

        return isShellUri ? null : TryExtractViaShellFileInfo(path, isDirectory);
    }

    private static ImageSource? TryExtractViaShellItemImageFactory(string path)
    {
        NativeMethods.IShellItemImageFactory? factory = null;
        IntPtr hBitmap = IntPtr.Zero;
        try
        {
            int hr = NativeMethods.SHCreateItemFromParsingName(
                path,
                IntPtr.Zero,
                NativeMethods.ShellItemImageFactoryGuid,
                out factory);

            if (hr != 0 || factory is null)
            {
                return null;
            }

            var size = new NativeMethods.SIZE(DesiredIconSize, DesiredIconSize);
            hr = factory.GetImage(
                size,
                NativeMethods.SIIGBF.SIIGBF_ICONONLY | NativeMethods.SIIGBF.SIIGBF_BIGGERSIZEOK,
                out hBitmap);

            if (hr != 0 || hBitmap == IntPtr.Zero)
            {
                return null;
            }

            BitmapSource source = Imaging.CreateBitmapSourceFromHBitmap(
                hBitmap,
                IntPtr.Zero,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());

            source.Freeze();
            return source;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (hBitmap != IntPtr.Zero)
            {
                NativeMethods.DeleteObject(hBitmap);
            }

            if (factory is not null)
            {
                Marshal.ReleaseComObject(factory);
            }
        }
    }

    private static ImageSource? TryExtractViaShellFileInfo(string path, bool isDirectory)
    {
        IntPtr hIcon = IntPtr.Zero;
        try
        {
            uint flags = NativeMethods.SHGFI_ICON | NativeMethods.SHGFI_LARGEICON;
            uint attributes = isDirectory
                ? NativeMethods.FILE_ATTRIBUTE_DIRECTORY
                : NativeMethods.FILE_ATTRIBUTE_NORMAL;

            if (!File.Exists(path) && !Directory.Exists(path))
            {
                flags |= NativeMethods.SHGFI_USEFILEATTRIBUTES;
            }

            IntPtr result = NativeMethods.SHGetFileInfo(
                path,
                attributes,
                out NativeMethods.SHFILEINFO shinfo,
                (uint)Marshal.SizeOf<NativeMethods.SHFILEINFO>(),
                flags);

            if (result == IntPtr.Zero || shinfo.hIcon == IntPtr.Zero)
            {
                return null;
            }

            hIcon = shinfo.hIcon;
            BitmapSource source = Imaging.CreateBitmapSourceFromHIcon(
                hIcon,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());

            source.Freeze();
            return source;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (hIcon != IntPtr.Zero)
            {
                NativeMethods.DestroyIcon(hIcon);
            }
        }
    }
}
