using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

// A plume swinging in depth behind the haunches, anchored at the middle of the rump.
internal sealed class TailRig
{
    private const int Columns = 18, Rows = 14;
    private const double RootX = 255, RootY = 348;
    private readonly Point[] rest = new Point[(Columns + 1) * (Rows + 1)];
    private readonly Point3D[] vertices = new Point3D[(Columns + 1) * (Rows + 1)];
    private readonly MeshGeometry3D mesh = new MeshGeometry3D();
    private double phase, lastTime = -1;
    internal readonly GeometryModel3D Model;

    internal TailRig(BitmapSource sprite)
    {
        var bounds = new Int32Rect(0, 230, 283, 252);
        var brush = new ImageBrush(new CroppedBitmap(sprite, bounds)) { Stretch = Stretch.Fill };
        brush.Freeze();
        var fur = new DiffuseMaterial(brush);
        fur.Freeze();
        Model = new GeometryModel3D(mesh, fur) { BackMaterial = fur };
        var uv = new PointCollection(rest.Length);
        var triangles = new Int32Collection(Columns * Rows * 6);
        for (int row = 0; row <= Rows; row++)
        for (int col = 0; col <= Columns; col++)
        {
            int i = row * (Columns + 1) + col;
            double u = (double)col / Columns, v = (double)row / Rows;
            rest[i] = new Point(bounds.X + u * bounds.Width, bounds.Y + v * bounds.Height);
            uv.Add(new Point(u, v));
            if (col == Columns || row == Rows) continue;
            int below = i + Columns + 1;
            triangles.Add(i); triangles.Add(below); triangles.Add(i + 1);
            triangles.Add(i + 1); triangles.Add(below); triangles.Add(below + 1);
        }
        uv.Freeze(); triangles.Freeze();
        mesh.TextureCoordinates = uv;
        mesh.TriangleIndices = triangles;
    }

    internal void Apply(double seconds, double sleepDepth)
    {
        // Integrate the slowing swing so falling asleep cannot teleport the tail to the other side.
        double awake = 1 - sleepDepth;
        double speed = 1.16 * awake * awake;
        if (lastTime < 0 || seconds < lastTime) phase = seconds * speed;
        else phase += (seconds - lastTime) * speed;
        lastTime = seconds;
        double swing = phase + .10 * Math.Sin(phase * .57);
        for (int i = 0; i < vertices.Length; i++)
        {
            Point p = rest[i];
            double reach = Math.Min(1, Math.Max(0, (RootX - p.X) / 245));
            double angle = swing - .48 * reach;
            double side = Math.Cos(angle);
            double x = RootX + (p.X - RootX) * (.98 * side);
            double y = RootY + (p.Y - RootY) * (1 - .10 * (1 - side * side));
            y -= reach * (12 + 24 * (1 - side * side));
            y += reach * (6 * Math.Sin(angle) + sleepDepth * 2.2 * Math.Sin(seconds * .86));
            vertices[i] = new Point3D(x / 512 - .5, .5 - y / 512, -.001);
        }
        var positions = new Point3DCollection(vertices);
        positions.Freeze();
        mesh.Positions = positions;
    }
}
