namespace WinSpotlight.Models;

/// <summary>
/// Compact indexed file record carrying a precomputed 64-bit CharMask for O(1) bitwise search rejection.
/// </summary>
public sealed record IndexedFile(
    string FullPath,
    string Name,
    string DirectoryName,
    bool IsDirectory,
    ulong CharMask);
