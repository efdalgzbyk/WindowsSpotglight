using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using WinSpotlight.Helpers;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

/// <summary>
/// Provides built-in slash system commands (/lock, /sleep, /restart, /shutdown, /trash).
/// </summary>
public sealed class SystemCommandService
{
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

    private readonly IReadOnlyList<SystemCommandDefinition> _commands;

    public SystemCommandService()
    {
        _commands =
        [
            new SystemCommandDefinition(
                "/lock",
                "/lock — Lock Workstation",
                "Immediately lock your Windows session",
                LockGlyph,
                LockWorkstation),

            new SystemCommandDefinition(
                "/sleep",
                "/sleep — Sleep",
                "Put the computer into low-power sleep mode",
                SleepGlyph,
                PutToSleep),

            new SystemCommandDefinition(
                "/restart",
                "/restart — Restart",
                "Restart Windows immediately",
                RestartGlyph,
                RestartComputer),

            new SystemCommandDefinition(
                "/shutdown",
                "/shutdown — Shut Down",
                "Power off the computer immediately",
                ShutdownGlyph,
                ShutdownComputer),

            new SystemCommandDefinition(
                "/trash",
                "/trash — Empty Recycle Bin",
                "Permanently delete all items in the Windows Recycle Bin",
                TrashGlyph,
                EmptyRecycleBin)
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
                results.Add(ToResult(cmd, rank));
                rank -= 10.0;
            }

            return results;
        }

        foreach (SystemCommandDefinition cmd in _commands)
        {
            if (FuzzyMatcher.TryMatch(trimmed, cmd.Trigger, out double triggerScore))
            {
                results.Add(ToResult(cmd, triggerScore + 500.0));
            }
            else if (FuzzyMatcher.TryMatch(trimmed[1..], cmd.Title, out double titleScore))
            {
                results.Add(ToResult(cmd, titleScore + 250.0));
            }
        }

        return results.OrderByDescending(r => r.Score).ToList();
    }

    private static SearchResultItem ToResult(SystemCommandDefinition cmd, double score)
    {
        return new SearchResultItem
        {
            Id = $"cmd:{cmd.Trigger}",
            Title = cmd.Title,
            Subtitle = cmd.Description,
            Category = ResultCategory.Command,
            Payload = cmd.Trigger,
            GlyphPathData = cmd.GlyphPathData,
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
            // Ignore command invocation errors
        }
    }
}
