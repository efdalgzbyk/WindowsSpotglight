using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinSpotlight.Helpers;

namespace WinSpotlight.Services;

/// <summary>
/// Extracts crisp, high-resolution native Windows icons for apps, shortcuts, files, and folders
/// and caches frozen cross-thread BitmapSources in memory.
/// </summary>
public sealed class IconExtractorService
{
    private const int DesiredIconSize = 64;

    private readonly ConcurrentDictionary<string, ImageSource?> _cache = new(StringComparer.OrdinalIgnoreCase);

    public bool TryGetCachedIcon(string path, bool isDirectory, out ImageSource? icon)
    {
        string key = GetCacheKey(path, isDirectory);
        return _cache.TryGetValue(key, out icon);
    }

    public ImageSource? GetIcon(string path, bool isDirectory = false)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        string cacheKey = GetCacheKey(path, isDirectory);
        return _cache.GetOrAdd(cacheKey, _ => ExtractIconCore(path, isDirectory));
    }

    public void ClearCache()
    {
        _cache.Clear();
    }

    private static string GetCacheKey(string path, bool isDirectory)
    {
        if (isDirectory)
        {
            return "dir::generic";
        }

        string ext = Path.GetExtension(path);
        if (string.IsNullOrEmpty(ext))
        {
            return "file::" + path;
        }

        // Executables, shortcuts, icons, and MSI installers carry unique per-file icons
        if (ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".ico", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".url", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".appref-ms", StringComparison.OrdinalIgnoreCase))
        {
            return "file::" + path;
        }

        // Share cached icon across files with the same document/media extension
        return "ext::" + ext.ToLowerInvariant();
    }

    private static ImageSource? ExtractIconCore(string path, bool isDirectory)
    {
        // Primary: IShellItemImageFactory delivers high-res alpha-blended Vista/10/11 icons
        if (File.Exists(path) || Directory.Exists(path))
        {
            ImageSource? highRes = TryExtractViaShellItemImageFactory(path);
            if (highRes is not null)
            {
                return highRes;
            }
        }

        // Fallback: SHGetFileInfo works reliably for extensions, virtual paths, or non-STA threads
        return TryExtractViaShellFileInfo(path, isDirectory);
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
