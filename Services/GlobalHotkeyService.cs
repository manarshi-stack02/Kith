using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Kith.Services;

/// <summary>
/// Registers Ctrl+Alt+K for the lifetime of the supplied WPF window handle.
/// </summary>
public sealed class GlobalHotkeyService : IDisposable
{
    private const int HotkeyId = 0x4B17;
    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModNoRepeat = 0x4000;
    private const uint VirtualKeyK = 0x4B;

    private HwndSource? _source;
    private IntPtr _hwnd;
    private bool _registered;
    private bool _disposed;

    public event EventHandler? HotkeyPressed;

    public bool TryRegister(IntPtr hwnd, out string? errorMessage)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        errorMessage = null;

        if (hwnd == IntPtr.Zero)
        {
            errorMessage = "The Kith window handle is not available.";
            return false;
        }

        if (_registered)
            return true;

        _source = HwndSource.FromHwnd(hwnd);

        if (_source is null)
        {
            errorMessage = "Could not attach the Ctrl+Alt+K message hook.";
            return false;
        }

        if (!RegisterHotKey(
            hwnd,
            HotkeyId,
            ModControl | ModAlt | ModNoRepeat,
            VirtualKeyK))
        {
            errorMessage = new Win32Exception(
                Marshal.GetLastWin32Error()).Message;

            _source = null;
            return false;
        }

        _hwnd = hwnd;
        _source.AddHook(WindowProcedure);
        _registered = true;
        return true;
    }

    private IntPtr WindowProcedure(
        IntPtr hwnd,
        int message,
        IntPtr wParam,
        IntPtr lParam,
        ref bool handled)
    {
        if (message == WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            HotkeyPressed?.Invoke(this, EventArgs.Empty);
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        if (_source is not null)
            _source.RemoveHook(WindowProcedure);

        if (_registered)
            UnregisterHotKey(_hwnd, HotkeyId);

        _registered = false;
        _source = null;
        _hwnd = IntPtr.Zero;
        HotkeyPressed = null;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(
        IntPtr hWnd,
        int id,
        uint fsModifiers,
        uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
