// Renders the D7M mark (same geometry as design/brand/d7m-mark.svg) into a multi-size .ico and PNGs.
// Usage: dotnet run --project tools/IconGen -- <out-dir>
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

var outDir = args.Length > 0 ? args[0] : ".";
Directory.CreateDirectory(outDir);

var t = new Thread(() =>
{
    var grad = new LinearGradientBrush
    {
        MappingMode = BrushMappingMode.Absolute,
        StartPoint = new Point(8, 4), EndPoint = new Point(56, 60),
        GradientStops = { new GradientStop(Color.FromRgb(0x8B, 0x5C, 0xFF), 0), new GradientStop(Color.FromRgb(0x6A, 0x4C, 0xFF), .55), new GradientStop(Color.FromRgb(0x19, 0xD3, 0xF0), 1) },
    };
    var hex = Geometry.Parse("M32 3 L57 17.5 V46.5 L32 61 L7 46.5 V17.5 Z");
    var inner = Geometry.Parse("M32 7.6 L53 19.8 V44.2 L32 56.4 L11 44.2 V19.8 Z");
    var d = Geometry.Parse("F0 M19 18 H33 C41.8 18 47 23.8 47 32 S41.8 46 33 46 H19 Z M26 24 V40 H32.5 C37.1 40 40 36.9 40 32 S37.1 24 32.5 24 Z");
    var slash = Geometry.Parse("M41 12 H46 L29 52 H24 Z");
    var gold = Geometry.Parse("M43 12 H46 L29 52 H26 Z");

    BitmapSource Render(int size)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(size / 64.0, size / 64.0));
            dc.DrawGeometry(grad, null, hex);
            if (size >= 32) dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(56, 255, 255, 255)), 1), inner);
            dc.DrawGeometry(Brushes.White, null, d);
            dc.DrawGeometry(grad, null, slash);
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(230, 0xE7, 0xC7, 0x7B)), null, gold);
            dc.Pop();
        }
        var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        return bmp;
    }

    byte[] Png(BitmapSource b)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(b));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    var sizes = new[] { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
    var images = sizes.Select(s => Png(Render(s))).ToList();
    using (var fs = File.Create(Path.Combine(outDir, "d7m.ico")))
    using (var w = new BinaryWriter(fs))
    {
        w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
        var offset = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
            w.Write(images[i].Length); w.Write(offset);
            offset += images[i].Length;
        }
        foreach (var img in images) w.Write(img);
    }
    // Installer wizard artwork (Inno Setup): obsidian panel with the mark and wordmark.
    BitmapSource Wizard(int w, int h, bool small)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var bg = new RadialGradientBrush(Color.FromRgb(0x24, 0x1C, 0x46), Color.FromRgb(0x0A, 0x0A, 0x10)) { Center = new Point(.3, .15), GradientOrigin = new Point(.3, .15), RadiusX = 1.1, RadiusY = .9 };
            dc.DrawRectangle(bg, null, new Rect(0, 0, w, h));
            if (!small)
            {
                var gridPen = new Pen(new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)), 1);
                for (double x = 0; x < w; x += w / 8.0) dc.DrawLine(gridPen, new Point(x, 0), new Point(x, h));
                for (double y = 0; y < h; y += w / 8.0) dc.DrawLine(gridPen, new Point(0, y), new Point(w, y));
            }
            var size = small ? w * 0.78 : w * 0.46;
            var ox = (w - size) / 2; var oy = small ? (h - size) / 2 : h * 0.26;
            dc.PushTransform(new TranslateTransform(ox, oy));
            dc.PushTransform(new ScaleTransform(size / 64.0, size / 64.0));
            dc.DrawGeometry(grad, null, hex);
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(56, 255, 255, 255)), 1), inner);
            dc.DrawGeometry(Brushes.White, null, d);
            dc.DrawGeometry(grad, null, slash);
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(230, 0xE7, 0xC7, 0x7B)), null, gold);
            dc.Pop(); dc.Pop();
            if (!small)
            {
                var tf = new Typeface(new FontFamily("Bahnschrift"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
                var title = new FormattedText("D7M", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, w * 0.2, Brushes.White, 1.0);
                dc.DrawText(title, new Point((w - title.Width) / 2, oy + size + h * 0.05));
                var sub = new FormattedText("S E R V I C E S", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Bahnschrift"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), w * 0.062, new SolidColorBrush(Color.FromRgb(0x95, 0x92, 0xAD)), 1.0);
                dc.DrawText(sub, new Point((w - sub.Width) / 2, oy + size + h * 0.05 + title.Height));
                var tag = new FormattedText("FRESH INSTALL. FULLY LOADED.", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Bahnschrift"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), w * 0.048, new SolidColorBrush(Color.FromArgb(150, 0xE7, 0xC7, 0x7B)), 1.0);
                dc.DrawText(tag, new Point((w - tag.Width) / 2, h * 0.9));
            }
        }
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        return bmp;
    }
    void Bmp(BitmapSource b, string name)
    {
        var enc = new BmpBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(b, PixelFormats.Bgr24, null, 0)));
        using var fs = File.Create(Path.Combine(outDir, name));
        enc.Save(fs);
    }
    if (args.Length > 1)
    {
        var wiz = args[1];
        Directory.CreateDirectory(wiz);
        var old = outDir; outDir = wiz;
        Bmp(Wizard(164, 314, false), "wizard-large.bmp");
        Bmp(Wizard(410, 785, false), "wizard-large-250.bmp");
        Bmp(Wizard(55, 55, true), "wizard-small.bmp");
        Bmp(Wizard(138, 138, true), "wizard-small-250.bmp");
        outDir = old;
    }

    File.WriteAllBytes(Path.Combine(outDir, "d7m-256.png"), images[^1]);
    File.WriteAllBytes(Path.Combine(outDir, "d7m-512.png"), Png(Render(512)));
    Console.WriteLine("Wrote d7m.ico and PNGs to " + Path.GetFullPath(outDir));
});
t.SetApartmentState(ApartmentState.STA);
t.Start();
t.Join();
