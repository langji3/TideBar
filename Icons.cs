namespace TideBar;

internal static class Icons
{
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IImageFactory
    {
        [PreserveSig] int GetImage(Drawing.Size size, uint flags, out nint bmp);
    }
    [DllImport("shell32", CharSet = CharSet.Unicode)]
    static extern int SHCreateItemFromParsingName(string name, nint bind, in Guid id, [MarshalAs(UnmanagedType.Interface)] out IImageFactory result);
    [DllImport("gdi32")] static extern bool DeleteObject(nint obj);
    [DllImport("gdi32")] static extern int GetObjectW(nint h, int len, out BitmapData data);
    [StructLayout(LayoutKind.Sequential)]
    struct BitmapData
    {
        public int Type, Width, Height, Stride;
        public short Planes, BitsPerPixel;
        public nint Bits;
    }

    static BitmapSource? FromFile(string file)
    {
        if (string.IsNullOrEmpty(file)) return null;
        var iid = typeof(IImageFactory).GUID;
        if (SHCreateItemFromParsingName(file, 0, in iid, out var factory) != 0) return null;
        try
        {
            if (factory.GetImage(new(64, 64), 5, out var h) != 0 || h == 0) return null;
            try
            {
                if (GetObjectW(h, Marshal.SizeOf<BitmapData>(), out var bm) > 0 && bm.BitsPerPixel == 32 && bm.Bits != 0 && bm.Height > 0)
                {
                    int n = checked(bm.Stride * bm.Height);
                    var px = new byte[n];
                    for (int row = 0; row < bm.Height; row++) Marshal.Copy(bm.Bits + row * bm.Stride, px, (bm.Height - row - 1) * bm.Stride, bm.Stride);
                    var src = BitmapSource.Create(bm.Width, bm.Height, 96, 96, PixelFormats.Pbgra32, null, px, bm.Stride);
                    src.Freeze(); return src;
                }
                var img = Imaging.CreateBitmapSourceFromHBitmap(h, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                img.Freeze(); return img;
            }
            finally { DeleteObject(h); }
        }
        finally { Marshal.ReleaseComObject(factory); }
    }
    static BitmapSource? FromWindow(nint h)
    {
        if (h == 0) return null;
        SendMessageTimeout(h, 0x7F, 1, 192, 2, 80, out nint handle);
        if (handle == 0) handle = GetClassLongPtrW(h, -14);
        if (handle == 0) return null;
        var copy = CopyIcon(handle); if (copy == 0) return null;
        try
        {
            var src = Imaging.CreateBitmapSourceFromHIcon(copy, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            src.Freeze(); return src;
        }
        finally { DestroyIcon(copy); }
    }
    internal static BitmapSource? Get(Group g)
    {
        try
        {
            if (g.Key.StartsWith("frame-")) return FromWindow(g.Windows[0].Hwnd);
            if (g.Key == "explorer") return FromFile(@"shell:AppsFolder\Microsoft.Windows.Explorer") ?? FromFile(g.Path);
            if (g.Command.StartsWith("shell:")) return FromFile(g.Command) ?? FromFile(g.Path) ?? FromWindow(g.Windows.FirstOrDefault()?.Hwnd ?? 0);
            return FromFile(g.Path) ?? FromWindow(g.Windows.FirstOrDefault()?.Hwnd ?? 0) ?? FromFile(g.Command);
        }
        catch { return null; }
    }
}
