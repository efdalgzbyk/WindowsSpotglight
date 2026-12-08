using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using WinSpotlight.Helpers;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

/// <summary>
/// Event-driven clipboard history listener using Win32 AddClipboardFormatListener (zero polling CPU).
/// Strictly bounded to 50 entries and 4 KB per entry to guarantee minimal RAM consumption.
/// </summary>
public sealed class ClipboardHistoryService : IDisposable
{
    private const int MaxEntries = 50;
    private const int MaxTextLength = 4_096;

    private const string ClipboardGlyph =
        "M16,3 H14.82 C14.4,1.84 13.3,1 12,1 C10.7,1 9.6,1.84 9.18,3 H8 A2,2 0 0,0 6,5 V19 A2,2 0 0,0 8,21 H16 A2,2 0 0,0 18,19 V5 A2,2 0 0,0 16,3 Z " +
        "M12,3 A1,1 0 1,1 12,5 A1,1 0 1,1 12,3 Z M16,19 H8 V5 H10 V7 H14 V5 H16 V19 Z";

    private const string ClearGlyph =
        "M9,3 V4 H4 V6 H5 V19 A2,2 0 0,0 7,21 H17 A2,2 0 0,0 19,19 V6 H20 V4 H15 V3 H9 Z M7,6 H17 V19 H7 V6 Z";

    private readonly SettingsService _settingsService;
    private readonly object _lock = new();
    private readonly List<ClipboardEntry> _entries = new(MaxEntries);

    private HwndSource? _hwndSource;
    private IntPtr _hwnd;
    private bool _listening;
    private bool _disposed;
    private string? _lastInternalCopy;

    public ClipboardHistoryService(SettingsService settingsService)
    {
        _settingsService = settingsService;
    }

    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _entries.Count;
            }
        }
    }

    public void Attach(IntPtr windowHandle)
    {
        if (windowHandle == IntPtr.Zero || _listening)
        {
            return;
        }

        _hwnd = windowHandle;
        _hwndSource = HwndSource.FromHwnd(windowHandle);
        _hwndSource?.AddHook(WndProc);
        _listening = NativeMethods.AddClipboardFormatListener(windowHandle);
    }

    public void AddManualEntry(string text)
    {
        RecordText(text);
    }

    public void Clear()
    {
        lock (_lock)
        {
            _entries.Clear();
        }
    }

    public List<SearchResultItem> Search(string filter)
    {
        var results = new List<SearchResultItem>();

        if ("clear".StartsWith(filter, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(filter))
        {
            results.Add(new SearchResultItem
            {
                Id = "clip:clear",
                Title = "/clip clear — Clear Clipboard History",
                Subtitle = "Remove all saved clipboard items from memory",
                Category = ResultCategory.Clipboard,
                GlyphPathData = ClearGlyph,
                Score = 9_500.0,
                ExecuteAction = Clear
            });
        }

        List<ClipboardEntry> snapshot;
        lock (_lock)
        {
            snapshot = [.. _entries];
        }

        if (snapshot.Count == 0 && results.Count == 0)
        {
            results.Add(new SearchResultItem
            {
                Id = "clip:empty",
                Title = "Clipboard history is empty",
                Subtitle = "Copy any text to automatically capture it here",
                Category = ResultCategory.Clipboard,
                GlyphPathData = ClipboardGlyph,
                Score = 100.0
            });
            return results;
        }

        double rank = 900.0;
        foreach (ClipboardEntry entry in snapshot)
        {
            if (string.IsNullOrWhiteSpace(filter))
            {
                results.Add(ToResult(entry, rank, null));
                rank -= 5.0;
            }
            else if (FuzzyMatcher.TryMatch(filter, entry.Preview, out double score, out int[] indices))
            {
                results.Add(ToResult(entry, score + 100.0, indices));
            }
            else if (entry.Text.Contains(filter, StringComparison.OrdinalIgnoreCase))
            {
                results.Add(ToResult(entry, 300.0, null));
            }
        }

        return results.OrderByDescending(r => r.Score).ToList();
    }

    private SearchResultItem ToResult(ClipboardEntry entry, double score, int[]? matchIndices)
    {
        TimeSpan age = DateTime.UtcNow - entry.CapturedUtc;
        string ageLabel = age.TotalSeconds < 60
            ? "Just now"
            : age.TotalMinutes < 60
                ? $"{(int)age.TotalMinutes}m ago"
                : $"{(int)age.TotalHours}h ago";

        return new SearchResultItem
        {
            Id = entry.Id,
            Title = entry.Preview,
            Subtitle = $"{ageLabel} · {entry.Text.Length} chars — Press Enter to copy",
            Category = ResultCategory.Clipboard,
            Payload = entry.Text,
            GlyphPathData = ClipboardGlyph,
            MatchIndices = matchIndices,
            Score = score,
            ExecuteAction = () => CopyToClipboard(entry.Text)
        };
    }

    private void CopyToClipboard(string text)
    {
        try
        {
            _lastInternalCopy = text;
            Clipboard.SetDataObject(text, true);
        }
        catch
        {
            // Clipboard briefly unavailable
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_CLIPBOARDUPDATE && _settingsService.Current.EnableClipboardHistory)
        {
            CaptureCurrentClipboard();
        }

        return IntPtr.Zero;
    }

    private void CaptureCurrentClipboard()
    {
        try
        {
            if (!Clipboard.ContainsText())
            {
                return;
            }

            string raw = Clipboard.GetText();
            if (string.IsNullOrWhiteSpace(raw))
            {
                return;
            }

            if (string.Equals(raw, _lastInternalCopy, StringComparison.Ordinal))
            {
                _lastInternalCopy = null;
                return;
            }

            RecordText(raw);
        }
        catch
        {
            // Another process holds the clipboard lock temporarily
        }
    }

    private void RecordText(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        string trimmed = raw.Length > MaxTextLength ? raw[..MaxTextLength] : raw;
        string singleLine = string.Join(" ", trimmed
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Replace('\t', ' ')
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));

        string preview = singleLine.Length > 96 ? singleLine[..96] + "…" : singleLine;
        if (string.IsNullOrEmpty(preview))
        {
            return;
        }

        lock (_lock)
        {
            _entries.RemoveAll(e => string.Equals(e.Text, trimmed, StringComparison.Ordinal));
            _entries.Insert(0, new ClipboardEntry(
                Id: $"clip:{Guid.NewGuid():N}",
                Text: trimmed,
                Preview: preview,
                CapturedUtc: DateTime.UtcNow));

            if (_entries.Count > MaxEntries)
            {
                _entries.RemoveRange(MaxEntries, _entries.Count - MaxEntries);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_hwndSource is not null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource = null;
        }

        if (_listening && _hwnd != IntPtr.Zero)
        {
            NativeMethods.RemoveClipboardFormatListener(_hwnd);
            _listening = false;
        }
    }
}
