namespace TideBar;

// Only the primary Explorer window's *visibility* is leased. No change to Explorer,
// autohide preference, work area, registry, secondary taskbars or pinned items.
internal sealed class BarLease : IDisposable
{
    static string Session { get { using var process = Process.GetCurrentProcess(); return process.SessionId.ToString(); } }
    internal static readonly string Id = @"Local\TideBar.Main." + Session;
    internal static readonly string QuitEvent = Id + ".Quit";
    internal static readonly string ToggleEvent = Id + ".Reveal";
    readonly string key = Id + "." + Guid.NewGuid().ToString("N");
    readonly EventWaitHandle ready, stop, beat, armed, failed;
    Process? guard;
    long nextHeartbeat;
    nint leased;
    bool disposed;
    public bool Active => leased != 0;
    public BarLease()
    {
        ready = New(".ready"); stop = New(".stop"); beat = New(".beat", EventResetMode.AutoReset);
        armed = New(".armed"); failed = New(".failed");
    }
    EventWaitHandle New(string name, EventResetMode mode = EventResetMode.ManualReset) => new(false, mode, key + name);
    public bool Start()
    {
        var h = ShellBar;
        if (!IsExplorerBar(h) || !IsWindowVisible(h)) return false;
        if (guard == null)
        {
            guard = Process.Start(new ProcessStartInfo(CurrentExe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                Arguments = $"--guard {CurrentPid} {key}"
            });
            if (guard == null || !ready.WaitOne(5500)) return false;
        }
        if (guard.HasExited || failed.WaitOne(0)) return false;
        beat.Set(); armed.Set(); leased = h;
        ShowWindowAsync(h, 0);
        return true;
    }
    public bool Tick()
    {
        if (disposed || guard == null || failed.WaitOne(0)) return false;
        long now = Uptime.ElapsedMilliseconds;
        if (now >= nextHeartbeat)
        {
            if (guard.HasExited || (Active && leased != ShellBar)) return false;
            nextHeartbeat = now + 1000;
            beat.Set();
        }
        if (Active)
        {
            if (!IsWindow(leased)) return false;
            if (IsWindowVisible(leased))
            {
                if (leased != ShellBar) return false;
                ShowWindowAsync(leased, 0);
            }
        }
        return true;
    }
    internal static bool Restore()
    {
        var h = ShellBar;
        if (!IsExplorerBar(h)) return false;
        if (!IsWindowVisible(h)) ShowWindowAsync(h, 4);
        for (int i = 0; i < 25 && !IsWindowVisible(h); i++) Thread.Sleep(20);
        return IsWindowVisible(h);
    }
    public void Pause()
    {
        if (Active && Restore()) { leased = 0; armed.Reset(); }
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Pause();
        stop.Set();
        guard?.WaitForExit(1500);
        guard?.Dispose();
        ready.Dispose(); beat.Dispose(); armed.Dispose(); stop.Dispose(); failed.Dispose();
    }
    public static int RunGuard(int pid, string key)
    {
        if (!key.StartsWith(Id + ".", StringComparison.Ordinal)) return 2;
        using var owner = Process.GetProcessById(pid);
        if (owner.MainModule?.FileName != CurrentExe) return 3;
        using var ready = EventWaitHandle.OpenExisting(key + ".ready");
        using var armed = EventWaitHandle.OpenExisting(key + ".armed");
        using var beat = EventWaitHandle.OpenExisting(key + ".beat");
        using var stop = EventWaitHandle.OpenExisting(key + ".stop");
        using var failed = EventWaitHandle.OpenExisting(key + ".failed");
        // Wait directly on the parent handle. No separate polling loop, no
        // extra process queries, immediate recovery even between heartbeats.
        using var exited = new ProcessExit(owner);
        WaitHandle[] signals = [stop, exited, beat];
        ready.Set();
        while (true)
        {
            int s = WaitHandle.WaitAny(signals, 9000);
            if (s == 2) continue;
            if (s == WaitHandle.WaitTimeout && !armed.WaitOne(0)) continue;
            break;
        }
        if (armed.WaitOne(0))
        {
            failed.Set();
            bool ok = Restore(); AppLog.Write("guard restored=" + ok);
            return ok ? 0 : 1;
        }
        return 0;
    }

    sealed class ProcessExit : WaitHandle
    {
        public ProcessExit(Process process) =>
            SafeWaitHandle = new Microsoft.Win32.SafeHandles.SafeWaitHandle(process.Handle, ownsHandle: false);
    }
}
