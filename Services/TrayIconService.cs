using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using Kith.Models;

namespace Kith.Services;

public sealed class TrayIconService : IDisposable
{
    private const uint NimAdd = 0x00000000;
    private const uint NimModify = 0x00000001;
    private const uint NimDelete = 0x00000002;
    private const uint NifMessage = 0x00000001;
    private const uint NifIcon = 0x00000002;
    private const uint NifTip = 0x00000004;
    private const uint NifInfo = 0x00000010;
    private const uint NiifInfo = 0x00000001;
    private const uint WmApp = 0x8000;
    private const int TrayCallbackMessage = (int)(WmApp + 42);
    private const int WmLeftButtonUp = 0x0202;
    private const int WmLeftButtonDoubleClick = 0x0203;
    private const int WmRightButtonUp = 0x0205;
    private const int WmContextMenu = 0x007B;
    private const uint LrDefaultColor = 0x00000000;
    private const uint IconResourceVersion = 0x00030000;

    private readonly HwndSource _messageWindow;
    private readonly ContextMenu _contextMenu;
    private readonly Dictionary<AppTheme, MenuItem> _themeMenuItems = new();
    private readonly uint _taskbarCreatedMessage;
    private readonly IntPtr _iconHandle;
    private readonly bool _ownsIconHandle;
    private NotifyIconData _notifyData;
    private bool _disposed;

    public event EventHandler? QuickSearchRequested;
    public event EventHandler? OpenRequested;
    public event EventHandler? AddContactRequested;
    public event EventHandler? ExitRequested;
    public event Action<AppTheme>? ThemeSelected;

    public TrayIconService()
    {
        (_iconHandle, _ownsIconHandle) = LoadTrayIcon();
        _taskbarCreatedMessage = RegisterWindowMessage("TaskbarCreated");

        var parameters = new HwndSourceParameters("Kith.TrayMessageWindow")
        {
            Width = 0,
            Height = 0,
            PositionX = -32000,
            PositionY = -32000,
            WindowStyle = 0
        };

        _messageWindow = new HwndSource(parameters);
        _messageWindow.AddHook(WindowProc);
        _contextMenu = BuildContextMenu();

        _notifyData = new NotifyIconData
        {
            cbSize = (uint)Marshal.SizeOf<NotifyIconData>(),
            hWnd = _messageWindow.Handle,
            uID = 1,
            uFlags = NifMessage | NifIcon | NifTip,
            uCallbackMessage = TrayCallbackMessage,
            hIcon = _iconHandle,
            szTip = "Kith — Local Excel Contacts",
            szInfo = string.Empty,
            szInfoTitle = string.Empty
        };

        AddIcon();
        SetCurrentTheme(AppTheme.WarmPaper);
    }

    public void SetCurrentTheme(AppTheme theme)
    {
        foreach (var pair in _themeMenuItems)
            pair.Value.IsChecked = pair.Key == theme;
    }

