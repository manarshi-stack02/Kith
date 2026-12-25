using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Kith.Models;

namespace Kith.Helpers;

/// <summary>Applies Windows 10/11 title-bar colors without requiring DWM support.</summary>
public static class WindowChromeHelper
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeLegacy = 19;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;
    private static readonly ConditionalWeakTable<Window, PendingTheme> PendingThemes = new();

    public static uint ToColorRef(byte r, byte g, byte b) =>
        (uint)(r | (g << 8) | (b << 16));

    public static bool IsDarkTheme(AppTheme theme) =>
        theme is AppTheme.EspressoDark or AppTheme.ObsidianCopper;

    public static void ApplyTitleBarTheme(Window window, AppTheme theme)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (window.WindowStyle == WindowStyle.None) return;

        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            var pending = PendingThemes.GetValue(window, _ => new PendingTheme());
            pending.Theme = theme;
            if (pending.Handler is null)
            {
                EventHandler handler = null!;
                handler = (_, _) =>
                {
                    window.SourceInitialized -= handler;
                    var latestTheme = pending.Theme;
                    PendingThemes.Remove(window);
                    ApplyTitleBarTheme(window, latestTheme);
                };
                pending.Handler = handler;
                window.SourceInitialized += handler;
            }
            return;
        }

        var darkMode = IsDarkTheme(theme) ? 1 : 0;
        var result = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref darkMode, sizeof(int));
        if (result != 0)
            _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkModeLegacy, ref darkMode, sizeof(int));

        var (captionColor, textColor) = GetTitleBarColors(theme);
        _ = DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref captionColor, sizeof(uint));
        _ = DwmSetWindowAttribute(hwnd, DwmwaTextColor, ref textColor, sizeof(uint));
    }

    private static (uint Caption, uint Text) GetTitleBarColors(AppTheme theme) => theme switch
    {
        AppTheme.EspressoDark => (ToColorRef(0x16, 0x13, 0x11), ToColorRef(0xF3, 0xEC, 0xE6)),
        AppTheme.ObsidianCopper => (ToColorRef(0x11, 0x13, 0x17), ToColorRef(0xF1, 0xF5, 0xF9)),
        _ => (ToColorRef(0xFA, 0xF7, 0xF4), ToColorRef(0x2C, 0x21, 0x1B))
    };

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int valueSize);

    [DllImport("dwmapi.dll", EntryPoint = "DwmSetWindowAttribute", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref uint value, int valueSize);

    private sealed class PendingTheme
    {
        public AppTheme Theme { get; set; } = AppTheme.WarmPaper;
        public EventHandler? Handler { get; set; }
    }
}
