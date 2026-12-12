namespace TideBar;

internal static class Brand
{
    internal static void Icon(string output)
    {
        int[] sizes = [16, 24, 32, 48, 64, 128, 256];
        var images = new List<byte[]>();
        foreach (int size in sizes)
        {
            var drawing = new DrawingVisual();
            using (var dc = drawing.RenderOpen())
            {
                dc.PushTransform(new ScaleTransform(size / 64.0, size / 64.0));
                dc.DrawRoundedRectangle(Art.Gradient("#124D49", "#051A20", 65), null, new(1, 1, 62, 62), 16, 16);
                dc.DrawGeometry(Art.Gradient("#D6FFEF", "#4FEACA", 55), null,
                    Geometry.Parse("M 8,29 C 22,29 25,12 38,12 C 47,12 54,20 56,29 C 47,20 41,19 35,23 C 27,29 22,39 8,29 Z"));
                dc.DrawGeometry(Art.Gradient("#14A8CE", "#80FFD0", 20), null,
                    Geometry.Parse("M 14,36 C 31,42 34,18 49,29 C 53,32 55,35 56,39 C 42,26 35,53 14,36 Z"));
                dc.DrawRoundedRectangle(Art.White, null, new(11, 47, 27, 5), 2.5, 2.5);
                dc.DrawRoundedRectangle(Art.Mint, null, new(42, 47, 11, 5), 2.5, 2.5);
                dc.Pop();
            }
            var b = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            b.Render(drawing);
            var writer = new PngBitmapEncoder();
            writer.Frames.Add(BitmapFrame.Create(b));
            using var stream = new MemoryStream();
            writer.Save(stream);
            images.Add(stream.ToArray());
        }
        using var file = new BinaryWriter(File.Create(output));
        file.Write((short)0); file.Write((short)1); file.Write((short)sizes.Length);
        int start = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            file.Write((byte)sizes[i]); file.Write((byte)sizes[i]); file.Write((short)0);
            file.Write((short)1); file.Write((short)32); file.Write(images[i].Length); file.Write(start); start += images[i].Length;
        }
        foreach (var b in images) file.Write(b);
    }
}
