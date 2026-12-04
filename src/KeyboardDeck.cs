using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Layout coordinates are in the seated cat's reading order. Row zero is closest to its body.
internal sealed class KeyboardDeck
{
    private sealed class Key
    {
        internal readonly string Legend;
        internal readonly double Start, Units;
        internal readonly int Row;
        internal Key(string legend, double start, double units, int row)
        {
            Legend = legend; Start = start; Units = units; Row = row;
        }
        internal Point Center { get { return Project(Start + Units / 2, Row + .42); } }
    }

    private static readonly List<Key> Keys = new List<Key>();
    private static readonly Dictionary<string, Key> Positions = new Dictionary<string, Key>();
    private static readonly Typeface Face = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal,
                                                         FontWeights.SemiBold, FontStretches.Normal);
    // Only the lower edge of each resting paw intersects the replaceable top panel.
    private static readonly Geometry LeftRest = Geometry.Parse(
        "M 183,366 L 265,366 C 266,380 261,387 252,391 C 248,393 244,393 238,394 " +
        "C 231,398 220,397 213,394 C 205,394 200,391 196,388 C 190,384 187,379 187,372 Z");
    private static readonly Geometry RightRest = Geometry.Parse(
        "M 289,363 L 371,363 C 371,374 368,381 359,386 C 354,390 347,391 340,391 " +
        "C 331,395 318,394 311,390 C 304,389 297,385 294,378 C 292,373 291,368 292,364 Z");
    private static readonly Geometry Faceplate = Geometry.Parse(
        "M 150,375.3 L 386.9,375.3 Q 391,375.2 392.4,380 L 410.4,440.9 " +
        "Q 411.7,445.5 406,445.5 L 127.6,445.5 Q 122.2,445.5 123.8,440.7 L 144.3,380 Q 146,375.4 150,375.3 Z");
    private readonly Dictionary<BitmapSource,BitmapSource> composites = new Dictionary<BitmapSource,BitmapSource>();
    private readonly DrawingGroup board;

    static KeyboardDeck()
    {
        AddRow(0, "Ctrl Win Alt SPACE Alt Fn Menu Ctrl", 1.25,1.25,1.25,6.25,1.25,1.25,1.25,1.25);
        AddRow(1, "Shift Z X C V B N M , . / Shift", 2.25,1,1,1,1,1,1,1,1,1,1,2.75);
        AddRow(2, "Caps A S D F G H J K L ; ' Enter", 1.75,1,1,1,1,1,1,1,1,1,1,1,2.25);
        AddRow(3, "Tab Q W E R T Y U I O P [ ] \\", 1.5,1,1,1,1,1,1,1,1,1,1,1,1,1.5);
        AddRow(4, "Esc 1 2 3 4 5 6 7 8 9 0 - = Bksp Del", 1,1,1,1,1,1,1,1,1,1,1,1,1,1.15,.85);
        LeftRest.Freeze(); RightRest.Freeze(); Faceplate.Freeze();
    }

    private static void AddRow(int row, string labels, params double[] widths)
    {
        string[] words = labels.Split(' ');
        double u = 0;
        for(int i=0;i<words.Length;i++)
        {
            Key key = new Key(words[i], u, widths[i], row);
            Keys.Add(key); Positions[words[i]] = key; u += widths[i];
        }
        if (Math.Abs(u - 15) > .0001) throw new InvalidOperationException("Keyboard row width mismatch");
    }

    private static Point Project(double u, double r)
    {
        double t = r / 5.0;
        double depth = t * (.86 + .14 * t);
        double left = 145.5 - depth * 21.0, right = 390.8 + depth * 19.1;
        return new Point(right - u / 15 * (right - left), 376.7 + 67.35 * depth);
    }

    internal static bool TryLetterPosition(int virtualKey, out Point point)
    {
        if(virtualKey >= 'A' && virtualKey <= 'Z') { point = Positions[((char)virtualKey).ToString()].Center; return true; }
        point = new Point(); return false;
    }
    internal static bool TryPosition(string legend, bool rightSide, out Point point)
    {
        Key key;
        if (Positions.TryGetValue(legend, out key))
        {
            // Rows are stored in the cat's left-to-right order. Positions holds the last match.
            if (!rightSide && (legend == "Shift" || legend == "Ctrl" || legend == "Alt"))
                key = Keys.Find(delegate(Key item) { return item.Legend == legend; });
            point = key.Center;
            return true;
        }
        point = new Point();
        return false;
    }
    internal static Point Backspace { get { return Positions["Bksp"].Center; } }
    internal static Point ForwardDelete { get { return Positions["Del"].Center; } }
    internal static Point Space { get { return Positions["SPACE"].Center; } }
    internal static Point Tab { get { return Positions["Tab"].Center; } }
    internal static Point Enter { get { return Positions["Enter"].Center; } }
    internal static Point Escape { get { return Positions["Esc"].Center; } }

    private static Brush Brush(string hex) { return (Brush)new BrushConverter().ConvertFromString(hex); }
    private static Brush Fade(string near, string far)
    {
        return new LinearGradientBrush((Color)ColorConverter.ConvertFromString(near),
                                       (Color)ColorConverter.ConvertFromString(far), 80);
    }

    private static Geometry RoundedCap(double start, double end, double top, double bottom, double inset)
    {
        double radius = Math.Min(.12, (end - start) * .15);
        var path = new StreamGeometry();
        using (var g = path.Open())
        {
            g.BeginFigure(Project(start+radius+inset,top), true,true);
            g.LineTo(Project(end-radius-inset,top),true,false);
            g.QuadraticBezierTo(Project(end-inset,top),Project(end-inset+.014,top+.13),true,false);
            g.LineTo(Project(end,bottom-.13),true,false);
            g.QuadraticBezierTo(Project(end+.008,bottom),Project(end-radius,bottom),true,false);
            g.LineTo(Project(start+radius,bottom),true,false);
            g.QuadraticBezierTo(Project(start-.008,bottom),Project(start,bottom-.13),true,false);
            g.LineTo(Project(start+inset-.014,top+.13),true,false);
            g.QuadraticBezierTo(Project(start+inset,top),Project(start+radius+inset,top),true,false);
        }
        path.Freeze(); return path;
    }

    internal KeyboardDeck()
    {
        board = new DrawingGroup();
        Brush tray = Fade("#5a514c","#776c64"), cap = Fade("#fff9ef","#e9ded3"),
              side = Fade("#d4c8ba","#b6a99d"), honey = Fade("#f4cf91","#e1b16e"),
              amberEdge = Fade("#d7ac70","#a57948"), legend = Brush("#847a70");
        Pen keyline = new Pen(Brush("#71685e"), .52), spaceLine = new Pen(Brush("#846540"), .56);
        using (DrawingContext dc = board.Open())
        {
            dc.DrawGeometry(tray, null, Faceplate);
            foreach(Key key in Keys)
            {
                bool space = key.Legend == "SPACE";
                double u = key.Start+.035, end=key.Start+key.Units-.035;
                double top=key.Row+.015, bottom=key.Row+.98;
                dc.DrawGeometry(space ? amberEdge : side, space ? spaceLine : keyline,
                    RoundedCap(u, end, top+.035, bottom,.045));
                dc.DrawGeometry(space ? honey : cap, null,
                    RoundedCap(u+.055,end-.055,top+.015,bottom-.255,.045));
                if (space) continue;
                Point p = key.Center;
                string text=key.Legend;
                var f = new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,Face,
                    text.Length>1 ? 5.4 : 6.3, legend, 1);
                dc.PushTransform(new TranslateTransform(p.X,p.Y-.45));
                dc.PushTransform(new ScaleTransform(-1,-.78));
                dc.DrawText(f,new Point(-f.Width/2,-f.Height/2));
                dc.Pop(); dc.Pop();
            }
        }
        board.Freeze();
    }

    internal BitmapSource Apply(BitmapSource plate, Pose pose)
    {
        BitmapSource ready;
        if (composites.TryGetValue(plate,out ready)) return ready;
        Geometry visible = Faceplate;
        // Typing and gripping draw the active foreleg in a separate mesh after the keyboard.
        if (pose != Pose.Left && pose != Pose.Mouse && pose != Pose.TypingWithMouse)
            visible = new CombinedGeometry(GeometryCombineMode.Exclude,visible,LeftRest);
        if (pose != Pose.Right && pose != Pose.TypingWithMouse)
            visible = new CombinedGeometry(GeometryCombineMode.Exclude,visible,RightRest);
        DrawingVisual v = new DrawingVisual();
        using(DrawingContext dc=v.RenderOpen())
        {
            dc.DrawImage(plate,new Rect(0,0,512,512));
            dc.PushClip(visible);
            dc.DrawDrawing(board);
            dc.Pop();
        }
        var bmp=new RenderTargetBitmap(512,512,96,96,PixelFormats.Pbgra32);
        bmp.Render(v); bmp.Freeze(); composites.Add(plate,bmp); return bmp;
    }
}
