using System;

namespace WinSpotlight.Models;

public sealed class UsageEntry
{
    public int Count { get; set; }
    public DateTime LastUsedUtc { get; set; }
}
