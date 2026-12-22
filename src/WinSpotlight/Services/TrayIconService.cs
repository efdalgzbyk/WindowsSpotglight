using System;
using System.Drawing;
using System.IO;
using System.Windows;
using Forms = System.Windows.Forms;

namespace WinSpotlight.Services;

/// <summary>
/// Manages the Windows System Tray NotifyIcon and dark-styled context menu.
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly Forms.ContextMenuStrip _contextMenu;
    private readonly Forms.ToolStripMenuItem _openItem;
    private readonly Forms.ToolStripMenuItem _startWithWindowsItem;
    private readonly Icon _trayIcon;
    private bool _disposed;

    public event EventHandler? OpenRequested;
    public event EventHandler? SettingsRequested;
    public event EventHandler<bool>? StartWithWindowsToggled;
    public event EventHandler? ReindexRequested;
    public event EventHandler? ExitRequested;

    public TrayIconService(string hotkeyDisplay = "Alt + Space", bool startWithWindows = true)
    {
        _trayIcon = LoadAppIcon();
        (_contextMenu, _openItem, _startWithWindowsItem) = BuildContextMenu(hotkeyDisplay, startWithWindows);

        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = _trayIcon,
            Text = $"WinSpotlight ({hotkeyDisplay})",
            Visible = true,
            ContextMenuStrip = _contextMenu
        };

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                OpenRequested?.Invoke(this, EventArgs.Empty);
            }
        };

        _notifyIcon.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                OpenRequested?.Invoke(this, EventArgs.Empty);
            }
        };
    }

    public void UpdateHotkeyLabel(string hotkeyDisplay)
    {
        if (_disposed)
        {
            return;
        }

        _openItem.ShortcutKeyDisplayString = hotkeyDisplay.Replace(" ", string.Empty);
        _notifyIcon.Text = $"WinSpotlight ({hotkeyDisplay})";
    }

    public void UpdateStartWithWindows(bool enabled)
    {
        if (_disposed)
        {
            return;
        }

        _startWithWindowsItem.Checked = enabled;
    }

    public void ShowBalloonTip(string title, string message)
    {
        if (_disposed)
        {
            return;
        }

        _notifyIcon.ShowBalloonTip(2000, title, message, Forms.ToolTipIcon.Info);
    }

    private (Forms.ContextMenuStrip Menu, Forms.ToolStripMenuItem OpenItem, Forms.ToolStripMenuItem StartupItem) BuildContextMenu(string hotkeyDisplay, bool startWithWindows)
    {
        var menu = new Forms.ContextMenuStrip
        {
            ShowImageMargin = false,
            ShowCheckMargin = true,
            Renderer = new DarkMenuRenderer(),
            BackColor = Color.FromArgb(30, 30, 34),
            ForeColor = Color.FromArgb(244, 244, 246),
            Font = new Font("Segoe UI", 9.5f)
        };

        var openItem = new Forms.ToolStripMenuItem("Open Spotlight")
        {
            ShortcutKeyDisplayString = hotkeyDisplay.Replace(" ", string.Empty),
            ForeColor = Color.FromArgb(244, 244, 246)
        };
        openItem.Click += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);

        var settingsItem = new Forms.ToolStripMenuItem("Settings & Appearance...")
        {
            ForeColor = Color.FromArgb(244, 244, 246)
        };
        settingsItem.Click += (_, _) => SettingsRequested?.Invoke(this, EventArgs.Empty);

        var startupItem = new Forms.ToolStripMenuItem("Start with Windows")
        {
            Checked = startWithWindows,
            ForeColor = Color.FromArgb(244, 244, 246)
        };
        startupItem.Click += (_, _) =>
        {
            bool nextState = !startupItem.Checked;
            startupItem.Checked = nextState;
            StartWithWindowsToggled?.Invoke(this, nextState);
        };

        var reindexItem = new Forms.ToolStripMenuItem("Re-index Apps")
        {
            ForeColor = Color.FromArgb(244, 244, 246)
        };
        reindexItem.Click += (_, _) => ReindexRequested?.Invoke(this, EventArgs.Empty);

        var separator = new Forms.ToolStripSeparator();

        var exitItem = new Forms.ToolStripMenuItem("Exit")
        {
            ForeColor = Color.FromArgb(251, 113, 133)
        };
        exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

        menu.Items.Add(openItem);
        menu.Items.Add(settingsItem);
        menu.Items.Add(startupItem);
        menu.Items.Add(reindexItem);
        menu.Items.Add(separator);
        menu.Items.Add(exitItem);

        return (menu, openItem, startupItem);
    }

    private static Icon LoadAppIcon()
    {
        try
        {
            var resourceUri = new Uri("pack://application:,,,/Resources/app.ico", UriKind.Absolute);
            var streamInfo = Application.GetResourceStream(resourceUri);
            if (streamInfo?.Stream is not null)
            {
                using Stream stream = streamInfo.Stream;
                return new Icon(stream, 32, 32);
            }
        }
        catch
        {
            // Fallback
        }

        try
        {
            string? exePath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
            {
                Icon? extracted = Icon.ExtractAssociatedIcon(exePath);
                if (extracted is not null)
                {
                    return extracted;
                }
            }
        }
        catch
        {
            // Ignore
        }

        return (Icon)SystemIcons.Application.Clone();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _contextMenu.Dispose();
        _trayIcon.Dispose();
    }

    private sealed class DarkMenuRenderer : Forms.ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColorTable())
        {
        }

        protected override void OnRenderMenuItemBackground(Forms.ToolStripItemRenderEventArgs e)
        {
            Rectangle rect = new(System.Drawing.Point.Empty, e.Item.Size);
            Color fill = e.Item.Selected
                ? Color.FromArgb(48, 48, 58)
                : Color.FromArgb(30, 30, 34);

            using var brush = new SolidBrush(fill);
            e.Graphics.FillRectangle(brush, rect);
        }

        protected override void OnRenderSeparator(Forms.ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using var pen = new Pen(Color.FromArgb(51, 51, 58));
            e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
        }

        protected override void OnRenderItemCheck(Forms.ToolStripItemImageRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Rectangle r = e.ImageRectangle;
            using var pen = new Pen(Color.FromArgb(129, 140, 248), 2.0f)
            {
                StartCap = System.Drawing.Drawing2D.LineCap.Round,
                EndCap = System.Drawing.Drawing2D.LineCap.Round,
                LineJoin = System.Drawing.Drawing2D.LineJoin.Round
            };

            System.Drawing.Point[] checkPoints =
            [
                new System.Drawing.Point(r.Left + 3, r.Top + (r.Height / 2)),
                new System.Drawing.Point(r.Left + (r.Width / 2) - 1, r.Bottom - 4),
                new System.Drawing.Point(r.Right - 3, r.Top + 4)
            ];
            e.Graphics.DrawLines(pen, checkPoints);
        }
    }

    private sealed class DarkColorTable : Forms.ProfessionalColorTable
    {
        public override Color MenuBorder => Color.FromArgb(51, 51, 58);
        public override Color ToolStripDropDownBackground => Color.FromArgb(30, 30, 34);
        public override Color ImageMarginGradientBegin => Color.FromArgb(30, 30, 34);
        public override Color ImageMarginGradientMiddle => Color.FromArgb(30, 30, 34);
        public override Color ImageMarginGradientEnd => Color.FromArgb(30, 30, 34);
    }
}
