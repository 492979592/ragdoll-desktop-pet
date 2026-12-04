using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

// Coordinates always describe the original artwork with the origin at its top left.
internal sealed class BodyRig
{
    private const int Columns = 20, Rows = 28;
    private readonly Artwork art;
    private readonly IdleMoves idleMoves;
    private readonly Image body = new Image { Stretch = Stretch.Fill };
    private readonly Grid eyes = new Grid { IsHitTestVisible = false };
    private readonly Image sleepMarks = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false };
    private readonly TranslateTransform pupils = new TranslateTransform();
    private readonly MeshGeometry3D surface = new MeshGeometry3D();
    private readonly PawRig leftPaw, rightPaw;
    private readonly MouseRig mouse;
    private readonly KeyboardDeck deck = new KeyboardDeck();
    private readonly Point[] neutral = new Point[(Columns + 1) * (Rows + 1)];
    private readonly Point[] projected = new Point[(Columns + 1) * (Rows + 1)];
    private readonly Point3D[] vertices = new Point3D[(Columns + 1) * (Rows + 1)];
    private double shoulderX, shoulderY, slide, lift, cosineDelta, sine, sleepDepth;
    private double tailBend, tailTipBend;
    internal readonly Viewport3D View = new Viewport3D { ClipToBounds = true, IsHitTestVisible = false };
    internal Pose CurrentPose { get; private set; }
    internal bool IsGripping { get { return mouse.IsGripping; } }

    internal BodyRig(Artwork artwork)
    {
        art = artwork;
        leftPaw = new PawRig(art, false);
        rightPaw = new PawRig(art, true);
        // PawRig side names use screen coordinates. The cat's own right paw is on the left.
        mouse = new MouseRig(art, leftPaw.Plate, rightPaw.RemoveFrom(leftPaw.Plate));
        BitmapSource idle = art.Frames[Pose.Idle];
        Grid paint = new Grid { Width = idle.PixelWidth, Height = idle.PixelHeight, Background = Brushes.Transparent };
        RenderOptions.SetBitmapScalingMode(paint, BitmapScalingMode.HighQuality);
        paint.Children.Add(body);
        eyes.Children.Add(Eye(art.LeftIris, art.LeftAperture));
        eyes.Children.Add(Eye(art.RightIris, art.RightAperture));
        paint.Children.Add(eyes);
        sleepMarks.Source = DrawSleepMarks();
        paint.Children.Add(sleepMarks);
        idleMoves = new IdleMoves(paint, idle);
        SetPose(Pose.Idle);
        paint.Measure(new Size(paint.Width, paint.Height));
        paint.Arrange(new Rect(0, 0, paint.Width, paint.Height));

        PointCollection uv = new PointCollection(neutral.Length);
        Int32Collection triangles = new Int32Collection(Columns * Rows * 6);
        for (int row = 0; row <= Rows; row++)
        for (int col = 0; col <= Columns; col++)
        {
            int i = row * (Columns + 1) + col;
            uv.Add(neutral[i] = new Point((double)col / Columns, (double)row / Rows));
            if (col == Columns || row == Rows) continue;
            int below = i + Columns + 1;
            triangles.Add(i); triangles.Add(below); triangles.Add(i + 1);
            triangles.Add(i + 1); triangles.Add(below); triangles.Add(below + 1);
        }
        uv.Freeze(); triangles.Freeze();
        surface.TextureCoordinates = uv;
        surface.TriangleIndices = triangles;
        View.Camera = new OrthographicCamera(new Point3D(0, 0, 2), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 1);
        VisualBrush texture = new VisualBrush(paint) { Stretch = Stretch.Fill, AutoLayoutContent = false };
        texture.ViewboxUnits = BrushMappingMode.Absolute;
        texture.Viewbox = new Rect(0, 0, paint.Width, paint.Height);
        RenderOptions.SetCachingHint(texture, CachingHint.Cache);
        GeometryModel3D model = new GeometryModel3D(surface, new DiffuseMaterial(texture));
        Model3DGroup scene = new Model3DGroup();
        scene.Children.Add(new AmbientLight(Colors.White));
        scene.Children.Add(model);
        scene.Children.Add(mouse.Model);
        scene.Children.Add(leftPaw.Model);
        scene.Children.Add(rightPaw.Model);
        View.Children.Add(new ModelVisual3D { Content = scene });
        Apply(0, 0, 0, 0);
    }

    private UIElement Eye(BitmapSource iris, BitmapSource aperture)
    {
        ImageBrush mask = new ImageBrush(aperture) { Stretch = Stretch.Fill };
        mask.Freeze();
        ImageBrush pigment = new ImageBrush(iris) { Stretch = Stretch.Fill, Transform = pupils };
        return new System.Windows.Shapes.Rectangle { Fill = pigment, OpacityMask = mask };
    }

    private static DrawingImage DrawSleepMarks()
    {
        // Rounded ink strokes, with a quiet light edge so they also read on a dark desktop.
        Geometry strokes = Geometry.Parse("M 419,99 L 432,97 L 421,112 L 435,110 M 442,77 L 462,74 L 445,94 L 466,91");
        DrawingGroup drawing = new DrawingGroup();
        using (DrawingContext dc = drawing.Open())
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 512, 512));
            foreach (Pen pen in new[] {
                new Pen(new SolidColorBrush(Color.FromArgb(205, 244, 239, 230)), 6.8),
                new Pen(new SolidColorBrush(Color.FromRgb(96, 103, 115)), 3.7) })
            {
                pen.LineJoin = PenLineJoin.Round;
                pen.StartLineCap = pen.EndLineCap = PenLineCap.Round;
                dc.DrawGeometry(null, pen, strokes);
            }
        }
        DrawingImage image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }

    internal void SetPose(Pose value)
    {
        CurrentPose = value;
        BitmapSource basePose = value == Pose.Left ? leftPaw.Plate : value == Pose.Right ? rightPaw.Plate : art.Frames[value];
        BitmapSource plate = mouse.Select(basePose, value);
        Pose deckPose = value == Pose.Pet || value == Pose.Blink ? Pose.Mouse : value;
        body.Source = deck.Apply(plate, deckPose);
        leftPaw.Show(value == Pose.Left);
        rightPaw.Show(value == Pose.Right || value == Pose.TypingWithMouse);
        bool openEyes = value == Pose.Idle || value == Pose.Left || value == Pose.Right || value == Pose.Mouse || value == Pose.TypingWithMouse;
        eyes.Visibility = openEyes ? Visibility.Visible : Visibility.Hidden;
        sleepMarks.Visibility = value == Pose.Sleep ? Visibility.Visible : Visibility.Hidden;
    }

    internal void SetIdleMove(string move, double progress)
    {
        idleMoves.Set(move, progress);
    }

    internal void SetStrike(double keyX, double keyY, double pressure)
    {
        if (CurrentPose == Pose.Left) leftPaw.SetStrike(keyX,keyY,pressure);
        if (CurrentPose == Pose.Right) rightPaw.SetStrike(keyX,keyY,pressure);
        if (CurrentPose == Pose.TypingWithMouse)
        {
            // Let the inside toes reach across the board while the wrist stays closer to the chest.
            double inward = Math.Max(0, 305 - keyX) * .2;
            rightPaw.SetStrike(Math.Max(200, keyX + inward), keyY, pressure);
        }
    }

    internal void SetMouseOffset(double dx, double dy)
    {
        mouse.SetOffset(dx,dy);
    }

    internal void SetEyes(double offsetX, double offsetY)
    {
        // Keep the texture cache when a tiny breathing motion moves the eye anchor by a subpixel.
        if (Math.Abs(pupils.X - offsetX) > .045) pupils.X = offsetX;
        if (Math.Abs(pupils.Y - offsetY) > .045) pupils.Y = offsetY;
    }

    internal void Apply(double lookX, double lookY, double pet, double seconds, double sleepDepth = 0)
    {
        double breath = Math.Sin(seconds * 1.8);
        // The tip trails the middle of the plume. Crossfade to a slower, smaller
        // sleeping motion so falling asleep never jumps to another point in the swing.
        double phase = seconds * 1.43 + .37 * Math.Sin(seconds * .54);
        double amplitude = (1 - sleepDepth) * (.86 + .14 * Math.Sin(seconds * .71));
        tailBend = amplitude * Math.Sin(phase) + sleepDepth * .14 * Math.Sin(seconds * .84);
        tailTipBend = amplitude * Math.Sin(phase - .72) + sleepDepth * .14 * Math.Sin(seconds * .84 - .72);
        double peek = Math.Sin(seconds * .80) * Math.Sin(seconds * .41);
        double nuzzle = pet * Math.Sin(seconds * 3.0);
        double turn = lookX * .082 + .006 * peek + .014 * nuzzle;
        slide = lookX * .029 + peek * .0028 + nuzzle * .004;
        lift = lookY * (lookY < 0 ? .029 : .021) + breath * .0026 - pet * .010;
        shoulderX = .0045 * lookX;
        shoulderY = .004 * lookY + breath * .0012;
        this.sleepDepth = sleepDepth;
        if (sleepDepth > 0)
        {
            double awake = 1 - sleepDepth;
            double slowBreath = Math.Sin(seconds * 1.13);
            turn = awake * turn + sleepDepth * (-.145 + .006 * slowBreath);
            slide = awake * slide - sleepDepth * .018;
            lift = awake * lift + sleepDepth * (.062 + .0035 * slowBreath);
            shoulderX = awake * shoulderX - sleepDepth * .005;
            shoulderY = awake * shoulderY + sleepDepth * (.016 + .0039 * slowBreath);
        }
        cosineDelta = Math.Cos(turn) - 1;
        sine = Math.Sin(turn);
        for (int i = 0; i < neutral.Length; i++)
        {
            Point d = Deform(neutral[i]) + TailOffset(neutral[i]);
            projected[i] = d;
            vertices[i] = new Point3D(d.X - .5, (.5 - d.Y) / art.Aspect, 0);
        }
        Point3DCollection positions = new Point3DCollection(vertices);
        positions.Freeze();
        surface.Positions = positions;
        mouse.Apply(Deform);
        leftPaw.Apply(Deform);
        rightPaw.Apply(Deform);
    }

    private static double Ramp(double a, double b, double v)
    {
        double t = Math.Min(1, Math.Max(0, (v - a) / (b - a)));
        return t * t * (3 - 2 * t);
    }

    private Vector TailOffset(Point p)
    {
        // The plume curls from the left flank toward the lower-left corner. Pin
        // the nearest mesh column left of the keyboard before its top edge.
        double innerEdge = .30 - .10 * Ramp(.61, .70, p.Y);
        if (p.X >= innerEdge || p.Y <= .49 || p.Y >= .97) return new Vector();
        // Tuck the outer plume slightly back from the mouse. Pin the column beside the keyboard.
        double curl = Ramp(.53, .87, p.Y) * (1 - Ramp(.13, .20, p.X));
        Vector tuck = new Vector(-.035 * Ramp(0, .10, p.X) * curl, -.062 * curl);
        double mask = Ramp(.49, .58, p.Y) * (1 - Ramp(.88, .97, p.Y)) * (1 - Ramp(.085, innerEdge, p.X));
        double reach = Ramp(0, .38, (.27 - p.X) * .71 + (p.Y - .53) * .76);
        double bend = mask * reach * (tailBend + reach * (tailTipBend - tailBend));
        // Bend about the flank. Near the transparent left margin most travel
        // is vertical, keeping the outer hairs inside the window.
        return tuck + new Vector((p.Y - .57) * .15 * Ramp(0, .14, p.X) * bend,
                          (.275 - p.X) * .16 * bend);
    }

    private Point Deform(Point p)
    {
        double u = p.X, v = p.Y;
        if (v >= .64) return p;
        // This torso deformation also drives the arm meshes. Tail motion is applied only to the body texture.
        double tip = 1 - Ramp(.255, .60, v);
        double shoulder = 1 - Ramp(.35, .635, v);
        double outline = Ramp(.035, .22, u) * (1 - Ramp(.865, .985, u));
        double tailAnchor = 1 - Ramp(.44, .55, v) * (1 - Ramp(.21, .33, u));
        double weight = outline * tailAnchor;
        double px = u - .54, py = v - .43;
        double dx = tip * (slide + cosineDelta * px - sine * py) + shoulder * shoulderX;
        double dy = tip * (lift + sine * px + cosineDelta * py) + shoulder * shoulderY;
        // Preserve transparent padding around both ears even at maximum upward stretch.
        dy *= Ramp(0, .060, v);
        return new Point(u + dx * weight, v + dy * weight) + idleMoves.Offset(p);
    }

    // The same triangles used for rendering determine whether a screen point lies in the strokable area.
    // A local search covers all possible displacements of the muzzle without scanning the entire mesh.
    internal Point OriginalPoint(Point screen)
    {
        int col0 = Math.Max(0, (int)Math.Floor((screen.X - .085) * Columns));
        int col1 = Math.Min(Columns - 1, (int)Math.Floor((screen.X + .085) * Columns));
        double reachY = .075 + .055 * sleepDepth;
        int row0 = Math.Max(0, (int)Math.Floor((screen.Y - reachY) * Rows));
        int row1 = Math.Min(Rows - 1, (int)Math.Floor((screen.Y + reachY) * Rows));
        Point original;
        for (int row = row0; row <= row1; row++)
        for (int col = col0; col <= col1; col++)
        {
            int a = row * (Columns + 1) + col, b = a + Columns + 1;
            if (OriginalInTriangle(screen, a, b, a + 1, out original) || OriginalInTriangle(screen, a + 1, b, b + 1, out original)) return original;
        }
        return screen;
    }

    private bool OriginalInTriangle(Point s, int a, int b, int c, out Point original)
    {
        Vector ab = projected[b] - projected[a], ac = projected[c] - projected[a], as0 = s - projected[a];
        double area = Vector.CrossProduct(ab, ac);
        double u = Vector.CrossProduct(as0, ac) / area, v = Vector.CrossProduct(ab, as0) / area;
        if (u < -.000001 || v < -.000001 || u + v > 1.000001) { original = s; return false; }
        original = neutral[a] + u * (neutral[b] - neutral[a]) + v * (neutral[c] - neutral[a]);
        return true;
    }

    internal Point EyeAnchor { get { return Deform(new Point(.54, .27)); } }
}

