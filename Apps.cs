using static TideBar.Art;
namespace TideBar;

internal sealed partial class Controller
{
    static string AppLabel(Group group) => group.Windows.Length > 1 ? $"{group.Name} · {group.Windows.Length} 个窗口" : group.Name;
    List<Cell> AppCells(bool small, bool tiny)
    {
        var items = new List<Cell>();
        int size = IconSize;
        if (prefs.Weather && !tiny) items.Add(new("$weather", appWidth + 4,
            shell.Weather.Length > 0 ? shell.Weather : "小组件", () => Weather(shell.Temperature, shell.Weather), () => Special(0x57)));
        items.Add(new("$start", appWidth, "开始", () => Art.Start(size), () => Chord(0x11, 0x1B), () => Special(0x58)));
        if (!tiny) items.Add(new("$search", appWidth, "搜索", () => Glyph("\uE721", size - 1), () => Special(0x53)));
        if (!small) items.Add(new("$view", appWidth, "任务视图", () => TaskView(size), () => Special(9)));
        foreach (var group in groups)
        {
            var key = group.Key;
            var label = AppLabel(group);
            Action? newWindow = BrowserLaunch.For(group) != null ? () => NewBrowserWindow(key) : null;
            items.Add(new(key, appWidth, label, () => Visual(group, size), () => Use(key), () => AppMenu(key),
                newWindow, d => Cycle(key, d), true));
        }
        return items;
    }
    Group? Latest(string key) => groups.FirstOrDefault(g => g.Key == key);
    void NewBrowserWindow(string key)
    {
        if (Latest(key) is not Group group || BrowserLaunch.For(group) is not BrowserLaunch browser) return;
        try
        {
            using var request = Process.Start(new ProcessStartInfo(browser.Executable, browser.Arguments)
            {
                UseShellExecute = false
            });
            refreshScan = true;
        }
        catch (Exception ex)
        {
            AppLog.Write("Browser launch: " + ex.GetType().Name);
            MessageBox.Show("未能打开 " + group.Name + " 的新窗口，请检查浏览器是否仍安装在原位置。",
                "TideBar", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
    FrameworkElement Visual(Group g, int size)
    {
        if (icons.TryGetValue(g.Key, out var icon) && icon != null) return Image(icon, size);
        if (!icons.ContainsKey(g.Key) && getting.Add(g.Key)) LoadIcon(g);
        var initial = g.Name.Length > 0 ? g.Name.Substring(0, 1).ToUpperInvariant() : "·";
        return new Border { Width = size, Height = size, CornerRadius = new(size * .29), Background = Gradient("#328883", "#185055"), Child = Text(initial, size * .6) };
    }
    async void LoadIcon(Group g)
    {
        var result = await Task.Run(() => Icons.Get(g));
        if (disposed) return;
        getting.Remove(g.Key);
        if (Latest(g.Key) == null) return;
        icons[g.Key] = result;
        if (result != null) Main.Get(g.Key)?.SetVisual(Image(result, IconSize));
    }
    void Use(string key)
    {
        if (Latest(key) is not Group g) return;
        if (g.Windows.Length == 0) { g.Launch(); return; }
        if (g.Windows.Length > 1) { AppMenu(key, true); return; }
        var w = g.Windows[0];
        if (!Valid(w)) { refreshScan = true; return; }
        if (GetForegroundWindow() == w.Hwnd && !IsIconic(w.Hwnd)) ShowWindowAsync(w.Hwnd, 6);
        else Activate(w.Hwnd);
        alerts.Remove(w.Hwnd);
    }
    static bool Valid(Client w) => IsWindow(w.Hwnd) && Class(w.Hwnd) == w.ClassName;
    void Cycle(string key, int delta)
    {
        if (Latest(key) is not Group g || g.Windows.Length == 0) return;
        int current = Array.FindIndex(g.Windows, w => w.Hwnd == GetForegroundWindow());
        int index = current < 0 ? 0 : (current + (delta < 0 ? 1 : -1) + g.Windows.Length) % g.Windows.Length;
        if (Valid(g.Windows[index])) Activate(g.Windows[index].Hwnd);
    }
    void AppMenu(string key, bool compact = false)
    {
        if (Latest(key) is Group group) Menus.Show(Anchor(key), AppEntries(group, compact));
    }
    List<Entry> AppEntries(Group g, bool compact)
    {
        var key = g.Key;
        var entries = new List<Entry> { new(g.Name, null, Hint: g.Windows.Length > 0 ? $"{g.Windows.Length} 个窗口" : "已固定", Emphasis: true, Bitmap: icons.GetValueOrDefault(key)) };
        foreach (var window in g.Windows)
        {
            string title = Valid(window) ? Caption(window.Hwnd) : "";
            entries.Add(new(title.Length == 0 ? window.Title : title, () => { if (Valid(window)) Activate(window.Hwnd); },
                IsIconic(window.Hwnd) ? "\uE921" : "\uE8A7", Checked: GetForegroundWindow() == window.Hwnd));
        }
        bool browser = BrowserLaunch.For(g) != null;
        if (!compact || browser) entries.Add(Entry.Line);
        if (g.Windows.Length == 0) entries.Add(new("打开", g.Launch, "\uE8A7"));
        else if (browser) entries.Add(new("新开窗口", () => NewBrowserWindow(key), "\uE710", "中键"));
        if (!compact && !key.StartsWith("frame-") && !key.StartsWith("pid-"))
            entries.Add(new(g.Fixed ? "从 TideBar 取消固定" : "固定到 TideBar", () => PinOrRemove(g), g.Fixed ? "\uE77A" : "\uE718"));
        if (!compact && g.Windows.Length == 1)
        {
            var w = g.Windows[0];
            entries.Add(new("关闭窗口", () => { if (Valid(w)) PostMessage(w.Hwnd, 0x10, 0, 0); }, "\uE8BB"));
        }
        if (!compact)
        {
            entries.Add(Entry.Line);
            entries.Add(new("任务栏设置", () => Options(Anchor(key)), "\uE713"));
            entries.Add(new("退出并恢复系统任务栏", Exit, "\uE711"));
        }
        return entries;
    }
    void PinOrRemove(Group g)
    {
        prefs.Added.RemoveAll(x => x.Id == g.Key); prefs.Removed.RemoveAll(x => x == g.Key);
        if (g.Fixed)
        {
            if (pins.Any(p => p.Id == g.Key)) prefs.Removed.Add(g.Key);
            prefs.Order.Remove(g.Key);
        }
        else if (!pins.Any(p => p.Id == g.Key)) prefs.Added.Add(new(g.Key, g.Path, g.Name, g.Command));
        Reload();
    }
    void Add(IEnumerable<string> files)
    {
        foreach (var file in files.Take(30))
        {
            if (!File.Exists(file) && !Directory.Exists(file)) continue;
            if (!Directory.Exists(file) && Path.GetExtension(file).ToLowerInvariant() is not (".lnk" or ".exe")) continue;
            string path = Desktop.ResolveLink(file);
            string id = Directory.Exists(path) ? "folder:" + path : Desktop.Slug(path);
            if (prefs.Added.Any(x => x.Id == id)) continue;
            prefs.Removed.RemoveAll(x => x == id);
            if (pins.Any(x => x.Id == id)) continue;
            prefs.Added.Add(new(id, path, Path.GetFileNameWithoutExtension(file), file));
        }
        Reload();
    }
    void Reorder(string id, string to)
    {
        var items = groups.Select(g => g.Key).ToList();
        int dst = items.IndexOf(to);
        if (dst < 0 || !items.Remove(id)) return;
        items.Insert(dst, id);
        prefs.Order = items;
        Reload();
    }
    void Reload()
    {
        prefs.Save(); Motion = prefs.Animations;
        groups = Desktop.Build(clients, pins, order.ToArray(), prefs); Layout(true);
    }
    void Options(UIElement target)
    {
        var items = new List<Entry>
        {
            new("TideBar",null,"\uE91B",preview?"预览":"主显示器",Emphasis:true),
            Entry.Line,
            new("小巧",()=>{prefs.Slot=36;Reload();},Hint:"18 / 36",Checked:prefs.Slot==36),
            new("标准",()=>{prefs.Slot=40;Reload();},Hint:"20 / 40",Checked:prefs.Slot==40),
            new("宽松",()=>{prefs.Slot=46;Reload();},Hint:"23 / 46",Checked:prefs.Slot==46),
            Entry.Line,
            new("显示天气",()=>{prefs.Weather=!prefs.Weather;Reload();},Checked:prefs.Weather),
            new("半透明背景",()=>{prefs.Blur=!prefs.Blur;Reload();},Checked:prefs.Blur),
            new("交互动效",()=>{prefs.Animations=!prefs.Animations;Reload();},Checked:prefs.Animations),
            new("底部间距",()=>{prefs.Gap=prefs.Gap switch{8=>12,12=>16,16=>4,_=>8};Reload();},"\uE74A",prefs.Gap.ToString()),
            new("跟随系统排列",()=>{prefs.Order.Clear();Reload();},"\uE8B1"),
            Entry.Line
        };
        if (!preview) items.Add(new("暂时显示系统任务栏", Reveal, "\uE7F4", HotShow ? "Ctrl Alt F9" : "13 秒"));
        items.Add(new(preview ? "关闭预览" : "退出并恢复系统任务栏", Exit, "\uE711", HotExit ? "Ctrl Alt F10" : ""));
        Menus.Show(target, items);
    }
}
