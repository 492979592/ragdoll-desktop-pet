using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

// One foreleg is animated on its own 2-D mesh; its mate and the keys stay on the painted plate.
internal sealed class PawRig
{
    private const int Cols = 10, Rows = 18;
    private const int Side = 512;
    private readonly bool right;
    private readonly Rect crop;
    private readonly MeshGeometry3D mesh = new MeshGeometry3D();
    private readonly Point3D[] verts = new Point3D[(Cols + 1) * (Rows + 1)];
    private readonly Point[] uvInArt = new Point[(Cols + 1) * (Rows + 1)];
    private readonly Point tip;
    internal readonly BitmapSource Plate;
    internal readonly GeometryModel3D Model;
    private bool visible;
    private double keyX, keyY, force;

    internal PawRig(Artwork art, bool right)
    {
        this.right = right;
        crop = right ? new Rect(284, 277, 115, 123) : new Rect(174, 279, 100, 124);
        tip = right ? new Point(329.5,389) : new Point(226,391);
        Geometry outline = Geometry.Parse(right ?
            "M 308,323 C 312,316 325,306 339,301 C 350,296 360,284 366,287 C 371,291 373,302 374,309 C 375,317 379,325 380,330 C 380,342 375,351 369,362 C 369,371 369,378 359,385 C 354,389 347,390 340,390 C 331,395 318,393 312,390 C 305,389 297,385 294,378 C 291,371 292,364 297,355 C 301,349 301,342 303,335 Z" :
            "M 193,300 C 199,291 210,294 222,299 C 234,304 241,308 247,314 C 251,322 250,337 254,347 C 257,355 263,360 264,368 C 266,380 261,387 252,391 C 248,393 244,393 238,394 C 231,398 220,397 213,394 C 205,394 200,391 196,388 C 188,383 187,375 188,368 C 188,362 190,359 188,354 C 185,347 182,342 181,335 C 179,325 181,313 186,306 Z");
        outline.Freeze();
        BitmapSource idle = art.Frames[Pose.Idle];
        BitmapSource other = art.Frames[right ? Pose.Right : Pose.Left];
        byte[] mask = RenderMask(outline);
        byte[] original = Pixels(idle), moved = Pixels(other);
        Plate = CleanPlate(original, moved, mask);
        BitmapSource arm = ExtractArm(original, mask);
        ImageBrush paint = new ImageBrush(arm) { Stretch = Stretch.Fill };
        paint.Freeze();
        Model = new GeometryModel3D { Material = new DiffuseMaterial(paint) };

        PointCollection coordinates = new PointCollection(verts.Length);
        Int32Collection indices = new Int32Collection(Cols * Rows * 6);
        for (int row = 0; row <= Rows; row++)
        for (int col = 0; col <= Cols; col++)
        {
            double x = (double)col / Cols, y = (double)row / Rows;
            int i = row * (Cols + 1) + col;
            coordinates.Add(new Point(x, y));
            uvInArt[i] = new Point(crop.Left + x * crop.Width, crop.Top + y * crop.Height);
            if (col == Cols || row == Rows) continue;
            int below = i + Cols + 1;
            indices.Add(i); indices.Add(below); indices.Add(i + 1);
            indices.Add(i + 1); indices.Add(below); indices.Add(below + 1);
        }
        coordinates.Freeze(); indices.Freeze();
        mesh.TextureCoordinates = coordinates;
        mesh.TriangleIndices = indices;
        SetStrike(right ? 360 : 185,403,1);
    }

    internal void Show(bool enabled)
    {
        if (visible == enabled) return;
        visible = enabled;
        Model.Geometry = enabled ? mesh : null;
    }

    // The two foreleg crops do not overlap. Reuse this cleaned patch when both paws move.
    internal BitmapSource RemoveFrom(BitmapSource background)
    {
        var patch = new Int32Rect((int)crop.X, (int)crop.Y, (int)crop.Width, (int)crop.Height);
        int stride = patch.Width * 4;
        byte[] pixels = new byte[stride * patch.Height];
        Plate.CopyPixels(patch, pixels, stride, 0);
        var result = new WriteableBitmap(background);
        result.WritePixels(patch, pixels, stride, 0);
        result.Freeze();
        return result;
    }

    internal void SetStrike(double x, double y, double pressure)
    {
        keyX = Math.Max(126, Math.Min(406, x));
        keyY = Math.Max(374, Math.Min(444, y));
        force = Math.Max(0, Math.Min(1, pressure));
    }

