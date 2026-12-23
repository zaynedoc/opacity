namespace Opal;

// WPF's built-in Hand is a pointing finger. Draw the open palm and fist once,
// with the same hotspot so pressing the grip doesn't move the pointer.
internal static class HandCursors
{
    internal static readonly Cursor Grab = Create("""
        M 11,27 C 10,23 8,22 6,19 L 3,14 C 2,12 4,10 6,12 L 10,16
        L 7,7 C 6,4 10,3 11,6 L 14,13 L 13,4 C 13,1 17,1 17,4
        L 18,13 L 20,5 C 21,2 25,4 24,7 L 22,15 L 25,10
        C 27,7 30,10 28,13 L 26,19 C 25,23 22,25 22,28 L 11,28 Z
        """);

    internal static readonly Cursor Grabbing = Create("""
        M 10,26 C 9,23 5,21 5,17 L 5,14 Q 5,11 8,11 L 8,9
        C 8,6 12,6 13,8 C 14,5 18,5 19,8 C 21,6 24,7 24,10
        C 27,9 28,12 27,16 L 26,20 C 25,23 23,24 23,27 L 10,27 Z
        M 8,11 L 12,12 Q 16,15 11,17 L 9,17
        M 13,8 L 13,12 M 19,8 L 19,13 M 24,10 L 24,14
        """);

    static Cursor Create(string path)
    {
        int size = Math.Clamp((int)SystemParameters.CursorWidth, 32, 256);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(size / 32d, size / 32d));
            dc.DrawGeometry(Brushes.White, new Pen(Brushes.Black, 1.5) {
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
