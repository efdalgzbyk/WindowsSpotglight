using System;
using System.Windows.Interop;
using WinSpotlight.Helpers;

namespace WinSpotlight.Services;

/// <summary>
/// Manages global Win32 hotkey registration (Alt + Space) and clean unregistration on exit.
/// </summary>
public sealed class GlobalHotkeyService : IDisposable
{
    private const int HotkeyId = 0x5753; // "WS"

    private HwndSource? _hwndSource;
    private IntPtr _windowHandle;
    private bool _isRegistered;
    private bool _disposed;

    public event EventHandler? HotkeyPressed;

    public bool IsRegistered => _isRegistered;

    public bool Register(IntPtr windowHandle, uint modifiers = NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, uint virtualKey = NativeMethods.VK_SPACE)
    {
        if (windowHandle == IntPtr.Zero)
        {
            throw new ArgumentException("Window handle must be valid before registering a global hotkey.", nameof(windowHandle));
        }

        Unregister();

        _windowHandle = windowHandle;
        _hwndSource = HwndSource.FromHwnd(windowHandle);
        _hwndSource?.AddHook(WndProc);

        _isRegistered = NativeMethods.RegisterHotKey(windowHandle, HotkeyId, modifiers, virtualKey);
        if (!_isRegistered)
        {
            // Fallback without MOD_NOREPEAT if system rejects extended modifier flags
            _isRegistered = NativeMethods.RegisterHotKey(windowHandle, HotkeyId, modifiers & ~NativeMethods.MOD_NOREPEAT, virtualKey);
        }

        return _isRegistered;
    }

    public void Unregister()
    {
        if (_hwndSource is not null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource = null;
        }

        if (_isRegistered && _windowHandle != IntPtr.Zero)
        {
            NativeMethods.UnregisterHotKey(_windowHandle, HotkeyId);
            _isRegistered = false;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            HotkeyPressed?.Invoke(this, EventArgs.Empty);
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Unregister();
        _disposed = true;
    }
}
