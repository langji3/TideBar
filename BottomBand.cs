namespace TideBar;

// XAML sizes use DIPs. The last safe row of the work area and the final HWND
// position are physical pixels, so a fractional scale must never round them up.
internal readonly record struct BottomBand(int Top, int Height)
{
    internal const int Compact = 40;
    internal bool Hidden => Height == 0;

    internal static BottomBand Fit(int bottom, int safeTop, double scale, int gap)
    {
        int available = bottom - safeTop;
        int pixels = (int)Math.Round(Compact * scale);
        if (pixels > available) return new(bottom, 0);
        int inset = Math.Min((int)Math.Round(gap * scale), available - pixels);
        return new(bottom - pixels - inset, Compact);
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
        // With a reserved taskbar area, geometry must depend only on the
        // monitor and the user's preference, never on window transitions.
        var fixedBand = Fit(screen.Bottom, work.Bottom, scale, gap);
        if (!fixedBand.Hidden) return fixedBand;

        // Auto-hide or an unusually thin work-area reservation: show the same
        // compact strip over empty desktop, otherwise yield to the app.
        var floating = Fit(screen.Bottom, screen.Top, scale, gap);
        int top = floating.Top;
        int height = (int)Math.Round(Compact * scale);
        var dock = new Drawing.Rectangle(dockX, top, dockWidth, height);
        var tray = new Drawing.Rectangle(trayX, top, trayWidth, height);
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
        return limit > top ? fixedBand : floating;
    }
}
