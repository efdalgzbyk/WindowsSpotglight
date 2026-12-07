namespace WinSpotlight.Models;

public sealed record IndexedFile(
    string FullPath,
    string Name,
    string DirectoryName,
    string Extension,
    bool IsDirectory);
