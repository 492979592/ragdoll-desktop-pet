using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// The lids cover the existing moving irises. Only the narrow strip around the eyes changes.
internal sealed class BlinkLids : Image
{
    private static readonly Int32Rect EyeStrip = new Int32Rect(198, 110, 157, 60);
    private readonly BitmapSource[] frames = new BitmapSource[13];

    internal BlinkLids(Artwork art)
    {
        Width = EyeStrip.Width;
        Height = EyeStrip.Height;
        Margin = new Thickness(EyeStrip.X, EyeStrip.Y, 0, 0);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        Stretch = Stretch.Fill;
        IsHitTestVisible = false;
        int width = EyeStrip.Width, height = EyeStrip.Height;
        byte[] closed = ReadStrip(art.Frames[Pose.Pet]);
        byte[] left = ReadStrip(art.LeftAperture), right = ReadStrip(art.RightAperture);
        var top = new double[width];
        var bottom = new double[width];
        for (int x = 0; x < width; x++)
        {
            top[x] = height;
            for (int y = 0; y < height; y++)
            {
                int alpha = 4 * (y * width + x) + 3;
                double coverage = Math.Max(left[alpha], right[alpha]) / 255.0;
                if (coverage == 0) continue;
                top[x] = Math.Min(top[x], y + 1 - coverage);
                bottom[x] = y + coverage;
            }
        }
        for (int i = 1; i < frames.Length; i++)
        {
            double closure = i / (double)(frames.Length - 1);
            byte[] pixels = new byte[closed.Length];
            for (int x = 0; x < width; x++)
            {
                int absoluteX = x + EyeStrip.X;
                bool isLeft = absoluteX < 275;
                // Follow the painted arc of each closed lid in the petting portrait.
                double u = absoluteX - (isLeft ? 231 : 324);
                double seam = 131 + .012 * u * u - EyeStrip.Y;
                bool hasIris = bottom[x] > top[x];
                double upper = hasIris ? top[x] : seam;
                double lower = hasIris ? bottom[x] : seam;
                double upperLid = upper + (seam + 3 - upper) * closure;
                double lowerLid = lower + (seam + 3 - lower) * closure;
                double nx = (absoluteX - (isLeft ? 235 : 319)) / 35.0;
                for (int y = 0; y < height; y++)
                {
                    double ny = (y + EyeStrip.Y - 141) / 28.0;
                    double feather = Unit(5 * (1 - Math.Sqrt(nx * nx + ny * ny)));
                    // Leave the live iris visible only through the gap between the two lids.
                    double cover = Unit(Math.Max(0, upperLid - y) + Math.Max(0, y + 1 - lowerLid));
                    double eye = hasIris ? Unit((y + 7 - upper) / 3) * Unit((lower + 7 - y) / 3) : 0;
                    cover *= feather * (closure * closure + (1 - closure * closure) * eye);
                    if (cover <= 0) continue;
                    bool above = y + .5 <= (upperLid + lowerLid) * .5;
                    double sy = y + seam - (above ? upperLid : lowerLid) +
                        (above ? -1 : 1) * 1.6 * (1 - closure);
                    sy = Math.Max(0, Math.Min(height - 1.001, sy));
                    int row = (int)sy;
                    double fraction = sy - row;
                    int src = 4 * (row * width + x), dst = 4 * (y * width + x);
                    for (int channel = 0; channel < 3; channel++)
                        pixels[dst + channel] = (byte)Math.Round(cover *
                            (closed[src + channel] * (1 - fraction) + closed[src + width * 4 + channel] * fraction));
                    pixels[dst + 3] = (byte)Math.Round(255 * cover);
                }
            }
            frames[i] = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
            frames[i].Freeze();
        }
    }

    private static double Unit(double value) { return Math.Max(0, Math.Min(1, value)); }

    private static byte[] ReadStrip(BitmapSource source)
    {
        var image = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int stride = EyeStrip.Width * 4;
        byte[] pixels = new byte[stride * EyeStrip.Height];
        image.CopyPixels(EyeStrip, pixels, stride, 0);
        return pixels;
    }

    internal void SetClosure(double closure)
    {
        int i = (int)Math.Round(Math.Max(0, Math.Min(1, closure)) * (frames.Length - 1));
        if (Source != frames[i]) Source = frames[i];
    }
}