// Uses the same texture, triangles and layer order as the transparent desktop window.
public static class RagdollPreview
{
    private static BodyRig rig;
    public static BitmapSource Frame(string pose, double lookX, double lookY, double rub, double seconds, int width)
    {
        return Render(pose,lookX,lookY,rub,seconds,width,0,0,0);
    }

    public static BitmapSource StrikeFrame(string pose, double keyX, double keyY, double pressure, int width)
    {
        return Render(pose,0,0,0,0,width,keyX,keyY,pressure);
    }

    public static BitmapSource MouseFrame(string pose, double dx, double dy, int width)
    {
        return Render(pose,0,0,0,0,width,0,0,0,dx,dy);
    }

    private static BitmapSource Render(string pose, double lookX, double lookY, double rub, double seconds, int width, double keyX, double keyY, double pressure, double mouseX = 0, double mouseY = 0)
    {
        if (rig == null) rig = new BodyRig(new Artwork());
        Pose state = (Pose)Enum.Parse(typeof(Pose), pose, true);
        rig.SetPose(state);
        rig.SetMouseOffset(mouseX,mouseY);
        if (keyY > 0) rig.SetStrike(keyX,keyY,pressure);
        else if (state == Pose.Left || state == Pose.Right || state == Pose.TypingWithMouse)
            rig.SetStrike(state == Pose.Left ? 185 : 360,403,1);
        rig.SetEyes(lookX * 10, lookY * 5.6);
        double sleepDepth = state == Pose.Sleep ? 1 : state == Pose.Drowsy ? .45 : 0;
        rig.Apply(lookX, lookY, rub, seconds, sleepDepth);
        rig.View.Width = width; rig.View.Height = width;
        rig.View.Measure(new Size(width, width));
        rig.View.Arrange(new Rect(0, 0, width, width));
        rig.View.UpdateLayout();
        RenderTargetBitmap image = new RenderTargetBitmap(width, width, 96, 96, PixelFormats.Pbgra32);
        image.Render(rig.View);
        image.Freeze();
        return image;
    }
}
