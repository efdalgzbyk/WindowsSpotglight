using System;

namespace WinSpotlight.Models;

public sealed record ClipboardEntry(
    string Id,
    string Text,
    string Preview,
    DateTime CapturedUtc);

public sealed record OpenWindowInfo(
    IntPtr Handle,
    string Title,
    string ProcessName,
    string? ExecutablePath);

public sealed class WebShortcutEntry
{
    public string Prefix { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string UrlTemplate { get; set; } = string.Empty;
}
