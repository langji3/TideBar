using System.Text;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TideBar;

internal record Client(nint Hwnd, string Path, string Id, string Title, string ClassName);
[DataContract]
internal record Pin([property: DataMember] string Id, [property: DataMember] string Path, [property: DataMember] string Name, [property: DataMember] string Command);
internal record Group(string Key, string Name, string Path, string Command, Client[] Windows, bool Fixed)
{
    public bool Has(nint h) => h != 0 && Windows.Any(w => w.Hwnd == h);
    public void Launch()
    {
        if (Command.StartsWith("shell:AppsFolder", StringComparison.OrdinalIgnoreCase)) Open("explorer.exe", Command);
        else if (File.Exists(Command)) Open(Command);
        else if (Directory.Exists(Command)) Open(Command);
        else if (File.Exists(Path)) Open(Path);
        else if (Windows.Length > 0) Activate(Windows[0].Hwnd);
    }
}

internal static class Desktop
{
    static readonly StringComparer CI = StringComparer.OrdinalIgnoreCase;
    static readonly Dictionary<int, (string path, string id)> identities = new();
    internal static List<Client> Scan()
    {
        var list = new List<Client>();
        var pids = new HashSet<int>();
        EnumWindows((h, _) =>
        {
            try
            {
                if (!IsWindowVisible(h)) return true;
                var pid = Pid(h);
                if (pid == CurrentPid || pid < 4) return true;
                long style = (long)Style(h, -20);
                if ((style & 0x40000) == 0 && ((style & 0x8000080) != 0 || GetWindow(h, 4) != 0)) return true;
                var cls = Class(h);
                if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow" or "ApplicationManager_DesktopShellWindow" or "TaskListThumbnailWnd") return true;
                if (DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0) return true;
                string title = Caption(h); if (string.IsNullOrWhiteSpace(title)) return true;
                pids.Add(pid);
                if (!identities.TryGetValue(pid, out var pair)) identities[pid] = pair = Identity(pid);
                string path = pair.path, id = pair.id;
                if (path.Length == 0) path = "pid-" + pid;
                if (Path.GetFileName(path).Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
                {
                    id = "frame-" + h;
                }
                list.Add(new(h, path, id, title, cls));
            }
            catch { }
            return true;
        }, 0);
        foreach (var pid in identities.Keys.Where(i => !pids.Contains(i)).ToArray()) identities.Remove(pid);
        return list;
    }
    internal static string Slug(string value)
    {
        var file = Path.GetFileNameWithoutExtension(value).ToLowerInvariant();
        if (value.Contains('!')) return value.ToLowerInvariant();
        return value.ToLowerInvariant() switch
        {
            "microsoft.windows.explorer" => "explorer",
            "electron.app.antigravity" => "antigravity",
            "cn.apifox.app" => "apifox",
            "com.electron.feishu" => "feishu",
            _ => file switch { "file explorer" or "文件资源管理器" => "explorer", "google chrome" => "chrome", "microsoft edge" => "msedge", "微信" => "weixin", "飞书" => "feishu", _ => file }
        };
    }
    internal static string Key(Client w) => string.IsNullOrEmpty(w.Id) ? Slug(w.Path) : Slug(w.Id);
    static string Label(string key, string path)
    {
        var n = Slug(path);
        return n switch
        {
            "explorer" => "文件资源管理器",
            "msedge" => "Microsoft Edge",
            "chrome" => "Google Chrome",
            "idea64" => "IntelliJ IDEA",
            "weixin" => "微信",
            "feishu" => "飞书",
            "lark" => "飞书",
            "navicat" => "Navicat",
            "windowsterminal" => "终端",
            "applicationframehost" => "Windows 应用",
            _ => key switch
            {
                var x when x.StartsWith("microsoft.windowsstore_") => "Microsoft Store",
                var x when x.StartsWith("openai.codex_") => "ChatGPT",
                var x when x.StartsWith("microsoft.windowsterminal_") => "终端",
                _ => Path.GetFileNameWithoutExtension(path)
            }
        };
    }
    internal static string ResolveLink(string file)
    {
        if (!file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return file;
        object? shell = null, link = null;
        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type == null) return file;
            shell = Activator.CreateInstance(type);
            link = type.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, [file]);
            if (link == null) return file;
            var path = link.GetType().InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, link, null) as string;
            return string.IsNullOrEmpty(path) ? file : Environment.ExpandEnvironmentVariables(path);
        }
        catch { return file; }
        finally
        {
            if (link != null && Marshal.IsComObject(link)) Marshal.ReleaseComObject(link);
            if (shell != null && Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell);
        }
    }
    static string[] FavoriteText()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband");
            if (k?.GetValue("Favorites") is byte[] b && b.Length > 1) return [Encoding.Unicode.GetString(b), Encoding.Unicode.GetString(b, 1, b.Length - 1)];
        }
        catch { }
        return [];
    }
    internal static List<Pin> Pinned(string[] order)
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
        var pins = new Dictionary<string, Pin>(CI);
        if (Directory.Exists(folder))
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*.lnk"))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                var path = ResolveLink(file);
                var id = Slug(path);
                if (Slug(name) == "explorer") { id = "explorer"; path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"); name = "文件资源管理器"; }
                pins.TryAdd(id, new(id, path, name, file));
            }
        }
        var raw = FavoriteText();
        foreach (var id in order)
        {
            if (id.Contains('!') && raw.Any(s => s.Contains(id, StringComparison.OrdinalIgnoreCase)))
            {
                var key = Slug(id); var command = @"shell:AppsFolder\" + id;
                pins.TryAdd(key, new(key, command, Label(key, id.Split('_')[0]), command));
            }
        }
        return pins.Values.OrderBy(p => Rank(order, p.Id)).ToList();
    }
    static int Rank(string[] ids, string k)
    {
        var index = Array.FindIndex(ids, id => CI.Equals(Slug(id), k));
        return index < 0 ? 10000 : index;
    }
    internal static List<Group> Build(IEnumerable<Client> apps, IEnumerable<Pin> pinned, string[] order, Preferences prefs)
    {
        var buckets = apps.GroupBy(Key, CI).ToDictionary(g => g.Key, g => g.ToArray(), CI);
        var result = new List<Group>();
        var extra = prefs.Added.Where(p => p.Command.StartsWith(@"shell:AppsFolder\", StringComparison.OrdinalIgnoreCase) || File.Exists(p.Command) || Directory.Exists(p.Command));
        foreach (var pin in extra.Concat(pinned.Where(p => !prefs.Removed.Contains(p.Id))).DistinctBy(x => x.Id, CI))
        {
            if (!buckets.Remove(pin.Id, out var clients))
            {
                var key = buckets.FirstOrDefault(x => CI.Equals(x.Value[0].Path, pin.Path)).Key;
                if (key != null) buckets.Remove(key, out clients);
            }
            result.Add(new(pin.Id, pin.Name, pin.Path, pin.Command, clients ?? [], true));
        }
        foreach (var (key, wins) in buckets)
        {
            var first = wins[0]; var path = first.Path;
            string command = first.Id.Contains('!') ? @"shell:AppsFolder\" + first.Id : path;
            result.Add(new(key, Label(key, path), path, command, wins, false));
        }
        var manual = prefs.Order.ToArray();
        int ManualRank(Group g) { int index = Array.IndexOf(manual, g.Key); return index < 0 ? int.MaxValue : index; }
        return result.OrderBy(ManualRank)
            .ThenBy(x => x.Fixed ? 0 : 1).ThenBy(x => Rank(order, x.Key)).ThenBy(x => x.Key, CI).ToList();
    }
}

[DataContract]
internal sealed class Preferences
{
    [DataMember] public List<Pin> Added { get; set; } = [];
    [DataMember] public List<string> Removed { get; set; } = [];
    [DataMember] public List<string> Order { get; set; } = [];
    [DataMember] public bool Weather { get; set; } = true;
    [DataMember] public bool Animations { get; set; } = true;
    [DataMember] public bool Blur { get; set; } = true;
    [DataMember] public int Slot { get; set; } = 40;
    // Preserve the four existing setting positions. Earlier releases stored
    // the larger desktop gap, twice the compact inset for the default preset.
    [DataMember(Name = "Gap")]
    int StoredGap { get => Gap * 2; set => Gap = ClampValue(value / 2, 2, 8); }
    public int Gap { get; set; } = 4;
    static string Filename => Path.Combine(AppLog.Folder, "settings.json");
    internal static Preferences Load(string? filePath = null)
    {
        try
        {
            var path = filePath ?? Filename;
            if (!File.Exists(path)) return new();
            using var file = File.OpenRead(path);
            if (new DataContractJsonSerializer(typeof(Preferences)).ReadObject(file) is Preferences { Added: not null, Removed: not null, Order: not null } p)
            { p.Slot = ClampValue(p.Slot, 36, 48); if (p.Gap == 0) p.Gap = 4; return p; }
        }
        catch { AppLog.Write("Settings unavailable, using defaults"); }
        return new();
    }
    internal void Save(string? filePath = null)
    {
        try
        {
            string path = filePath ?? Filename;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var file = File.Create(path + ".tmp")) new DataContractJsonSerializer(typeof(Preferences)).WriteObject(file, this);
            if (File.Exists(path)) File.Replace(path + ".tmp", path, null);
            else File.Move(path + ".tmp", path);
        }
        catch { AppLog.Write("Could not save settings"); }
    }
}
