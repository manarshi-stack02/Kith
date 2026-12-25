using Drawing = System.Drawing;
using Kith.Models;
using Forms = System.Windows.Forms;

namespace Kith.Services;

/// <summary>
/// Owns the Windows notification-area icon and its context menu.
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private readonly Drawing.Icon _icon;
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly Forms.ContextMenuStrip _contextMenu;
    private readonly Drawing.Font _openItemFont;
    private readonly Dictionary<AppTheme, Forms.ToolStripMenuItem> _themeMenuItems = new();
    private bool _disposed;

    public event EventHandler? QuickSearchRequested;
    public event EventHandler? OpenRequested;
    public event EventHandler? AddContactRequested;
    public event EventHandler? ExitRequested;
    public event Action<AppTheme>? ThemeSelected;

    public TrayIconService()
    {
        _icon = LoadTrayIcon();
        _contextMenu = BuildContextMenu();

        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = _icon,
            Text = "Kith — Local Excel Contacts",
            ContextMenuStrip = _contextMenu,
            Visible = true
        };

        _notifyIcon.MouseClick += NotifyIcon_MouseClick;
        _notifyIcon.MouseDoubleClick += NotifyIcon_MouseDoubleClick;

        var openItem = _contextMenu.Items
            .OfType<Forms.ToolStripMenuItem>()
            .First(item => item.Text == "Open Kith");

        _openItemFont = new Drawing.Font(openItem.Font, Drawing.FontStyle.Bold);
        openItem.Font = _openItemFont;
        SetCurrentTheme(AppTheme.WarmPaper);
    }

    public void SetCurrentTheme(AppTheme theme)
    {
        foreach (var pair in _themeMenuItems)
            pair.Value.Checked = pair.Key == theme;
    }

    public void ShowCloseToTrayBalloon()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _notifyIcon.ShowBalloonTip(
            3500,
            "Kith",
            "Kith is running in the system tray. Press Ctrl+Alt+K anytime.",
            Forms.ToolTipIcon.Info);
    }

    private Forms.ContextMenuStrip BuildContextMenu()
    {
        var menu = new Forms.ContextMenuStrip();

        var quickSearchItem = new Forms.ToolStripMenuItem("Quick Search (Ctrl+Alt+K)");
        quickSearchItem.Click += (_, _) => QuickSearchRequested?.Invoke(this, EventArgs.Empty);

        var openItem = new Forms.ToolStripMenuItem("Open Kith");
        openItem.Click += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);

        var addItem = new Forms.ToolStripMenuItem("Add Contact");
        addItem.Click += (_, _) => AddContactRequested?.Invoke(this, EventArgs.Empty);

        var exitItem = new Forms.ToolStripMenuItem("Exit Kith");
        exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

        menu.Items.Add(quickSearchItem);
        menu.Items.Add(openItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(addItem);

        var themeMenu = new Forms.ToolStripMenuItem("Theme");
        AddThemeMenuItem(themeMenu, AppTheme.WarmPaper, "Warm Paper");
        AddThemeMenuItem(themeMenu, AppTheme.EspressoDark, "Espresso Dark");
        AddThemeMenuItem(themeMenu, AppTheme.ObsidianCopper, "Obsidian & Copper");

        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(themeMenu);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(exitItem);

        return menu;
    }

    private void AddThemeMenuItem(Forms.ToolStripMenuItem parent, AppTheme theme, string label)
    {
        var item = new Forms.ToolStripMenuItem(label) { CheckOnClick = true };
        item.Click += (_, _) => ThemeSelected?.Invoke(theme);
        _themeMenuItems[theme] = item;
        parent.DropDownItems.Add(item);
    }

    private static Drawing.Icon LoadTrayIcon()
    {
        try
        {
            var resource = System.Windows.Application.GetResourceStream(
                new Uri("pack://application:,,,/Assets/kith.ico", UriKind.Absolute));

            if (resource?.Stream is { } stream)
            {
                using (stream)
                using (var sourceIcon = new Drawing.Icon(stream))
                {
                    return (Drawing.Icon)sourceIcon.Clone();
                }
            }
        }
        catch
        {
            // Fall back safely if the embedded icon cannot be read.
        }

        return (Drawing.Icon)Drawing.SystemIcons.Application.Clone();
    }

    private void NotifyIcon_MouseClick(object? sender, Forms.MouseEventArgs e)
    {
        if (e.Button == Forms.MouseButtons.Left)
            OpenRequested?.Invoke(this, EventArgs.Empty);
    }

    private void NotifyIcon_MouseDoubleClick(object? sender, Forms.MouseEventArgs e)
    {
        if (e.Button == Forms.MouseButtons.Left)
            OpenRequested?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        _notifyIcon.Visible = false;
        _notifyIcon.MouseClick -= NotifyIcon_MouseClick;
        _notifyIcon.MouseDoubleClick -= NotifyIcon_MouseDoubleClick;
        _notifyIcon.Dispose();

        _contextMenu.Dispose();
        _openItemFont.Dispose();
        _icon.Dispose();

        QuickSearchRequested = null;
        OpenRequested = null;
        AddContactRequested = null;
        ExitRequested = null;
        ThemeSelected = null;
        _themeMenuItems.Clear();
    }
}
