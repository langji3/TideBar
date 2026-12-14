using System.Text;

namespace TideBar;

internal static class Native
{
    internal static int ClampValue(int value, int low, int high) => Math.Max(low, Math.Min(high, value));
    internal static readonly int CurrentPid = Process.GetCurrentProcess().Id;
    internal static readonly string CurrentExe = Process.GetCurrentProcess().MainModule!.FileName;
    internal static readonly Stopwatch Uptime = Stopwatch.StartNew();
    internal delegate bool WindowVisitor(nint h, nint data);
    internal delegate int ShellHook(nint h, uint msg, nint wp, nint lp);
    [StructLayout(LayoutKind.Sequential)]
    internal struct Bounds
    {
        internal int Left, Top, Right, Bottom;
        internal int Width => Right - Left;
        internal int Height => Bottom - Top;
        internal bool Contains(int x, int y) => x >= Left && y >= Top && x < Right && y < Bottom;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Power
    {
        internal byte AC, Flags, Percent, Saver;
        internal int Life, Full;
    }
    [DllImport("kernel32")] internal static extern bool GetSystemPowerStatus(out Power status);
    [DllImport("user32")] internal static extern bool EnumWindows(WindowVisitor callback, nint l);
    [DllImport("user32", CharSet = CharSet.Unicode)] internal static extern nint FindWindow(string cls, string? title);
    [DllImport("user32", CharSet = CharSet.Unicode)] internal static extern nint FindWindowEx(nint parent, nint after, string cls, string? title);
    [DllImport("user32", CharSet = CharSet.Unicode)] internal static extern int GetClassName(nint h, StringBuilder sb, int capacity);
    [DllImport("user32", CharSet = CharSet.Unicode)] internal static extern int GetWindowText(nint h, StringBuilder sb, int capacity);
    [DllImport("user32")] internal static extern int GetWindowThreadProcessId(nint h, out int pid);
    [DllImport("user32")] internal static extern nint GetForegroundWindow();
    [DllImport("user32")] internal static extern bool SetForegroundWindow(nint h);
    [DllImport("user32")] internal static extern bool IsWindow(nint h);
    [DllImport("user32")] internal static extern bool IsIconic(nint h);
    [DllImport("user32")] static extern bool GetClientRect(nint h, out Bounds box);
    [DllImport("user32")] static extern bool ClientToScreen(nint h, ref Drawing.Point point);
    [DllImport("user32")] internal static extern bool IsWindowVisible(nint h);
    [DllImport("user32")] internal static extern nint GetWindow(nint h, uint which);
    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] internal static extern nint Style(nint h, int index);
    [DllImport("user32", EntryPoint = "SetWindowLongPtrW")] internal static extern nint SetStyle(nint h, int index, nint value);
    [DllImport("user32")] internal static extern bool GetWindowRect(nint h, out Bounds box);
    [DllImport("user32")] internal static extern uint GetDpiForWindow(nint h);
    [DllImport("user32")] internal static extern bool GetCursorPos(out Drawing.Point point);
    [DllImport("user32")] internal static extern bool ShowWindowAsync(nint h, int cmd);
    [DllImport("user32")] internal static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int height, uint mode);
    [DllImport("user32")] internal static extern bool PostMessage(nint h, int msg, nint wp, nint lp);
    [DllImport("user32")] internal static extern nint SendMessageTimeout(nint h, int msg, nint wp, nint lp, uint flags, uint ms, out nint result);
    [DllImport("user32")] internal static extern nint GetClassLongPtrW(nint h, int index);
    [DllImport("user32")] internal static extern nint CopyIcon(nint icon);
    [DllImport("user32")] internal static extern bool DestroyIcon(nint icon);
    [DllImport("user32")] internal static extern bool RegisterHotKey(nint h, int id, uint modifiers, uint key);
    [DllImport("user32")] internal static extern bool UnregisterHotKey(nint h, int id);
    [DllImport("user32")] internal static extern bool RegisterShellHookWindow(nint h);
    [DllImport("user32")] internal static extern bool DeregisterShellHookWindow(nint h);
    [DllImport("user32", CharSet = CharSet.Unicode)] internal static extern int RegisterWindowMessage(string name);
    [DllImport("dwmapi")] internal static extern int DwmGetWindowAttribute(nint h, int id, out int attr, int size);
    [DllImport("dwmapi", EntryPoint = "DwmGetWindowAttribute")] static extern int DwmGetFrame(nint h, int id, out Bounds bounds, int size);
    [DllImport("user32")] internal static extern nint GetKeyboardLayout(int thread);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] internal static extern nint OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32")] internal static extern bool CloseHandle(nint handle);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] internal static extern bool QueryFullProcessImageName(nint handle, uint flags, StringBuilder sb, ref int len);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] internal static extern int GetApplicationUserModelId(nint handle, ref uint length, StringBuilder id);
    [DllImport("user32")] private static extern uint SendInput(uint count, KeyPacket[] keys, int size);
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct KeyPacket
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Key;
        [FieldOffset(12)] public uint Flags;
        public KeyPacket(ushort key, bool up) { Type = 1; Key = key; Flags = up ? 2u : 0; }
    }
    internal static void Chord(ushort modifier, ushort key)
    {
        KeyPacket[] keys = [new(modifier, false), new(key, false), new(key, true), new(modifier, true)];
        SendInput(4, keys, 40);
    }
    internal static void Special(ushort key) => Chord(0x5B, key);
    internal static string Class(nint h)
    {
        var sb = new StringBuilder(160);
        GetClassName(h, sb, sb.Capacity);
        return sb.ToString();
    }
    internal static string Caption(nint h)
    {
        var sb = new StringBuilder(512);
        GetWindowText(h, sb, sb.Capacity);
        return sb.ToString().Trim();
    }
    internal static int Pid(nint h) { GetWindowThreadProcessId(h, out var id); return id; }
    internal static (string Path, string Id) Identity(int pid)
    {
        nint handle = OpenProcess(0x1000, false, pid);
        if (handle == 0) return ("", "");
        try
        {
            int n = 2048; var sb = new StringBuilder(n);
            string path = QueryFullProcessImageName(handle, 0, sb, ref n) ? sb.ToString() : "";
            uint len = 256; var id = new StringBuilder(256);
            return (path, GetApplicationUserModelId(handle, ref len, id) == 0 ? id.ToString() : "");
        }
        finally { CloseHandle(handle); }
    }
    internal static nint ShellBar => FindWindow("Shell_TrayWnd", null);
    internal static bool IsExplorerBar(nint bar) => bar != 0 && bar == ShellBar &&
        string.Equals(Path.GetFileName(Identity(Pid(bar)).Path), "explorer.exe", StringComparison.OrdinalIgnoreCase);

    const int WmSysCommand = 0x0112;
    const int ScRestore = 0xF120, ScMinimize = 0xF020;

    // ShowWindowAsync can be denied even though the window accepts its
    // ordinary system-menu command. Foreground status alone doesn't tell us
    // whether a minimized window was actually restored.
    internal static bool Minimize(nint window) => IsWindow(window) &&
        (ShowWindowAsync(window, 6) || PostMessage(window, WmSysCommand, ScMinimize, 0));

    internal static bool RequestRestore(nint window) =>
        IsWindow(window) && PostMessage(window, WmSysCommand, ScRestore, 0);

    internal static bool Activate(nint window)
    {
        if (!IsWindow(window)) return false;
        if (IsIconic(window) && !ShowWindowAsync(window, 9) && !RequestRestore(window)) return false;
        return SetForegroundWindow(window);
    }
    internal static Drawing.Rectangle VisibleFrame(nint h, Bounds fallback)
    {
        if (DwmGetFrame(h, 9, out var b, Marshal.SizeOf<Bounds>()) != 0 || b.Width <= 0 || b.Height <= 0)
            b = fallback;
        return Drawing.Rectangle.FromLTRB(b.Left, b.Top, b.Right, b.Bottom);
    }
    internal static bool IsApplicationWindow(nint h)
    {
        if (h == 0 || Pid(h) == CurrentPid || IsIconic(h) || !IsWindowVisible(h)) return false;
        return Class(h) is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd"
            or "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow" or "NotifyIconOverflowWindow"
            or "TopLevelWindowForOverflowXamlIsland");
    }
    internal static bool FullScreen(nint h, Drawing.Rectangle screen) =>
        IsApplicationWindow(h) && CoversMonitor(h, screen);
    internal static bool CoversMonitor(nint h, Drawing.Rectangle screen)
    {
        if (!GetWindowRect(h, out var r) ||
            r.Left > screen.Left || r.Top > screen.Top || r.Right < screen.Right || r.Bottom < screen.Bottom)
            return false;
        // A borderless F11 window may retain its caption style. Compare actual
        // client bounds instead of the invisible resize border of a maximized window.
        var origin = new Drawing.Point();
        return GetClientRect(h, out var client) && ClientToScreen(h, ref origin) &&
            new Drawing.Rectangle(origin.X, origin.Y, client.Width, client.Height).Contains(screen);
    }
    internal static void Open(string file, string args = "")
    {
        try { Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true }); }
        catch (Exception e) { AppLog.Write("Open: " + e.GetType().Name); }
    }
}
