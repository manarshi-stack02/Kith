using System.IO;
using System.Runtime.InteropServices;
using System.Windows;

namespace Kith.Helpers;

/// <summary>
/// Applies the Kith ICO to the native WPF window and its window class.
/// Windows may query either icon source when rendering the taskbar button.
/// </summary>
public static class WindowIconHelper
{
    private const uint ImageIcon = 1;
    private const uint LoadFromFile = 0x0010;
    private const uint WmSetIcon = 0x0080;
    private const int IconSmall = 0;
    private const int IconBig = 1;
    private const int GclpHIcon = -14;
    private const int GclpHIconSmall = -34;

    private static readonly object SyncRoot = new();
    private static IntPtr _smallIcon;
    private static IntPtr _largeIcon;
    private static bool _iconsLoaded;

    /// <summary>
    /// Loads the original multi-resolution .ico from the output Assets folder
    /// and assigns it to WM_SETICON and GCLP_HICON/GCLP_HICONSM.
    /// Icon handles stay alive for the lifetime of the process.
    /// </summary>
    public static bool ApplyExecutableIcon(IntPtr windowHandle)
    {
        if (windowHandle == IntPtr.Zero || !EnsureIconsLoaded())
            return false;

        // Window-specific icons are used by WPF and the shell's WM_GETICON path.
        _ = SendMessage(windowHandle, WmSetIcon, new IntPtr(IconSmall), _smallIcon);
        _ = SendMessage(windowHandle, WmSetIcon, new IntPtr(IconBig), _largeIcon);

        // The taskbar can fall back to the native window-class icons.
        _ = SetClassLongPtr(windowHandle, GclpHIcon, _largeIcon);
        _ = SetClassLongPtr(windowHandle, GclpHIconSmall, _smallIcon);

        return true;
    }

    private static bool EnsureIconsLoaded()
    {
        if (_iconsLoaded)
            return _smallIcon != IntPtr.Zero && _largeIcon != IntPtr.Zero;

        lock (SyncRoot)
        {
            if (_iconsLoaded)
                return _smallIcon != IntPtr.Zero && _largeIcon != IntPtr.Zero;

            try
            {
                var iconPath = ResolveIconPath();
                if (iconPath is not null)
                {
                    _smallIcon = LoadImage(
                        IntPtr.Zero, iconPath, ImageIcon, 16, 16, LoadFromFile);
                    _largeIcon = LoadImage(
                        IntPtr.Zero, iconPath, ImageIcon, 32, 32, LoadFromFile);
                }

                // A WPF resource fallback covers unusual publish layouts where
                // the content file is bundled and not extracted beside the app.
                if (_smallIcon == IntPtr.Zero || _largeIcon == IntPtr.Zero)
                    LoadFromWpfResource();
            }
            catch
            {
                // Keep the XAML Window.Icon as a safe fallback.
            }

            if (_smallIcon == IntPtr.Zero && _largeIcon != IntPtr.Zero)
                _smallIcon = _largeIcon;
            if (_largeIcon == IntPtr.Zero && _smallIcon != IntPtr.Zero)
                _largeIcon = _smallIcon;

            _iconsLoaded = true;
            return _smallIcon != IntPtr.Zero && _largeIcon != IntPtr.Zero;
        }
    }

