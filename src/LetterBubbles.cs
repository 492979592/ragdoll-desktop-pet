using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

internal sealed class LetterBubbles : FrameworkElement
{
    private const int Lifetime = 1040, Capacity = 6;
    private const double WidthInArt = 42, HeightInArt = 37, Rise = 108;
    private static readonly int[] Lanes = { 0, -34, 34, -62, 62 };
    private static readonly Brush Cream = Solid(255, 247, 229);
    private static readonly Brush Shadow = new SolidColorBrush(Color.FromArgb(45, 62, 45, 36));
    private static readonly Pen Edge = new Pen(Solid(143, 111, 76), 1.8);
    private static readonly Brush Ink = Solid(67, 52, 45);
    private static readonly Brush Mist = Solid(231, 243, 248);
    private static readonly Brush MouseInk = Solid(47, 68, 78);
    private static readonly Pen MouseEdge = new Pen(Solid(104, 135, 148), 1.8);
    private static readonly Typeface Font = new Typeface(new FontFamily("Segoe UI"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface ChineseFont = new Typeface(new FontFamily("Microsoft YaHei UI"),
        FontStyles.Normal, FontWeights.Medium, FontStretches.Normal);
    private static readonly CultureInfo Chinese = CultureInfo.GetCultureInfo("zh-CN");
    private const int BackspaceGlyph = 52, DeleteGlyph = 53;
    private const double KeyPadding = 18, MaxKeyWidth = 226;
    private static readonly Dictionary<string, int> KeyLabels = new Dictionary<string, int>(StringComparer.Ordinal);
    private static readonly List<Geometry> Glyphs = new List<Geometry>();
    private static readonly Geometry[] MouseGlyphs = new Geometry[5];
    private readonly List<Bubble> active = new List<Bubble>(Capacity);
    private readonly List<Bubble> clicks = new List<Bubble>(4);
    private long clock;

    private struct Bubble
    {
        internal int Glyph;
        internal long Born;
        internal double X, Y, Drift;
        internal long PushedAt;
        internal double StackFrom, StackTo;
    }

    static LetterBubbles()
    {
        Shadow.Freeze();
        Edge.Freeze();
        MouseEdge.Freeze();
        for (int i = 0; i < BackspaceGlyph; i++)
        {
            char letter = (char)(i < 26 ? 'A' + i : 'a' + i - 26);
            KeyboardGlyph(letter.ToString());
        }
        KeyboardGlyph("退格");
        KeyboardGlyph("删除");
        string[] labels = { "左键", "右键", "中键", "侧键1", "侧键2" };
        for (int i = 0; i < labels.Length; i++)
            MouseGlyphs[i] = CenteredGlyph(labels[i], ChineseFont, 24, MouseInk, Chinese);
    }

    private static Geometry CenteredGlyph(string text, Typeface font, double size, Brush ink, CultureInfo culture,
                                          double maxWidth = double.PositiveInfinity)
    {
        FormattedText label = new FormattedText(text, culture, FlowDirection.LeftToRight, font, size, ink, 1.0);
        Geometry shape = label.BuildGeometry(new Point());
        Rect bounds = shape.Bounds;
        if (bounds.IsEmpty) return Geometry.Empty;
        double scale = Math.Min(1, maxWidth / Math.Max(bounds.Width, 1));
        shape.Transform = new MatrixTransform(scale, 0, 0, scale,
            -scale * (bounds.Left + bounds.Width / 2), -scale * (bounds.Top + bounds.Height / 2));
        shape.Freeze();
        return shape;
    }

    private static int KeyboardGlyph(string text)
    {
        int index;
        if (KeyLabels.TryGetValue(text, out index)) return index;
        bool latin = true;
        foreach (char ch in text)
            if (ch > 127) { latin = false; break; }
        double size = latin && text.Length == 1 ? 29 : 24;
        Geometry shape = CenteredGlyph(text, latin ? Font : ChineseFont, size, Ink,
            latin ? CultureInfo.InvariantCulture : Chinese, MaxKeyWidth - KeyPadding);
        if (shape.Bounds.IsEmpty) return -1;
        index = Glyphs.Count;
        KeyLabels.Add(text, index);
        Glyphs.Add(shape);
        return index;
    }

    private static double KeyWidth(int glyph)
    {
        return Math.Max(WidthInArt, Math.Ceiling(Glyphs[glyph].Bounds.Width + KeyPadding));
    }

    internal LetterBubbles()
    {
        IsHitTestVisible = false;
        Focusable = false;
        ClipToBounds = true;
    }

    private static Brush Solid(byte r, byte g, byte b)
    {
        SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    internal void Emit(char letter, long now)
    {
        bool lower = letter >= 'a' && letter <= 'z';
        if (!lower && (letter < 'A' || letter > 'Z')) return;
        char key = char.ToUpperInvariant(letter);
        Point position; Pose paw;
        if (!KeyPositions.TryLetter(key, out position, out paw)) return;
        if (active.Count > 0 && active[active.Count - 1].Glyph == key - 'A' + (lower ? 26 : 0) &&
            now - active[active.Count - 1].Born < 80) return;
        EmitKey(letter.ToString(), position, now);
    }

    internal void EmitEditingKey(int key, long now)
    {
        if (key == 0x08) EmitKey("退格", KeyboardDeck.Backspace, now);
        if (key == 0x2E) EmitKey("删除", KeyboardDeck.ForwardDelete, now);
    }

    internal void EmitKey(string label, Point position, long now)
    {
        if (label == " ") label = "空格";
        if (string.IsNullOrWhiteSpace(label)) return;
        int glyph = KeyboardGlyph(label);
        if (glyph < 0) return;
        Advance(now);
        double keyX = position.X, keyY = position.Y - 20;
        if (active.Count == Capacity) active.RemoveAt(0);
        double lane = PickLane(keyX, keyY, KeyWidth(glyph));
        active.Add(new Bubble {
            Glyph = glyph, Born = now, X = keyX, Y = keyY,
            Drift = lane + (keyX - 260) * .24
        });
        InvalidateVisual();
    }

    private double mouseSlideX, mouseSlideY;

    internal void SetMouseOrigin(double dx, double dy)
    {
        mouseSlideX = dx;
        mouseSlideY = dy;
    }

    internal void EmitMouse(int button, long now)
    {
        if (button < 0 || button >= MouseGlyphs.Length) return;
        Advance(now);
        if (clicks.Count == 4) clicks.RemoveAt(0);
        double mouseY = MouseRig.ClickOrigin.Y + mouseSlideY;
        double below = mouseY;
        // Leave room for the next click on the narrow strip above the mouse.
        for (int i = clicks.Count - 1; i >= 0; i--)
        {
            Bubble prior = clicks[i];
            double y = Position(prior, now).Y;
            double next = Math.Min(prior.StackTo, below - HeightInArt - 4 - y);
            if (next < prior.StackTo)
            {
                prior.StackFrom = StackOffset(prior, now);
                prior.StackTo = next;
                prior.PushedAt = now;
                clicks[i] = prior;
            }
            below = y + next;
        }
        double mouseX = MouseRig.ClickOrigin.X + mouseSlideX;
        clicks.Add(new Bubble { Glyph = button, Born = now, X = mouseX, Y = mouseY, Drift = (button % 3 - 1) * 7 });
        InvalidateVisual();
    }

    private static double StackOffset(Bubble bubble, long now)
    {
        double t = Math.Min(1, Math.Max(0, (now - bubble.PushedAt) / 120.0));
        return bubble.StackTo + (bubble.StackFrom - bubble.StackTo) * (1 - t) * (1 - t);
    }

    private double PickLane(double x, double y, double width)
    {
        double best = 0, bestClearance = -1;
        // Look a short distance ahead so repeated presses can fan out from the very same key.
        foreach (int lane in Lanes)
        {
            double drift = lane + (x - 260) * .24;
            Bubble candidate = new Bubble { Born = clock, X = x, Y = y, Drift = drift };
            Point next = Position(candidate, clock + 190);
            next.X = VisibleCenterX(next.X, width);
            double clearance = double.MaxValue;
            foreach (Bubble prior in active)
            {
                if (clock + 190 - prior.Born >= Lifetime) continue;
                Point other = Position(prior, clock + 190);
                double otherWidth = KeyWidth(prior.Glyph);
                double dx = (VisibleCenterX(other.X, otherWidth) - next.X) / ((otherWidth + width) / 2 + 2);
                double dy = (other.Y - next.Y) / (HeightInArt + 2);
                clearance = Math.Min(clearance, dx * dx + dy * dy);
            }
            if (clearance >= 1) return lane;
            if (clearance > bestClearance) { bestClearance = clearance; best = lane; }
        }
        return best;
    }

    private static double VisibleCenterX(double x, double width)
    {
        double margin = width / 2 + 2;
        return Math.Max(margin, Math.Min(512 - margin, x));
    }

    private static Point Position(Bubble bubble, long at)
    {
        double t = Math.Min(1, Math.Max(0, (at - bubble.Born) / (double)Lifetime));
        double travel = 1 - (1 - t) * (1 - t);
        return new Point(bubble.X + bubble.Drift * travel, bubble.Y - Rise * travel);
    }

    internal void Advance(long now)
    {
        clock = now;
        if (active.Count == 0 && clicks.Count == 0) return;
        while (active.Count > 0 && now - active[0].Born >= Lifetime) active.RemoveAt(0);
        while (clicks.Count > 0 && now - clicks[0].Born >= Lifetime) clicks.RemoveAt(0);
        InvalidateVisual();
    }

    internal void Clear()
    {
        ClearLetters();
        ClearMouse();
    }

    internal void ClearMouse()
    {
        if (clicks.Count == 0) return;
        clicks.Clear();
        InvalidateVisual();
    }

    internal void ClearLetters()
    {
        if (active.Count == 0) return;
        active.Clear();
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if ((active.Count == 0 && clicks.Count == 0) || ActualWidth <= 0 || ActualHeight <= 0) return;
        dc.PushTransform(new ScaleTransform(ActualWidth / 512.0, ActualHeight / 512.0));
        foreach (Bubble bubble in active)
            DrawBubble(dc, bubble, KeyWidth(bubble.Glyph), 0, Cream, Edge, Ink, Glyphs[bubble.Glyph]);
        foreach (Bubble bubble in clicks)
        {
            double width = bubble.Glyph < 3 ? 66 : 81;
            DrawBubble(dc, bubble, width, StackOffset(bubble, clock), Mist, MouseEdge, MouseInk, MouseGlyphs[bubble.Glyph]);
        }
        dc.Pop();
    }

    private void DrawBubble(DrawingContext dc, Bubble bubble, double width, double lift, Brush fill, Pen edge, Brush ink, Geometry glyph)
    {
        double t = Math.Min(1, Math.Max(0, (clock - bubble.Born) / (double)Lifetime));
        double opacity = t < .10 ? .55 + t * 4.5 : Math.Min(1, (1 - t) / .38);
        Point p = Position(bubble, clock);
        double visibleY = Math.Max(HeightInArt / 2 + 2, Math.Min(512 - HeightInArt / 2 - 4, p.Y + lift));
        dc.PushOpacity(opacity);
        dc.PushTransform(new TranslateTransform(VisibleCenterX(p.X, width), visibleY));
        dc.DrawRoundedRectangle(Shadow, null, new Rect(-width / 2, -HeightInArt / 2 + 3, width, HeightInArt), 15, 15);
        dc.DrawRoundedRectangle(fill, edge, new Rect(-width / 2, -HeightInArt / 2, width, HeightInArt), 15, 15);
        dc.DrawGeometry(ink, null, glyph);
        dc.Pop();
        dc.Pop();
    }
}
