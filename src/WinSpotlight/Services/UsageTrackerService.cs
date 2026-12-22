using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

/// <summary>
/// Tracks launch frequency per result ID and persists usage statistics in %LocalAppData%\WinSpotlight\usage.json.
/// </summary>
public sealed class UsageTrackerService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _storagePath;
    private readonly ConcurrentDictionary<string, UsageEntry> _usage = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public UsageTrackerService()
        : this(GetDefaultStoragePath())
    {
    }

    public UsageTrackerService(string storagePath)
    {
        _storagePath = storagePath;
        Load();
    }

    private static string GetDefaultStoragePath()
    {
        string appDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinSpotlight");

        return Path.Combine(appDataDir, "usage.json");
    }

    public List<string> GetTopUsedIds(int maxCount)
    {
        var ranked = new List<(string Id, double Score)>(_usage.Count);
        foreach (KeyValuePair<string, UsageEntry> kvp in _usage)
        {
            if (kvp.Value.Count > 0)
            {
                ranked.Add((kvp.Key, GetFrequencyBoost(kvp.Key)));
            }
        }

        ranked.Sort((a, b) => b.Score.CompareTo(a.Score));

        int take = Math.Min(maxCount, ranked.Count);
        var result = new List<string>(take);
        for (int i = 0; i < take; i++)
        {
            result.Add(ranked[i].Id);
        }

        return result;
    }

    public int GetLaunchCount(string id)
    {
        return _usage.TryGetValue(id, out UsageEntry? entry) ? entry.Count : 0;
    }

    public double GetFrequencyBoost(string id)
    {
        if (!_usage.TryGetValue(id, out UsageEntry? entry) || entry.Count <= 0)
        {
            return 0;
        }

        // Smooth logarithmic boost so frequent apps bubble up without overriding exact matches
        double frequencyBoost = Math.Log2(1.0 + entry.Count) * 24.0;

        // Slight recency bonus for apps used in the last 7 days
        double daysAgo = Math.Max(0, (DateTime.UtcNow - entry.LastUsedUtc).TotalDays);
        double recencyBoost = daysAgo <= 7.0 ? (7.0 - daysAgo) * 1.5 : 0;

        return frequencyBoost + recencyBoost;
    }

    public void RecordUsage(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        _usage.AddOrUpdate(
            id,
            _ => new UsageEntry { Count = 1, LastUsedUtc = DateTime.UtcNow },
            (_, existing) => new UsageEntry
            {
                Count = existing.Count + 1,
                LastUsedUtc = DateTime.UtcNow
            });

        _ = PersistAsync();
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
            var loaded = JsonSerializer.Deserialize<Dictionary<string, UsageEntry>>(json, JsonOptions);
            if (loaded is null)
            {
                return;
            }

            foreach (KeyValuePair<string, UsageEntry> kvp in loaded)
            {
                if (!string.IsNullOrWhiteSpace(kvp.Key) && kvp.Value is not null)
                {
                    _usage[kvp.Key] = kvp.Value;
                }
            }
        }
        catch
        {
            // Ignore corrupted cache and rebuild cleanly on next launch
        }
    }

    private async Task PersistAsync()
    {
        await _writeLock.WaitAsync().ConfigureAwait(false);
        try
        {
            string? directory = Path.GetDirectoryName(_storagePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var snapshot = new Dictionary<string, UsageEntry>(_usage, StringComparer.OrdinalIgnoreCase);
            string json = JsonSerializer.Serialize(snapshot, JsonOptions);

            string tempPath = _storagePath + ".tmp";
            await File.WriteAllTextAsync(tempPath, json).ConfigureAwait(false);
            File.Move(tempPath, _storagePath, overwrite: true);
        }
        catch
        {
            // Persistence failure should never interrupt launcher UX
        }
        finally
        {
            _writeLock.Release();
        }
    }
}
