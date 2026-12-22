using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using WinSpotlight.Helpers;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

/// <summary>
/// Built-in slash commands (/settings, /clip, /lock, /sleep, /restart, /shutdown, /trash)
/// with double-Enter safety confirmation on destructive actions.
/// </summary>
public sealed class SystemCommandService
{
    private const string SettingsGlyph =
        "M19.14,12.94 C19.18,12.64 19.2,12.33 19.2,12 C19.2,11.68 19.18,11.36 19.13,11.06 L21.16,9.48 C21.34,9.34 21.39,9.07 21.28,8.87 L19.36,5.55 " +
        "C19.24,5.33 18.99,5.26 18.77,5.33 L16.38,6.29 C15.88,5.91 15.35,5.59 14.76,5.35 L14.4,2.81 C14.36,2.57 14.16,2.4 13.92,2.4 H10.08 " +
        "C9.84,2.4 9.65,2.57 9.61,2.81 L9.25,5.35 C8.66,5.59 8.12,5.92 7.63,6.29 L5.24,5.33 C5.02,5.25 4.77,5.33 4.65,5.55 L2.74,8.87 " +
        "C2.62,9.08 2.66,9.34 2.86,9.48 L4.89,11.06 C4.84,11.36 4.8,11.69 4.8,12 C4.8,12.31 4.82,12.64 4.87,12.94 L2.84,14.52 " +
        "C2.66,14.66 2.61,14.93 2.72,15.13 L4.64,18.45 C4.76,18.67 5.01,18.74 5.23,18.67 L7.62,17.71 C8.12,18.09 8.65,18.41 9.24,18.65 L9.6,21.19 " +
        "C9.65,21.43 9.84,21.6 10.08,21.6 H13.92 C14.16,21.6 14.36,21.43 14.39,21.19 L14.75,18.65 C15.34,18.41 15.88,18.09 16.37,17.71 L18.76,18.67 " +
        "C18.98,18.75 19.23,18.67 19.35,18.45 L21.27,15.13 C21.39,14.91 21.34,14.66 21.15,14.52 L19.14,12.94 Z " +
        "M12,15.6 A3.6,3.6 0 1,1 12,8.4 A3.6,3.6 0 1,1 12,15.6 Z";

    private const string LockGlyph =
        "M12,2 A5,5 0 0,0 7,7 V10 H6 A2,2 0 0,0 4,12 V20 A2,2 0 0,0 6,22 H18 A2,2 0 0,0 20,20 V12 A2,2 0 0,0 18,10 H17 V7 A5,5 0 0,0 12,2 Z " +
        "M9,7 A3,3 0 0,1 15,7 V10 H9 V7 Z M12,14 A1.5,1.5 0 1,1 12,17 A1.5,1.5 0 1,1 12,14 Z";

    private const string SleepGlyph =
        "M12.3,2.1 A9.5,9.5 0 1,0 21.9,14.7 A7.5,7.5 0 0,1 12.3,2.1 Z";

    private const string RestartGlyph =
        "M17.65,6.35 A7.96,7.96 0 0,0 12,4 A8,8 0 1,0 19.73,14 H17.65 A6,6 0 1,1 12,6 C13.66,6 15.14,6.69 16.22,7.78 L13,11 H20 V4 L17.65,6.35 Z";

    private const string ShutdownGlyph =
        "M13,3 H11 V13 H13 V3 Z M17.83,5.17 L16.41,6.59 A6,6 0 1,1 7.59,6.59 L6.17,5.17 A8,8 0 1,0 17.83,5.17 Z";

    private const string TrashGlyph =
        "M9,3 V4 H4 V6 H5 V19 A2,2 0 0,0 7,21 H17 A2,2 0 0,0 19,19 V6 H20 V4 H15 V3 H9 Z " +
        "M7,6 H17 V19 H7 V6 Z M9,8 V17 H11 V8 H9 Z M13,8 V17 H15 V8 H13 Z";

    private const string UninstallGlyph =
        "M19,4 H15.5 L14.5,3 H9.5 L8.5,4 H5 V6 H19 V4 Z M6,19 A2,2 0 0,0 8,21 H16 A2,2 0 0,0 18,19 V7 H6 V19 Z M10.5,10 L12,11.5 L13.5,10 L15,11.5 L13.5,13 L15,14.5 L13.5,16 L12,14.5 L10.5,16 L9,14.5 L10.5,13 L9,11.5 L10.5,10 Z";

    private readonly IReadOnlyList<SystemCommandDefinition> _commands;

