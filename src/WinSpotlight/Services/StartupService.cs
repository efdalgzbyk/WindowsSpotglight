using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using Microsoft.Win32;

namespace WinSpotlight.Services;

/// <summary>
/// Manages automatic launch of WinSpotlight when Windows starts using the per-user
/// Run registry key (HKCU\Software\Microsoft\Windows\CurrentVersion\Run), with a
/// Startup-folder shortcut fallback if registry writes are blocked by policy.
/// </summary>
public static class StartupService
{
    public const string StartupArgument = "--autostart";

    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupApprovedRunPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ValueName = "WinSpotlight";
    private const string FallbackShortcutFileName = "WinSpotlight.lnk";

    private static readonly byte[] EnabledStartupApprovedBytes =
    [
        0x02, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00
    ];

    /// <summary>
    /// Resolves the actual WinSpotlight executable path, avoiding registering dotnet.exe
    /// if launched via `dotnet WinSpotlight.dll`.
    /// </summary>
    public static string? ResolveExecutablePath()
    {
        string? processPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(processPath) && File.Exists(processPath))
        {
            string fileName = Path.GetFileNameWithoutExtension(processPath);
            if (!fileName.Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            {
                return processPath;
            }
        }

        string appHostCandidate = Path.Combine(AppContext.BaseDirectory, "WinSpotlight.exe");
        return File.Exists(appHostCandidate) ? appHostCandidate : null;
    }

    public static string BuildStartupCommand(string executablePath)
    {
        return $"\"{executablePath}\" {StartupArgument}";
    }

    /// <summary>
    /// Synchronizes Windows startup registration with the desired enabled state.
    /// When <paramref name="userInitiated"/> is true and enabling, also clears any
    /// Task Manager disabled flag in StartupApproved\Run so the user's explicit choice takes effect.
    /// </summary>
    public static bool Apply(bool enable, bool userInitiated = false)
    {
        if (enable)
        {
            string? exePath = ResolveExecutablePath();
            if (string.IsNullOrWhiteSpace(exePath))
            {
                return false;
            }

            string command = BuildStartupCommand(exePath);
            if (TryWriteRegistryRun(command, clearDisabledApproval: userInitiated))
            {
                // Avoid duplicate launches if a fallback shortcut existed previously
                TryDeleteStartupFolderShortcut();
                return true;
            }

            // Fallback when HKCU\...\Run is locked down by enterprise policy
            return TryCreateStartupFolderShortcut(exePath);
        }

        bool regRemoved = TryDeleteRegistryRun();
        bool shortcutRemoved = TryDeleteStartupFolderShortcut();
        return regRemoved || shortcutRemoved;
    }

    /// <summary>
    /// Returns true if WinSpotlight is currently registered in either HKCU Run or the Startup folder.
    /// </summary>
    public static bool IsRegistered()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: false);
            if (key?.GetValue(ValueName) is string existing && !string.IsNullOrWhiteSpace(existing))
            {
                return true;
            }
        }
        catch
        {
            // Ignore registry read failure
        }

        string? shortcutPath = GetFallbackShortcutPath();
        return !string.IsNullOrWhiteSpace(shortcutPath) && File.Exists(shortcutPath);
    }

    /// <summary>
    /// Returns true if Windows Task Manager / Startup Apps explicitly disabled our HKCU Run entry.
    /// </summary>
    public static bool IsDisabledByWindowsStartupApps()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(StartupApprovedRunPath, writable: false);
            if (key?.GetValue(ValueName) is byte[] data && data.Length > 0)
            {
                // In Windows StartupApproved binary blobs, byte[0] == 0x02 or 0x06 means enabled; odd values (0x03, 0x07, etc.) mean disabled.
                return (data[0] & 0x01) == 0x01;
            }
        }
        catch
        {
            // Ignore registry read failure
        }

        return false;
    }

    private static bool TryWriteRegistryRun(string command, bool clearDisabledApproval)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.CreateSubKey(RunRegistryPath, writable: true);
            if (key is null)
            {
                return false;
            }

            string? existing = key.GetValue(ValueName) as string;
            if (!string.Equals(existing, command, StringComparison.OrdinalIgnoreCase))
            {
                key.SetValue(ValueName, command, RegistryValueKind.String);
            }

            if (clearDisabledApproval)
            {
                TryClearStartupDisabledFlag();
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void TryClearStartupDisabledFlag()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(StartupApprovedRunPath, writable: true);
            if (key?.GetValue(ValueName) is byte[] data && data.Length > 0 && (data[0] & 0x01) == 0x01)
            {
                key.SetValue(ValueName, EnabledStartupApprovedBytes, RegistryValueKind.Binary);
            }
        }
        catch
        {
            // Non-critical if StartupApproved is inaccessible
        }
    }

    private static bool TryDeleteRegistryRun()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true);
            key?.DeleteValue(ValueName, throwOnMissingValue: false);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string? GetFallbackShortcutPath()
    {
        try
        {
            string startupFolder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            return string.IsNullOrWhiteSpace(startupFolder)
                ? null
                : Path.Combine(startupFolder, FallbackShortcutFileName);
        }
        catch
        {
            return null;
        }
    }

    private static bool TryCreateStartupFolderShortcut(string executablePath)
    {
        string? shortcutPath = GetFallbackShortcutPath();
        if (string.IsNullOrWhiteSpace(shortcutPath))
        {
            return false;
        }

        IShellLinkW? shellLink = null;
        try
        {
            string? dir = Path.GetDirectoryName(shortcutPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            shellLink = (IShellLinkW)new ShellLink();
            shellLink.SetPath(executablePath);
            shellLink.SetArguments(StartupArgument);

            string? workingDir = Path.GetDirectoryName(executablePath);
            if (!string.IsNullOrWhiteSpace(workingDir))
            {
                shellLink.SetWorkingDirectory(workingDir);
            }

            shellLink.SetDescription("WinSpotlight Desktop Launcher");
            var persistFile = (IPersistFile)shellLink;
            persistFile.Save(shortcutPath, true);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (shellLink is not null)
            {
                Marshal.ReleaseComObject(shellLink);
            }
        }
    }

    private static bool TryDeleteStartupFolderShortcut()
    {
        try
        {
            string? shortcutPath = GetFallbackShortcutPath();
            if (!string.IsNullOrWhiteSpace(shortcutPath) && File.Exists(shortcutPath))
            {
                File.Delete(shortcutPath);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink
    {
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszFile, int cchMaxPath, IntPtr pfd, uint fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszIconPath, int cchIconPath, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
        void Resolve(IntPtr hwnd, uint fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }
}