    private static string? ResolveIconPath()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Assets", "kith.ico"),
            Path.Combine(AppContext.BaseDirectory, "kith.ico"),
            Path.Combine(Environment.CurrentDirectory, "Assets", "kith.ico")
        };

        return candidates.FirstOrDefault(File.Exists);
    }

    private static void LoadFromWpfResource()
    {
        var resource = Application.GetResourceStream(
            new Uri("pack://application:,,,/Assets/kith.ico", UriKind.Absolute));

        if (resource?.Stream is null)
            return;

        using (resource.Stream)
        using (var memory = new MemoryStream())
        {
            resource.Stream.CopyTo(memory);
            var bytes = memory.ToArray();

            if (!TryReadIconDirectory(bytes, out var entries))
                return;

            if (_smallIcon == IntPtr.Zero)
                _smallIcon = CreateIconFromEntry(bytes, entries, 16);
            if (_largeIcon == IntPtr.Zero)
                _largeIcon = CreateIconFromEntry(bytes, entries, 32);
        }
    }

    private static IntPtr CreateIconFromEntry(
        byte[] bytes,
        IReadOnlyList<IconEntry> entries,
        int requestedSize)
    {
        var entry = entries
            .OrderBy(candidate => candidate.Width < requestedSize ? 1 : 0)
            .ThenBy(candidate => Math.Abs(candidate.Width - requestedSize))
            .ThenBy(candidate => Math.Abs(candidate.Height - requestedSize))
            .FirstOrDefault();

        if (entry.Length <= 0 ||
            entry.Offset < 0 ||
            entry.Offset > bytes.Length - entry.Length)
        {
            return IntPtr.Zero;
        }

        var pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            var pointer = IntPtr.Add(pinned.AddrOfPinnedObject(), entry.Offset);
            return CreateIconFromResourceEx(
                pointer,
                (uint)entry.Length,
                true,
                0x00030000,
                requestedSize,
                requestedSize,
                0);
        }
        finally
        {
            pinned.Free();
        }
    }

    private static bool TryReadIconDirectory(
        byte[] bytes,
        out List<IconEntry> entries)
    {
        entries = [];

        if (bytes.Length < 6 ||
            ReadUInt16(bytes, 0) != 0 ||
            ReadUInt16(bytes, 2) != 1)
        {
            return false;
        }

        var count = ReadUInt16(bytes, 4);
        if (count == 0 || bytes.Length < 6 + count * 16)
            return false;

        for (var index = 0; index < count; index++)
        {
            var offset = 6 + index * 16;
            var width = bytes[offset] == 0 ? 256 : bytes[offset];
            var height = bytes[offset + 1] == 0 ? 256 : bytes[offset + 1];
            var length = checked((int)ReadUInt32(bytes, offset + 8));
            var imageOffset = checked((int)ReadUInt32(bytes, offset + 12));

            if (length <= 0 || imageOffset < 0 || imageOffset > bytes.Length - length)
                continue;

            entries.Add(new IconEntry(width, height, imageOffset, length));
        }

        return entries.Count > 0;
    }

    private static ushort ReadUInt16(byte[] bytes, int offset) =>
        (ushort)(bytes[offset] | (bytes[offset + 1] << 8));

    private static uint ReadUInt32(byte[] bytes, int offset) =>
        (uint)(bytes[offset] |
               (bytes[offset + 1] << 8) |
               (bytes[offset + 2] << 16) |
               (bytes[offset + 3] << 24));

    private readonly record struct IconEntry(int Width, int Height, int Offset, int Length);

    private static IntPtr SetClassLongPtr(IntPtr windowHandle, int index, IntPtr value)
    {
        return IntPtr.Size == 8
            ? SetClassLongPtr64(windowHandle, index, value)
            : new IntPtr(unchecked((int)SetClassLong32(windowHandle, index, value.ToInt32())));
    }

    [DllImport("user32.dll", EntryPoint = "LoadImageW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadImage(
        IntPtr instance,
        string name,
        uint type,
        int width,
        int height,
        uint flags);

    [DllImport("user32.dll", EntryPoint = "SetClassLongPtrW", SetLastError = true)]
    private static extern IntPtr SetClassLongPtr64(
        IntPtr windowHandle,
        int index,
        IntPtr value);

    [DllImport("user32.dll", EntryPoint = "SetClassLongW", SetLastError = true)]
    private static extern uint SetClassLong32(
        IntPtr windowHandle,
        int index,
        int value);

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
    private static extern IntPtr SendMessage(
        IntPtr windowHandle,
        uint message,
        IntPtr wParam,
        IntPtr lParam);
}
