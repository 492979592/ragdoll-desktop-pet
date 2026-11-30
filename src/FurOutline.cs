using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Adjust the painted linework once, before the animation rig samples the body and paw textures.
internal static class FurOutline
{
    private static readonly int[] SampleX = { -4, 4, 0, 0, -3, 3, -3, 3 };
    private static readonly int[] SampleY = { 0, 0, -4, 4, -3, -3, 3, 3 };

    private static bool InOval(double x, double y, double cx, double cy, double rx, double ry)
    {
        double u = (x - cx) / rx, v = (y - cy) / ry;
        return u * u + v * v <= 1;
    }

    private static bool IsFur(double x, double y, Pose pose)
    {
        // Facial features keep their original ink; the open-eye irises are separate layers.
        if (InOval(x,y,238,139,25,19) || InOval(x,y,312,139,24,19) || InOval(x,y,275,178,15,12))
            return false;
        if (y < 372) return true;
        // Below the chest, follow the tail and toes where they overlap the desk accessories.
        if (x < 140 - (y - 372) * .34) return true;
        if (x > 397 && x < 420 && y < 383) return true;
        if (pose == Pose.Left ? InOval(x,y,183,375,31,32) : InOval(x,y,226,369,37,26)) return true;
        if (pose == Pose.Mouse) return InOval(x,y,440,384,34,27);
        return pose == Pose.Right ? InOval(x,y,359,377,31,29) : InOval(x,y,330,368,36,25);
    }

    internal static BitmapSource Apply(BitmapSource source, Pose? pose)
    {
        int width = source.PixelWidth, height = source.PixelHeight, stride = width * 4;
        var bitmap = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        byte[] pixels = new byte[stride * height];
        bitmap.CopyPixels(pixels, stride, 0);
        byte[] light = new byte[width * height];
        for (int i = 0; i < light.Length; i++)
        {
            int p = 4 * i;
            light[i] = (byte)((54 * pixels[p+2] + 183 * pixels[p+1] + 19 * pixels[p]) >> 8);
        }
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int i = y * width + x, p = i * 4;
            int luma = light[i], alpha = pixels[p+3];
            if (alpha == 0 || luma >= 177) continue;
            if (pose.HasValue && !IsFur(x * 512.0 / width, y * 512.0 / height, pose.Value)) continue;

            int brightest = luma, leastAlpha = alpha;
            for (int s = 0; s < SampleX.Length; s++)
            {
                int nx = x + SampleX[s], ny = y + SampleY[s];
                if (nx < 0 || nx >= width || ny < 0 || ny >= height) { leastAlpha = 0; continue; }
                int j = ny * width + nx, a = pixels[j * 4 + 3];
                leastAlpha = Math.Min(leastAlpha, a);
                if (a >= 128) brightest = Math.Max(brightest, light[j]);
            }
            double contour = Math.Max(1 - leastAlpha / 255.0, Math.Min(1, (brightest - luma) / 47.0));
            double blend = .38 * contour * Math.Min(1, (177 - luma) / 79.0);
            // Pale warm grey keeps the original hue differences in seal-point ears and tail.
            pixels[p]   += (byte)Math.Max(0, Math.Round((178 - pixels[p])   * blend));
            pixels[p+1] += (byte)Math.Max(0, Math.Round((190 - pixels[p+1]) * blend));
            pixels[p+2] += (byte)Math.Max(0, Math.Round((201 - pixels[p+2]) * blend));
        }
        var result = BitmapSource.Create(width, height, source.DpiX, source.DpiY, PixelFormats.Bgra32, null, pixels, stride);
        result.Freeze();
        return result;
    }
}
