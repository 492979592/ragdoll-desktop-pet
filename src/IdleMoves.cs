using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// An extra local deformation on the neutral art grid. The main rig still owns gaze, sleep and breathing.
internal sealed class IdleMoves
{
    private readonly HindPaw paw;
    private bool active;
    private double headTurn, headX, headY, chestX, chestY, flank;

    internal IdleMoves(Grid paint, BitmapSource neutral)
    {
        using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("idle-scratch-paw.png"))
        {
            if (stream == null) throw new InvalidDataException("缺少挠痒动作图层");
            var art = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            art.Freeze();
            paw = new HindPaw(FurOutline.Apply(art, null)) { Width = neutral.PixelWidth, Height = neutral.PixelHeight };
        }
        paint.Children.Add(paw);
    }

    private static double Smooth(double from, double to, double x)
    {
        double t = Math.Max(0, Math.Min(1, (x - from) / (to - from)));
        return t * t * (3 - 2 * t);
    }

    internal void Set(string move, double progress)
    {
        double p = Math.Max(0, Math.Min(1, progress));
        bool scratching = move == "Scratch" && p > 0 && p < 1;
        active = (scratching || move == "HeadShake" || move == "BodyShake") && p > 0 && p < 1;
        paw.Visibility = scratching ? Visibility.Visible : Visibility.Hidden;
        if (!active) return;

        if (scratching)
        {
            double reach = Smooth(.02, .30, p) * (1 - Smooth(.76, .99, p));
            double beat = Smooth(.30, .75, p);
            double tap = .5 - .5 * Math.Cos(beat * Math.PI * 4);
            paw.Set(reach, tap);
            headTurn = reach * (.070 + .015 * tap);
            headX = reach * .011;
            headY = reach * (.016 + .006 * tap);
            chestX = reach * .006;
            chestY = reach * .003;
            flank = 0;
        }
        else
        {
            bool fullBody = move == "BodyShake";
            double envelope = Smooth(0, .16, p) * (1 - Smooth(.56, 1, p));
            double phase = 2 * Math.PI * (fullBody ? 3.05 : 2.10) * p;
            double head = envelope * Math.Sin(phase);
            double shoulder = envelope * Math.Sin(phase - (fullBody ? 1.55 : .62));
            headTurn = head * (fullBody ? .115 : .155);
            headX = head * (fullBody ? .008 : .014);
            headY = fullBody ? -.008 * envelope * (1 - Math.Cos(2 * phase)) : -.003 * envelope;
            chestX = shoulder * (fullBody ? .038 : .006);
            chestY = shoulder * (fullBody ? .008 : .001);
            flank = fullBody ? .021 * envelope * Math.Sin(phase - 2.30) : 0;
        }
    }

    internal Vector Offset(Point uv)
    {
        if (!active || uv.Y >= .64) return new Vector();
        double head = 1 - Smooth(.23, .55, uv.Y);
        double chest = 1 - Smooth(.38, .64, uv.Y);
        double tailAnchor = 1 - Smooth(.40, .57, uv.Y) * (1 - Smooth(.23, .36, uv.X));
        double body = Smooth(.05, .22, uv.X) * (1 - Smooth(.86, .97, uv.X)) * tailAnchor;
        double side = uv.X - .54;
        double dx = head * (headX - headTurn * (uv.Y - .42)) + chest * chestX + flank * side * chest;
        double dy = head * (headY + headTurn * side) + chest * chestY;
        return new Vector(body * dx, body * dy * Smooth(0, .075, uv.Y));
    }

    private sealed class HindPaw : FrameworkElement
    {
        private static readonly Rect Bounds = new Rect(359, 112, 109, 224);
        private static readonly Point Hip = new Point(430, 318);
        private static readonly Brush FurBlend = MakeFurBlend();
        private readonly BitmapSource art;
        private readonly Rect drawBounds;
        private double reach, tap;

        internal HindPaw(BitmapSource source)
        {
            // Shape the foot once. The toe pad is wider and rounder than the ankle,
            // while the original folded knee and its join to the flank stay in place.
            int w = source.PixelWidth, h = source.PixelHeight, pad = (int)Math.Ceiling(.25 * w);
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
            using (DrawingContext dc = visual.RenderOpen())
            {
                for (int y = 0; y < h; y++)
                {
                    double t = (y + .5) / h;
                    double sourceY = y - .26 * Math.Min(y, .19 * h) * (1 - Smooth(.18, .53, t));
                    double v = sourceY / h;
                    double width = 1 + .68 * (1 - Smooth(.33, .60, v));
                    double axis = w * (.16 + .61 * Smooth(0, .59, v));
                    dc.PushClip(new RectangleGeometry(new Rect(0, y, w + pad * 2, 1)));
                    dc.DrawImage(source, new Rect(pad + axis * (1 - width), y - sourceY, w * width, h));
                    dc.Pop();
                }
            }
            var sprite = new RenderTargetBitmap(w + 2 * pad, h, 96, 96, PixelFormats.Pbgra32);
            sprite.Render(visual);
            sprite.Freeze();
            art = sprite;
            double margin = pad * Bounds.Width / w;
            drawBounds = new Rect(Bounds.X - margin, Bounds.Y, Bounds.Width + 2 * margin, Bounds.Height);
            IsHitTestVisible = false;
            Visibility = Visibility.Hidden;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        }

        private static Brush MakeFurBlend()
        {
            // Feather just the root of the drawn limb into the existing long fur on the flank.
            var mask = new LinearGradientBrush { StartPoint = new Point(0,0), EndPoint = new Point(0,1) };
            mask.GradientStops.Add(new GradientStop(Colors.White,0));
            mask.GradientStops.Add(new GradientStop(Colors.White,.76));
            mask.GradientStops.Add(new GradientStop(Colors.Transparent,1));
            mask.Freeze();
            return mask;
        }

        internal void Set(double extension, double contact)
        {
            reach = extension;
            tap = contact;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (reach <= .001) return;
            dc.PushTransform(new ScaleTransform(ActualWidth / 512.0, ActualHeight / 512.0));
            dc.PushOpacity(Smooth(.04, .55, reach));
            double twist = (1 - reach) * 45 + (6.2 - 8.7 * tap) * reach;
            dc.PushTransform(new RotateTransform(twist, Hip.X, Hip.Y));
            dc.PushTransform(new ScaleTransform(.93 + .07 * reach, .29 + (.67 + .04 * tap) * reach, Hip.X, Hip.Y));
            dc.PushOpacityMask(FurBlend);
            dc.DrawImage(art, drawBounds);
            dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop();
        }
    }
}
