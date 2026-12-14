using static TideBar.Art;
using System.Text.RegularExpressions;
namespace TideBar;

internal sealed partial class Controller
{
    string StatusName(string id, string fallback) => shell.Status.GetValueOrDefault(id, fallback);
    string? inputName;
    static string InputLabel(string name, nint window)
    {
        if (name.Contains("中文模式") || name.Contains("Chinese mode", StringComparison.OrdinalIgnoreCase)) return "中";
        if (name.Contains("英文模式") || name.Contains("英语模式") || name.Contains("English mode", StringComparison.OrdinalIgnoreCase)) return "英";
        if (name.Contains("英语") || name.Contains("ENG")) return "EN";
        return ((long)GetKeyboardLayout(GetWindowThreadProcessId(window, out _)) & 1023) == 4 ? "中" : "EN";
    }
    void UpdateInputMode(string name)
    {
        if (disposed || string.IsNullOrWhiteSpace(name) || inputName == name) return;
        inputName = name;
        if (Tray.Get("$ime") is not Tile tile) return;
        tile.UpdateTooltip(name);
        tile.SetVisual(Text(InputLabel(name, foreground), 15));
    }
    static string DayTime() => DateTime.Now.ToString("HH:mm");
    static string Today() => DateTime.Now.ToString("yyyy/M/d");
    static Power CurrentPower() { GetSystemPowerStatus(out var p); return p; }
    string Signature()
    {
        var p = CurrentPower();
        return $"{Today()} {DayTime()} {p.Percent} {p.AC} {shell.Temperature} {shell.Weather} " +
            string.Join("/", shell.Status.Where(pair => pair.Key != "ime").Select(pair => pair.Value));
    }
    async void NativeAction(string role, Action fallback)
    {
        bool invoked = false;
        try { invoked = await Task.Run(() => ShellInfo.Invoke(role)).WaitAsync(TimeSpan.FromMilliseconds(900)); } catch { }
        if (disposed) return;
        if (FloatingWindow.Inspect) AppLog.Write($"Invoke {role} = {invoked}");
        if (!invoked) fallback();
        else if (role == "overflow")
        {
            await Task.Delay(420);
            if (disposed) return;
            bool visible = OverflowVisible();
            if (FloatingWindow.Inspect) AppLog.Write("tray flyout visible=" + visible);
            // A second click can also be an intentional dismissal. Don't reveal the
            // original taskbar if Explorer has already accepted the command.
        }
        else if (role == "ime")
        {
            await Task.Delay(150);
            if (!disposed) inputIndicator?.Refresh();
        }
    }
    static bool OverflowVisible()
    {
        foreach (string cls in new[] { "TopLevelWindowForOverflowXamlIsland", "NotifyIconOverflowWindow" })
        {
            nint h = FindWindow(cls, null);
            if (h != 0 && IsWindowVisible(h) && (DwmGetWindowAttribute(h, 14, out int cloaked, 4) != 0 || cloaked == 0)) return true;
        }
        return false;
    }
    void Volume(int delta)
    {
        // One standard volume step per notch.
        for (int i = 0; i < ClampValue(Math.Abs(delta) / 120, 1, 6); i++)
            PostMessage(ShellBar, 0x319, dock.Handle, (delta > 0 ? 10 : 9) << 16);
    }
    List<Cell> StatusCells(bool small, bool tiny)
    {
        var items = new List<Cell>();
        int n = small ? 28 : 32;
        var p = CurrentPower();
        var sound = StatusName("volume", "音量");
        var bell = StatusName("bell", "通知");
        var net = StatusName("network", "网络");
        var language = inputName ?? StatusName("ime", "输入法");
        bool quiet = bell.Contains("勿扰") || bell.Contains("请勿打扰") || bell.Contains("do not disturb", StringComparison.OrdinalIgnoreCase);
        bool mute = sound.Contains("静音") || sound.Contains("mute", StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(sound, @"\b0%");
        var match = Regex.Match(sound, @"(\d+)%");
        var vol = match.Success ? int.Parse(match.Groups[1].Value) : 80;
        var audio = mute ? "\uE74F" : vol < 33 ? "\uE993" : vol < 67 ? "\uE994" : "\uE995";
        var input = InputLabel(language, foreground);
        items.Add(new("$tray", n, "隐藏的图标 · 右键设置", () => Glyph("\uE70E", 13), () => NativeAction("overflow", Reveal)));
        if (!small && shell.Status.ContainsKey("update"))
            items.Add(new("$update", n, StatusName("update", "Windows 更新"), UpdateIcon, () => Native.Open("ms-settings:windowsupdate")));
        if (!tiny) items.Add(new("$ime", n, language, () => Text(input, 15), () => NativeAction("ime", () => Special(0x20))));
        if (!tiny) items.Add(new("$net", n, net, () => Glyph(net.Contains("Wi-Fi") || net.Contains("无线") ? "\uE701" : "\uE839", 16), () => Special(0x41)));
        items.Add(new("$volume", n, sound + " · 滚轮调节", () => Glyph(audio, 16), () => Special(0x41),
            Middle: () => PostMessage(ShellBar, 0x319, dock.Handle, 8 << 16), Wheel: Volume));
        if (p.Percent <= 100 && (p.Flags & 128) == 0)
        {
            int value = p.Percent;
            items.Add(new("$power", small ? 31 : 59, StatusName("battery", "电池 " + value + "%"), () => Battery(value, p.AC == 1, small), () => Special(0x41)));
        }
        items.Add(new("$time", tiny ? 51 : 82, DateTime.Now.ToString("D dddd"), () =>
        {
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(Text(DayTime(), tiny ? 13 : 12.5));
            if (!tiny) t.Children.Add(Text(Today(), 11.5, Frost));
            return t;
        }, () => Special(0x4E)));
        if (!tiny) items.Add(new("$bell", n, bell, () => Glyph(quiet ? "\uEE79" : "\uEA8F", 15), () => Special(0x4E)));
        items.Add(new("$show", 6, "显示桌面", () => new Grid(), () => Special(0x44)));
        return items;
    }
}
