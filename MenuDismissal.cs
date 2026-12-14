namespace TideBar;

// Desktop surfaces and other non-activating windows can handle clicks without
// changing the foreground window. Observe mouse button-down only while a menu
// exists. Keep the normal input path intact, including the original click.
internal sealed class MenuDismissal : IDisposable
{
    const int InputMessage = 0x00FF;
    const uint InputData = 0x10000003, BackgroundInput = 0x100, Remove = 1;
    const ushort ButtonDown = 0x0001 | 0x0004 | 0x0010;
    readonly HwndSource source;
    readonly Action outside;
    bool listening, pending;

    [StructLayout(LayoutKind.Sequential)]
    struct Device
    {
        public ushort Page, Usage;
        public uint Flags;
        public nint Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Header
    {
        public uint Type, Size;
        public nint Device, Param;
    }

    // RAWMOUSE begins with a USHORT plus padding followed by the button union.
    [StructLayout(LayoutKind.Sequential)]
    struct Packet
    {
        public Header Header;
        public uint FlagsAndPadding;
        public ushort Buttons, Data;
        public uint RawButtons;
        public int X, Y;
        public uint Extra;
    }

    [DllImport("user32")]
    static extern bool RegisterRawInputDevices(ref Device device, uint count, uint size);
    [DllImport("user32")]
    static extern uint GetRawInputData(nint handle, uint command, out Packet packet, ref uint bytes, uint headerSize);

    static readonly uint HeaderSize = (uint)Marshal.SizeOf<Header>();
    static readonly uint PacketSize = (uint)Marshal.SizeOf<Packet>();
    static bool Listen(nint window)
    {
        var device = new Device { Page = 1, Usage = 2, Flags = window == 0 ? Remove : BackgroundInput, Target = window };
        return RegisterRawInputDevices(ref device, 1, (uint)Marshal.SizeOf<Device>());
    }

    public MenuDismissal(nint window, Action outside)
    {
        this.outside = outside;
        source = HwndSource.FromHwnd(window)!;
        listening = Listen(window);
        if (listening) source.AddHook(OnInput);
    }

    nint OnInput(nint hwnd, int message, nint w, nint l, ref bool handled)
    {
        if (message != InputMessage || pending || !listening) return 0;
        uint bytes = PacketSize;
        if (GetRawInputData(l, InputData, out var packet, ref bytes, HeaderSize) != PacketSize ||
            packet.Header.Type != 0 || (packet.Buttons & ButtonDown) == 0) return 0;
        if (GetCursorPos(out var point) && GetWindowRect(hwnd, out var bounds) && !bounds.Contains(point.X, point.Y))
        {
            pending = true;
            source.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (listening) outside();
            }));
        }
        // Let WPF and DefWindowProc process the message before the HWND closes.
        return 0;
    }

    public void Dispose()
    {
        if (!listening) return;
        listening = false;
        Listen(0);
        source.RemoveHook(OnInput);
    }
}
