namespace TideBar;

internal static class Program
{
    [STAThread]
    internal static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--guard")
        {
            try { return BarLease.RunGuard(int.Parse(args[1]), args[2]); } catch { return 5; }
        }
        if (Installation.User.Bootstrap(args) is int result) return result;
        return Run(args);
    }

    // Keep the recovery process free of the WPF startup path and its JIT cost.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static int Run(string[] args)
    {
        if (args.Length == 2 && args[0] == "--make-icon") { Brand.Icon(args[1]); return 0; }
        if (args.Length == 2 && args[0] == "--verify-lease")
        {
            var record = args[1];
            using var lease = new BarLease();
            var init = Task.Run(() => ShellInfo.Read()).GetAwaiter().GetResult();
            if (!lease.Start()) return 6;
            try
            {
                Thread.Sleep(240);
                var p = Task.Run(() => ShellInfo.Read(true)).WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
                File.WriteAllLines(record + ".summary", p.Diagnostics);
                File.WriteAllText(record, $"hidden={!IsWindowVisible(ShellBar)} items={p.PinIds.Length} weather={p.Temperature} work={Forms.Screen.PrimaryScreen?.WorkingArea}");
            }
            finally { lease.Dispose(); }
            File.AppendAllText(record, $" restored={IsWindowVisible(ShellBar)}");
            return 0;
        }
        if (args.Length == 2 && args[0] == "--probe")
        {
            var dest = args[1];
            var lines = new List<string>();
            var h = ShellBar;
            GetWindowRect(h, out var b);
            lines.Add($"Explorer={IsExplorerBar(h)} visible={IsWindowVisible(h)} dpi={GetDpiForWindow(h)} rect={b.Left},{b.Top},{b.Width},{b.Height}");
            foreach (var s in Forms.Screen.AllScreens) lines.Add($"primary={s.Primary} {s.Bounds} work={s.WorkingArea}");
            var p = Task.Run(() => ShellInfo.Read(true)).WaitAsync(TimeSpan.FromSeconds(6)).GetAwaiter().GetResult();
            lines.Add("Weather: " + p.Temperature);
            var groups = Desktop.Build(Desktop.Scan(), Desktop.Pinned(p.PinIds), p.PinIds, new());
            lines.AddRange(groups.Select(g => $"{g.Name} pin={g.Fixed} wins={g.Windows.Length} icon={Icons.Get(g)?.PixelWidth}"));
            lines.Add(string.Join(",", p.Status.Keys));
            File.WriteAllLines(dest, lines);
            return 0;
        }
        if (args.Length == 1 && args[0] is "--exit" or "--restore" or "--reveal")
        {
            string name = args[0] == "--reveal" ? BarLease.ToggleEvent : BarLease.QuitEvent;
            if (EventWaitHandle.TryOpenExisting(name, out var evt))
            {
                using (evt) evt.Set();
                return 0;
            }
            if (args[0] == "--restore") return BarLease.Restore() ? 0 : 4;
            return 0;
        }
        FloatingWindow.Inspect = args.Contains("--inspect");
        bool check = args.Length == 2 && args[0] == "--check";
        using var mutex = new Mutex(true, BarLease.Id, out bool first);
        if (!first && !check)
        {
            MessageBox.Show("TideBar 正在运行。右键单击状态区可调整外观或退出。\nCtrl + Alt + F10 可恢复系统任务栏。", "TideBar");
            return 0;
        }
        bool bench = args.Length >= 2 && args[0] == "--benchmark";
        if (!args.Contains("--gpu")) RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Controller? bar = null;
        app.DispatcherUnhandledException += (_, e) =>
        {
            e.Handled = true; AppLog.Write(e.Exception.ToString()); app.Shutdown(2);
        };
        app.SessionEnding += (_, _) => bar?.Dispose();
        app.Startup += async (_, _) =>
        {
            try
            {
                bar = new Controller(check || bench || args.Contains("--preview"), check || bench ? new Preferences() : null);
                await bar.Prepare();
                if (check) { bar.RenderCheck(args[1]); app.Shutdown(); return; }
                bar.Start();
                Installation.User.Acknowledge(args);
                if (bench) { await bar.Benchmark(args[1]); app.Shutdown(); }
            }
            catch (Exception e) { AppLog.Write(e.ToString()); app.Shutdown(3); }
        };
        app.Exit += (_, _) => bar?.Dispose();
        try { return app.Run(); }
        finally { bar?.Dispose(); }
    }
}