    internal void Apply(Func<Point, Point> bodyDeform)
    {
        if (!visible) return;
        double reach = keyX - tip.X;
        double rise = (1 - force) * 16;
        double extension = keyY - tip.Y - rise;
        // Small paw rotation follows the wrist. The pad and toes retain their round silhouette.
        double angle = Math.Max(-.23,Math.Min(.23,-reach * .0025));
        double cs = Math.Cos(angle), sn = Math.Sin(angle);
        double armAngle = -.85 * Math.Atan2(reach, Math.Max(52,keyY - 298 - rise));
        double armCos = Math.Cos(armAngle), armSin = Math.Sin(armAngle);
        for (int i = 0; i < verts.Length; i++)
        {
            Point p = uvInArt[i];
            double w = Smooth((p.Y - 297) / 63);
            double wrist = Smooth((p.Y - 320) / 44);
            double palm = Smooth((p.Y - 342) / 28);
            double px = p.X - tip.X, py = p.Y - tip.Y;
            double dx = reach * w + palm * ((cs - 1) * px - sn * py);
            double dy = extension * w + palm * (sn * px + (cs - 1) * py);
            // Turn each forearm cross section perpendicular to its reach, without flattening its fur into ribbons.
            double elbow = Smooth((p.Y - 295) / 25) * (1 - Smooth((p.Y - 337) / 27));
            double across = p.X - (right ? 346 - .19 * (p.Y - 305) : 211 + .15 * (p.Y - 305));
            dx += elbow * (armCos - 1) * across;
            dy += elbow * armSin * across;
            // Taper the foreleg towards the toes. Pressing a key compresses the pad slightly.
            double taper = across * (-.075 * w + .012 * palm * force);
            dx += cs * taper;
            dy += sn * taper;
            dy -= 3.4 * (1 - force) * 4 * wrist * (1 - wrist);
            dy -= palm * py * .035 * force;
            Point basePos = bodyDeform(new Point(p.X / Side, p.Y / Side));
            verts[i] = new Point3D(basePos.X - .5 + dx / Side, .5 - basePos.Y - dy / Side, .001);
        }
        Point3DCollection positions = new Point3DCollection(verts);
        positions.Freeze();
        mesh.Positions = positions;
    }

    private static double Smooth(double v)
    {
        v = Math.Min(1,Math.Max(0,v));
        return v * v * (3 - 2 * v);
    }

    private static byte[] Pixels(BitmapSource source)
    {
        BitmapSource pixels = new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0);
        byte[] data = new byte[Side * Side * 4];
        pixels.CopyPixels(data, Side * 4, 0);
        return data;
    }

    private static byte[] RenderMask(Geometry outline)
    {
        DrawingVisual visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen()) dc.DrawGeometry(Brushes.White, null, outline);
        RenderTargetBitmap bitmap = new RenderTargetBitmap(Side, Side, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        return Pixels(bitmap);
    }

    private static BitmapSource Bitmap(int width, int height, byte[] pixels)
    {
        BitmapSource result = BitmapSource.Create(width,height,96,96,PixelFormats.Pbgra32,null,pixels,width * 4);
        result.Freeze();
        return result;
    }

    private BitmapSource ExtractArm(byte[] source, byte[] mask)
    {
        int x0 = (int)crop.X, y0 = (int)crop.Y, width = (int)crop.Width, height = (int)crop.Height;
        byte[] rgba = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int src = ((y + y0) * Side + x + x0) * 4, dst = (y * width + x) * 4;
            double alpha = mask[src + 3] / 255.0;
            for (int ch = 0; ch < 4; ch++) rgba[dst + ch] = (byte)Math.Round(source[src + ch] * alpha);
        }
        return Bitmap(width,height,rgba);
    }

    private BitmapSource CleanPlate(byte[] source, byte[] moved, byte[] mask)
    {
        byte[] rgba = (byte[])source.Clone();
        for (int y = (int)crop.Top; y < (int)crop.Bottom; y++)
        for (int x = (int)crop.Left; x < (int)crop.Right; x++)
        {
            int src = (y * Side + x) * 4;
            double alpha = mask[src + 3] / 255.0;
            if (alpha == 0) continue;
            double edge = right ? 306 + 17 * Smooth((y - 304) / 63.0) : 223 - 5 * Smooth((y - 307) / 57.0);
            bool blocked = right ? x > edge : x < edge;
            double donor = x;
            if (y < 372)
            {
                // Continue the actual fur from the revealed belly. A monotonic sample avoids mirrored tufts.
                donor = right ? 278 + (x - 278) * .25 : 263 + (x - 263) * .46;
            }
            else if (blocked)
            {
                // In the other drawing the paw has moved away; recover any shared occlusion from adjacent keys.
                donor = x + (right ? -1 : 1) * (46 + .12 * (y - 380));
            }
            int x1 = (int)donor, x2 = Math.Min(Side - 1, x1 + 1);
            double frac = donor - x1;
            for (int ch = 0; ch < 4; ch++)
            {
                double sample = moved[(y * Side + x1) * 4 + ch] * (1 - frac) + moved[(y * Side + x2) * 4 + ch] * frac;
                rgba[src + ch] = (byte)Math.Round(source[src + ch] * (1 - alpha) + sample * alpha);
            }
        }
        return Bitmap(Side,Side,rgba);
    }
}
