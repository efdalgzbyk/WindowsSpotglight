using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WinSpotlight.Helpers;
using WinSpotlight.Models;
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

    public void AllowExit()
    {
        _isExiting = true;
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

            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                NativeMethods.ForceForegroundWindow(hwnd);
            }

            Activate();
            FocusSearchInput();
        }
        finally
        {
            // Release deactivation guard right after activation messages finish processing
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
    }

    private void PositionInUpperThird()
    {
        Rect workArea = SystemParameters.WorkArea;
        double windowWidth = Width;

        Left = workArea.Left + ((workArea.Width - windowWidth) / 2.0);
        Top = workArea.Top + Math.Max(40.0, workArea.Height * 0.18);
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
                if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
                {
                    _viewModel.RevealSelectedInExplorer();
                }
                else
                {
                    _viewModel.ExecuteSelected();
                }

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
        if (clicked is null)
        {
            return;
        }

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
