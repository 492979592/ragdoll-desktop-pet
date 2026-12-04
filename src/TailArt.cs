using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Split the plume where the flank and the near corner of the keyboard cover it in the painting.
internal sealed class TailArt
{
    private const int Side = 512, Stride = Side * 4;
    private readonly byte[] tailArea, flank;
    private readonly Dictionary<BitmapSource, BitmapSource> plates = new Dictionary<BitmapSource, BitmapSource>();
    internal BitmapSource Sprite { get; private set; }

    internal TailArt(BitmapSource idle)
    {
        // The return edge follows the three tufts on the flank, then the keyboard bevel.
        tailArea = Mask("M -2,278 L 115,278 L 127.5,284 Q 124.8,303 130,315 " +
            "L 134,305 Q 131,317 135,321 Q 132,329 121,333 " +
            "Q 131,340 142,340 L 139,346 Q 141,350 152,348 L 151,355 " +
            "Q 160,365 164,373 L 149,373 Q 142,373 140,378 L 114,449 H -2 Z");
        byte[] source = Pixels(idle);
        // The opposite haunch supplies the short length of light fur hidden by the tail.
        flank = new byte[source.Length];
        for (int y = 278; y < 386; y++)
        for (int x = 65; x < 168; x++)
        {
            int donorX = 563 - x;
            if (donorX >= Side || (y >= 380 && donorX > 418 - (y - 380) * 2)) continue;
            double opacity = Smooth((y - 278) / 11.0);
            int from = y * Stride + donorX * 4, to = y * Stride + x * 4;
            for (int c = 0; c < 4; c++) flank[to+c] = (byte)Math.Round(source[from+c] * opacity);
        }

        // Continue the shaded feathering under the cat to form a tapered, drawable tail root.
        byte[] root = Mask("M 87,290 Q 109,278 133,289 Q 146,290 158,298 L 153,291 " +
            "Q 170,295 181,303 Q 207,307 241,322 Q 271,332 270,346 Q 271,357 251,367 " +
            "Q 228,379 200,389 L 207,384 Q 187,397 169,403 L 175,397 " +
            "Q 151,413 130,421 Q 108,432 88,432 Z");
        byte[] sprite = new byte[source.Length];
        for (int y = 276; y < 449; y++)
        {
            int cut = 0;
            while (cut < 174 && tailArea[y * Stride + cut * 4 + 3] > 128) cut++;
            for (int x = 0; x < 274; x++)
            {
                int i = y * Stride + x * 4;
                double fill = root[i+3] / 255.0;
                // Narrow a strip of real plume texture towards the concealed root.
                double t = Math.Max(0,Math.Min(1,(x - 85) / 186.0));
                double centerY = 358 - 13*t + 5*Math.Sin(Math.PI*t);
                double spread = 73*Math.Pow(1-t,.67) + 7;
                double sampleX = 83 + 19*Math.Sin(Math.PI*t) + 6*t;
                double sampleY = Math.Max(293,Math.Min(419,357 + (y-centerY)*(52-8*t)/spread));
                int sx = (int)sampleX, sy = (int)sampleY, donor = sy * Stride + sx * 4;
                double fx = sampleX-sx, fy = sampleY-sy;
                double original = tailArea[i+3] / 255.0;
                if (y >= 373) original *= Smooth((cut-x-1) / 3.0);
                double blend = fill > 0 ? original * Smooth((cut-x-3) / 18.0) : original;
                for (int c = 0; c < 4; c++)
                {
                    double top = source[donor+c]*(1-fx) + source[donor+4+c]*fx;
                    double bottom = source[donor+Stride+c]*(1-fx) + source[donor+Stride+4+c]*fx;
                    double texture = top*(1-fy) + bottom*fy;
                    sprite[i+c] = (byte)Math.Round(source[i+c]*blend + texture*fill*(1-blend));
                }
            }
        }
        Sprite = Bitmap(sprite);
    }

    internal BitmapSource RemoveFrom(BitmapSource seatedPlate)
    {
        BitmapSource cached;
        if (plates.TryGetValue(seatedPlate, out cached)) return cached;
        byte[] pixels = Pixels(seatedPlate);
        for (int y = 277; y < 450; y++)
        for (int x = 0; x < 168; x++)
        {
            int i = y * Stride + x * 4;
            double amount = tailArea[i+3] / 255.0;
            if (amount == 0) continue;
            for (int c = 0; c < 4; c++)
                pixels[i+c] = (byte)Math.Round(pixels[i+c] * (1 - amount) + flank[i+c] * amount);
        }
        cached = Bitmap(pixels);
        plates.Add(seatedPlate,cached);
        return cached;
    }

    private static double Smooth(double x)
    {
        x = Math.Max(0, Math.Min(1,x));
        return x*x*(3-2*x);
    }

    private static byte[] Pixels(BitmapSource image)
    {
        var pixels = new byte[Side * Stride];
        var source = image.Format == PixelFormats.Pbgra32 ? image :
            new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0);
        source.CopyPixels(pixels,Stride,0);
        return pixels;
    }

    private static BitmapSource Bitmap(byte[] pixels)
    {
        var image = BitmapSource.Create(Side,Side,96,96,PixelFormats.Pbgra32,null,pixels,Stride);
        image.Freeze();
        return image;
    }

    private static byte[] Mask(string path)
    {
        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen()) dc.DrawGeometry(Brushes.White,null,Geometry.Parse(path));
        var image = new RenderTargetBitmap(Side,Side,96,96,PixelFormats.Pbgra32);
        image.Render(visual);
        return Pixels(image);
    }
}
