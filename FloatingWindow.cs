namespace TideBar;

internal sealed class FloatingWindow : Window
{
    internal nint Handle { get; private set; }
    internal Strip Panel { get; }
    internal bool Opened { get; private set; }
    internal static bool Inspect;
    (int x, int y, int w, int h, bool glass) placement;
    internal FloatingWindow(bool tray)
    {
        Title = tray ? "TideBar · 状态" : "TideBar · 应用";
        ShowInTaskbar = Inspect; ShowActivated = false; Focusable = false;
        Topmost = true; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = 0; Top = 0; Width = 32; Height = 48; AllowsTransparency = true; Background = Brushes.Transparent;
        Content = Panel = new Strip(tray);
        Handle = new WindowInteropHelper(this).EnsureHandle();
        if (!Inspect) SetStyle(Handle, -20, Style(Handle, -20) | 0x08000080);
        HwndSource.FromHwnd(Handle)?.AddHook((nint h, int msg, nint wp, nint lp, ref bool done) =>
        {
            if (msg == 0x21) { done = true; return (nint)3; } // MA_NOACTIVATE
            return IntPtr.Zero;
        });
    }
    internal void Place(int x, int y, double scale, bool glass)
    {
        var w = (int)Math.Round(Panel.Length * scale); var h = (int)Math.Round(48 * scale);
        glass = glass && !SystemParameters.HighContrast && !SystemParameters.IsRemoteSession;
        if (placement == (x, y, w, h, glass) && Opened && GetWindowRect(Handle, out var rect)
            && rect.Left == x && rect.Top == y && rect.Width == w && rect.Height == h) return;
        Width = Panel.Length; Height = 48; Left = x / scale; Top = y / scale;
        // Keep every pixel in the same per-pixel alpha layer. A compositor accent
        // on the HWND can tint even fully transparent pixels outside WPF's clip.
        if (!Opened || placement.glass != glass) Panel.Surface(glass);
        if (!Opened) { Show(); Opened = true; }
        SetWindowPos(Handle, -1, x, y, w, h, 0x10 | 0x40);
        placement = (x, y, w, h, glass);
    }
    internal void Conceal()
    {
        if (!Opened) return;
        Hide(); Opened = false;
    }
    internal void EnsureShown()
    {
        if (!Opened) return;
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        if (!IsWindowVisible(Handle)) ShowWindowAsync(Handle, 4);
    }
}

internal record Arrangement(int MainX, int TrayX, int Y)
{
    internal static int Clearance(int gap, int reserved, bool maximized) =>
        maximized ? Math.Min(gap, Math.Max(0, reserved - 48)) : gap;
    // Compute in device-independent pixels. Keep centered while possible, then use left hand slack.
    internal static Arrangement Plan(double width, int height, int gap, int mainWidth, int trayWidth)
    {
        int edge = 8, space = 12;
        int right = (int)Math.Floor(width) - edge - trayWidth;
        int x = (int)Math.Round((width - mainWidth) / 2);
        return new(Math.Max(edge, Math.Min(x, right - space - mainWidth)), right, height - 48 - gap);
    }
}
