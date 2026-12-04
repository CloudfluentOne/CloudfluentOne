using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Windows.Graphics;

namespace CloudflareOne_Fluent;

internal static class TrayFlyoutPlacement
{
    [StructLayout(LayoutKind.Sequential)]
    private struct IconIdentifier
    {
        public uint Size;
        public nint Window;
        public uint Id;
        public Guid Guid;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }

    [DllImport("shell32.dll")] private static extern int Shell_NotifyIconGetRect(ref IconIdentifier identifier, out NativeRect rect);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetCursorPos(out NativePoint point);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(nint monitor, int type, out uint dpiX, out uint dpiY);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint window, int index, nint value);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    public static RectInt32 GetIconBounds(Guid id, nint window)
    {
        var identifier = new IconIdentifier { Size = (uint)Marshal.SizeOf<IconIdentifier>(), Window = window, Guid = id };
        if (Shell_NotifyIconGetRect(ref identifier, out var rect) == 0)
            return new RectInt32(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
        GetCursorPos(out var point);
        return new RectInt32(point.X, point.Y, 1, 1);
    }

    public static void ConfigureFrame(nint window)
    {
        var style = (long)GetWindowLongPtr(window, -16);
        SetWindowLongPtr(window, -16, (nint)(style & ~0x00CF0000L));
        var extendedStyle = (long)GetWindowLongPtr(window, -20);
        SetWindowLongPtr(window, -20, (nint)((extendedStyle & ~0x00040000L) | 0x00000080L));
        SetWindowPos(window, 0, 0, 0, 0, 0, 0x0037);
        var rounded = 2;
        DwmSetWindowAttribute(window, 33, ref rounded, sizeof(int));
    }

    public static void SetCloaked(nint window, bool cloaked)
    {
        var value = cloaked ? 1 : 0;
        Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(window, 13, ref value, sizeof(int)));
    }

    public static void Position(AppWindow window, RectInt32 anchor, int widthDips, int heightDips)
    {
        var display = DisplayArea.GetFromPoint(new PointInt32(anchor.X + anchor.Width / 2, anchor.Y + anchor.Height / 2), DisplayAreaFallback.Nearest);
        var monitor = Microsoft.UI.Win32Interop.GetMonitorFromDisplayId(display.DisplayId);
        var scale = GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 ? dpi / 96d : 1;
        var work = display.WorkArea;
        var gap = (int)Math.Ceiling(8 * scale);
        var width = Math.Min((int)Math.Ceiling(widthDips * scale), work.Width - 2 * gap);
        var height = Math.Min((int)Math.Ceiling(heightDips * scale), work.Height - 2 * gap);
        var right = work.X + work.Width;
        var bottom = work.Y + work.Height;
        var x = anchor.X + (anchor.Width - width) / 2;
        var y = anchor.Y - height - gap;
        if (anchor.Y + anchor.Height <= work.Y) y = work.Y + gap;
        else if (anchor.X + anchor.Width <= work.X) { x = work.X + gap; y = anchor.Y + (anchor.Height - height) / 2; }
        else if (anchor.X >= right) { x = right - width - gap; y = anchor.Y + (anchor.Height - height) / 2; }
        x = Math.Clamp(x, work.X + gap, right - width - gap);
        y = Math.Clamp(y, work.Y + gap, bottom - height - gap);
        // Move onto the target display before applying its physical size.
        if (DisplayArea.GetFromWindowId(window.Id, DisplayAreaFallback.Nearest).DisplayId.Value != display.DisplayId.Value)
            window.MoveAndResize(new RectInt32(work.X + gap, work.Y + gap, 1, 1));
        window.MoveAndResize(new RectInt32(x, y, width, height));
    }
}
