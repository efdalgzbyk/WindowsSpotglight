using System;
using System.Windows.Media;
using WinSpotlight.Helpers;

namespace WinSpotlight.Models;

public sealed class SearchResultItem : ObservableObject
{
    private ImageSource? _icon;
    private bool _isArmedForConfirmation;
    private bool _isPinned;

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
        ResultCategory.Clipboard => "Clipboard",
        ResultCategory.Window => "Window",
        ResultCategory.Terminal => "Terminal",
        ResultCategory.Bookmark => "Bookmark",
        _ => string.Empty
    };

    public string PrimaryActionHint
    {
        get
        {
            if (_isArmedForConfirmation)
            {
                return "Confirm";
            }

            return Category switch
            {
                ResultCategory.App => "Launch",
                ResultCategory.Calculator => "Copy",
                ResultCategory.File => "Open",
                ResultCategory.Command => "Execute",
                ResultCategory.Web => "Search",
                ResultCategory.Clipboard => "Copy",
                ResultCategory.Window => "Focus",
                ResultCategory.Terminal => "Run",
                ResultCategory.Bookmark => "Open",
                _ => "Open"
            };
        }
    }

    /// <summary>
    /// Displayed subtitle; flips to a warning prompt when awaiting second-Enter confirmation.
    /// </summary>
    public string DisplaySubtitle => _isArmedForConfirmation
        ? "Press Enter again to confirm this action, or Esc to cancel"
        : Subtitle;

    /// <summary>
    /// Full file system path for apps and files (enables Ctrl+Enter reveal in Explorer and Ctrl+C copy).
    /// </summary>
    public string? FilePath { get; init; }

    /// <summary>
    /// Path or shell URI used by IconExtractorService when resolving uncached icons asynchronously.
    /// </summary>
    public string? IconPath { get; init; }

    /// <summary>
    /// Indicates whether the represented file system entry is a directory.
    /// </summary>
    public bool IsDirectory { get; init; }

    /// <summary>
    /// Payload such as calculated result string, launch arguments, URL, clipboard text, or command key.
    /// </summary>
    public string? Payload { get; init; }

    /// <summary>
    /// Text copied to clipboard when the user presses Ctrl+C on this item.
    /// </summary>
    public string? CopyableText => Category switch
    {
        ResultCategory.Calculator => Payload ?? Title,
        ResultCategory.Clipboard => Payload ?? Title,
        ResultCategory.Web => Payload ?? Title,
        ResultCategory.Terminal => Payload ?? Title,
        ResultCategory.Bookmark => Payload ?? Title,
        _ => FilePath ?? Payload ?? Title
    };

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
    /// Character indices within Title that matched the user's fuzzy query (for highlight rendering).
    /// </summary>
    public int[]? MatchIndices { get; init; }

    /// <summary>
    /// Ranking score computed by fuzzy matcher and usage frequency.
    /// </summary>
    public double Score { get; init; }

    /// <summary>
    /// Optional secondary detail shown in Quick Look (e.g., bookmark browser & folder path, or matched content line).
    /// </summary>
    public string? DetailInfo { get; init; }

    /// <summary>
    /// Indicates whether the item can be pinned to Quick Access via Ctrl+P.
    /// </summary>
    public bool CanPin => Category is ResultCategory.App or ResultCategory.File or ResultCategory.Bookmark or ResultCategory.Command;

    public bool IsPinned
    {
        get => _isPinned;
        set => SetProperty(ref _isPinned, value);
    }

    /// <summary>
    /// Indicates whether Ctrl+Enter can reveal this item in Windows File Explorer.
    /// </summary>
    public bool CanRevealInExplorer => !string.IsNullOrWhiteSpace(FilePath) && !FilePath.StartsWith("shell:", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Indicates whether Ctrl+Shift+Enter can execute this item elevated as Administrator.
    /// </summary>
    public bool CanRunAsAdmin => RunAsAdminAction is not null;

    /// <summary>
    /// Indicates whether destructive commands require a second Enter press before execution.
    /// </summary>
    public bool RequiresConfirmation { get; init; }

    public bool IsArmedForConfirmation
    {
        get => _isArmedForConfirmation;
        set
        {
            if (SetProperty(ref _isArmedForConfirmation, value))
            {
                OnPropertyChanged(nameof(DisplaySubtitle));
                OnPropertyChanged(nameof(PrimaryActionHint));
            }
        }
    }

    /// <summary>
    /// Primary action executed on Enter.
    /// </summary>
    public Action? ExecuteAction { get; init; }

    /// <summary>
    /// Optional elevated action executed on Ctrl+Shift+Enter.
    /// </summary>
    public Action? RunAsAdminAction { get; init; }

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
