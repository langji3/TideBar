using static TideBar.Art;

namespace TideBar;

internal sealed partial class Controller : IDisposable
{
    readonly FloatingWindow dock = new(false), status = new(true);
    Strip Main => dock.Panel;
    Strip Tray => status.Panel;
    readonly Preferences prefs;
    readonly DispatcherTimer ticker = new() { Interval = TimeSpan.FromMilliseconds(125) };
    readonly Dictionary<string, BitmapSource?> icons = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> getting = new();
    readonly HashSet<nint> alerts = new();
    readonly List<string> order = [];
    readonly List<Pin> pins = [];
    readonly EventWaitHandle quit = new(false, EventResetMode.AutoReset, BarLease.QuitEvent);
    readonly EventWaitHandle show = new(false, EventResetMode.AutoReset, BarLease.ToggleEvent);
    readonly BarLease lease = new();
    readonly int shellMessage = RegisterWindowMessage("SHELLHOOK");
    readonly int taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    HwndSource? source;
    ShellInfo.Probe shell = ShellInfo.Probe.Empty;
    List<Group> groups = [];
    List<Client> clients = [];
    nint foreground;
    string? selected;
    bool scanBusy, infoBusy, disposed, hidden, preview, failSafe;
    long revealUntil;
    int ticks;
    double dpi = 1;
    Drawing.Rectangle screen;
    int appWidth = 40;
    int IconSize => appWidth >= 44 ? 23 : appWidth <= 36 ? 18 : 20;
    string traySignature = "";
    internal bool HotExit, HotShow;
    internal Controller(bool preview, Preferences? settings = null)
    {
        this.preview = preview;
        prefs = settings ?? Preferences.Load();
        Motion = prefs.Animations;
        Main.Options = () => Options(Main);
        Tray.Options = () => Options(Tray);
        Main.Move = Reorder;
        dock.AllowDrop = true;
        dock.DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None; e.Handled = true; };
        dock.Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files) Add(files);
        };
        ticker.Tick += (_, _) => Tick();
    }
    internal async Task Prepare()
    {
        var task = Task.Run(() => ShellInfo.Read());
        try { shell = await task.WaitAsync(TimeSpan.FromSeconds(3)); }
        catch { AppLog.Write("Explorer details unavailable, using local shortcuts"); }
        if (disposed) return;
        order.AddRange(shell.PinIds);
        pins.AddRange(Desktop.Pinned(shell.PinIds));
        clients = Desktop.Scan();
        groups = Desktop.Build(clients, pins, order.ToArray(), prefs);
        var snapshot = groups.ToArray();
        var images = Task.Run(() => snapshot.Select(g => (g.Key, Image: Icons.Get(g))).ToArray());
        await Task.WhenAny(images, Task.Delay(2100));
        if (disposed) return;
        if (images.Status == TaskStatus.RanToCompletion)
            foreach (var t in images.Result) icons[t.Key] = t.Image;
        MeasureScreen();
        Layout(false);
    }
    void MeasureScreen()
    {
        screen = Forms.Screen.PrimaryScreen?.Bounds ?? new Drawing.Rectangle(0, 0, 1920, 1080);
        dpi = Math.Max(1, GetDpiForWindow(ShellBar) / 96d);
        if (ShellBar == 0) dpi = Math.Max(1, GetDpiForWindow(dock.Handle) / 96d);
    }
    internal void Start()
    {
        if (disposed) return;
        source = HwndSource.FromHwnd(dock.Handle);
        source?.AddHook(Message);
        HotExit = RegisterHotKey(dock.Handle, 1, 0x4003, 0x79);
        HotShow = RegisterHotKey(dock.Handle, 2, 0x4003, 0x78);
        RegisterShellHookWindow(dock.Handle);
        if (!preview && !lease.Start())
        {
            preview = true;
            AppLog.Write("Shell unavailable or already hidden. Preview only.");
        }
        foreground = GetForegroundWindow();
        Layout(true);
        ticker.Start();
        dock.Dispatcher.InvokeAsync(Report, DispatcherPriority.ApplicationIdle);
        AppLog.Write($"mode={(preview ? "preview" : "live")} groups={groups.Count} pins={pins.Count} status={shell.Status.Count} size={Main.Length}+{Tray.Length} dpi={dpi} exitKey={HotExit} revealKey={HotShow}");
    }
    void Report()
    {
        if (disposed) return;
        foreach (var view in new[] { dock, status })
        {
            if (GetWindowRect(view.Handle, out var b)) AppLog.Write($"{view.Title} visible={IsWindowVisible(view.Handle)} x={b.Left} y={b.Top} w={b.Width} h={b.Height} display={view.Panel.ActualWidth} x {view.Panel.ActualHeight}");
        }
    }
    nint Message(nint h, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == 0x312)
        {
            if (w == 1) dock.Dispatcher.InvokeAsync(Exit);
            else if (w == 2) dock.Dispatcher.InvokeAsync(Reveal);
            handled = true;
        }
        if (msg == shellMessage)
        {
            if (w == 0x8006 && l != 0) { alerts.Add(l); Mark(true); }
            if (w == 2) alerts.Remove(l);
            if (w == 1 || w == 2 || w == 4 || w == 0x8004) refreshScan = true;
            if ((w == 4 || w == 0x8004) && l != 0 && l != foreground)
            {
                foreground = l; alerts.Remove(l); Mark(false);
            }
        }
        if (msg == 0x7e || msg == 0x2e0 || msg == taskbarCreated)
        {
            dock.Dispatcher.InvokeAsync(() =>
            {
                if (disposed) return;
                if (msg == taskbarCreated) ShellInfo.Invalidate();
                MeasureScreen(); Layout(true);
            });
        }
        return 0;
    }
    bool refreshScan;
    int shownGap = -1;
    int CurrentGap()
    {
        var work = Forms.Screen.PrimaryScreen?.WorkingArea ?? screen;
        int reserved = (int)Math.Floor((screen.Bottom - work.Bottom) / dpi);
        if (preview) return prefs.Gap + Math.Max(52, reserved);
        var h = GetForegroundWindow();
        if (Menus.Open || Mouse.Captured != null || Main.IsMouseOver || Tray.IsMouseOver)
            return shownGap >= 0 ? shownGap : prefs.Gap;
        bool maximized = IsZoomed(h) && GetWindowRect(h, out var box) &&
            box.Left <= screen.Left && box.Right >= screen.Right && box.Bottom >= work.Bottom;
        return Arrangement.Clearance(prefs.Gap, reserved, maximized);
    }
    void Tick()
    {
        if (disposed) return;
        ticks++;
        if (quit.WaitOne(0)) { Exit(); return; }
        if (show.WaitOne(0)) Reveal();
        if (!preview && !lease.Tick())
        {
            if (!failSafe) { failSafe = true; AppLog.Write("Shell or guard changed, restoring original taskbar."); Exit(); }
            return;
        }
        if (revealUntil != 0)
        {
            if (Uptime.ElapsedMilliseconds < revealUntil) return;
            GetCursorPos(out var pt);
            if (GetWindowRect(ShellBar, out var r) && r.Contains(pt.X, pt.Y)) return;
            if (Class(GetForegroundWindow()) is "NotifyIconOverflowWindow" or "TopLevelWindowForOverflowXamlIsland") return;
            Reveal(); return;
        }
        var fg = GetForegroundWindow();
        bool full = FullScreen(fg, screen);
        if (full != hidden)
        {
            hidden = full;
            if (full) { Menus.Close(); dock.Conceal(); status.Conceal(); }
            else Layout(true);
        }
        if (hidden) return;
        if (shownGap != CurrentGap()) Layout(true);
        if (fg != foreground) { foreground = fg; alerts.Remove(fg); Mark(false); }
        if ((refreshScan || ticks % 9 == 0) && !scanBusy) { refreshScan = false; RefreshApps(); }
        if (ticks % 40 == 0 && !infoBusy) RefreshStatus();
        if (ticks % 8 == 0)
        {
            dock.EnsureShown(); status.EnsureShown();
            CheckStatus();
        }
    }
    async void RefreshApps()
    {
        scanBusy = true;
        try
        {
            var next = await Task.Run(Desktop.Scan);
            if (disposed) return;
            if (Mouse.Captured != null || Menus.Open) return;
            if (next.Count == clients.Count && next.ToHashSet().SetEquals(clients)) return;
            clients = next;
            var nextGroups = Desktop.Build(clients, pins, order.ToArray(), prefs);
            bool changed = !groups.Select(x => x.Key).SequenceEqual(nextGroups.Select(x => x.Key));
            groups = nextGroups;
            alerts.RemoveWhere(h => !IsWindow(h));
            if (changed) Layout(true); else Mark(true);
        }
        finally { scanBusy = false; }
    }
    async void RefreshStatus()
    {
        infoBusy = true;
        try
        {
            var sample = await Task.Run(() => ShellInfo.Read());
            if (disposed) return;
            if (sample.PinIds.Length > 0)
            {
                foreach (var item in sample.PinIds) if (!order.Contains(item)) order.Add(item);
                shell = sample;
            }
            CheckStatus();
        }
        catch { AppLog.Write("Status unavailable"); }
        finally { infoBusy = false; }
    }
    void Mark(bool force)
    {
        string? key = groups.FirstOrDefault(g => g.Has(foreground))?.Key;
        if (key == null && Pid(foreground) == CurrentPid && Menus.Open) return;
        if (!force && selected == key) return;
        selected = key;
        Main.Select(key);
        foreach (var g in groups)
            Main.Get(g.Key)?.Mark(g.Windows.Length > 0, g.Key == key, g.Windows.Any(w => alerts.Contains(w.Hwnd)), g.Windows.Length > 1);
    }
    internal void Layout(bool display)
    {
        if (disposed) return;
        appWidth = prefs.Slot;
        int width = (int)Math.Floor(screen.Width / dpi), height = (int)Math.Floor(screen.Height / dpi);
        bool small = width < 1290, tiny = width < 1000;
        var trayItems = StatusCells(small, tiny);
        Tray.Populate(trayItems);
        var all = AppCells(small, tiny);
        int capacity = width - Tray.Length - 28;
        var visible = Fit(all, capacity);
        var previous = new Dictionary<string, double>();
        if (display && dock.Opened && GetWindowRect(dock.Handle, out var before))
        {
            double x = before.Left / dpi;
            foreach (var t in Main.Tiles) { previous[t.Model.Id] = x + t.Width / 2; x += t.Width; }
        }
        Main.Populate(visible);
        traySignature = Signature();
        Mark(true);
        if (!display || hidden || revealUntil != 0) return;
        int gap = shownGap = CurrentGap();
        var plan = Arrangement.Plan(width, height, gap, Main.Length, Tray.Length);
        int y = screen.Top + (int)Math.Round(plan.Y * dpi);
        dock.Place(screen.Left + (int)Math.Round(plan.MainX * dpi), y, dpi, prefs.Blur);
        status.Place(screen.Left + (int)Math.Round(plan.TrayX * dpi), y, dpi, prefs.Blur);
        if (previous.Count > 0)
        {
            double x = screen.Left / dpi + plan.MainX;
            foreach (var t in Main.Tiles)
            {
                bool known = previous.TryGetValue(t.Model.Id, out double center);
                t.Settle(center - x - t.Width / 2, !known);
                x += t.Width;
            }
        }
    }
    List<Cell> Fit(List<Cell> cells, int capacity)
    {
        if (cells.Sum(t => t.Width) + 12 <= capacity) return cells;
        var shown = new List<Cell>();
        var extra = new List<Cell>();
        int used = 12 + 36;
        foreach (var c in cells)
        {
            if (used + c.Width <= capacity) { shown.Add(c); used += c.Width; }
            else extra.Add(c);
        }
        shown.Add(new("$more", 36, "更多应用", () => Glyph("\uE712"), () => Menus.Show(Anchor("$more"), extra.Select(c =>
            new Entry(c.Tooltip, c.Primary, Bitmap: icons.GetValueOrDefault(c.Id))))));
        return shown;
    }
    UIElement Anchor(string id) => Main.Get(id) as UIElement ?? Main;
    void CheckStatus()
    {
        if (traySignature == Signature() || Menus.Open || Mouse.Captured != null) return;
        Layout(true);
    }
    void Reveal()
    {
        if (preview || disposed) { if (preview) Exit(); return; }
        if (revealUntil == 0)
        {
            Menus.Close(); dock.Conceal(); status.Conceal(); lease.Pause();
            revealUntil = Uptime.ElapsedMilliseconds + 13000;
        }
        else
        {
            revealUntil = 0;
            if (!lease.Start()) { Exit(); return; }
            Layout(true);
        }
    }
    internal static void Exit() => Application.Current.Shutdown();
    public void Dispose()
    {
        if (disposed) return;
        disposed = true; ticker.Stop();
        lease.Dispose();
        Menus.Close();
        if (HotExit) UnregisterHotKey(dock.Handle, 1);
        if (HotShow) UnregisterHotKey(dock.Handle, 2);
        DeregisterShellHookWindow(dock.Handle);
        source?.RemoveHook(Message);
        dock.Close(); status.Close(); quit.Dispose(); show.Dispose();
    }
}