    public SystemCommandService(Action? openSettingsAction = null, Action? uninstallAction = null)
    {
        _commands =
        [
            new SystemCommandDefinition(
                "/settings",
                "/settings — Preferences & Appearance",
                "Customize search bar shape, theme, hotkey, folders, and web shortcuts",
                SettingsGlyph,
                () => openSettingsAction?.Invoke(),
                RequiresConfirmation: false),

            new SystemCommandDefinition(
                "/lock",
                "/lock — Lock Workstation",
                "Immediately lock your Windows session",
                LockGlyph,
                LockWorkstation,
                RequiresConfirmation: false),

            new SystemCommandDefinition(
                "/sleep",
                "/sleep — Sleep",
                "Put the computer into low-power sleep mode",
                SleepGlyph,
                PutToSleep,
                RequiresConfirmation: false),

            new SystemCommandDefinition(
                "/restart",
                "/restart — Restart",
                "Restart Windows (requires double Enter confirmation)",
                RestartGlyph,
                RestartComputer,
                RequiresConfirmation: true),

            new SystemCommandDefinition(
                "/shutdown",
                "/shutdown — Shut Down",
                "Power off the computer (requires double Enter confirmation)",
                ShutdownGlyph,
                ShutdownComputer,
                RequiresConfirmation: true),

            new SystemCommandDefinition(
                "/trash",
                "/trash — Empty Recycle Bin",
                "Permanently delete Recycle Bin items (requires double Enter confirmation)",
                TrashGlyph,
                EmptyRecycleBin,
                RequiresConfirmation: true),

            new SystemCommandDefinition(
                "/uninstall",
                "/uninstall — Uninstall WinSpotlight",
                "Cleanly remove WinSpotlight, registry keys, shortcuts, and optional data",
                UninstallGlyph,
                () => uninstallAction?.Invoke(),
                RequiresConfirmation: false)
        ];
    }

    public List<SearchResultItem> Match(string query)
    {
        var results = new List<SearchResultItem>();
        if (string.IsNullOrWhiteSpace(query))
        {
            return results;
        }

        string trimmed = query.Trim();
        if (!trimmed.StartsWith('/'))
        {
            return results;
        }

        if (trimmed == "/")
        {
            double rank = 900.0;
            foreach (SystemCommandDefinition cmd in _commands)
            {
                results.Add(ToResult(cmd, rank, null));
                rank -= 10.0;
            }

            return results;
        }

        foreach (SystemCommandDefinition cmd in _commands)
        {
            if (FuzzyMatcher.TryMatch(trimmed, cmd.Trigger, out double triggerScore, out int[] triggerIndices))
            {
                results.Add(ToResult(cmd, triggerScore + 500.0, triggerIndices));
            }
            else if (FuzzyMatcher.TryMatch(trimmed[1..], cmd.Title, out double titleScore, out int[] titleIndices))
            {
                results.Add(ToResult(cmd, titleScore + 250.0, titleIndices));
            }
        }

        return results.OrderByDescending(r => r.Score).ToList();
    }

    public SearchResultItem? TryGetById(string id)
    {
        foreach (SystemCommandDefinition cmd in _commands)
        {
            if (string.Equals($"cmd:{cmd.Trigger}", id, StringComparison.OrdinalIgnoreCase))
            {
                return ToResult(cmd, 800.0, null);
            }
        }

        return null;
    }

    private static SearchResultItem ToResult(SystemCommandDefinition cmd, double score, int[]? matchIndices)
    {
        return new SearchResultItem
        {
            Id = $"cmd:{cmd.Trigger}",
            Title = cmd.Title,
            Subtitle = cmd.Description,
            Category = ResultCategory.Command,
            Payload = cmd.Trigger,
            GlyphPathData = cmd.GlyphPathData,
            MatchIndices = matchIndices,
            RequiresConfirmation = cmd.RequiresConfirmation,
            Score = score,
            ExecuteAction = cmd.Execute
        };
    }

    private static void LockWorkstation()
    {
        NativeMethods.LockWorkStation();
    }

    private static void PutToSleep()
    {
        NativeMethods.SetSuspendState(hibernate: false, forceCritical: false, disableWakeEvent: false);
    }

    private static void RestartComputer()
    {
        RunSystemTool("shutdown.exe", "/r /t 0");
    }

    private static void ShutdownComputer()
    {
        RunSystemTool("shutdown.exe", "/s /t 0");
    }

    private static void EmptyRecycleBin()
    {
        NativeMethods.SHEmptyRecycleBinW(
            IntPtr.Zero,
            null,
            NativeMethods.SHERB_NOCONFIRMATION | NativeMethods.SHERB_NOPROGRESSUI | NativeMethods.SHERB_NOSOUND);
    }

    private static void RunSystemTool(string fileName, string arguments)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                CreateNoWindow = true,
                UseShellExecute = false
            });
        }
        catch
        {
            // Ignore command errors
        }
    }
}
