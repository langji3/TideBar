using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace TideBar;

// Optional accessibility data only. No screen scraping, network lookup or dependence on a taskbar mod.
internal static class ShellInfo
{
    internal sealed record Probe(string Temperature, string Weather, string[] PinIds, string[] Diagnostics)
    {
        public Dictionary<string, string> Status { get; init; } = new();
        public static Probe Empty => new("", "", [], []);
    }
    static AutomationElement? frame;
    static AutomationElement? widgets;
    static readonly Dictionary<string, AutomationElement> tray = new();
    static readonly object sync = new();
    static string Role(string id, string cls, string name)
    {
        if (id == "NotifyItemIcon") return name.Contains("更新") || name.Contains("update", StringComparison.OrdinalIgnoreCase) ? "update" : "external";
        if (cls == "SystemTray.ShowDesktopButton") return "desktop";
        if (name.Contains("隐藏") || name.Contains("hidden", StringComparison.OrdinalIgnoreCase)) return "overflow";
        if (name.Contains("输入") || name.Contains("input", StringComparison.OrdinalIgnoreCase)) return "ime";
        if (name.Contains("电源") || name.Contains("电池") || name.Contains("battery", StringComparison.OrdinalIgnoreCase)) return "battery";
        if (name.Contains("音量") || name.Contains("volume", StringComparison.OrdinalIgnoreCase)) return "volume";
        if (name.Contains("网络") || name.Contains("network", StringComparison.OrdinalIgnoreCase)) return "network";
        if (name.Contains("通知") || name.Contains("notification", StringComparison.OrdinalIgnoreCase)) return "bell";
        if (name.Contains("时钟") || name.Contains("clock", StringComparison.OrdinalIgnoreCase)) return "clock";
        return "";
    }
    internal static AutomationElement? Indicator()
    {
        lock (sync) return tray.TryGetValue("ime", out var element) ? element : null;
    }
    // Shell_TrayWnd can expose zero descendants after we hide it. Its XAML
    // bridge still contains the tray, which is a sibling of TaskbarFrame.
    static AutomationElement? Bridge(nint bar)
    {
        var host = FindWindowEx(bar, 0, "Windows.UI.Composition.DesktopWindowContentBridge", null);
        return host != 0 && Pid(host) == Pid(bar) ? AutomationElement.FromHandle(host) : null;
    }
    internal static AutomationElement? FindIndicator()
    {
        var bar = ShellBar;
        if (bar == 0) return null;
        var root = Bridge(bar) ?? AutomationElement.FromHandle(bar);
        var buttons = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "SystemTrayIcon"));
        foreach (AutomationElement button in buttons)
        {
            var info = button.Current;
            if (!info.ClassName.StartsWith("SystemTray.") || Role("SystemTrayIcon", info.ClassName, info.Name) != "ime") continue;
            lock (sync) tray["ime"] = button;
            return button;
        }
        return null;
    }
    internal static void ForgetIndicator(AutomationElement element)
    {
        lock (sync)
            if (tray.TryGetValue("ime", out var current) && ReferenceEquals(element, current)) tray.Remove("ime");
    }
    internal static bool Invoke(string role)
    {
        AutomationElement? element;
        lock (sync) tray.TryGetValue(role, out element);
        try
        {
            if (element != null && element.TryGetCurrentPattern(InvokePattern.Pattern, out var pattern))
            {
                ((InvokePattern)pattern).Invoke(); return true;
            }
        }
        catch { }
        return false;
    }
    internal static void Invalidate() { lock (sync) { frame = null; widgets = null; tray.Clear(); } }
    static readonly Regex Degree = new(@"(?<!\d)[−-]?\d{1,3}\s*°(?:[CF])?|[−-]?\d{1,3}[℃℉]", RegexOptions.CultureInvariant);
    // Reuse the small set of shell providers between full discovery passes.
    // A status change need not re-enumerate all app buttons or read their names.
    internal static Probe Refresh(Probe previous)
    {
        if (frame == null) return Read();
        var sample = new Probe(previous.Temperature, previous.Weather, previous.PinIds, []);
        try
        {
            if (widgets != null)
            {
                var name = widgets.Current.Name;
                if (name != previous.Weather)
                {
                    var value = Degree.Match(name);
                    if (value.Success) sample = sample with
                    {
                        Temperature = value.Value.Replace(" ", "").Replace("℃", "°").Replace("°C", "°"),
                        Weather = name
                    };
                }
            }
        }
        catch { widgets = null; }
        ReadTray(sample);
        return sample;
    }
    internal static Probe Read(bool diagnostic = false)
    {
        string degrees = "", kind = "";
        var order = new List<string>(); var trace = new List<string>();
        try
        {
            var bar = ShellBar;
            if (bar == 0) return new("", "", [], []);
            var root = IsWindowVisible(bar) ? AutomationElement.FromHandle(bar) :
                Bridge(bar) ?? frame ?? AutomationElement.FromHandle(bar);
            var cache = new CacheRequest();
            cache.Add(AutomationElement.ClassNameProperty); cache.Add(AutomationElement.AutomationIdProperty);
            cache.Add(AutomationElement.NameProperty);
            using var active = cache.Activate();
            var children = root.FindAll(TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition);
            foreach (AutomationElement e in children)
            {
                try
                {
                    var cls = e.Cached.ClassName; var id = e.Cached.AutomationId;
                    if (id == "TaskbarFrame") frame = e;
                    if (cls.StartsWith("SystemTray."))
                    {
                        var role = Role(id, cls, e.Cached.Name);
                        if (role.Length > 0) lock (sync) tray[role] = e;
                    }
                    if (id.StartsWith("Appid: ", StringComparison.OrdinalIgnoreCase)) order.Add(id.Substring(7));
                    if (diagnostic && cls.Length > 0 && trace.Count < 95)
                        trace.Add(cls + " | " + (id.StartsWith("Appid: ") ? ("Appid: " + Path.GetFileName(id.Substring(7))) : id.Split('\\').Last().Split('/').Last()) +
                            (cls.StartsWith("SystemTray.") ? " " + Role(id, cls, e.Cached.Name) : ""));
                    if (cls.Contains("AugmentedEntry") || id.Contains("Widgets") || cls.Contains("Widget"))
                    {
                        var name = e.Cached.Name; var m = Degree.Match(name);
                        if (m.Success) { widgets = e; degrees = m.Value.Replace(" ", "").Replace("℃", "°").Replace("°C", "°"); kind = name; }
                    }
                }
                catch (ElementNotAvailableException) { }
            }
        }
        catch (Exception e) { frame = null; trace.Add(e.GetType().Name); }
        var result = new Probe(degrees, kind, order.ToArray(), trace.ToArray());
        ReadTray(result);
        return result;
    }
    static void ReadTray(Probe result)
    {
        KeyValuePair<string, AutomationElement>[] entries;
        lock (sync) entries = tray.ToArray();
        foreach (var (role, element) in entries)
        {
            try { result.Status[role] = element.Current.Name; }
            catch
            {
                lock (sync)
                    if (tray.TryGetValue(role, out var current) && ReferenceEquals(current, element)) tray.Remove(role);
            }
        }
    }
}

internal static class AppLog
{
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TideBar");
    public static void Write(string msg)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var file = Path.Combine(Folder, "TideBar.log");
            if (File.Exists(file) && new FileInfo(file).Length > 200000) File.WriteAllText(file, "");
            File.AppendAllText(file, DateTime.Now.ToString("s") + " " + msg + Environment.NewLine);
        }
        catch { }
    }
}
