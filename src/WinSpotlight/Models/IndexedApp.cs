namespace WinSpotlight.Models;

public sealed record IndexedApp(
    string Id,
    string Name,
    string LaunchPath,
    string? TargetPath,
    string? Arguments,
    string? WorkingDirectory,
    string? IconSourcePath,
    string? Description,
    string SourceLocation,
    bool IsStoreApp = false,
    ulong CharMask = 0);
