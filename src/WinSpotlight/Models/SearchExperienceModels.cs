using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace WinSpotlight.Models;

public sealed record IndexedBookmark(
    string Id,
    string Title,
    string Url,
    string Host,
    string BrowserName,
    string FolderPath);

public sealed class PinnedEntry
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public ResultCategory Category { get; set; }
    public string? FilePath { get; set; }
    public string? Payload { get; set; }
    public string? IconPath { get; set; }
    public bool IsDirectory { get; set; }
    public string? DetailInfo { get; set; }
    public DateTime PinnedUtc { get; set; } = DateTime.UtcNow;
}

public sealed record PreviewMetadataRow(string Label, string Value);

public sealed class QuickPreviewContent
{
    public required string Title { get; init; }
    public string Subtitle { get; init; } = string.Empty;
    public required ResultCategory Category { get; init; }
    public string CategoryLabel { get; init; } = string.Empty;
    public ImageSource? Icon { get; init; }
    public string? GlyphPathData { get; init; }
    public ImageSource? PreviewImage { get; init; }
    public string? TextSnippet { get; init; }
    public string? SnippetCaption { get; init; }
    public IReadOnlyList<string> DirectoryEntries { get; init; } = [];
    public IReadOnlyList<PreviewMetadataRow> Metadata { get; init; } = [];

    public bool HasImageIcon => Icon is not null;
    public bool HasPreviewImage => PreviewImage is not null;
    public bool HasTextSnippet => !string.IsNullOrEmpty(TextSnippet);
    public bool HasDirectoryEntries => DirectoryEntries.Count > 0;
    public bool HasMetadata => Metadata.Count > 0;
    public bool HasVisualBody => HasPreviewImage || HasTextSnippet || HasDirectoryEntries;
}
