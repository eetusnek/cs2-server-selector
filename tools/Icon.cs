using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Compile the application mark at native shell sizes from the same artwork as the UI.
internal static class Icon
{
    [STAThread]
    static void Main(string[] args)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 };
        BitmapFrame source;
        using (var file = File.OpenRead(args[0]))
            source = BitmapFrame.Create(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        var frames = new byte[sizes.Length][];
        for (int i=0; i<sizes.Length; i++)
        {
            int side = sizes[i];
            var mark = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(mark, BitmapScalingMode.HighQuality);
            using (var dc = mark.RenderOpen())
            {
                double s = side / 100.0;
                dc.PushTransform(new ScaleTransform(s,s));
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(14,14,14)),
                    new Pen(Brushes.DimGray,1.5), new Rect(1,1,98,98), 18,18);
                dc.PushOpacityMask(new ImageBrush(source));
                dc.DrawRectangle(Brushes.White,null,new Rect(14,6,72,88));
                dc.Pop();
                dc.Pop();
            }
            var bmp = new RenderTargetBitmap(side,side,96,96,PixelFormats.Pbgra32);
            bmp.Render(mark);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using (var stream = new MemoryStream()) { encoder.Save(stream); frames[i]=stream.ToArray(); }
        }
        using (var w=new BinaryWriter(File.Create(args[1])))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
            int offset=6+16*sizes.Length;
            for (int i=0;i<sizes.Length;i++)
            {
                w.Write((byte)(sizes[i]%256)); w.Write((byte)(sizes[i]%256));
                w.Write((short)0); w.Write((short)1); w.Write((short)32);
                w.Write(frames[i].Length); w.Write(offset);
                offset+=frames[i].Length;
            }
            foreach (var frame in frames) w.Write(frame);
        }
    }
}
