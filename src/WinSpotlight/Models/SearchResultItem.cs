using System;
using System.Windows.Media;
using WinSpotlight.Helpers;

namespace WinSpotlight.Models;

public sealed class SearchResultItem : ObservableObject
{
    private ImageSource? _icon;

    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string Subtitle { get; init; }
    public required ResultCategory Category { get; init; }

    public string CategoryLabel => Category switch
    {
        ResultCategory.App => "App",
        ResultCategory.Calculator => "Calculator",
        ResultCategory.File => "File",
        ResultCategory.Command => "Command",
        ResultCategory.Web => "Web",
        _ => string.Empty
    };

    public string PrimaryActionHint => Category switch
    {
        ResultCategory.App => "Launch",
        ResultCategory.Calculator => "Copy",
        ResultCategory.File => "Open",
        ResultCategory.Command => "Execute",
        ResultCategory.Web => "Search",
        _ => "Open"
    };

    /// <summary>
    /// Full file system path for apps and files (enables Ctrl+Enter reveal in Explorer).
    /// </summary>
    public string? FilePath { get; init; }

    /// <summary>
    /// Path used by IconExtractorService when resolving uncached icons asynchronously.
    /// </summary>
    public string? IconPath { get; init; }

    /// <summary>
    /// Indicates whether the represented file system entry is a directory.
    /// </summary>
    public bool IsDirectory { get; init; }

    /// <summary>
    /// Payload such as calculated result string, launch arguments, URL, or command key.
    /// </summary>
    public string? Payload { get; init; }

    /// <summary>
    /// Optional working directory when launching an application.
    /// </summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>
    /// Optional launch arguments for resolved shortcuts.
    /// </summary>
    public string? Arguments { get; init; }

    /// <summary>
    /// Optional vector path geometry used when no native image icon is attached.
    /// </summary>
    public string? GlyphPathData { get; init; }

    /// <summary>
    /// Ranking score computed by fuzzy matcher and usage frequency.
    /// </summary>
    public double Score { get; init; }

    /// <summary>
    /// Indicates whether Ctrl+Enter can reveal this item in Windows File Explorer.
    /// </summary>
    public bool CanRevealInExplorer => !string.IsNullOrWhiteSpace(FilePath);

    /// <summary>
    /// Action executed on Enter. Returns true if the launcher window should hide.
    /// </summary>
    public Action? ExecuteAction { get; init; }

    /// <summary>
    /// Native extracted icon (populated synchronously from cache or asynchronously on demand).
    /// </summary>
    public ImageSource? Icon
    {
        get => _icon;
        set
        {
            if (SetProperty(ref _icon, value))
            {
                OnPropertyChanged(nameof(HasImageIcon));
            }
        }
    }

    public bool HasImageIcon => _icon is not null;
}
