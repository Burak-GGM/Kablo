using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

internal static class MakeIcon
{
    static void Main(string[] args)
    {
        int[] sizes = { 16, 24, 32, 48, 64, 128, 256 };
        using (var output = new BinaryWriter(File.Create(args[0])))
        {
            output.Write((short)0);
            output.Write((short)1);
            output.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            foreach (int size in sizes)
            using (var icon = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(icon))
            using (var surface = new GraphicsPath())
            using (var brush = new SolidBrush(Color.FromArgb(36, 89, 223)))
            using (var pen = new Pen(Color.White, 7))
            using (var buffer = new MemoryStream())
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.ScaleTransform(size / 100f, size / 100f);
                surface.AddArc(2, 2, 48, 48, 180, 90);
                surface.AddArc(50, 2, 48, 48, 270, 90);
                surface.AddArc(50, 50, 48, 48, 0, 90);
                surface.AddArc(2, 50, 48, 48, 90, 90);
                surface.CloseFigure();
                g.FillPath(brush, surface);
                pen.StartCap = pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, new[] {new Point(24,40),new Point(76,40),new Point(62,26)});
                g.DrawLines(pen, new[] {new Point(76,60),new Point(24,60),new Point(38,74)});
                icon.Save(buffer, ImageFormat.Png);
                output.Write((byte)size);
                output.Write((byte)size);
                output.Write((short)0);
                output.Write((short)1);
                output.Write((short)32);
                output.Write((int)buffer.Length);
                output.Write(offset);
                long next = output.BaseStream.Position;
                output.Seek(offset, SeekOrigin.Begin);
                output.Write(buffer.ToArray());
                output.Seek((int)next, SeekOrigin.Begin);
                offset += (int)buffer.Length;
            }
        }
    }
}
