using System.Runtime.InteropServices;

namespace Kith.Helpers;

/// <summary>
/// Applies the icon compiled into Kith.exe to a native WPF window handle.
/// Setting both WM_SETICON sizes makes the same application icon available
/// to the Windows taskbar, title bar and Alt+Tab switcher.
/// </summary>
public static class WindowIconHelper
{
    private const uint ImageIcon = 1;
    private const uint LrShared = 0x00008000;
    private const uint WmSetIcon = 0x0080;
    private const int IconSmall = 0;
    private const int IconBig = 1;
    private const int ApplicationIconResourceId = 32512;

    /// <summary>
    /// Loads the icon group embedded by the project's ApplicationIcon
    /// property and assigns its small and large variants to the HWND.
    /// The icon handles are shared with Windows and must not be destroyed.
    /// </summary>
    public static bool ApplyExecutableIcon(IntPtr windowHandle)
    {
        if (windowHandle == IntPtr.Zero)
            return false;

        var module = GetModuleHandle(null);
        if (module == IntPtr.Zero)
            return false;

        var smallIcon = LoadImage(
            module,
            new IntPtr(ApplicationIconResourceId),
            ImageIcon,
            16,
            16,
            LrShared);

        var largeIcon = LoadImage(
            module,
            new IntPtr(ApplicationIconResourceId),
            ImageIcon,
            32,
            32,
            LrShared);

        if (smallIcon == IntPtr.Zero && largeIcon == IntPtr.Zero)
            return false;

        if (smallIcon == IntPtr.Zero)
            smallIcon = largeIcon;

        if (largeIcon == IntPtr.Zero)
            largeIcon = smallIcon;

        _ = SendMessage(
            windowHandle,
            WmSetIcon,
            new IntPtr(IconSmall),
            smallIcon);

        _ = SendMessage(
            windowHandle,
            WmSetIcon,
            new IntPtr(IconBig),
            largeIcon);

        return true;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? moduleName);

    [DllImport("user32.dll", EntryPoint = "LoadImageW", ExactSpelling = true, SetLastError = true)]
    private static extern IntPtr LoadImage(
        IntPtr instance,
        IntPtr name,
        uint type,
        int width,
        int height,
        uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessage(
        IntPtr windowHandle,
        uint message,
        IntPtr wParam,
        IntPtr lParam);
}
