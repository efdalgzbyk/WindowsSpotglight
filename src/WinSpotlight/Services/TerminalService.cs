using System;
using System.Diagnostics;
using System.IO;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

/// <summary>
/// Runs quick shell commands prefixed with '>' in Windows Terminal (or PowerShell fallback).
/// </summary>
public sealed class TerminalService
{
    private const string TerminalGlyph =
        "M3,5 A2,2 0 0,1 5,3 H19 A2,2 0 0,1 21,5 V19 A2,2 0 0,1 19,21 H5 A2,2 0 0,1 3,19 V5 Z " +
        "M6.5,8.5 L10.5,12 L6.5,15.5 L7.8,16.8 L13.1,12 L7.8,7.2 L6.5,8.5 Z M12.5,15 H17.5 V16.8 H12.5 V15 Z";

    private static readonly Lazy<bool> HasWindowsTerminal = new(DetectWindowsTerminal);

    public SearchResultItem? TryBuildCommand(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return null;
        }

        string trimmed = query.Trim();
        if (!trimmed.StartsWith('>'))
        {
            return null;
        }

        string command = trimmed[1..].Trim();
        if (string.IsNullOrWhiteSpace(command))
        {
            return new SearchResultItem
            {
                Id = "term:prompt",
                Title = "Run Terminal Command",
                Subtitle = "Type a command after '>' (e.g. > ipconfig, > ping google.com)",
                Category = ResultCategory.Terminal,
                GlyphPathData = TerminalGlyph,
                Score = 9_500.0
            };
        }

        string shellHost = HasWindowsTerminal.Value ? "Windows Terminal" : "PowerShell";
        return new SearchResultItem
        {
            Id = $"term:{command}",
            Title = $"> {command}",
            Subtitle = $"Execute in {shellHost}  ·  Ctrl+Shift+Enter to run as Admin",
            Category = ResultCategory.Terminal,
            Payload = command,
            GlyphPathData = TerminalGlyph,
            Score = 9_800.0,
            ExecuteAction = () => ExecuteInTerminal(command, elevated: false),
            RunAsAdminAction = () => ExecuteInTerminal(command, elevated: true)
        };
    }

    private static void ExecuteInTerminal(string command, bool elevated)
    {
        try
        {
            string escaped = command.Replace("\"", "\\\"");

            if (HasWindowsTerminal.Value && !elevated)
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "wt.exe",
                    Arguments = $"powershell.exe -NoExit -Command \"{escaped}\"",
                    UseShellExecute = true
                });
                return;
            }

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoExit -Command \"{escaped}\"",
                UseShellExecute = true
            };

            if (elevated)
            {
                psi.Verb = "runas";
            }

            Process.Start(psi);
        }
        catch
        {
            // Ignore cancelled UAC or launch errors
        }
    }

    private static bool DetectWindowsTerminal()
    {
        try
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string wtAlias = Path.Combine(localAppData, "Microsoft", "WindowsApps", "wt.exe");
            return File.Exists(wtAlias);
        }
        catch
        {
            return false;
        }
    }
}