    public void ShowCloseToTrayBalloon()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var data = _notifyData;
        data.uFlags |= NifInfo;
        data.szInfoTitle = "Kith";
        data.szInfo = "Kith is running in the system tray. Press Ctrl+Alt+K anytime.";
        data.uTimeoutOrVersion = 3500;
        data.dwInfoFlags = NiifInfo;
        _ = Shell_NotifyIcon(NimModify, ref data);
    }

    private void AddIcon()
    {
        var data = _notifyData;
        data.uFlags = NifMessage | NifIcon | NifTip;
        data.hWnd = _messageWindow.Handle;
        data.hIcon = _iconHandle;
        data.szTip = "Kith — Local Excel Contacts";
        _ = Shell_NotifyIcon(NimAdd, ref data);
        _notifyData = data;
    }

    private ContextMenu BuildContextMenu()
    {
        var menu = new ContextMenu
        {
            Placement = PlacementMode.MousePoint,
            HasDropShadow = true,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(5)
        };

        menu.SetResourceReference(Control.BackgroundProperty, "SurfaceBg");
        menu.SetResourceReference(Control.ForegroundProperty, "TextPrimary");
        menu.SetResourceReference(Control.BorderBrushProperty, "BorderStrong");

        var quickSearch = CreateMenuItem(
            "Quick Search (Ctrl+Alt+K)",
            (_, _) => QuickSearchRequested?.Invoke(this, EventArgs.Empty));
        var open = CreateMenuItem(
            "Open Kith",
            (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty));
        open.FontWeight = FontWeights.SemiBold;

        var add = CreateMenuItem(
            "Add Contact",
            (_, _) => AddContactRequested?.Invoke(this, EventArgs.Empty));
        var exit = CreateMenuItem(
            "Exit Kith",
            (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty));

        menu.Items.Add(quickSearch);
        menu.Items.Add(open);
        menu.Items.Add(new Separator());
        menu.Items.Add(add);

        var themeMenu = CreateMenuItem("Theme", (_, _) => { });
        foreach (var (theme, label) in new[]
        {
            (AppTheme.WarmPaper, "Warm Paper"),
            (AppTheme.EspressoDark, "Espresso Dark"),
            (AppTheme.ObsidianCopper, "Obsidian & Copper")
        })
        {
            var item = new MenuItem
            {
                Header = label,
                IsCheckable = true,
                Padding = new Thickness(12, 6, 12, 6)
            };
            item.SetResourceReference(Control.ForegroundProperty, "TextPrimary");
            item.SetResourceReference(Control.BackgroundProperty, "SurfaceBg");
            item.Click += (_, _) => ThemeSelected?.Invoke(theme);
            _themeMenuItems[theme] = item;
            themeMenu.Items.Add(item);
        }

        menu.Items.Add(new Separator());
        menu.Items.Add(themeMenu);
        menu.Items.Add(new Separator());
        menu.Items.Add(exit);

        foreach (var separator in menu.Items.OfType<Separator>())
            separator.SetResourceReference(Control.BackgroundProperty, "BorderSubtle");

        return menu;
    }

    private static MenuItem CreateMenuItem(string header, RoutedEventHandler click)
    {
        var item = new MenuItem
        {
            Header = header,
            Padding = new Thickness(12, 7, 12, 7)
        };
        item.SetResourceReference(Control.ForegroundProperty, "TextPrimary");
        item.SetResourceReference(Control.BackgroundProperty, "SurfaceBg");
        item.Click += click;
        return item;
    }

    private IntPtr WindowProc(
        IntPtr hwnd,
        int message,
        IntPtr wParam,
        IntPtr lParam,
        ref bool handled)
    {
        if (_taskbarCreatedMessage != 0 &&
            unchecked((uint)message) == _taskbarCreatedMessage)
        {
            AddIcon();
            handled = true;
            return IntPtr.Zero;
        }

        if (message != TrayCallbackMessage)
            return IntPtr.Zero;

        switch (unchecked((int)lParam.ToInt64()))
        {
            case WmLeftButtonUp:
            case WmLeftButtonDoubleClick:
                OpenRequested?.Invoke(this, EventArgs.Empty);
                handled = true;
                break;

            case WmRightButtonUp:
            case WmContextMenu:
                ShowContextMenu();
                handled = true;
                break;
        }

        return IntPtr.Zero;
    }

    private void ShowContextMenu()
    {
        if (_disposed)
            return;

        Application.Current.Dispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.Background,
            new Action(() =>
            {
                if (_disposed)
                    return;

                _contextMenu.IsOpen = false;
                _contextMenu.Placement = PlacementMode.MousePoint;
                _contextMenu.IsOpen = true;
            }));
    }

    private static (IntPtr Handle, bool Owned) LoadTrayIcon()
    {
        try
        {
            var resource = Application.GetResourceStream(
                new Uri("pack://application:,,,/Assets/kith.ico", UriKind.Absolute));

            if (resource?.Stream is { } stream)
            {
                using (stream)
                using (var memory = new MemoryStream())
                {
                    stream.CopyTo(memory);
                    var iconFile = memory.ToArray();
                    var handle = CreateIconHandle(iconFile);
                    if (handle != IntPtr.Zero)
                        return (handle, true);
                }
            }
        }
        catch
        {
            // Use the shared Windows application icon as a fallback.
        }

        return (LoadIcon(IntPtr.Zero, new IntPtr(32512)), false);
    }

    private static IntPtr CreateIconHandle(byte[] iconFile)
    {
        if (iconFile.Length < 22 ||
            BitConverter.ToUInt16(iconFile, 0) != 0 ||
            BitConverter.ToUInt16(iconFile, 2) != 1)
        {
            return IntPtr.Zero;
        }

        using var directoryPin = new PinnedBytes(iconFile);
        _ = LookupIconIdFromDirectoryEx(
            directoryPin.Pointer,
            fIcon: true,
            cxDesired: 32,
            cyDesired: 32,
            flags: LrDefaultColor);

        var imageCount = BitConverter.ToUInt16(iconFile, 4);
        var bestOffset = -1;
        var bestLength = 0;
        var bestArea = -1;

        for (var index = 0; index < imageCount; index++)
        {
            var entry = 6 + index * 16;
            if (entry + 16 > iconFile.Length)
                break;

            var width = iconFile[entry] == 0 ? 256 : iconFile[entry];
            var height = iconFile[entry + 1] == 0 ? 256 : iconFile[entry + 1];
            var length = checked((int)BitConverter.ToUInt32(iconFile, entry + 8));
            var offset = checked((int)BitConverter.ToUInt32(iconFile, entry + 12));
            if (length <= 0 || offset < 0 || offset + length > iconFile.Length)
                continue;

            var area = width * height;
            if (area > bestArea)
            {
                bestArea = area;
                bestOffset = offset;
                bestLength = length;
            }
        }

        if (bestOffset < 0)
            return IntPtr.Zero;

        var imageBytes = iconFile.AsSpan(bestOffset, bestLength).ToArray();
        using var imagePin = new PinnedBytes(imageBytes);

        return CreateIconFromResourceEx(
            imagePin.Pointer,
            (uint)imageBytes.Length,
            fIcon: true,
            dwVer: IconResourceVersion,
            cxDesired: 0,
            cyDesired: 0,
            flags: LrDefaultColor);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        var data = _notifyData;
        data.uFlags = 0;
        _ = Shell_NotifyIcon(NimDelete, ref data);

        _contextMenu.IsOpen = false;
        _contextMenu.Items.Clear();
        _messageWindow.RemoveHook(WindowProc);
        _messageWindow.Dispose();

        if (_ownsIconHandle && _iconHandle != IntPtr.Zero)
            _ = DestroyIcon(_iconHandle);

        QuickSearchRequested = null;
        OpenRequested = null;
        AddContactRequested = null;
        ExitRequested = null;
        ThemeSelected = null;
        _themeMenuItems.Clear();
    }

    private sealed class PinnedBytes : IDisposable
    {
        private GCHandle _handle;

        public PinnedBytes(byte[] bytes)
        {
            _handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            Pointer = _handle.AddrOfPinnedObject();
        }

        public IntPtr Pointer { get; }

        public void Dispose()
        {
            if (_handle.IsAllocated)
                _handle.Free();
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public uint uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIcon(uint dwMessage, ref NotifyIconData lpData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterWindowMessage(string lpString);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern ushort LookupIconIdFromDirectoryEx(
        IntPtr presbits,
        [MarshalAs(UnmanagedType.Bool)] bool fIcon,
        int cxDesired,
        int cyDesired,
        uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreateIconFromResourceEx(
        IntPtr presbits,
        uint dwResSize,
        [MarshalAs(UnmanagedType.Bool)] bool fIcon,
        uint dwVer,
        int cxDesired,
        int cyDesired,
        uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr LoadIcon(IntPtr hInstance, IntPtr lpIconName);
}
