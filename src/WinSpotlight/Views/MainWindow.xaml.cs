using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WinSpotlight.Helpers;
using WinSpotlight.Models;
using WinSpotlight.Services;
using WinSpotlight.ViewModels;

namespace WinSpotlight.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private bool _isExiting;
    private bool _isShowing;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();

        _viewModel = viewModel;
        DataContext = _viewModel;
        _viewModel.RequestHide += (_, _) => HideSpotlight();
    }

    public event EventHandler? SpotlightOpened;
    public event EventHandler? SpotlightClosed;

    public void AllowExit()
    {
        _isExiting = true;
    }

    public void ApplyBackdropAndShape()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        if (_viewModel.EnableAcrylicBlur)
        {
            uint tint = ThemeService.GetAcrylicAbgrColor(_viewModel.Theme);
            NativeMethods.SetAcrylicBackdrop(hwnd, enable: true, tint);
            ApplyRoundedClipRegion(hwnd);
        }
        else
        {
            NativeMethods.SetAcrylicBackdrop(hwnd, enable: false, 0);
            NativeMethods.SetWindowRgn(hwnd, IntPtr.Zero, true);
        }
    }

    public void ToggleSpotlight()
    {
        if (IsVisible && IsActive)
        {
            HideSpotlight();
        }
        else
        {
            ShowSpotlight();
        }
    }

    public void ShowSpotlight()
    {
        _isShowing = true;
        try
        {
            _viewModel.Reset();
            PositionInUpperThird();

            if (!IsVisible)
            {
                Show();
            }

            ApplyBackdropAndShape();

            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                NativeMethods.ForceForegroundWindow(hwnd);
            }

            PlayEntranceAnimation();
            Activate();
            FocusSearchInput();
            SpotlightOpened?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => _isShowing = false);
        }
    }

    public void HideSpotlight()
    {
        if (!IsVisible)
        {
            return;
        }

        Hide();
        _viewModel.Reset();
        SpotlightClosed?.Invoke(this, EventArgs.Empty);
    }

    private void PlayEntranceAnimation()
    {
        ThemeMotion motion = _viewModel.Theme.Motion;
        string mode = motion.OpenAnimation?.ToLowerInvariant() ?? "slidedown";

        RootContainer.BeginAnimation(OpacityProperty, null);
        EntranceTranslate.BeginAnimation(TranslateTransform.YProperty, null);
        EntranceScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        EntranceScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);

        RootContainer.Opacity = 1.0;
        EntranceTranslate.Y = 0;
        EntranceScale.ScaleX = 1.0;
        EntranceScale.ScaleY = 1.0;

        if (mode == "none")
        {
            return;
        }

        var duration = TimeSpan.FromMilliseconds(Math.Clamp(motion.DurationMs, 60, 250));
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        RootContainer.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, duration) { EasingFunction = ease });

        if (mode == "slidedown")
        {
            EntranceTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-10.0, 0.0, duration) { EasingFunction = ease });
        }
        else if (mode == "scalepop")
        {
            var scaleAnim = new DoubleAnimation(0.955, 1.0, duration) { EasingFunction = ease };
            EntranceScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            EntranceScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
        }
    }

    private void PositionInUpperThird()
    {
        Rect workArea = _viewModel.Settings.OpenOnActiveMonitor
            ? GetActiveMonitorWorkAreaInDips()
            : SystemParameters.WorkArea;

        double windowWidth = _viewModel.WindowWidth;
        Left = workArea.Left + ((workArea.Width - windowWidth) / 2.0);
        Top = workArea.Top + Math.Max(40.0, workArea.Height * 0.18);
    }

    private Rect GetActiveMonitorWorkAreaInDips()
    {
        try
        {
            if (NativeMethods.GetCursorPos(out NativeMethods.POINT cursor))
            {
                IntPtr hMonitor = NativeMethods.MonitorFromPoint(cursor, NativeMethods.MONITOR_DEFAULTTONEAREST);
                if (hMonitor != IntPtr.Zero)
                {
                    var info = new NativeMethods.MONITORINFO
                    {
                        cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>()
                    };

                    if (NativeMethods.GetMonitorInfoW(hMonitor, ref info))
                    {
                        double scaleX = 1.0;
                        double scaleY = 1.0;

                        try
                        {
                            if (NativeMethods.GetDpiForMonitor(hMonitor, NativeMethods.MDT_EFFECTIVE_DPI, out uint dpiX, out uint dpiY) == 0 &&
                                dpiX > 0 && dpiY > 0)
                            {
                                scaleX = dpiX / 96.0;
                                scaleY = dpiY / 96.0;
                            }
                        }
                        catch
                        {
                            DpiScale fallbackDpi = VisualTreeHelper.GetDpi(this);
                            scaleX = fallbackDpi.DpiScaleX;
                            scaleY = fallbackDpi.DpiScaleY;
                        }

                        return new Rect(
                            info.rcWork.Left / scaleX,
                            info.rcWork.Top / scaleY,
                            (info.rcWork.Right - info.rcWork.Left) / scaleX,
                            (info.rcWork.Bottom - info.rcWork.Top) / scaleY);
                    }
                }
            }
        }
        catch
        {
            // Fall back to primary monitor work area
        }

        return SystemParameters.WorkArea;
    }

    private void ApplyRoundedClipRegion(IntPtr hwnd)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        int pxWidth = (int)Math.Round(ActualWidth * dpi.DpiScaleX);
        int pxHeight = (int)Math.Round(ActualHeight * dpi.DpiScaleY);
        int diameterX = (int)Math.Round(_viewModel.Theme.Layout.CornerRadius * 2.0 * dpi.DpiScaleX);
        int diameterY = (int)Math.Round(_viewModel.Theme.Layout.CornerRadius * 2.0 * dpi.DpiScaleY);

        IntPtr region = NativeMethods.CreateRoundRectRgn(0, 0, pxWidth + 1, pxHeight + 1, diameterX, diameterY);
        if (region != IntPtr.Zero)
        {
            if (NativeMethods.SetWindowRgn(hwnd, region, true) == 0)
            {
                NativeMethods.DeleteObject(region);
            }
        }
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (IsVisible && _viewModel.EnableAcrylicBlur)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                ApplyRoundedClipRegion(hwnd);
            }
        }
    }

    private void FocusSearchInput()
    {
        SearchTextBox.Focus();
        Keyboard.Focus(SearchTextBox);
        SearchTextBox.CaretIndex = SearchTextBox.Text.Length;
    }

    private void ScrollSelectedIntoView()
    {
        if (_viewModel.SelectedItem is not null)
        {
            ResultsListBox.ScrollIntoView(_viewModel.SelectedItem);
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        ModifierKeys mods = Keyboard.Modifiers;

        switch (e.Key)
        {
            case Key.Escape:
                HideSpotlight();
                e.Handled = true;
                break;

            case Key.Down:
                _viewModel.MoveSelectionDown();
                ScrollSelectedIntoView();
                e.Handled = true;
                break;

            case Key.Up:
                _viewModel.MoveSelectionUp();
                ScrollSelectedIntoView();
                e.Handled = true;
                break;

            case Key.Enter:
                if ((mods & (ModifierKeys.Control | ModifierKeys.Shift)) == (ModifierKeys.Control | ModifierKeys.Shift))
                {
                    _viewModel.RunSelectedAsAdmin();
                }
                else if ((mods & ModifierKeys.Control) == ModifierKeys.Control)
                {
                    _viewModel.RevealSelectedInExplorer();
                }
                else
                {
                    _viewModel.ExecuteSelected();
                }

                e.Handled = true;
                break;

            case Key.C when mods == ModifierKeys.Control:
                if (SearchTextBox.SelectionLength == 0 && _viewModel.CopySelectedToClipboard())
                {
                    e.Handled = true;
                }

                break;

            case Key.OemComma when mods == ModifierKeys.Control:
                _viewModel.OpenSettings();
                e.Handled = true;
                break;
        }
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        if (_isShowing || _isExiting)
        {
            return;
        }

        HideSpotlight();
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!_isExiting)
        {
            e.Cancel = true;
            HideSpotlight();
        }
    }

    private void ClearButton_Click(object sender, RoutedEventArgs e)
    {
        FocusSearchInput();
    }

    private void ResultsListBox_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        SearchResultItem? clicked = FindClickedItem(e.OriginalSource as DependencyObject);
        if (clicked is null) return;

        int index = _viewModel.Results.IndexOf(clicked);
        if (index >= 0)
        {
            _viewModel.SelectedIndex = index;
        }

        FocusSearchInput();
    }

    private void ResultsListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        SearchResultItem? clicked = FindClickedItem(e.OriginalSource as DependencyObject);
        if (clicked is not null)
        {
            _viewModel.ExecuteItem(clicked);
        }
    }

    private static SearchResultItem? FindClickedItem(DependencyObject? source)
    {
        DependencyObject? current = source;
        while (current is not null)
        {
            if (current is ListBoxItem container)
            {
                return container.DataContext as SearchResultItem;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }
}
