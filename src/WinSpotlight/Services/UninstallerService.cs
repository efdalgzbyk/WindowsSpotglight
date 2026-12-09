using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace WinSpotlight.Services;

/// <summary>
/// Registers WinSpotlight in Windows "Installed Apps" (HKCU, zero Admin needed) and performs
/// a complete, zero-residue uninstall including registry cleanup, %LocalAppData%\WinSpotlight removal,
/// shortcut removal, and clean PID-waited self-deletion of WinSpotlight.exe.
/// </summary>
public static class UninstallerService
{
    public const string UninstallArg = "--uninstall";

    private const string UninstallRegPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\WinSpotlight";
    private const string StartupRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupValueName = "WinSpotlight";

    private static readonly string[] ClassSubKeys =
    [
        @"Software\Classes\winspotlight",
        @"Software\Classes\.wstheme",
        @"Software\Classes\WinSpotlight.ThemeFile"
    ];

    public static string AppDataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinSpotlight");

    public static bool IsRunningFromDeployedExecutable()
    {
        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
        {
            return false;
        }

        string fileName = Path.GetFileName(exePath);
        if (fileName.Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // Protect developer build outputs under src\WinSpotlight\bin\ from accidental self-deletion
        string normalized = exePath.Replace('/', '\\');
        if (normalized.Contains(@"\src\WinSpotlight\bin\", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Registers WinSpotlight under Windows Settings -> Apps -> Installed Apps (per-user HKCU).
    /// </summary>
    public static void EnsureWindowsAppsEntryRegistered()
    {
        try
        {
            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            {
                return;
            }

            if (Path.GetFileName(exePath).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            long sizeKb = Math.Max(1024, new FileInfo(exePath).Length / 1024);

            using RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallRegPath);
            key.SetValue("DisplayName", "WinSpotlight");
            key.SetValue("DisplayVersion", "3.0.0");
            key.SetValue("Publisher", "WinSpotlight Contributors");
            key.SetValue("DisplayIcon", $"\"{exePath}\",0");
            key.SetValue("InstallLocation", Path.GetDirectoryName(exePath) ?? string.Empty);
            key.SetValue("UninstallString", $"\"{exePath}\" {UninstallArg}");
            key.SetValue("QuietUninstallString", $"\"{exePath}\" {UninstallArg}");
            key.SetValue("URLInfoAbout", "https://efdalgzbyk.github.io/WindowsSpotglight/");
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            key.SetValue("EstimatedSize", (int)Math.Min(int.MaxValue, sizeKb), RegistryValueKind.DWord);
        }
        catch
        {
            // Ignore restricted registry environments
        }
    }

    public static List<string> BuildRemovalSummary(bool removeUserData, bool removeExecutable)
    {
        var items = new List<string>
        {
            "Windows Startup auto-launch entry (HKCU\\...\\Run\\WinSpotlight)",
            "Custom URI & theme associations (winspotlight:// and .wstheme)",
            "Windows Installed Apps entry (Settings → Apps → WinSpotlight)",
            "Start Menu / Desktop WinSpotlight shortcuts (if present)"
        };

        if (removeUserData)
        {
            items.Add($"Saved settings, custom .wstheme files, cache & usage stats ({AppDataDirectory})");
        }

        if (removeExecutable && IsRunningFromDeployedExecutable())
        {
            items.Add($"Application executable ({Environment.ProcessPath})");
        }

        return items;
    }

    /// <summary>
    /// Cleans all registry keys, shortcuts, optional AppData directory, and schedules clean PID-waited
    /// self-deletion of WinSpotlight.exe after the current process exits.
    /// </summary>
    public static void PerformUninstall(bool removeUserData, bool removeExecutable)
    {
        // 1. Remove Windows Startup value
        try
        {
            using RegistryKey? runKey = Registry.CurrentUser.OpenSubKey(StartupRegPath, writable: true);
            runKey?.DeleteValue(StartupValueName, throwOnMissingValue: false);
        }
        catch
        {
            // Ignore
        }

        // 2. Remove winspotlight:// protocol and .wstheme associations
        foreach (string subKey in ClassSubKeys)
        {
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(subKey, throwOnMissingSubKey: false);
            }
            catch
            {
                // Ignore
            }
        }

        // 3. Remove Windows Installed Apps entry
        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(UninstallRegPath, throwOnMissingSubKey: false);
        }
        catch
        {
            // Ignore
        }

        // 4. Remove Start Menu & Desktop WinSpotlight.lnk shortcuts if user pinned any
        TryDeleteShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "WinSpotlight.lnk"));
        TryDeleteShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "WinSpotlight.lnk"));

        // 5. Optionally delete %LocalAppData%\WinSpotlight (themes, settings, cache, usage)
        if (removeUserData && Directory.Exists(AppDataDirectory))
        {
            try
            {
                Directory.Delete(AppDataDirectory, recursive: true);
            }
            catch
            {
                // Best-effort cleanup if a file handle is still releasing
            }
        }

        // 6. Schedule zero-residue PID-waited executable deletion after exit
        if (removeExecutable && IsRunningFromDeployedExecutable())
        {
            ScheduleSelfDelete(Environment.ProcessPath!, Environment.ProcessId, removeUserData ? AppDataDirectory : null);
        }
    }

    private static void TryDeleteShortcut(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Ignore
        }
    }

    private static void ScheduleSelfDelete(string exePath, int pid, string? fallbackAppDataDir)
    {
        try
        {
            string escapedExe = exePath.Replace("'", "''");
            string appDataCleanup = string.IsNullOrWhiteSpace(fallbackAppDataDir)
                ? string.Empty
                : $"$d='{fallbackAppDataDir.Replace("'", "''")}'; if (Test-Path -LiteralPath $d) {{ Remove-Item -LiteralPath $d -Recurse -Force -ErrorAction SilentlyContinue }}; ";

            // Wait for exact PID exit (up to 10s), then remove executable cleanly without leaving any batch script behind
            string psCommand =
                $"try {{ Wait-Process -Id {pid} -Timeout 10 -ErrorAction SilentlyContinue }} catch {{}}; " +
                $"Start-Sleep -Milliseconds 350; " +
                $"{appDataCleanup}" +
                $"Remove-Item -LiteralPath '{escapedExe}' -Force -ErrorAction SilentlyContinue";

            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -Command \"{psCommand}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }
        catch
        {
            // Ignore cleanup launcher failure
        }
    }
}
