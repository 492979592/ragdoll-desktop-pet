using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

// The unoccupied mouse slides as one rigid object. The gripping pose keeps its paw and mouse
// on the same mesh, with a fixed shoulder and progressively more motion towards the wrist.
internal sealed class MouseRig
{
    private const int Size = 512, Cols = 18, Rows = 17;
    // Fit the mouse beside the back corner of the keyboard, within reach of the resting shoulder.
    private const double ChestCenterX = 276, MouseX = 87, MouseY = 385, MouseScale = .82;
    internal static readonly Point ClickOrigin = PlaceOnDesk(450, 386, 1);
    private readonly Int32Rect gripBounds = new Int32Rect(305,280,194,174);
    private readonly Int32Rect freeBounds = new Int32Rect(407,378,88,77);
    private readonly Dictionary<BitmapSource,BitmapSource> clear = new Dictionary<BitmapSource,BitmapSource>();
    private readonly Dictionary<Pose,BitmapSource> gripPlates = new Dictionary<Pose,BitmapSource>();
    private readonly DiffuseMaterial held, free;
    private readonly MeshGeometry3D mesh = new MeshGeometry3D();
    private readonly Point3D[] verts = new Point3D[(Cols + 1) * (Rows + 1)];
    private readonly Point[] grid = new Point[(Cols + 1) * (Rows + 1)];
    private bool gripping, dirty = true;
    internal bool IsGripping { get { return gripping; } }
    private double offsetX, offsetY;
    internal readonly GeometryModel3D Model = new GeometryModel3D();

    internal MouseRig(Artwork art, BitmapSource rightForelegRemoved, BitmapSource bothForelegsRemoved)
    {
        BitmapSource idle = art.Frames[Pose.Idle];
        byte[] loose = Pixels(idle);
        byte[] freeSprite = new byte[freeBounds.Width * freeBounds.Height * 4];
        for (int y=freeBounds.Y; y<freeBounds.Y+freeBounds.Height; y++)
        for (int x=freeBounds.X; x<freeBounds.X+freeBounds.Width; x++)
            if (InMouseArea(x,y)) Buffer.BlockCopy(loose,(Size*y+x)*4,freeSprite,((y-freeBounds.Y)*freeBounds.Width+x-freeBounds.X)*4,4);
        free = Material(freeBounds.Width,freeBounds.Height,freeSprite);

        byte[] original = Pixels(art.Frames[Pose.Mouse]);
        byte[] behind = Pixels(ClearMouse(idle));
        byte[] gripSprite = new byte[gripBounds.Width * gripBounds.Height * 4];
        // At the shoulder follow the join under the ruff. At the keyboard follow the bottom
        // edge of the forearm so that the keys beneath it can be revealed as the hand moves.
        Geometry boundary = Geometry.Parse("M 318,324 C 325,315 332,307 341,301 C 349,296 356,291 362,285 C 368,286 375,295 379,300 C 386,307 390,319 397,329 C 402,336 410,341 419,345 C 429,350 438,357 445,362 C 453,367 462,370 468,376 C 478,381 485,391 487,398 L 495,453 L 425,453 L 413,432 L 409,408 C 408,403 408,399 405,396 C 400,391 398,386 394,382 C 390,378 387,376 382,375 C 373,374 364,375 356,374 C 343,374 335,369 329,362 C 324,358 322,351 319,345 C 315,338 316,331 318,324 Z");
        boundary.Freeze();
        DrawingVisual visual = new DrawingVisual();
        using (DrawingContext dc=visual.RenderOpen()) dc.DrawGeometry(Brushes.White,null,boundary);
        RenderTargetBitmap maskImage=new RenderTargetBitmap(Size,Size,96,96,PixelFormats.Pbgra32);
        maskImage.Render(visual);
        byte[] mask = Pixels(maskImage);
        for (int y=gripBounds.Y; y<gripBounds.Y+gripBounds.Height; y++)
        for (int x=gripBounds.X; x<gripBounds.X+gripBounds.Width; x++)
        {
            int s=(Size*y+x)*4, d=((y-gripBounds.Y)*gripBounds.Width+x-gripBounds.X)*4;
            double clip=mask[s+3]/255.0;
            // Keep every fine outline where the lifted arm projects beyond the seated body's
            // silhouette, including subpixel fur. A hand-drawn boundary alone misses that fringe.
            if (x>403 && y>339 && behind[s+3]<28) clip=1;
            // Once the palm clears the keyboard edge there is an actual transparent gap.
            // Exclude the keyboard rim from the moving layer on both sides of that seam.
            if (y>=395 && x<406+(y-395)*.28) clip=0;
            if (y>=404) clip=InMouseArea(x,y)?1:0;
            if (clip==0) continue;
            // Feather the skin join inside the fixed shoulder, without fading the exterior silhouette.
            double upper = ((x-326)*.58+(y-293)*.68)/28;
            clip *= Smooth(upper);
            // Where the elbow exits from behind the flank, a few stray body hairs are visible
            // just above the sloping forearm. Leave those hairs on the torso instead of the wrist.
            double pigment=clip;
            if (x>425 && y<379) pigment*=Smooth((y-(338+(x-410)*.64)+.8)/2);
            for (int c=0;c<4;c++) gripSprite[d+c]=(byte)Math.Round(original[s+c]*pigment);
        }
        BitmapSource gripPlate=ClearMouse(rightForelegRemoved);
        byte[] basePixels=Pixels(gripPlate);
        gripPlates[Pose.Mouse]=gripPlate;
        gripPlates[Pose.TypingWithMouse]=ClearMouse(bothForelegsRemoved);
        gripPlates[Pose.Blink]=WithPettingFace(basePixels,art.Frames[Pose.Blink]);
        gripPlates[Pose.Pet]=WithPettingFace(basePixels,art.Frames[Pose.Pet]);
        held=GripMaterial(gripSprite);
        PointCollection uv=new PointCollection(grid.Length);
        Int32Collection triangles=new Int32Collection(Cols*Rows*6);
        for (int row=0;row<=Rows;row++)
        for (int col=0;col<=Cols;col++)
        {
            int i=row*(Cols+1)+col;
            uv.Add(grid[i]=new Point(1.0-(double)col/Cols,(double)row/Rows));
            if (row==Rows || col==Cols) continue;
            int below=i+Cols+1;
            triangles.Add(i);triangles.Add(below);triangles.Add(i+1);
            triangles.Add(i+1);triangles.Add(below);triangles.Add(below+1);
        }
        uv.Freeze();triangles.Freeze();
        mesh.TextureCoordinates=uv;mesh.TriangleIndices=triangles;
        Model.Geometry=mesh;Model.Material=free;
    }

