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
    InputIndicator? inputIndicator;
    List<Group> groups = [];
    List<Client> clients = [];
    nint foreground;
    string? selected;
    bool scanBusy, infoBusy, disposed, hidden, preview, failSafe;
    long revealUntil;
    long nextScan, nextStatus, nextDiscovery, nextHealth, nextPlacement;
    bool shellEvents;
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
        Main.Options = () => Options(Main.Tiles.FirstOrDefault(t => t.IsMouseOver) as UIElement ?? Main);
        Tray.Options = () => Options(Tray.Tiles.FirstOrDefault(t => t.IsMouseOver) as UIElement ?? Tray);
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
        var now = Uptime.ElapsedMilliseconds;
        nextDiscovery = now + (shell.PinIds.Length == 0 ? 15000 : 60000);
        nextStatus = now + 5000;
        nextScan = now + 1200;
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
        shellEvents = RegisterShellHookWindow(dock.Handle);
        inputIndicator = new InputIndicator(dock.Dispatcher, UpdateInputMode);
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
            if (w == 1 || w == 2) refreshScan = true;
            if ((w == 4 || w == 0x8004) && l != 0 && l != foreground)
            {
                foreground = l; alerts.Remove(l); Mark(false); nextPlacement = 0;
                if (selected == null && Pid(l) != CurrentPid) refreshScan = true;
            }
        }
        if (msg == 0x7e || msg == 0x2e0 || msg == taskbarCreated)
        {
            dock.Dispatcher.InvokeAsync(() =>
            {
                if (disposed) return;
                if (msg == taskbarCreated)
                {
                    ShellInfo.Invalidate();
                    nextDiscovery = nextStatus = 0;
                    inputIndicator?.Refresh();
                }
                MeasureScreen(); Layout(true);
            });
        }
        return 0;
    }
    bool refreshScan;
    BottomBand? shownBand;
    (int Dock, int Tray, BottomBand Band) Placement(nint fg)
    {
        var work = Forms.Screen.PrimaryScreen?.WorkingArea ?? screen;
        var plan = Arrangement.Plan(Math.Floor(screen.Width / dpi), Main.Length, Tray.Length);
        int Left(int x) => screen.Left + (int)Math.Round(x * dpi);
        int dockX = Left(plan.MainX), trayX = Left(plan.TrayX);
        if (preview)
        {
            int bottom = Math.Min(work.Bottom, screen.Bottom - (int)Math.Ceiling(52 * dpi));
            return (dockX, trayX, BottomBand.Fit(bottom, screen.Top, dpi, prefs.Gap));
        }
        var band = BottomBand.Measure(screen, work, dpi, prefs.Gap,
            dockX, (int)Math.Round(Main.Length * dpi), trayX, (int)Math.Round(Tray.Length * dpi), clients, fg);
        return (dockX, trayX, band);
    }
    void Position(nint fg, bool force = false)
    {
        var (x, tx, band) = Placement(fg);
        if (band.Hidden)
        {
            // With system auto-hide there may be no reserved area. Only show
            // on demand while the pointer is at the edge or interacting with us.
            bool atEdge = GetCursorPos(out var pointer) && screen.Contains(pointer) &&
                pointer.Y >= screen.Bottom - (shownBand is { Hidden: false } ?
                    (int)Math.Ceiling((BottomBand.Compact + prefs.Gap + 3) * dpi) : 2);
            if (atEdge || Menus.Open || Mouse.Captured != null)
                band = BottomBand.Fit(screen.Bottom, screen.Top, dpi, prefs.Gap);
        }
        if (!force && shownBand == band) return;
        shownBand = band;
        if (band.Hidden) { dock.Conceal(); status.Conceal(); return; }
        dock.Place(x, band.Top, band.Height, dpi, prefs.Blur);
        status.Place(tx, band.Top, band.Height, dpi, prefs.Blur);
    }
    void Tick()
    {
        if (disposed) return;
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
        long now = Uptime.ElapsedMilliseconds;
        if (fg != foreground || now >= nextPlacement || refreshScan || shownBand is { Hidden: true })
        {
            nextPlacement = now + 240;
            bool full = FullScreen(fg, screen);
            if (full != hidden)
            {
                hidden = full;
                if (full) { Menus.Close(); dock.Conceal(); status.Conceal(); }
                else Layout(true);
            }
            else if (!hidden) Position(fg);
        }
        if (hidden) return;
        if (fg != foreground) { foreground = fg; alerts.Remove(fg); Mark(false); }
        if ((refreshScan || now >= nextScan) && !scanBusy && !Menus.Open && Mouse.Captured == null)
        {
            // New HWNDs sometimes receive their title only after the first event.
            nextScan = now + (refreshScan ? 650 : shellEvents ? 8000 : 1200);
            refreshScan = false;
            RefreshApps();
        }
        if (now >= nextStatus && !infoBusy)
        {
            nextStatus = now + 5000;
            RefreshStatus();
        }
        if (now >= nextHealth)
        {
            nextHealth = now + 1000;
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
            if (Mouse.Captured != null || Menus.Open) { refreshScan = true; return; }
            if (next.SequenceEqual(clients)) return;
            clients = next;
            var nextGroups = Desktop.Build(clients, pins, order.ToArray(), prefs);
            bool changed = !groups.Select(x => x.Key).SequenceEqual(nextGroups.Select(x => x.Key));
            groups = nextGroups;
            alerts.RemoveWhere(h => !IsWindow(h));
            if (changed)
            {
                var live = new HashSet<string>(groups.Select(g => g.Key), StringComparer.OrdinalIgnoreCase);
                foreach (var key in icons.Keys.Where(key => !live.Contains(key)).ToArray()) icons.Remove(key);
                Layout(true);
            }
            else
            {
                foreach (var group in groups)
                    Main.Get(group.Key)?.UpdateTooltip(AppLabel(group));
                Mark(true);
            }
        }
        finally { scanBusy = false; }
    }
    async void RefreshStatus()
    {
        infoBusy = true;
        try
        {
            var previous = shell;
            var now = Uptime.ElapsedMilliseconds;
            bool discover = now >= nextDiscovery;
            if (discover) nextDiscovery = now + (previous.PinIds.Length == 0 ? 15000 : 60000);
            var before = inputName;
            var sample = await Task.Run(() => discover ? ShellInfo.Read() : ShellInfo.Refresh(previous));
            if (disposed) return;
            // Don't let an older tray snapshot undo an input event received
            // while the rest of the shell was being read.
            if (before == inputName && sample.Status.TryGetValue("ime", out var name))
                UpdateInputMode(name);
            inputIndicator?.Refresh();
            if (sample.PinIds.Length > 0)
            {
                if (sample.PinIds != previous.PinIds)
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
        int width = (int)Math.Floor(screen.Width / dpi);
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
        Position(GetForegroundWindow(), true);
        if (previous.Count > 0 && dock.Opened && GetWindowRect(dock.Handle, out var after))
        {
            double x = after.Left / dpi;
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
            inputIndicator?.Refresh();
            Layout(true);
        }
    }
    internal static void Exit() => Application.Current.Shutdown();
    public void Dispose()
    {
        if (disposed) return;
        disposed = true; ticker.Stop();
        updates?.Dispose();
        inputIndicator?.Dispose();
        lease.Dispose();
        Menus.Close();
        if (HotExit) UnregisterHotKey(dock.Handle, 1);
        if (HotShow) UnregisterHotKey(dock.Handle, 2);
        DeregisterShellHookWindow(dock.Handle);
        source?.RemoveHook(Message);
        dock.Close(); status.Close(); quit.Dispose(); show.Dispose();
    }
}
