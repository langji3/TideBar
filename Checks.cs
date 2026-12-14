namespace TideBar;

internal sealed partial class Controller
{
    internal async Task Benchmark(string output)
    {
        if (!preview) return;
        await Task.Delay(400);
        var frames = new List<double>();
        var clock = Stopwatch.StartNew();
        double last = -1;
        TimeSpan sample = TimeSpan.MinValue;
        var proc = Process.GetCurrentProcess();
        var cpu = proc.TotalProcessorTime;
        void Capture(object? sender, EventArgs args)
        {
            if (args is not RenderingEventArgs render || render.RenderingTime == sample) return;
            sample = render.RenderingTime;
            var now = clock.Elapsed.TotalMilliseconds;
            if (last >= 0) frames.Add(now - last);
            last = now;
        }
        var tiles = Main.Tiles.ToArray();
        CompositionTarget.Rendering += Capture;
        try
        {
            for (int i = 0; i < 24; i++)
            {
                var target = tiles[i % tiles.Length];
                Main.Select(target.Model.Id);
                await Task.Delay(104);
            }
        }
        finally { CompositionTarget.Rendering -= Capture; }
        var elapsed = clock.Elapsed.TotalSeconds;
        proc.Refresh();
        if (frames.Count < 2) throw new InvalidOperationException("No presentation ticks");
        frames.Sort();
        File.WriteAllText(output, $"ticks={frames.Count} mean={frames.Average():0.0}ms median={frames[frames.Count / 2]:0.0}ms p95={frames[(int)(frames.Count * .95)]:0.0}ms frames>32ms={frames.Count(f => f > 32)} cpu={(proc.TotalProcessorTime - cpu).TotalSeconds / elapsed:0.00}core private={proc.PrivateMemorySize64 / 1048576}MiB");
    }
    internal void RenderCheck(string dir)
    {
        Directory.CreateDirectory(dir);
        Art.Motion = false;
        Layout(false);
        var active = groups.FirstOrDefault(g => g.Windows.Length > 0);
        Main.Select(active?.Key, false);
        if (active != null) Main.Get(active.Key)?.Mark(true, true, false, false);
        var last = groups.LastOrDefault();
        if (last != null && Main.Get(last.Key) is Tile t) { Main.Hover(t); t.Mark(true, false, true, false); }
        if (Tray.Get("$tray") is Tile arrow) Tray.Hover(arrow);
        Main.Surface(prefs.Blur); Tray.Surface(prefs.Blur);
        Write(Main, "dock"); Write(Tray, "tray");
        void Write(Strip view, string name)
        {
            var size = new Size(view.Width, view.Height);
            view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout();
            var b = new RenderTargetBitmap(view.Length * 2, (int)(size.Height * 2), 192, 192, PixelFormats.Pbgra32);
            b.Render(view);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(b));
            using var file = File.Create(Path.Combine(dir, name + ".png"));
            png.Save(file);
        }
        var lines = new List<string>();
        CheckMenuActions(lines);
        CheckInputIndicator(lines);
        CheckUpdates(lines);
        CheckCorners(Main, dir, "dock", lines);
        CheckCorners(Tray, dir, "tray", lines);
        CheckWorkArea(lines);
        string config = Path.Combine(dir, "test-" + Guid.NewGuid().ToString("N") + ".json");
        var test = new Preferences { Added = [new Pin("sample", "a", "测试", "shell:AppsFolder\\sample")], Order = ["sample", "b"], Slot = 46, Weather = false };
        test.Save(config); test.Gap = 8; test.Save(config);
        var restored = Preferences.Load(config);
        if (restored.Weather || restored.Slot != 46 || restored.Gap != 8 || restored.Added.Single().Name != "测试")
            throw new InvalidOperationException("Settings round trip");
        File.WriteAllText(config, "{\"Added\":[],\"Order\":[],\"Removed\":[],\"Gap\":8,\"Slot\":40}");
        if (Preferences.Load(config).Gap != 4) throw new InvalidOperationException("Old gap migration");
        File.Delete(config);
        var combined = Desktop.Build([new(1, "b.exe", "", "first", "cls"), new(2, "b.exe", "", "second", "cls")],
            [new Pin("b", "b.exe", "B", "b.exe")], [], restored);
        if (combined.Count != 2 || combined[1].Windows.Length != 2 || combined[0].Key != "sample") throw new InvalidOperationException("Grouping");
        lines.Add("OK: settings save, update, restore, pinned items, multiple windows, ordering.");
        foreach (int slot in new[] { 36, 40, 46 })
        {
            appWidth = slot;
            foreach (int w in new[] { 640, 800, 960, 1024, 1152, 1280, 1366, 1440, 1536, 1560, 1600, 1920, 2560 })
            {
                bool small = w < 1290, tiny = w < 1000;
                int tray = StatusCells(small, tiny).Sum(t => t.Width) + 14;
                var cells = AppCells(small, tiny);
                foreach (int count in new[] { cells.Count, 55 })
                {
                    var list = cells.ToList();
                    while (list.Count < count) list.Add(new("test" + list.Count, slot, "", () => new Grid(), () => { }));
                    var fit = Fit(list, w - tray - 28);
                    var length = fit.Sum(x => x.Width) + 12;
                    var a = Arrangement.Plan(w, length, tray);
                    if (a.MainX < 8 || a.MainX + length + 12 > a.TrayX || a.TrayX + tray > w - 8) throw new InvalidOperationException("Layout conflict");
                    if (fit.Count < list.Count && !fit.Any(t => t.Id == "$more")) throw new InvalidOperationException("Missing overflow");
                    lines.Add($"slot {slot} width {w}, available items {count}, x={a.MainX}, width={length}, tray={a.TrayX}, overflow={fit.Any(t => t.Id == "$more")}");
                }
            }
        }
        foreach (var strip in new[] { Main, Tray })
        {
            foreach (var tile in strip.Tiles)
                if (tile.ActualHeight != BottomBand.Compact) throw new InvalidOperationException("Wrong click area");
        }
        lines.Add($"groups {groups.Count}, pins {pins.Count}, icons {icons.Values.Count(i => i != null)}, tray roles {string.Join(",", shell.Status.Keys)}");
        File.WriteAllLines(Path.Combine(dir, "checks.txt"), lines);
    }

    static void CheckUpdates(List<string> lines)
    {
        // Local fixture only. Diagnostics must never contact GitHub or install.
        const string json = """
            {"tag_name":"v1.0.10","draft":false,"prerelease":false,"assets":[
                {"name":"TideBar.exe","state":"uploaded","size":123456,
                 "browser_download_url":"https://github.com/langji3/TideBar/releases/download/v1.0.10/TideBar.exe",
                 "digest":"sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"}]}
            """;
        Updates.Offer? Read(string text, int build) =>
            Updates.Parse(System.Text.Encoding.UTF8.GetBytes(text), new Version(1, 0, build, 0));
        if (Read(json, 9)?.Size != 123456 || Read(json, 10) != null || Read(json, 11) != null)
            throw new InvalidOperationException("Update version ordering");
        foreach (var bad in new[] {
            json.Replace("false", "true"), json.Replace("v1.0.10", "v1.0.10-beta"),
            json.Replace("sha256:", ""), json.Replace("github.com", "example.org"),
            json.Replace("123456", "99999999"), json.Replace("TideBar.exe", "Other.exe")
        })
        {
            try { Read(bad, 9); }
            catch (InvalidDataException) { continue; }
            throw new InvalidOperationException("Invalid release accepted");
        }
        lines.Add("OK: manual update metadata, numeric ordering, release, source, size and hash restrictions.");
    }

    static void CheckInputIndicator(List<string> lines)
    {
        foreach (var (name, expected) in new[]
        {
            ("任务栏输入指示 中文模式", "中"),
            ("任务栏输入指示 英语模式\n单击右键以查看更多选项", "英"),
            ("任务栏输入指示 英文模式", "英"),
            ("任务栏输入指示 英语(美国)", "EN"),
            ("Input indicator Chinese mode", "中"),
            ("Input indicator English mode", "英")
        })
            if (InputLabel(name, 0) != expected)
                throw new InvalidOperationException("Incorrect input mode label");
        lines.Add("OK: Chinese and English IME indicators and English keyboard layout.");
    }
    void CheckMenuActions(List<string> lines)
    {
        string[] browsers = ["chrome", "msedge", "firefox", "brave", "vivaldi", "chromium"];
        var saved = groups;
        try
        {
            foreach (string app in browsers.Concat(new[] { "ChatGPT", "notepad", "explorer", "chrome-helper", "WindowsTerminal" }))
            {
                bool browser = browsers.Contains(app);
                string path = Path.Combine(Environment.SystemDirectory, app + ".exe");
                var window = new Client(0, path, "", "Sample", "sample");
                foreach (int count in new[] { 0, 1, 2 })
                {
                    var g = new Group(app, app, path, path, Enumerable.Repeat(window, count).ToArray(), true);
                    groups = [g];
                    var cell = AppCells(false, false).Single(c => c.Id == app);
                    if ((cell.Middle != null) != browser)
                        throw new InvalidOperationException("Invalid middle click for " + app);
                    foreach (bool compact in new[] { false, true })
                    {
                        var entries = AppEntries(g, compact);
                        if (entries.Any(e => e.Name.StartsWith("退出") || e.Name.StartsWith("卸载")) ||
                            entries.Count(e => e.Name == "TideBar 设置") != (compact ? 0 : 1))
                            throw new InvalidOperationException("Management controls leaked into the application menu");
                        if (entries.Any(x => x.Name == "新开窗口") != (count > 0 && browser)
                            || entries.Any(x => x.Name == "打开") != (count == 0)
                            || entries.Last().Name == "-")
                            throw new InvalidOperationException("Invalid menu for " + app);
                    }
                }
            }
            lines.Add("OK: browser menu and middle-click policies, 11 executables, 0/1/2 windows.");
        }
        finally { groups = saved; }
    }
    void CheckWorkArea(List<string> lines)
    {
        var monitor = new Drawing.Rectangle(0, 0, 3120, 2080);
        var workspace = new Drawing.Rectangle(0, 0, 3120, 1984);
        var expected = new BottomBand(1992, 40);
        var dockBox = new Drawing.Rectangle(904, 1992, 1312, 80);
        var statusBox = new Drawing.Rectangle(2398, 1992, 706, 80);
        int regressionCases = 0;
        foreach (var window in new[] { workspace, new Drawing.Rectangle(0, 0, 1560, 1984),
            new Drawing.Rectangle(1560, 0, 1560, 1984), Drawing.Rectangle.Empty })
        {
            if (BottomBand.Touches(window, dockBox) || BottomBand.Touches(window, statusBox))
                throw new InvalidOperationException("Application overlaps a fixed panel");
            if (BottomBand.Measure(monitor, workspace, 2, 4, 904, 1312, 2398, 706, clients, 0) != expected)
                throw new InvalidOperationException("Position depends on active windows");
            regressionCases++;
        }
        if (BottomBand.Limit(monitor, dockBox, statusBox, 2080, 1992) <= 1992 ||
            BottomBand.Limit(workspace, dockBox, statusBox, 2080, 1992) != 1992)
            throw new InvalidOperationException("Unexpected auto-hide boundary");
        foreach (var scale in new[] { 1.0, 1.25, 1.5, 1.75, 2.0, 2.25, 2.5, 3.0 })
            foreach (var gap in new[] { 2, 4, 6, 8 })
                for (int space = 0; space <= 200; space++)
                {
                    var band = BottomBand.Fit(2081, 2081 - space, scale, gap);
                    int size = (int)Math.Round(band.Height * scale);
                    if (band.Top < 2081 - space || band.Top + size > 2081 ||
                        band.Hidden != (space < Math.Round(40 * scale)) ||
                        (!band.Hidden && (band.Height != 40 || 2081 - band.Top - size != Math.Min(space - size, Math.Round(scale * gap)))))
                        throw new InvalidOperationException("Overlapping work area");
                    regressionCases++;
                }
        lines.Add($"OK: {regressionCases} bottom edge checks including inactive and snapped windows.");
        var work = Forms.Screen.PrimaryScreen?.WorkingArea ?? screen;
        var plan = Arrangement.Plan(Math.Floor(screen.Width / dpi), Main.Length, Tray.Length);
        int Px(int dip) => (int)Math.Round(dip * dpi);
        var actual = BottomBand.Measure(screen, work, dpi, prefs.Gap, screen.Left + Px(plan.MainX),
            Px(Main.Length), screen.Left + Px(plan.TrayX), Px(Tray.Length), clients, GetForegroundWindow());
        lines.Add($"Live geometry: working bottom={work.Bottom}, top={actual.Top}, height={Px(actual.Height)}, physical gap={screen.Bottom - actual.Top - Px(actual.Height)}");
    }

    // A rounded WPF background is not enough: hover and drag visuals may extend past it.
    static void CheckCorners(Strip view, string dir, string name, List<string> lines)
    {
        int original = view.Length;
        foreach (var width in new[] { original, original + 43 })
            foreach (bool glass in new[] { true, false })
                foreach (double scale in new[] { 1.0, 1.25, 1.5, 1.75, 2.0, 2.5 })
                {
                    view.Width = width;
                    view.Surface(glass);
                    var size = new Size(width, view.Height);
                    view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout();
                    var px = (int)Math.Ceiling(width * scale);
                    var py = (int)(view.Height * scale);
                    var target = new RenderTargetBitmap(px, py, scale * 96, scale * 96, PixelFormats.Pbgra32);
                    target.Render(view);
                    var pixels = new byte[px * py * 4];
                    target.CopyPixels(pixels, px * 4, 0);
                    int Alpha(int x, int y) => pixels[(y * px + x) * 4 + 3];
                    double r = Strip.Radius * scale;
                    int checkedPixels = 0;
                    for (int y = 0; y < py; y++)
                        for (int x = 0; x < px; x++)
                        {
                            var dx = r - Math.Min(x + .5, width * scale - x - .5);
                            var dy = r - Math.Min(y + .5, py - y - .5);
                            if (dx < 0 || dy < 0 || dx * dx + dy * dy <= (r + 1.5) * (r + 1.5)) continue;
                            if (Alpha(x, y) != 0) throw new InvalidOperationException($"Corner leak: {name} at {scale}x ({x},{y})");
                            checkedPixels++;
                        }
                    if (checkedPixels == 0 || Alpha(px / 2, 5) < 150) throw new InvalidOperationException("Missing surface");
                    lines.Add($"OK: {name} width={width} glass={glass} scale={scale} outside={checkedPixels}");
                    if (width == original && scale == 2 && glass)
                    {
                        var visual = new DrawingVisual();
                        using (var dc = visual.RenderOpen())
                        {
                            dc.DrawRectangle(Art.Gradient("#78F6C7", "#FFD373", 0), null, new Rect(0, 0, px + 48, py + 48));
                            dc.DrawImage(target, new Rect(24, 24, px, py));
                        }
                        var result = new RenderTargetBitmap(px + 48, py + 48, 96, 96, PixelFormats.Pbgra32);
                        result.Render(visual);
                        using var output = File.Create(Path.Combine(dir, name + "-contrast.png"));
                        var png = new PngBitmapEncoder();
                        png.Frames.Add(BitmapFrame.Create(result)); png.Save(output);
                    }
                }
        view.Width = original;
    }
}