    private static byte[] Pixels(BitmapSource source)
    {
        byte[] rgba=new byte[Size*Size*4];
        BitmapSource bitmap=source.Format==PixelFormats.Pbgra32?source:new FormatConvertedBitmap(source,PixelFormats.Pbgra32,null,0);
        bitmap.CopyPixels(rgba,Size*4,0);
        return rgba;
    }

    private static BitmapSource Bitmap(int width,int height,byte[] rgba)
    {
        BitmapSource image=BitmapSource.Create(width,height,96,96,PixelFormats.Pbgra32,null,rgba,width*4);
        image.Freeze();return image;
    }

    private static BitmapSource WithPettingFace(byte[] lowerBody,BitmapSource expression)
    {
        // Keep the ears and eyelids from the petting art, blending into the gripping pose in the chest ruff.
        byte[] rgba=Pixels(expression);
        const int first=231, last=279, stride=Size*4;
        for(int y=first;y<last;y++)
        {
            double mix=Smooth((double)(y-first)/(last-first));
            for(int i=y*stride;i<(y+1)*stride;i++) rgba[i]=(byte)Math.Round(rgba[i]+(lowerBody[i]-rgba[i])*mix);
        }
        Buffer.BlockCopy(lowerBody,last*stride,rgba,last*stride,rgba.Length-last*stride);
        return Bitmap(Size,Size,rgba);
    }

    private static DiffuseMaterial Material(int width,int height,byte[] rgba)
    {
        ImageBrush brush=new ImageBrush(Bitmap(width,height,rgba)){Stretch=Stretch.Fill};
        brush.Freeze();DiffuseMaterial result=new DiffuseMaterial(brush);result.Freeze();return result;
    }

