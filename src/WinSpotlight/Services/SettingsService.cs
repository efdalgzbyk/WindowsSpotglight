using System;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

/// <summary>
/// Persists user configuration in %LocalAppData%\WinSpotlight\settings.json and manages Windows startup registration.
/// </summary>
public sealed class SettingsService
{
    private const string StartupRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupValueName = "WinSpotlight";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _settingsPath;

    public SettingsService()
    {
        string dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinSpotlight");

        _settingsPath = Path.Combine(dir, "settings.json");
        Current = Load();
    }

    public AppSettings Current { get; private set; }

    public event EventHandler<AppSettings>? SettingsChanged;

    public void Update(AppSettings updated)
    {
        Sanitize(updated);
        Current = updated.Clone();
        Save(Current);
        ApplyStartupSetting(Current.StartWithWindows);
        SettingsChanged?.Invoke(this, Current);
    }

    private AppSettings Load()
    {
        try
        {
            if (File.Exists(_settingsPath))
            {
                string json = File.ReadAllText(_settingsPath);
                AppSettings? loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded is not null)
                {
                    Sanitize(loaded);
                    return loaded;
                }
            }
        }
        catch
        {
            // Fall back to clean defaults if settings file is corrupted
        }

        return new AppSettings();
    }

    private void Save(AppSettings settings)
    {
        try
        {
            string? dir = Path.GetDirectoryName(_settingsPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonSerializer.Serialize(settings, JsonOptions);
            string tempPath = _settingsPath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _settingsPath, overwrite: true);
        }
        catch
        {
            // Ignore write errors
        }
    }

    private static void Sanitize(AppSettings settings)
    {
        settings.CornerRadius = Math.Clamp(settings.CornerRadius, 0.0, 32.0);
        settings.CardWidth = Math.Clamp(settings.CardWidth, 500.0, 900.0);
        settings.SearchBarHeight = Math.Clamp(settings.SearchBarHeight, 46.0, 76.0);
        settings.BackgroundOpacity = Math.Clamp(settings.BackgroundOpacity, 0.55, 1.0);
        settings.MaxVisibleResults = Math.Clamp(settings.MaxVisibleResults, 4, 12);
        settings.CustomFolders ??= [];
        settings.WebShortcuts ??= AppSettings.CreateDefaultWebShortcuts();

        if (settings.WebShortcuts.Count == 0)
        {
            settings.WebShortcuts = AppSettings.CreateDefaultWebShortcuts();
        }
    }

    private static void ApplyStartupSetting(bool enable)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(StartupRegistryPath, writable: true);
            if (key is null)
            {
                return;
            }

            if (enable)
            {
                string? exePath = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
                {
                    key.SetValue(StartupValueName, $"\"{exePath}\"");
                }
            }
            else
            {
                key.DeleteValue(StartupValueName, throwOnMissingValue: false);
            }
        }
        catch
        {
            // Registry access may be restricted by enterprise policy
        }
    }
}
