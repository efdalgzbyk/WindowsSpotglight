using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

/// <summary>
/// Generates lightweight, RAM-bounded Quick Look previews (images, text/code snippets,
/// directory listings, clipboard text, bookmarks, and rich metadata) asynchronously on demand.
/// </summary>
public sealed class QuickPreviewService
{
    private const long MaxPreviewImageBytes = 20L * 1024 * 1024;
    private const int MaxTextPreviewBytes = 6 * 1024;
    private const int MaxTextPreviewLines = 42;
    private const int MaxDirectoryPreviewEntries = 14;
    private const int PreviewImageDecodeWidth = 340;

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".ico", ".tif", ".tiff", ".webp"
    };

    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".markdown", ".json", ".xml", ".yaml", ".yml", ".toml", ".ini", ".cfg", ".conf",
        ".csv", ".tsv", ".log", ".env", ".gitignore", ".editorconfig",
        ".cs", ".csproj", ".sln", ".xaml", ".vb", ".fs",
        ".js", ".jsx", ".ts", ".tsx", ".mjs", ".cjs", ".html", ".htm", ".css", ".scss", ".less", ".svg",
        ".py", ".rb", ".go", ".rs", ".java", ".kt", ".c", ".h", ".cpp", ".hpp", ".php", ".swift", ".dart",
        ".sql", ".sh", ".bash", ".zsh", ".ps1", ".psm1", ".bat", ".cmd", ".dockerfile"
    };

    public static bool IsTextFileExtension(string? extension)
    {
        return !string.IsNullOrEmpty(extension) && TextExtensions.Contains(extension);
    }

    public static bool IsImageFileExtension(string? extension)
    {
        return !string.IsNullOrEmpty(extension) && ImageExtensions.Contains(extension);
    }

    public Task<QuickPreviewContent> BuildPreviewAsync(SearchResultItem item, CancellationToken cancellationToken)
    {
        return Task.Run(() => BuildPreviewCore(item, cancellationToken), cancellationToken);
    }

    private static QuickPreviewContent BuildPreviewCore(SearchResultItem item, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return item.Category switch
        {
            ResultCategory.File => BuildFileOrFolderPreview(item, cancellationToken),
            ResultCategory.Clipboard => BuildClipboardPreview(item),
            ResultCategory.Bookmark => BuildBookmarkPreview(item),
            ResultCategory.Calculator => BuildCalculatorPreview(item),
            ResultCategory.App => BuildAppPreview(item),
            ResultCategory.Window => BuildWindowPreview(item),
            ResultCategory.Terminal => BuildTerminalPreview(item),
            ResultCategory.Web => BuildWebPreview(item),
            _ => BuildGenericPreview(item)
        };
    }

    private static QuickPreviewContent BuildFileOrFolderPreview(SearchResultItem item, CancellationToken cancellationToken)
    {
        string path = item.FilePath ?? string.Empty;
        var metadata = new List<PreviewMetadataRow>(5);

        if (item.IsDirectory)
        {
            var entries = new List<string>(MaxDirectoryPreviewEntries);
            int totalChildren = 0;

            try
            {
                var dirInfo = new DirectoryInfo(path);
                if (dirInfo.Exists)
                {
                    metadata.Add(new PreviewMetadataRow("Type", "Folder"));
                    metadata.Add(new PreviewMetadataRow("Modified", FormatDate(dirInfo.LastWriteTime)));

                    var dirs = new List<string>();
                    var files = new List<string>();
                    foreach (FileSystemInfo fsi in dirInfo.EnumerateFileSystemInfos())
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        totalChildren++;
                        if (fsi is DirectoryInfo)
                        {
                            if (dirs.Count < MaxDirectoryPreviewEntries) dirs.Add($"▸  {fsi.Name}/");
                        }
                        else
                        {
                            if (files.Count < MaxDirectoryPreviewEntries) files.Add($"·  {fsi.Name}");
                        }

                        if (totalChildren >= 500)
                        {
                            break;
                        }
                    }

                    entries.AddRange(dirs.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).Take(MaxDirectoryPreviewEntries));
                    int remaining = MaxDirectoryPreviewEntries - entries.Count;
                    if (remaining > 0)
                    {
                        entries.AddRange(files.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).Take(remaining));
                    }

                    string countLabel = totalChildren >= 500 ? "500+ items" : $"{totalChildren} items";
                    metadata.Add(new PreviewMetadataRow("Contents", countLabel));
                }
            }
            catch
            {
                metadata.Add(new PreviewMetadataRow("Type", "Folder"));
            }

            if (!string.IsNullOrWhiteSpace(path))
            {
                metadata.Add(new PreviewMetadataRow("Path", path));
            }

            return new QuickPreviewContent
            {
                Title = item.Title,
                Subtitle = item.Subtitle,
                Category = item.Category,
                CategoryLabel = "Folder",
                Icon = item.Icon,
                GlyphPathData = item.GlyphPathData,
                DirectoryEntries = entries,
                SnippetCaption = entries.Count > 0 ? "Folder Contents" : "Empty folder",
                Metadata = metadata
            };
        }

        string ext = Path.GetExtension(path);
        ImageSource? previewImage = null;
        string? textSnippet = null;
        string? snippetCaption = null;

        try
        {
            var fileInfo = new FileInfo(path);
            if (fileInfo.Exists)
            {
                string typeLabel = string.IsNullOrEmpty(ext) ? "File" : $"{ext.TrimStart('.').ToUpperInvariant()} File";
                metadata.Add(new PreviewMetadataRow("Type", typeLabel));
                metadata.Add(new PreviewMetadataRow("Size", FormatFileSize(fileInfo.Length)));
                metadata.Add(new PreviewMetadataRow("Modified", FormatDate(fileInfo.LastWriteTime)));

                if (IsImageFileExtension(ext) && fileInfo.Length > 0 && fileInfo.Length <= MaxPreviewImageBytes)
                {
                    previewImage = TryLoadPreviewImage(path, out string? dimensions);
                    if (!string.IsNullOrEmpty(dimensions))
                    {
                        metadata.Insert(1, new PreviewMetadataRow("Dimensions", dimensions));
                    }
                }
                else if (IsTextFileExtension(ext) && fileInfo.Length > 0)
                {
                    textSnippet = TryReadTextSnippet(path, out bool truncated);
                    if (!string.IsNullOrEmpty(textSnippet))
                    {
                        snippetCaption = truncated ? "Text Preview (truncated)" : "Text Preview";
                    }
                }
            }
        }
        catch
        {
            // File may have been moved or locked
        }

        if (!string.IsNullOrWhiteSpace(item.DetailInfo))
        {
            metadata.Add(new PreviewMetadataRow("Match", item.DetailInfo));
        }

        if (!string.IsNullOrWhiteSpace(path))
        {
            metadata.Add(new PreviewMetadataRow("Path", path));
        }

        return new QuickPreviewContent
        {
            Title = item.Title,
            Subtitle = item.Subtitle,
            Category = item.Category,
            CategoryLabel = item.CategoryLabel,
            Icon = item.Icon,
            GlyphPathData = item.GlyphPathData,
            PreviewImage = previewImage,
            TextSnippet = textSnippet,
            SnippetCaption = snippetCaption,
            Metadata = metadata
        };
    }

    private static QuickPreviewContent BuildClipboardPreview(SearchResultItem item)
    {
        string text = item.Payload ?? item.Title;
        int lineCount = text.Split('\n').Length;

        return new QuickPreviewContent
        {
            Title = "Clipboard Entry",
            Subtitle = item.Subtitle,
            Category = item.Category,
            CategoryLabel = item.CategoryLabel,
            Icon = item.Icon,
            GlyphPathData = item.GlyphPathData,
            TextSnippet = text.Length > 3_500 ? text[..3_500] + "\n…" : text,
            SnippetCaption = $"{text.Length:N0} chars · {lineCount} {(lineCount == 1 ? "line" : "lines")}",
            Metadata =
            [
                new PreviewMetadataRow("Action", "Enter to copy back to clipboard")
            ]
        };
    }

    private static QuickPreviewContent BuildBookmarkPreview(SearchResultItem item)
    {
        var metadata = new List<PreviewMetadataRow>();
        if (!string.IsNullOrWhiteSpace(item.DetailInfo))
        {
            metadata.Add(new PreviewMetadataRow("Source", item.DetailInfo));
        }

        if (!string.IsNullOrWhiteSpace(item.Payload))
        {
            metadata.Add(new PreviewMetadataRow("URL", item.Payload));
        }

        metadata.Add(new PreviewMetadataRow("Shortcuts", "Enter: Open · Ctrl+C: Copy URL · Ctrl+P: Pin"));

        return new QuickPreviewContent
        {
            Title = item.Title,
            Subtitle = item.Subtitle,
            Category = item.Category,
            CategoryLabel = item.CategoryLabel,
            Icon = item.Icon,
            GlyphPathData = item.GlyphPathData,
            TextSnippet = item.Payload,
            SnippetCaption = "Bookmark URL",
            Metadata = metadata
        };
    }

    private static QuickPreviewContent BuildCalculatorPreview(SearchResultItem item)
    {
        return new QuickPreviewContent
        {
            Title = item.Title,
            Subtitle = item.Subtitle,
            Category = item.Category,
            CategoryLabel = item.CategoryLabel,
            Icon = item.Icon,
            GlyphPathData = item.GlyphPathData,
            TextSnippet = item.Payload ?? item.Title,
            SnippetCaption = "Computed Result",
            Metadata =
            [
                new PreviewMetadataRow("Action", "Enter or Ctrl+C to copy value")
            ]
        };
    }

    private static QuickPreviewContent BuildAppPreview(SearchResultItem item)
    {
        var metadata = new List<PreviewMetadataRow>
        {
            new("Type", item.CanRunAsAdmin ? "Desktop Application" : "Windows / Store App")
        };

        if (!string.IsNullOrWhiteSpace(item.FilePath))
        {
            metadata.Add(new PreviewMetadataRow("Target", item.FilePath));
            try
            {
                var fi = new FileInfo(item.FilePath);
                if (fi.Exists)
                {
                    metadata.Add(new PreviewMetadataRow("Modified", FormatDate(fi.LastWriteTime)));
                }
            }
            catch
            {
                // Ignore
            }
        }

        if (!string.IsNullOrWhiteSpace(item.WorkingDirectory))
        {
            metadata.Add(new PreviewMetadataRow("Working Dir", item.WorkingDirectory));
        }

        metadata.Add(new PreviewMetadataRow("Shortcuts", item.CanRunAsAdmin
            ? "Enter: Launch · Ctrl+Shift+Enter: Admin · Ctrl+P: Pin"
            : "Enter: Launch · Ctrl+P: Pin"));

        return new QuickPreviewContent
        {
            Title = item.Title,
            Subtitle = item.Subtitle,
            Category = item.Category,
            CategoryLabel = item.CategoryLabel,
            Icon = item.Icon,
            GlyphPathData = item.GlyphPathData,
            Metadata = metadata
        };
    }

    private static QuickPreviewContent BuildWindowPreview(SearchResultItem item)
    {
        var metadata = new List<PreviewMetadataRow>
        {
            new("Action", "Enter to bring window to front")
        };

        if (!string.IsNullOrWhiteSpace(item.FilePath))
        {
            metadata.Add(new PreviewMetadataRow("Process", item.FilePath));
        }

        return new QuickPreviewContent
        {
            Title = item.Title,
            Subtitle = item.Subtitle,
            Category = item.Category,
            CategoryLabel = item.CategoryLabel,
            Icon = item.Icon,
            GlyphPathData = item.GlyphPathData,
            Metadata = metadata
        };
    }

    private static QuickPreviewContent BuildTerminalPreview(SearchResultItem item)
    {
        return new QuickPreviewContent
        {
            Title = item.Title,
            Subtitle = item.Subtitle,
            Category = item.Category,
            CategoryLabel = item.CategoryLabel,
            Icon = item.Icon,
            GlyphPathData = item.GlyphPathData,
            TextSnippet = item.Payload,
            SnippetCaption = "Shell Command",
            Metadata =
            [
                new PreviewMetadataRow("Shortcuts", "Enter: Run · Ctrl+Shift+Enter: Run as Admin")
            ]
        };
    }

    private static QuickPreviewContent BuildWebPreview(SearchResultItem item)
    {
        return new QuickPreviewContent
        {
            Title = item.Title,
            Subtitle = item.Subtitle,
            Category = item.Category,
            CategoryLabel = item.CategoryLabel,
            Icon = item.Icon,
            GlyphPathData = item.GlyphPathData,
            TextSnippet = item.Payload,
            SnippetCaption = "Target URL",
            Metadata =
            [
                new PreviewMetadataRow("Action", "Enter to open in default browser")
            ]
        };
    }

    private static QuickPreviewContent BuildGenericPreview(SearchResultItem item)
    {
        var metadata = new List<PreviewMetadataRow>
        {
            new("Category", item.CategoryLabel)
        };

        if (!string.IsNullOrWhiteSpace(item.Payload))
        {
            metadata.Add(new PreviewMetadataRow("Command", item.Payload));
        }

        if (item.RequiresConfirmation)
        {
            metadata.Add(new PreviewMetadataRow("Safety", "Requires double Enter confirmation"));
        }

        return new QuickPreviewContent
        {
            Title = item.Title,
            Subtitle = item.Subtitle,
            Category = item.Category,
            CategoryLabel = item.CategoryLabel,
            Icon = item.Icon,
            GlyphPathData = item.GlyphPathData,
            Metadata = metadata
        };
    }

    private static ImageSource? TryLoadPreviewImage(string path, out string? dimensions)
    {
        dimensions = null;
        try
        {
            byte[] bytes;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                bytes = new byte[fs.Length];
                int readTotal = 0;
                while (readTotal < bytes.Length)
                {
                    int n = fs.Read(bytes, readTotal, bytes.Length - readTotal);
                    if (n <= 0) break;
                    readTotal += n;
                }
            }

            // Read original pixel dimensions first without full decode
            using (var probeStream = new MemoryStream(bytes, writable: false))
            {
                BitmapDecoder decoder = BitmapDecoder.Create(probeStream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                if (decoder.Frames.Count > 0)
                {
                    BitmapFrame frame = decoder.Frames[0];
                    dimensions = $"{frame.PixelWidth} × {frame.PixelHeight} px";
                }
            }

            using var decodeStream = new MemoryStream(bytes, writable: false);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = PreviewImageDecodeWidth;
            bitmap.StreamSource = decodeStream;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    private static string? TryReadTextSnippet(string path, out bool truncated)
    {
        truncated = false;
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            int toRead = (int)Math.Min(MaxTextPreviewBytes, fs.Length);
            byte[] buffer = new byte[toRead];
            int bytesRead = fs.Read(buffer, 0, toRead);
            if (bytesRead <= 0)
            {
                return null;
            }

            // Reject binary files containing NUL bytes
            for (int i = 0; i < bytesRead; i++)
            {
                if (buffer[i] == 0)
                {
                    return null;
                }
            }

            truncated = fs.Length > bytesRead;
            string raw = Encoding.UTF8.GetString(buffer, 0, bytesRead).Replace("\r\n", "\n").Replace('\r', '\n');
            string[] lines = raw.Split('\n');

            if (lines.Length > MaxTextPreviewLines)
            {
                truncated = true;
                raw = string.Join("\n", lines.Take(MaxTextPreviewLines));
            }

            raw = raw.TrimEnd();
            if (truncated && !string.IsNullOrEmpty(raw))
            {
                raw += "\n…";
            }

            return raw;
        }
        catch
        {
            return null;
        }
    }

    private static string FormatFileSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        double kb = bytes / 1024.0;
        if (kb < 1024) return $"{kb:F1} KB";
        double mb = kb / 1024.0;
        if (mb < 1024) return $"{mb:F2} MB";
        double gb = mb / 1024.0;
        return $"{gb:F2} GB";
    }

    private static string FormatDate(DateTime localTime)
    {
        return localTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    }
}
