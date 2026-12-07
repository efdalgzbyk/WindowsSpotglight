using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace WinSpotlight.Helpers;

public sealed record ResolvedShortcut(
    string? TargetPath,
    string? Arguments,
    string? WorkingDirectory,
    string? IconLocation,
    string? Description);

/// <summary>
/// Resolves Windows .lnk shortcut metadata natively through COM IShellLinkW without external dependencies.
/// </summary>
public static class ShellLinkResolver
{
    private const int MaxPath = 1024;
    private const uint SlGpRawPath = 0x4;

    public static ResolvedShortcut? Resolve(string lnkPath)
    {
        if (string.IsNullOrWhiteSpace(lnkPath) || !File.Exists(lnkPath))
        {
            return null;
        }

        IShellLinkW? shellLink = null;
        try
        {
            shellLink = (IShellLinkW)new ShellLink();
            var persistFile = (IPersistFile)shellLink;
            persistFile.Load(lnkPath, 0);

            var targetSb = new StringBuilder(MaxPath);
            shellLink.GetPath(targetSb, targetSb.Capacity, IntPtr.Zero, SlGpRawPath);
            string target = Environment.ExpandEnvironmentVariables(targetSb.ToString().Trim());

            var argsSb = new StringBuilder(MaxPath);
            shellLink.GetArguments(argsSb, argsSb.Capacity);
            string args = argsSb.ToString().Trim();

            var workDirSb = new StringBuilder(MaxPath);
            shellLink.GetWorkingDirectory(workDirSb, workDirSb.Capacity);
            string workDir = Environment.ExpandEnvironmentVariables(workDirSb.ToString().Trim());

            var iconSb = new StringBuilder(MaxPath);
            shellLink.GetIconLocation(iconSb, iconSb.Capacity, out _);
            string iconLoc = Environment.ExpandEnvironmentVariables(iconSb.ToString().Trim());

            var descSb = new StringBuilder(MaxPath);
            shellLink.GetDescription(descSb, descSb.Capacity);
            string desc = descSb.ToString().Trim();

            return new ResolvedShortcut(
                string.IsNullOrWhiteSpace(target) ? null : target,
                string.IsNullOrWhiteSpace(args) ? null : args,
                string.IsNullOrWhiteSpace(workDir) ? null : workDir,
                string.IsNullOrWhiteSpace(iconLoc) ? null : iconLoc,
                string.IsNullOrWhiteSpace(desc) ? null : desc);
        }
        catch
        {
            return null;
        }
        finally
        {
            if (shellLink is not null)
            {
                Marshal.ReleaseComObject(shellLink);
            }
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
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, uint fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
        void Resolve(IntPtr hwnd, uint fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }
}
