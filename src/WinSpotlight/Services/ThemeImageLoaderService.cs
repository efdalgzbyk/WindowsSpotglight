using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinSpotlight.Services;

/// <summary>
/// Loads and caches background artwork for .wstheme cards while enforcing DecodePixelWidth = 900
/// so even 4K wallpapers decode to ~1.5 MB frozen BitmapSources instead of ~33 MB.
/// </summary>
public sealed class ThemeImageLoaderService
{
    private const int MaxDecodeWidth = 900;
    private const long MaxDownloadBytes = 5 * 1024 * 1024; // 5 MB safety limit

    private readonly string _cacheDir;
    private CancellationTokenSource? _pendingLoadCts;

    public ThemeImageLoaderService()
    {
        _cacheDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinSpotlight",
            "themes",
            "cache");
    }

    public ImageSource? CurrentImage { get; private set; }
    public string CurrentSource { get; private set; } = string.Empty;

    public event EventHandler<ImageSource?>? ActiveImageChanged;

    public async Task<ImageSource?> LoadActiveImageAsync(string? source)
    {
        _pendingLoadCts?.Cancel();
        _pendingLoadCts?.Dispose();
        var cts = new CancellationTokenSource();
        _pendingLoadCts = cts;
        CancellationToken token = cts.Token;

        string normalized = source?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(normalized))
        {
            CurrentSource = string.Empty;
            CurrentImage = null;
            ActiveImageChanged?.Invoke(this, null);
            return null;
        }

        if (string.Equals(normalized, CurrentSource, StringComparison.Ordinal) && CurrentImage is not null)
        {
            return CurrentImage;
        }

        ImageSource? loaded = await ResolveImageAsync(normalized, token).ConfigureAwait(false);
        if (token.IsCancellationRequested)
        {
            return null;
        }

        CurrentSource = normalized;
        CurrentImage = loaded;
        ActiveImageChanged?.Invoke(this, loaded);
        return loaded;
    }

    public Task<ImageSource?> LoadPreviewImageAsync(string? source, CancellationToken cancellationToken = default)
    {
        string normalized = source?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(normalized))
        {
            return Task.FromResult<ImageSource?>(null);
        }

        return ResolveImageAsync(normalized, cancellationToken);
    }

    private async Task<ImageSource?> ResolveImageAsync(string source, CancellationToken ct)
    {
        try
        {
            // 1. Bundled built-in theme wallpaper ("builtin://tokyo-rain")
            if (source.StartsWith("builtin://", StringComparison.OrdinalIgnoreCase))
            {
                string key = source["builtin://".Length..].Trim().ToLowerInvariant();
                return LoadFromPackResource($"pack://application:,,,/WinSpotlight;component/Resources/Themes/{key}.jpg");
            }

            // 2. Embedded Data URI ("data:image/jpeg;base64,..." or png/webp)
            if (source.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
            {
                int commaIdx = source.IndexOf(',');
                if (commaIdx <= 0 || !source[..commaIdx].Contains("base64", StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                string b64 = source[(commaIdx + 1)..];
                if (b64.Length > MaxDownloadBytes * 2)
                {
                    return null;
                }

                byte[] bytes = Convert.FromBase64String(b64);
                return DecodeBytes(bytes);
            }

            // 3. HTTPS Remote Image URL (cached on disk by SHA256)
            if (source.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                string cachedPath = GetCachedFilePath(source);
                if (File.Exists(cachedPath))
                {
                    return DecodeFile(cachedPath);
                }

                byte[]? downloaded = await DownloadHttpsBytesAsync(source, ct).ConfigureAwait(false);
                if (downloaded is null || ct.IsCancellationRequested)
                {
                    return null;
                }

                try
                {
                    Directory.CreateDirectory(_cacheDir);
                    string tmp = cachedPath + ".tmp";
                    await File.WriteAllBytesAsync(tmp, downloaded, ct).ConfigureAwait(false);
                    File.Move(tmp, cachedPath, overwrite: true);
                }
                catch
                {
                    // Cache write failure is non-fatal
                }

                return DecodeBytes(downloaded);
            }

            // 4. Local file path
            if (File.Exists(source))
            {
                return DecodeFile(source);
            }
        }
        catch
        {
            // Corrupted or unreachable image gracefully falls back to gradient surface
        }

        return null;
    }

    private static ImageSource? LoadFromPackResource(string packUri)
    {
        try
        {
            var uri = new Uri(packUri, UriKind.Absolute);
            var streamInfo = Application.GetResourceStream(uri);
            if (streamInfo?.Stream is null)
            {
                return null;
            }

            using Stream stream = streamInfo.Stream;
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            return DecodeBytes(ms.ToArray());
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource? DecodeFile(string filePath)
    {
        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var ms = new MemoryStream();
        fs.CopyTo(ms);
        return DecodeBytes(ms.ToArray());
    }

    private static ImageSource? DecodeBytes(byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            return null;
        }

        using var ms = new MemoryStream(bytes);
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.DecodePixelWidth = MaxDecodeWidth;
        bmp.StreamSource = ms;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    private static async Task<byte[]?> DownloadHttpsBytesAsync(string url, CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("WinSpotlight/2.1");

        using HttpResponseMessage resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
        {
            return null;
        }

        if (resp.Content.Headers.ContentLength is long len && len > MaxDownloadBytes)
        {
            return null;
        }

        await using Stream stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var ms = new MemoryStream();
        byte[] buffer = new byte[16_384];
        long total = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > MaxDownloadBytes)
            {
                return null;
            }

            ms.Write(buffer, 0, read);
        }

        return ms.ToArray();
    }

    private string GetCachedFilePath(string url)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(url));
        return Path.Combine(_cacheDir, Convert.ToHexString(hash).ToLowerInvariant() + ".img");
    }
}
