namespace TideBar;

// XAML sizes use DIPs. The last safe row of the work area and the final HWND
// position are physical pixels, so a fractional scale must never round them up.
internal readonly record struct BottomBand(int Top, int Height)
{
    internal const int Normal = 48;
    internal const int Compact = 40;
    internal bool Hidden => Height == 0;

    internal static BottomBand Fit(int bottom, int safeTop, double scale, int gap)
    {
        int available = bottom - safeTop;
        int normal = (int)Math.Round(Normal * scale);
        int requested = (int)Math.Round(gap * scale);
        if (available >= normal + requested)
            return new(bottom - normal - requested, Normal);

        // Leave a breathing space above and below the strip instead of pushing
        // it to the very bottom. The icon size and the horizontal pitch stay fixed.
        int height = (int)Math.Min(Normal, Math.Max(Compact, Math.Floor(available / scale) - 8));
        int pixels = (int)Math.Round(height * scale);
        if (pixels > available) return new(bottom, 0);
        int inset = Math.Min(requested, (available - pixels) / 2);
        return new(bottom - pixels - inset, height);
    }

    internal static bool Touches(Drawing.Rectangle window, Drawing.Rectangle strip) =>
        window.Width > 0 && window.Height > 0 && window.IntersectsWith(strip);

    internal static int Limit(Drawing.Rectangle window, Drawing.Rectangle dock,
        Drawing.Rectangle tray, int workBottom, int current)
    {
        if (!Touches(window, dock) && !Touches(window, tray)) return current;
        return Math.Max(current, Math.Min(workBottom, window.Bottom));
    }

    internal static BottomBand Measure(Drawing.Rectangle screen, Drawing.Rectangle work,
        double scale, int gap, int dockX, int dockWidth, int trayX, int trayWidth,
        IEnumerable<Client> clients, nint foreground)
    {
        int normal = (int)Math.Round(Normal * scale);
        int top = screen.Bottom - normal - (int)Math.Round(gap * scale);
        var dock = new Drawing.Rectangle(dockX, top, dockWidth, normal);
        var tray = new Drawing.Rectangle(trayX, top, trayWidth, normal);
        int limit = top;

        void Include(nint hwnd)
        {
            if (hwnd == 0 || !IsWindowVisible(hwnd) || IsIconic(hwnd) ||
                !GetWindowRect(hwnd, out var box) || box.Bottom <= top ||
                box.Left >= screen.Right || box.Right <= screen.Left || box.Top >= screen.Bottom) return;
            if (DwmGetWindowAttribute(hwnd, 14, out var cloaked, 4) == 0 && cloaked != 0) return;
            var rect = VisibleFrame(hwnd, box);
            limit = Limit(rect, dock, tray, work.Bottom, limit);
        }

        // An app can remain maximized behind a dialog, a capture overlay or an
        // active window on another monitor. IsZoomed(foreground) misses all three.
        if (IsApplicationWindow(foreground)) Include(foreground);
        foreach (var client in clients)
        {
            if (limit >= work.Bottom) break;
            if (client.Hwnd != foreground) Include(client.Hwnd);
        }
        return Fit(screen.Bottom, limit, scale, gap);
    }
}
