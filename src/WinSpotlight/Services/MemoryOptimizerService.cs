using System;
using System.Diagnostics;
using System.Runtime;
using System.Threading;
using System.Threading.Tasks;
using WinSpotlight.Helpers;

namespace WinSpotlight.Services;

/// <summary>
/// Trims idle RAM (compacting GC + LRU icon pruning + Win32 working-set release)
/// shortly after the launcher or settings window closes so WinSpotlight sits tiny in the tray.
/// </summary>
public sealed class MemoryOptimizerService : IDisposable
{
    private const int IdleIconCacheCap = 80;
    private static readonly TimeSpan IdleDebounceDelay = TimeSpan.FromSeconds(4);

    private readonly IconExtractorService _iconExtractor;
    private readonly object _lock = new();
    private CancellationTokenSource? _pendingCts;
    private bool _disposed;

    public MemoryOptimizerService(IconExtractorService iconExtractor)
    {
        _iconExtractor = iconExtractor;
    }

    public void CancelPendingTrim()
    {
        lock (_lock)
        {
            _pendingCts?.Cancel();
            _pendingCts?.Dispose();
            _pendingCts = null;
        }
    }

    public void ScheduleIdleTrim()
    {
        if (_disposed) return;

        CancellationTokenSource cts;
        lock (_lock)
        {
            _pendingCts?.Cancel();
            _pendingCts?.Dispose();
            cts = new CancellationTokenSource();
            _pendingCts = cts;
        }

        _ = Task.Delay(IdleDebounceDelay, cts.Token).ContinueWith(t =>
        {
            if (!t.IsCanceled && !_disposed)
            {
                TrimNow(aggressive: false);
            }
        }, TaskScheduler.Default);
    }

    public void TrimNow(bool aggressive)
    {
        if (_disposed) return;

        try
        {
            _iconExtractor.TrimTo(aggressive ? 40 : IdleIconCacheCap);

            if (aggressive)
            {
                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                GC.WaitForPendingFinalizers();
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            }
            else
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, blocking: false, compacting: true);
            }

            // Ask Windows Memory Manager to trim unused working set pages while app is hidden in tray
            NativeMethods.SetProcessWorkingSetSizeEx(
                NativeMethods.GetCurrentProcess(),
                new IntPtr(-1),
                new IntPtr(-1),
                0);
        }
        catch
        {
            // Never disrupt UX on trim failure
        }
    }

    public static double GetCurrentWorkingSetMb()
    {
        try
        {
            using Process proc = Process.GetCurrentProcess();
            return Math.Round(proc.WorkingSet64 / (1024.0 * 1024.0), 1);
        }
        catch
        {
            return 0;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CancelPendingTrim();
    }
}
