using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

/// <summary>
/// Manages built-in showcase themes, user-saved .wstheme files under %LocalAppData%\WinSpotlight\themes,
/// and 1:1 Web Theme Studio Base64URL / URI encoding & decoding.
/// </summary>
public sealed class ThemeManagerService
{
    public const string WebStudioUrl = "https://efdalgzbyk.github.io/WindowsSpotglight/#theme-studio";

    private readonly string _themesDir;
    private readonly List<SpotlightTheme> _builtInThemes;

    public ThemeManagerService()
    {
        _themesDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinSpotlight",
            "themes");

        _builtInThemes = BuiltInThemes.CreateAll().ToList();
        foreach (SpotlightTheme t in _builtInThemes)
        {
            t.Sanitize();
            t.IsBuiltIn = true;
        }
    }

    public string ThemesDirectory => _themesDir;

    public List<SpotlightTheme> GetAllThemes()
    {
        var all = new List<SpotlightTheme>(_builtInThemes.Count + 8);
        foreach (SpotlightTheme builtIn in _builtInThemes)
        {
            all.Add(builtIn.Clone());
        }

        if (Directory.Exists(_themesDir))
        {
            foreach (string file in Directory.EnumerateFiles(_themesDir, "*.wstheme"))
            {
                SpotlightTheme? parsed = TryLoadFromFile(file);
                if (parsed is null)
                {
                    continue;
                }

                parsed.IsBuiltIn = false;
                // Avoid colliding with built-in IDs if a user customized one
                all.RemoveAll(t => !t.IsBuiltIn && t.Id.Equals(parsed.Id, StringComparison.OrdinalIgnoreCase));
                all.Add(parsed);
            }
        }

        return all;
    }

    public SpotlightTheme? TryLoadFromFile(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return null;
            }

            string json = File.ReadAllText(path, Encoding.UTF8);
            return TryParseJson(json);
        }
        catch
        {
            return null;
        }
    }

    public SpotlightTheme? TryParseJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            SpotlightTheme? theme = JsonSerializer.Deserialize<SpotlightTheme>(json, SpotlightTheme.JsonOptions);
            if (theme is null)
            {
                return null;
            }

            theme.Sanitize();
            return theme;
        }
        catch
        {
            return null;
        }
    }

    public SpotlightTheme SaveUserTheme(SpotlightTheme theme)
    {
        SpotlightTheme copy = theme.Clone();
        copy.IsBuiltIn = false;
        copy.Sanitize();

        // Ensure custom themes never overwrite built-in IDs directly
        if (_builtInThemes.Any(b => b.Id.Equals(copy.Id, StringComparison.OrdinalIgnoreCase)))
        {
            copy.Id = SpotlightTheme.Slugify(copy.Id + "-custom");
        }

        Directory.CreateDirectory(_themesDir);
        string path = Path.Combine(_themesDir, $"{copy.Id}.wstheme");
        string json = JsonSerializer.Serialize(copy, SpotlightTheme.JsonOptions);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, json, Encoding.UTF8);
        File.Move(tmp, path, overwrite: true);

        return copy;
    }

    public void ExportToFile(SpotlightTheme theme, string targetFilePath)
    {
        SpotlightTheme copy = theme.Clone();
        copy.Sanitize();
        string json = JsonSerializer.Serialize(copy, SpotlightTheme.JsonOptions);
        File.WriteAllText(targetFilePath, json, Encoding.UTF8);
    }

    public bool DeleteUserTheme(string themeId)
    {
        if (string.IsNullOrWhiteSpace(themeId) ||
            _builtInThemes.Any(b => b.Id.Equals(themeId, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        try
        {
            string path = Path.Combine(_themesDir, $"{SpotlightTheme.Slugify(themeId)}.wstheme");
            if (File.Exists(path))
            {
                File.Delete(path);
                return true;
            }
        }
        catch
        {
            // Ignore delete error
        }

        return false;
    }

    /// <summary>
    /// Encodes a SpotlightTheme into UTF-8 Base64URL matching the Web Theme Studio JavaScript encoder 1:1.
    /// </summary>
    public static string EncodeToBase64Url(SpotlightTheme theme)
    {
        SpotlightTheme copy = theme.Clone();
        copy.Sanitize();
        string compactJson = JsonSerializer.Serialize(copy, SpotlightTheme.CompactJsonOptions);
        byte[] bytes = Encoding.UTF8.GetBytes(compactJson);
        return Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }

    /// <summary>
    /// Decodes a UTF-8 Base64URL string into a sanitized SpotlightTheme.
    /// </summary>
    public SpotlightTheme? TryDecodeBase64Url(string base64Url)
    {
        if (string.IsNullOrWhiteSpace(base64Url))
        {
            return null;
        }

        try
        {
            string padded = base64Url.Trim()
                .Replace('-', '+')
                .Replace('_', '/');

            int mod = padded.Length % 4;
            if (mod == 2) padded += "==";
            else if (mod == 3) padded += "=";
            else if (mod == 1) return null;

            byte[] bytes = Convert.FromBase64String(padded);
            string json = Encoding.UTF8.GetString(bytes);
            SpotlightTheme? theme = TryParseJson(json);
            if (theme is not null)
            {
                theme.IsBuiltIn = false;
            }

            return theme;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Parses a winspotlight://theme?data=&lt;base64url&gt; URI into a validated SpotlightTheme.
    /// </summary>
    public SpotlightTheme? TryParseProtocolUri(string uriString)
    {
        if (string.IsNullOrWhiteSpace(uriString))
        {
            return null;
        }

        try
        {
            if (!Uri.TryCreate(uriString.Trim(), UriKind.Absolute, out Uri? uri) ||
                !uri.Scheme.Equals("winspotlight", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            string query = uri.Query.TrimStart('?');
            foreach (string pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = pair.IndexOf('=');
                if (eq <= 0) continue;

                string key = pair[..eq];
                string val = Uri.UnescapeDataString(pair[(eq + 1)..]);
                if (key.Equals("data", StringComparison.OrdinalIgnoreCase) ||
                    key.Equals("t", StringComparison.OrdinalIgnoreCase))
                {
                    return TryDecodeBase64Url(val);
                }
            }
        }
        catch
        {
            // Malformed protocol URI
        }

        return null;
    }
}
