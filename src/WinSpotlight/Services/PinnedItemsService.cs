using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

/// <summary>
/// Persists user-pinned Quick Access items (toggled via Ctrl+P) in %LocalAppData%\WinSpotlight\pinned.json.
/// </summary>
public sealed class PinnedItemsService
{
    private const int MaxPinnedItems = 20;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _storagePath;
    private readonly object _lock = new();
    private readonly List<PinnedEntry> _pinned = [];

    public PinnedItemsService()
        : this(GetDefaultPath())
    {
    }

    public PinnedItemsService(string storagePath)
    {
        _storagePath = storagePath;
        Load();
    }

    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _pinned.Count;
            }
        }
    }

    public bool IsPinned(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        lock (_lock)
        {
            return _pinned.Any(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
        }
    }

    public IReadOnlyList<PinnedEntry> GetPinnedSnapshot()
    {
        lock (_lock)
        {
            return _pinned.ToList();
        }
    }

    /// <summary>
    /// Toggles pin state for an item. Returns true if now pinned, false if unpinned.
    /// </summary>
    public bool TogglePin(SearchResultItem item)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.Id) || !item.CanPin)
        {
            return false;
        }

        bool nowPinned;
        lock (_lock)
        {
            int existingIdx = _pinned.FindIndex(p => string.Equals(p.Id, item.Id, StringComparison.OrdinalIgnoreCase));
            if (existingIdx >= 0)
            {
                _pinned.RemoveAt(existingIdx);
                nowPinned = false;
            }
            else
            {
                _pinned.Insert(0, new PinnedEntry
                {
                    Id = item.Id,
                    Title = item.Title,
                    Subtitle = item.Subtitle,
                    Category = item.Category,
                    FilePath = item.FilePath,
                    Payload = item.Payload,
                    IconPath = item.IconPath,
                    IsDirectory = item.IsDirectory,
                    DetailInfo = item.DetailInfo,
                    PinnedUtc = DateTime.UtcNow
                });

                if (_pinned.Count > MaxPinnedItems)
                {
                    _pinned.RemoveRange(MaxPinnedItems, _pinned.Count - MaxPinnedItems);
                }

                nowPinned = true;
            }
        }

        item.IsPinned = nowPinned;
        Save();
        return nowPinned;
    }

    public void Clear()
    {
        lock (_lock)
        {
            _pinned.Clear();
        }

        Save();
    }

    private static string GetDefaultPath()
    {
        string dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinSpotlight");

        return Path.Combine(dir, "pinned.json");
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_storagePath))
            {
                return;
            }

            string json = File.ReadAllText(_storagePath);
            List<PinnedEntry>? loaded = JsonSerializer.Deserialize<List<PinnedEntry>>(json, JsonOptions);
            if (loaded is null)
            {
                return;
            }

            lock (_lock)
            {
                _pinned.Clear();
                foreach (PinnedEntry entry in loaded.Take(MaxPinnedItems))
                {
                    if (!string.IsNullOrWhiteSpace(entry.Id) && !string.IsNullOrWhiteSpace(entry.Title))
                    {
                        _pinned.Add(entry);
                    }
                }
            }
        }
        catch
        {
            // Ignore corrupted pinned file
        }
    }

    private void Save()
    {
        try
        {
            List<PinnedEntry> snapshot;
            lock (_lock)
            {
                snapshot = _pinned.ToList();
            }

            string? dir = Path.GetDirectoryName(_storagePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonSerializer.Serialize(snapshot, JsonOptions);
            string tempPath = _storagePath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _storagePath, overwrite: true);
        }
        catch
        {
            // Ignore write errors
        }
    }
}
