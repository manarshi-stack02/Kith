using System.IO;
using System.Runtime.InteropServices;
using System.Windows;

namespace Kith.Helpers;

/// <summary>
/// Applies Kith's packaged ICO file directly to a native WPF window.
/// The ICO resource stream is used rather than relying on a guessed Win32
/// resource identifier, which can vary between apphost build configurations.
/// </summary>
public static class WindowIconHelper
{
    private const uint WmSetIcon = 0x0080;
    private const int IconSmall = 0;
    private const int IconBig = 1;
    private const uint IconResourceVersion = 0x00030000;

    private static readonly object SyncRoot = new();
    private static IntPtr _smallIcon;
    private static IntPtr _largeIcon;
    private static bool _iconsLoaded;

    /// <summary>
    /// Applies 16px and 32px icons to the window. Handles are retained for
    /// the process lifetime because Windows may continue painting the taskbar
    /// button after the message returns.
    /// </summary>
    public static bool ApplyExecutableIcon(IntPtr windowHandle)
    {
        if (windowHandle == IntPtr.Zero || !EnsureIconsLoaded())
            return false;

        _ = SendMessage(
            windowHandle,
            WmSetIcon,
            new IntPtr(IconSmall),
            _smallIcon);

        _ = SendMessage(
            windowHandle,
            WmSetIcon,
            new IntPtr(IconBig),
            _largeIcon);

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
                var resource = Application.GetResourceStream(
                    new Uri("pack://application:,,,/Assets/kith.ico", UriKind.Absolute));

                if (resource?.Stream is null)
                    return false;

                using (resource.Stream)
                using (var memory = new MemoryStream())
                {
                    resource.Stream.CopyTo(memory);
                    var iconBytes = memory.ToArray();

                    if (!TryReadIconDirectory(iconBytes, out var entries))
                        return false;

                    _smallIcon = CreateBestIcon(iconBytes, entries, 16);
                    _largeIcon = CreateBestIcon(iconBytes, entries, 32);

                    if (_smallIcon == IntPtr.Zero && _largeIcon != IntPtr.Zero)
                        _smallIcon = _largeIcon;

                    if (_largeIcon == IntPtr.Zero && _smallIcon != IntPtr.Zero)
                        _largeIcon = _smallIcon;
                }
            }
            catch
            {
                // The WPF Window.Icon resource remains a fallback if loading fails.
            }

            _iconsLoaded = true;
            return _smallIcon != IntPtr.Zero && _largeIcon != IntPtr.Zero;
        }
    }

    private static IntPtr CreateBestIcon(
        byte[] iconBytes,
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
            entry.Offset > iconBytes.Length - entry.Length)
        {
            return IntPtr.Zero;
        }

        using var pinned = new PinnedBytes(iconBytes);
        var imagePointer = IntPtr.Add(pinned.Pointer, entry.Offset);

        return CreateIconFromResourceEx(
            imagePointer,
            (uint)entry.Length,
            fIcon: true,
            IconResourceVersion,
            requestedSize,
            requestedSize,
            0);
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

            if (length <= 0 ||
                imageOffset < 0 ||
                imageOffset > bytes.Length - length)
            {
                continue;
            }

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

    private readonly record struct IconEntry(
        int Width,
        int Height,
        int Offset,
        int Length);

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