    private DiffuseMaterial GripMaterial(byte[] pixels)
    {
        Rect bounds = new Rect(gripBounds.X, gripBounds.Y, gripBounds.Width, gripBounds.Height);
        BitmapSource grip = Bitmap(gripBounds.Width, gripBounds.Height, pixels);
        // Follow the contact line below the toes, leaving the wheel and casing on the base drawing.
        Geometry fur = Geometry.Parse("M 305,280 H 499 V 387 H 477 C 478,395 476,401 470,405 " +
            "C 466,411 461,411 458,411 C 452,416 444,414 439,411 " +
            "C 431,414 423,411 417,405 C 412,402 407,400 405,398 H 305 Z");
        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.PushTransform(new TranslateTransform(-bounds.X, -bounds.Y));
            dc.PushClip(fur);
            dc.DrawImage(grip, bounds);
            dc.Pop(); dc.Pop();
        }
        int width = gripBounds.Width, height = gripBounds.Height;
        var limb = new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        limb.Render(visual);
        byte[] paw = new byte[pixels.Length], result = (byte[])pixels.Clone();
        limb.CopyPixels(paw,width*4,0);
        // Work in axes along and across the foreleg. Keep its shoulder fixed and widen the wrist
        // continuously into the palm, so there is only one outline throughout the bend.
        const double alongX = .7880107536, alongY = .6156614753;
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            double ax = bounds.X + x, ay = bounds.Y + y;
            double amount = Smooth(((ax-354)*alongX + (ay-325)*alongY - 6) / 70);
            if (amount <= 0) continue;
            double px = ax - 444 - 5*amount, py = ay - 388 + 3*amount;
            double along = (px*alongX + py*alongY) / (1 + .08*amount);
            double across = (-px*alongY + py*alongX) / (1 + .58*amount);
            double sx = 444 + along*alongX - across*alongY - bounds.X;
            double sy = 388 + along*alongY + across*alongX - bounds.Y;
            // The paw lies flat on the button; keep the row of toes level as the wrist turns.
            double palm = Smooth(((ax-354)*alongX + (ay-325)*alongY - 60) / 29);
            sx += palm * (444 + px/1.31 - bounds.X - sx);
            sy += palm * (388 + py/1.26 - bounds.Y - sy);
            if (sx < 0 || sy < 0 || sx >= width-1 || sy >= height-1) continue;
            int ix = (int)sx, iy = (int)sy, j = 4*(iy*width + ix), dest = 4*(y*width + x);
            double fx = sx-ix, fy = sy-iy, background = 0;
            for (int c=3; c>=0; c--)
            {
                double top = paw[j+c]*(1-fx) + paw[j+4+c]*fx;
                double bottom = paw[j+width*4+c]*(1-fx) + paw[j+width*4+4+c]*fx;
                double value = top*(1-fy) + bottom*fy;
                if (c==3) background=1-value/255;
                result[dest+c]=(byte)Math.Round(value+background*pixels[dest+c]);
            }
        }
        return Material(width,height,result);
    }
    private static bool InMouseArea(int x,int y)
    {
        // The original loose mouse is separated from the keyboard and fur by a transparent gap.
        if (y<381 || y>450) return false;
        double left=y<394 ? 420-(y-381)*.55 : 413+Math.Max(0,y-402)*.18;
        return x>=left && x<=492;
    }

    private BitmapSource ClearMouse(BitmapSource source)
    {
        BitmapSource cached;
        if (clear.TryGetValue(source,out cached)) return cached;
        byte[] rgba=Pixels(source);
        for(int y=freeBounds.Y;y<freeBounds.Y+freeBounds.Height;y++)
        for(int x=freeBounds.X;x<freeBounds.X+freeBounds.Width;x++)
            if(InMouseArea(x,y)) Array.Clear(rgba,(Size*y+x)*4,4);
        cached=Bitmap(Size,Size,rgba);clear.Add(source,cached);return cached;
    }

    internal BitmapSource Select(BitmapSource ordinary,Pose pose)
    {
        BitmapSource gripPlate;
        bool grip=gripPlates.TryGetValue(pose,out gripPlate);
        if(gripping!=grip)
        {
            gripping=grip;dirty=true;Model.Material=grip?held:free;
        }
        return grip?gripPlate:ClearMouse(ordinary);
    }

    // The case slides between the canvas edge and the keyboard's front-left corner.
    internal static double LimitSlideX(double x)
    {
        return Math.Max(-10,Math.Min(10,x));
    }

    internal static double LimitSlideY(double y)
    {
        return Math.Max(-9,Math.Min(9,y));
    }

    internal void SetOffset(double x,double y)
    {
        // The hand and mouse remain inside the original transparent 512x512 window at all extremes.
        x=LimitSlideX(x);y=LimitSlideY(y);
        if(Math.Abs(offsetX-x)<.025 && Math.Abs(offsetY-y)<.025)return;
        offsetX=x;offsetY=y;dirty=true;
    }

    private static double Smooth(double v)
    {
        v=Math.Max(0,Math.Min(1,v));return v*v*(3-2*v);
    }

    private static Point PlaceOnDesk(double x, double y, double reach)
    {
        double shoulderX = 2 * ChestCenterX - x;
        double mouseX = MouseX + (450 - x) * MouseScale;
        double mouseY = MouseY + (y - 400) * MouseScale;
        return new Point(shoulderX + (mouseX - shoulderX) * reach, y + (mouseY - y) * reach);
    }

    internal void Apply(Func<Point,Point> bodyDeform)
    {
        if(!dirty && !gripping)return;
        dirty=false;
        Int32Rect b=gripping?gripBounds:freeBounds;
        for(int i=0;i<verts.Length;i++)
        {
            double x=b.X+grid[i].X*b.Width, y=b.Y+grid[i].Y*b.Height;
            double w=gripping?Smooth(((x-344)*.84+(y-308)*.59)/82):1;
            Point point = PlaceOnDesk(x, y, w);
            Point desk = new Point(point.X / Size, point.Y / Size);
            Point pose=gripping?bodyDeform(desk):desk;
            verts[i]=new Point3D(pose.X-.5+offsetX*w/Size,.5-pose.Y-offsetY*w/Size,.0006);
        }
        Point3DCollection positions=new Point3DCollection(verts);positions.Freeze();mesh.Positions=positions;
    }
}
