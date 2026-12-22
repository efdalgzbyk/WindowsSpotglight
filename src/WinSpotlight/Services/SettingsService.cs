using System;
using System.IO;
using System.Text.Json;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

/// <summary>
/// Persists user configuration in %LocalAppData%\WinSpotlight\settings.json and manages Windows startup registration.
/// </summary>
public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly string _settingsPath;
    private readonly bool _syncOsStartup;

    public SettingsService()
        : this(GetDefaultSettingsPath(), syncOsStartup: true)
    {
    }

    public SettingsService(string settingsPath, bool syncOsStartup = true)
    {
        _settingsPath = settingsPath;
        _syncOsStartup = syncOsStartup;
        Current = LoadAndMigrate(out bool needsSave);

        if (needsSave)
        {
            Save(Current);
        }

        if (_syncOsStartup)
        {
            StartupService.Apply(Current.StartWithWindows, userInitiated: false);
        }
    }

    public AppSettings Current { get; private set; }

    public event EventHandler<AppSettings>? SettingsChanged;

    public void Update(AppSettings updated)
    {
        updated.SettingsVersion = AppSettings.CurrentSettingsVersion;
        Sanitize(updated);
        Current = updated.Clone();
        Save(Current);

        if (_syncOsStartup)
        {
            StartupService.Apply(Current.StartWithWindows, userInitiated: true);
        }

        SettingsChanged?.Invoke(this, Current);
    }

    public void SetStartWithWindows(bool enabled)
    {
        AppSettings updated = Current.Clone();
        updated.StartWithWindows = enabled;
        Update(updated);
    }

    private static string GetDefaultSettingsPath()
    {
        string dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinSpotlight");

        return Path.Combine(dir, "settings.json");
    }

    private AppSettings LoadAndMigrate(out bool needsSave)
    {
        needsSave = false;
        try
        {
            if (File.Exists(_settingsPath))
            {
                string json = File.ReadAllText(_settingsPath);
                AppSettings? loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded is not null)
                {
                    if (loaded.SettingsVersion < AppSettings.CurrentSettingsVersion)
                    {
                        loaded.StartWithWindows = true;
                        loaded.SettingsVersion = AppSettings.CurrentSettingsVersion;
                        needsSave = true;
                    }

                    Sanitize(loaded);
                    return loaded;
                }
            }
        }
        catch
        {
            // Fall back to clean defaults
        }

        var defaults = new AppSettings
        {
            SettingsVersion = AppSettings.CurrentSettingsVersion,
            StartWithWindows = true
        };
        Sanitize(defaults);
        needsSave = true;
        return defaults;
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
        settings.MaxVisibleResults = Math.Clamp(settings.MaxVisibleResults, 4, 12);
        settings.CustomFolders ??= [];
        settings.WebShortcuts ??= AppSettings.CreateDefaultWebShortcuts();
        if (settings.WebShortcuts.Count == 0)
        {
            settings.WebShortcuts = AppSettings.CreateDefaultWebShortcuts();
        }

        settings.ActiveTheme ??= BuiltInThemes.CreateMacOsMidnightGlass();
        settings.ActiveTheme.Sanitize();
        settings.ActiveThemeId = settings.ActiveTheme.Id;
    }
}
