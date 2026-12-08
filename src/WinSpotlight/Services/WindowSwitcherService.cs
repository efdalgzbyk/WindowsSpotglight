using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using WinSpotlight.Helpers;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

/// <summary>
/// On-demand open window switcher using Win32 EnumWindows + DwmGetWindowAttribute (zero background polling).
/// </summary>
public sealed class WindowSwitcherService
{
    private const string WindowGlyph =
        "M4,4 H20 A2,2 0 0,1 22,6 V18 A2,2 0 0,1 20,20 H4 A2,2 0 0,1 2,18 V6 A2,2 0 0,1 4,4 Z " +
        "M4,8 V18 H20 V8 H4 Z M6,5.5 A0.8,0.8 0 1,0 6,7.1 A0.8,0.8 0 1,0 6,5.5 Z M9,5.5 A0.8,0.8 0 1,0 9,7.1 A0.8,0.8 0 1,0 9,5.5 Z";

    private readonly IconExtractorService _iconExtractor;
    private readonly SettingsService _settingsService;
    private IntPtr _selfWindowHandle;

    public WindowSwitcherService(IconExtractorService iconExtractor, SettingsService settingsService)
    {
        _iconExtractor = iconExtractor;
        _settingsService = settingsService;
    }

    public void SetSelfWindowHandle(IntPtr hwnd)
    {
        _selfWindowHandle = hwnd;
    }

    public List<OpenWindowInfo> GetOpenWindows()
    {
        var windows = new List<OpenWindowInfo>(24);

        NativeMethods.EnumWindows((hwnd, _) =>
        {
            if (hwnd == _selfWindowHandle || !NativeMethods.IsWindowVisible(hwnd))
            {
                return true;
            }

            long exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE);
            if ((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0 &&
                (exStyle & NativeMethods.WS_EX_APPWINDOW) == 0)
            {
                return true;
            }

            if (NativeMethods.GetWindow(hwnd, NativeMethods.GW_OWNER) != IntPtr.Zero &&
                (exStyle & NativeMethods.WS_EX_APPWINDOW) == 0)
            {
                return true;
            }

            int length = NativeMethods.GetWindowTextLengthW(hwnd);
            if (length <= 0)
            {
                return true;
            }

            if (NativeMethods.IsWindowCloaked(hwnd))
            {
                return true;
            }

            var sb = new StringBuilder(length + 1);
            NativeMethods.GetWindowTextW(hwnd, sb, sb.Capacity);
            string title = sb.ToString().Trim();
            if (string.IsNullOrWhiteSpace(title) ||
                title.Equals("Program Manager", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
            string? exePath = pid != 0 ? NativeMethods.TryGetProcessExecutablePath(pid) : null;
            string procName = !string.IsNullOrWhiteSpace(exePath)
                ? Path.GetFileNameWithoutExtension(exePath)
                : "Window";

            windows.Add(new OpenWindowInfo(hwnd, title, procName, exePath));
            return true;
        }, IntPtr.Zero);

        return windows;
    }

    public List<SearchResultItem> Search(string query, bool listAllIfEmpty)
    {
        var results = new List<SearchResultItem>();
        if (!_settingsService.Current.EnableWindowSwitcher)
        {
            return results;
        }

        List<OpenWindowInfo> openWindows = GetOpenWindows();
        double rank = 900.0;

        foreach (OpenWindowInfo win in openWindows)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                if (!listAllIfEmpty)
                {
                    continue;
                }

                results.Add(ToResult(win, rank, null));
                rank -= 5.0;
                continue;
            }

            if (FuzzyMatcher.TryMatch(query, win.Title, out double titleScore, out int[] indices))
            {
                results.Add(ToResult(win, titleScore + 95.0, indices));
            }
            else if (FuzzyMatcher.TryMatch(query, win.ProcessName, out double procScore, out _))
            {
                results.Add(ToResult(win, procScore + 45.0, null));
            }
        }

        return results.OrderByDescending(r => r.Score).ToList();
    }

    private SearchResultItem ToResult(OpenWindowInfo win, double score, int[]? matchIndices)
    {
        System.Windows.Media.ImageSource? cachedIcon = null;
        if (!string.IsNullOrWhiteSpace(win.ExecutablePath))
        {
            _iconExtractor.TryGetCachedIcon(win.ExecutablePath, isDirectory: false, out cachedIcon);
        }

        IntPtr targetHwnd = win.Handle;
        return new SearchResultItem
        {
            Id = $"win:{targetHwnd.ToInt64()}",
            Title = win.Title,
            Subtitle = $"{win.ProcessName} — Switch to active window",
            Category = ResultCategory.Window,
            FilePath = win.ExecutablePath,
            IconPath = win.ExecutablePath,
            GlyphPathData = WindowGlyph,
            MatchIndices = matchIndices,
            Score = score,
            Icon = cachedIcon,
            ExecuteAction = () => NativeMethods.ForceForegroundWindow(targetHwnd)
        };
    }
}
