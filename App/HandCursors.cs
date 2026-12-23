namespace Opal;

// Hover uses Windows' Hand. Keep the closed grip compact within the system cursor canvas.
internal static class HandCursors
{
    internal static readonly Cursor Grabbing = Create("""
        M 11,22 Q 10,20 8,18 Q 6,15 8,14 L 9,14 L 9,12
        C 9,10 11,10 12,11 C 12,8.5 15,8.5 16,10
        C 17,8.5 20,9 20,11 C 22,10 24,12 23,15
        L 22,19 Q 20,21 20,23 L 11,23 Z
        M 9,14 L 12,14 Q 15,15 12,17 L 10,17
        M 12,11 L 12,14 M 16,10 L 16,13 M 20,11 L 20,14
        """);

    static Cursor Create(string path)
    {
        int size = Math.Clamp((int)SystemParameters.CursorWidth, 32, 256);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(size / 32d, size / 32d));
            dc.DrawGeometry(Brushes.White, new Pen(Brushes.Black, 1.15) {
                LineJoin = PenLineJoin.Round, EndLineCap = PenLineCap.Round
            }, Geometry.Parse(path));
            dc.Pop();
        }
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var data = new MemoryStream();
        png.Save(data);

        // Single-image Windows CUR directory followed by the PNG.
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(new byte[] { 0, 0, 2, 0, 1, 0, (byte)size, (byte)size, 0, 0 });
        writer.Write((ushort)(size / 2));
        writer.Write((ushort)(size / 2));
        writer.Write((int)data.Length);
        writer.Write(22);
        data.WriteTo(stream);
        stream.Position = 0;
        return new Cursor(stream, scaleWithDpi: true);
    }
}
