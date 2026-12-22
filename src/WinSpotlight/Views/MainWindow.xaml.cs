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
        _viewModel.RequestLayoutRefresh += (_, _) => ApplyAppearanceUpdate();
    }

    public event EventHandler? SpotlightOpened;
    public event EventHandler? SpotlightClosed;

    public void AllowExit()
    {
        _isExiting = true;
    }

    public void ApplyAppearanceUpdate()
    {
        Rect workArea = GetTargetWorkAreaInDips();
        _viewModel.UpdateWorkAreaConstraints(workArea.Width, workArea.Height);

        if (IsVisible)
        {
            UpdateLayout();
            PositionInUpperThird(workArea);
        }

        UpdateCardContentClips();
        ApplyBackdropAndShape();

        if (_viewModel.EnableAcrylicBlur)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
            {
                if (IsVisible && _viewModel.EnableAcrylicBlur)
                {
                    IntPtr hwnd = new WindowInteropHelper(this).Handle;
                    if (hwnd != IntPtr.Zero)
                    {
                        ApplyRoundedClipRegion(hwnd);
                    }
                }
            });
        }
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
            Rect workArea = GetTargetWorkAreaInDips();
            _viewModel.UpdateWorkAreaConstraints(workArea.Width, workArea.Height);
            _viewModel.Reset(loadHomeSuggestions: true);
            PositionInUpperThird(workArea);

            if (!IsVisible)
            {
                Show();
            }

            UpdateLayout();
            PositionInUpperThird(workArea);
            UpdateCardContentClips();
            ApplyBackdropAndShape();

            if (_viewModel.EnableAcrylicBlur)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
                {
                    if (IsVisible && _viewModel.EnableAcrylicBlur)
                    {
                        IntPtr renderHwnd = new WindowInteropHelper(this).Handle;
                        if (renderHwnd != IntPtr.Zero)
                        {
                            ApplyRoundedClipRegion(renderHwnd);
                        }
                    }
                });
            }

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
        _viewModel.Reset(loadHomeSuggestions: false);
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

    private Rect GetTargetWorkAreaInDips()
    {
        return _viewModel.Settings.OpenOnActiveMonitor
            ? GetActiveMonitorWorkAreaInDips()
            : SystemParameters.WorkArea;
    }

    private void PositionInUpperThird(Rect workArea)
    {
        double windowWidth = ActualWidth > 0 ? ActualWidth : _viewModel.WindowWidth;
        double centeredLeft = workArea.Left + ((workArea.Width - windowWidth) / 2.0);
        double maxLeft = Math.Max(workArea.Left, workArea.Right - windowWidth);

        Left = Math.Clamp(centeredLeft, workArea.Left, maxLeft);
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
                        PresentationSource? source = PresentationSource.FromVisual(this);
                        if (source?.CompositionTarget is not null)
                        {
                            Matrix fromDevice = source.CompositionTarget.TransformFromDevice;
                            Point topLeft = fromDevice.Transform(new Point(info.rcWork.Left, info.rcWork.Top));
                            Point bottomRight = fromDevice.Transform(new Point(info.rcWork.Right, info.rcWork.Bottom));
                            return new Rect(topLeft, bottomRight);
                        }

                        DpiScale dpi = VisualTreeHelper.GetDpi(this);
                        double scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
                        double scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;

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
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        int pxWidth = 0;
        int pxHeight = 0;

        if (NativeMethods.GetWindowRect(hwnd, out NativeMethods.RECT rect))
        {
            pxWidth = rect.Right - rect.Left;
            pxHeight = rect.Bottom - rect.Top;
        }

        if (pxWidth <= 0 || pxHeight <= 0)
        {
            if (ActualWidth <= 0 || ActualHeight <= 0)
            {
                return;
            }

            pxWidth = (int)Math.Round(ActualWidth * dpi.DpiScaleX);
            pxHeight = (int)Math.Round(ActualHeight * dpi.DpiScaleY);
        }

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

    private void UpdateCardContentClips()
    {
        if (_viewModel.IsUnifiedLayout)
        {
            ApplyRoundedClip(UnifiedContentHost, _viewModel.InnerCardCornerRadius.TopLeft);
            if (ResultsCardContentHost is not null)
            {
                ResultsCardContentHost.Clip = null;
            }
        }
        else
        {
            if (UnifiedContentHost is not null)
            {
                UnifiedContentHost.Clip = null;
            }

            ApplyRoundedClip(ResultsCardContentHost, _viewModel.InnerResultsCornerRadius.TopLeft);
        }
    }

    private static void ApplyRoundedClip(FrameworkElement? host, double radius)
    {
        if (host is null || host.ActualWidth <= 0 || host.ActualHeight <= 0)
        {
            return;
        }

        double r = Math.Max(0.0, radius);
        var geometry = new RectangleGeometry(new Rect(0, 0, host.ActualWidth, host.ActualHeight), r, r);
        geometry.Freeze();
        host.Clip = geometry;
    }

    private void ContentHost_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateCardContentClips();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);

        if (IsVisible)
        {
            Rect workArea = GetTargetWorkAreaInDips();
            _viewModel.UpdateWorkAreaConstraints(workArea.Width, workArea.Height);
            UpdateLayout();
            PositionInUpperThird(workArea);
            UpdateCardContentClips();
            ApplyBackdropAndShape();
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

            case Key.Tab when mods == ModifierKeys.None:
                if (_viewModel.HasResults)
                {
                    _viewModel.TogglePreviewPane();
                    e.Handled = true;
                }

                break;

            case Key.P when mods == ModifierKeys.Control:
                if (_viewModel.TogglePinSelected())
                {
                    e.Handled = true;
                }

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
