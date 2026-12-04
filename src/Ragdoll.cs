using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: AssemblyTitle("布偶猫桌宠")]
[assembly: AssemblyDescription("会陪你打字、会在摸头时眯眼的布偶猫")]
[assembly: AssemblyProduct("布偶猫桌宠")]
[assembly: AssemblyVersion("1.10.0.0")]

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool checkOnly = args.Length == 1 && args[0] == "--check-assets";
        try
        {
            bool first;
            using (Mutex single = new Mutex(false, @"Local\RagdollDesktopPet.14323544-2824-4467-b915-148a73aa72b1", out first))
            {
                if (!checkOnly && !first) return 0;
                Artwork artwork = new Artwork();
                if (!checkOnly) new Application().Run(new PetWindow(artwork));
                return 0;
            }
        }
        catch (Exception error)
        {
            if (!checkOnly) MessageBox.Show(error.Message, "布偶猫桌宠", MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
    }
}

internal enum Pose { Idle, Left, Right, Mouse, Pet, Blink, Drowsy, Sleep, TypingWithMouse }

internal sealed class Artwork
{
    internal readonly Dictionary<Pose, BitmapSource> Frames = new Dictionary<Pose, BitmapSource>();
    internal readonly BitmapSource LeftIris, RightIris, LeftAperture, RightAperture;
    internal readonly double HeadX, HeadY, RadiusX, RadiusY;
    internal readonly double Aspect;

    internal Artwork()
    {
        Assembly assembly = Assembly.GetExecutingAssembly();
        foreach (Pose pose in Enum.GetValues(typeof(Pose)))
        {
            if (pose == Pose.Drowsy) Frames.Add(pose, Frames[Pose.Blink]);
            else if (pose == Pose.Sleep) Frames.Add(pose, Frames[Pose.Pet]);
            else if (pose == Pose.TypingWithMouse) Frames.Add(pose, Frames[Pose.Idle]);
            else Frames.Add(pose, FurOutline.Apply(ReadImage(assembly, pose.ToString().ToLowerInvariant() + ".png"), pose));
        }
        LeftIris = ReadImage(assembly, "gaze-left.png");
        RightIris = ReadImage(assembly, "gaze-right.png");
        LeftAperture = ReadImage(assembly, "aperture-left.png");
        RightAperture = ReadImage(assembly, "aperture-right.png");
        Aspect = Frames[Pose.Idle].PixelWidth / (double)Frames[Pose.Idle].PixelHeight;
        using (Stream file = assembly.GetManifestResourceStream("head.txt"))
        using (StreamReader reader = new StreamReader(file))
        {
            string[] values = reader.ReadToEnd().Trim().Split(',');
            HeadX = double.Parse(values[0], CultureInfo.InvariantCulture);
            HeadY = double.Parse(values[1], CultureInfo.InvariantCulture);
            RadiusX = double.Parse(values[2], CultureInfo.InvariantCulture);
            RadiusY = double.Parse(values[3], CultureInfo.InvariantCulture);
        }
    }

    private BitmapSource ReadImage(Assembly assembly, string name)
    {
        using (Stream file = assembly.GetManifestResourceStream(name))
        {
            if (file == null) throw new InvalidDataException("缺少角色图层 " + name);
            BitmapFrame frame = BitmapFrame.Create(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (Frames.Count > 0 && (frame.PixelWidth != Frames[Pose.Idle].PixelWidth || frame.PixelHeight != Frames[Pose.Idle].PixelHeight))
                throw new InvalidDataException("角色图层尺寸不一致 " + name);
            frame.Freeze();
            return frame;
        }
    }

    internal bool IsHead(double x, double y)
    {
        double a = (x - HeadX) / RadiusX;
        double b = (y - HeadY) / RadiusY;
        return a * a + b * b <= 1;
    }
}

internal sealed class PetWindow : Window
{
    private readonly Artwork artwork;
    private readonly BodyRig rig;
    private readonly LetterBubbles bubbles = new LetterBubbles();
    private readonly MenuItem bubbleOption = new MenuItem { Header = "显示键盘气泡", IsCheckable = true, IsChecked = true };
    private readonly MenuItem mouseBubbleOption = new MenuItem { Header = "显示鼠标气泡", IsCheckable = true, IsChecked = true };
    private int mouseButtonsDown;
    private bool capsOn, capsHeld, leftShift, rightShift;
    private int bubbleGeneration;
    private Vector gaze;
    private double pointerX, pointerY, targetX, targetY, headX, headY, rub, sleepDepth;
    private const long SleepAfter = 60000, DrowsyDuration = 1600;
    private sealed class IdleGesture
    {
        internal readonly string Name, Label;
        internal readonly int Duration;
        internal IdleGesture(string name, string label, int duration)
        {
            Name = name; Label = label; Duration = duration;
        }
    }
    private static readonly IdleGesture[] IdleActions = {
        new IdleGesture("EarFlick", "抖抖耳朵", 760),
        new IdleGesture("HeadTilt", "歪头听一听", 1900),
        new IdleGesture("HeadShake", "摇头", 850),
        new IdleGesture("Stretch", "伸懒腰", 2250),
        new IdleGesture("BodyShake", "抖毛", 1050)
    };
    private readonly Random idleRandom = new Random();
    private IdleGesture idleGesture;
    private int nextIdleAction;
    private long nextBlinkAt = -1;
    private long nextIdleAfter, idleStarted, previousIdleFor;
    private long lastActivityAt, mouseButtonAt = -10000;
    private bool havePointer;
    private bool pointerNear;
    private long nearbyMotionAt = -10000;
    private Native.PixelPoint previousPointer;
    private double pendingMouseX, pendingMouseY, drawnMouseX, drawnMouseY;
    private long lastBodyAt = -1;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly DispatcherTimer timer = new DispatcherTimer();
    private readonly DispatcherTimer recoveryTimer = new DispatcherTimer(DispatcherPriority.Normal);
    private int lastFrameTick;
    private IntPtr sessionWindow;
    private readonly ContextMenu menu = new ContextMenu();
    private readonly List<MenuItem> sizes = new List<MenuItem>();
    private readonly IntPtr inputBuffer = Marshal.AllocHGlobal(128);
    private readonly uint headerSize = (uint)Marshal.SizeOf(typeof(Native.RawHeader));
    private HwndSource source;
    private Pose pose = Pose.Idle;
    private Pose keyPose = Pose.Right;
    private double strikeX = 320, strikeY = 407;
    private int strikeKey;
    private bool strikeHeld, repeatingStrike, typingWithMouse;
    private long strokeAt = -10000;
    private long nextRepeatBubbleAt;
    private long keyAt = -10000, mouseAt = -10000, headEnteredAt = -1, lastHeadAt = -1000, petStartedAt;
    private bool petting, dragging;
    private long lastGazeAt = -1;
    private int reportedGazeX = int.MinValue, reportedGazeY = int.MinValue;
    private Native.PixelPoint dragStart;
    private Native.Rect dragBounds;

    internal PetWindow(Artwork artwork)
    {
        this.artwork = artwork;
        rig = new BodyRig(artwork);
        nextIdleAction = idleRandom.Next(IdleActions.Length);
        nextIdleAfter = idleRandom.Next(5500, 9001);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Title = PoseLabel(Pose.Idle);
        Width = 240;
        Height = Width / artwork.Aspect;
        Left = SystemParameters.WorkArea.Left + 22;
        Top = SystemParameters.WorkArea.Bottom - Height - 16;

        Grid canvas = new Grid { Background = Brushes.Transparent };
        RenderOptions.SetBitmapScalingMode(canvas, BitmapScalingMode.HighQuality);
        canvas.Children.Add(rig.View);
        canvas.Children.Add(bubbles);
        Content = canvas;
        AutomationProperties.SetName(this, Title);
        MouseLeftButtonDown += StartDrag;
        MouseLeftButtonUp += EndDrag;
        LostMouseCapture += delegate { dragging = false; };
        MouseMove += UpdateDrag;
        MouseRightButtonUp += delegate(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            menu.PlacementTarget = this;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen = true;
        };

        MenuItem sizeMenu = new MenuItem { Header = "桌宠大小" };
        foreach (int width in new[] { 180, 240, 320 })
        {
            int nextWidth = width;
            string label = width == 180 ? "小" : width == 240 ? "中" : "大";
            MenuItem item = new MenuItem { Header = label, IsCheckable = true, IsChecked = width == (int)Width };
            item.Click += delegate { SetPetSize(nextWidth, item); };
            sizeMenu.Items.Add(item);
            sizes.Add(item);
        }
        menu.Items.Add(sizeMenu);
        bubbleOption.Unchecked += delegate { bubbleGeneration++; bubbles.ClearLetters(); };
        menu.Items.Add(bubbleOption);
        mouseBubbleOption.Unchecked += delegate { bubbles.ClearMouse(); };
        menu.Items.Add(mouseBubbleOption);
        menu.Items.Add(new Separator());
        MenuItem exit = new MenuItem { Header = "退出布偶猫" };
        exit.Click += delegate { Close(); };
        menu.Items.Add(exit);

        timer.Interval = TimeSpan.FromMilliseconds(32);
        timer.Tick += UpdatePose;
        recoveryTimer.Interval = TimeSpan.FromMilliseconds(300);
        recoveryTimer.Tick += RecoverWindow;
        Loaded += delegate { ClampToMonitor(); lastFrameTick = Environment.TickCount; timer.Start(); };
        Closed += delegate
        {
            bubbleGeneration++;
            recoveryTimer.Stop();
            timer.Stop();
            if (source != null) source.RemoveHook(OnMessage);
            Marshal.FreeHGlobal(inputBuffer);
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        source = (HwndSource)PresentationSource.FromVisual(this);
        capsOn = (Native.GetKeyState(0x14) & 1) != 0;
        capsHeld = Native.GetAsyncKeyState(0x14) < 0;
        leftShift = Native.GetAsyncKeyState(0xA0) < 0;
        rightShift = Native.GetAsyncKeyState(0xA1) < 0;
        // Do not steal focus from the program into which the user is typing.
        int styles = Native.GetWindowLong(source.Handle, -20);
        Native.SetWindowLong(source.Handle, -20, styles | 0x08000000 | 0x80);
        source.AddHook(OnMessage);
        Native.RawDevice[] devices = {
            new Native.RawDevice { Page = 1, Usage = 2, Flags = 0x100, Target = source.Handle },
            new Native.RawDevice { Page = 1, Usage = 6, Flags = 0x100, Target = source.Handle }
        };
        if (!Native.RegisterRawInputDevices(devices, (uint)devices.Length, (uint)Marshal.SizeOf(typeof(Native.RawDevice))))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        if (Native.WTSRegisterSessionNotification(source.Handle, 0)) sessionWindow = source.Handle;
    }

    private void QueueRecovery()
    {
        if (IsLoaded && !Dispatcher.HasShutdownStarted && !recoveryTimer.IsEnabled) recoveryTimer.Start();
    }

    private void RecoverWindow(object sender, EventArgs args)
    {
        recoveryTimer.Stop();
        var app = Application.Current;
        if (app == null || app.MainWindow != this || !IsLoaded || Dispatcher.HasShutdownStarted) return;
        Native.Rect bounds;
        bool haveBounds = Native.GetWindowRect(source.Handle, out bounds);
        PetWindow next = null;
        try
        {
            // A new HWND also supplies a fresh WPF composition target, scene, timer and raw-input sink.
            next = new PetWindow(artwork) {
                Left = Left, Top = Top, Width = Width, Height = Height,
                Topmost = Topmost, Opacity = Opacity, IsHitTestVisible = IsHitTestVisible
            };
            next.bubbleOption.IsChecked = bubbleOption.IsChecked;
            next.mouseBubbleOption.IsChecked = mouseBubbleOption.IsChecked;
            for (int i = 0; i < sizes.Count; i++) next.sizes[i].IsChecked = sizes[i].IsChecked;
            next.Show();
            if (haveBounds)
                Native.SetWindowPos(next.source.Handle, IntPtr.Zero, bounds.Left, bounds.Top,
                    bounds.Right - bounds.Left, bounds.Bottom - bounds.Top, 0x14); // no activation or z-order change
            next.ClampToMonitor();
        }
        catch (ExternalException)
        {
            // The input desktop or display device can still be unavailable early in resume.
            if (next != null) next.Close();
            recoveryTimer.Interval = TimeSpan.FromSeconds(3);
            QueueRecovery();
            return;
        }
        app.MainWindow = next;
        menu.IsOpen = false;
        Close();
    }

    private IntPtr OnMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        long reason = wParam.ToInt64();
        if (message == 0x0218 && (reason == 6 || reason == 7 || reason == 18)) // WM_POWERBROADCAST: critical, resume, automatic
            QueueRecovery();
        if (message == 0x02B1 && (reason == 1 || reason == 3 || reason == 8)) // current session: console/remote connect or unlock
            QueueRecovery();
        if (message == 0x0002 && sessionWindow != IntPtr.Zero) // WM_DESTROY
        {
            Native.WTSUnRegisterSessionNotification(sessionWindow);
            sessionWindow = IntPtr.Zero;
        }
        if (message == 0x007E) Dispatcher.BeginInvoke(new Action(ClampToMonitor)); // WM_DISPLAYCHANGE
        if (message != 0x00FF) return IntPtr.Zero;
        uint size = 128;
        uint count = Native.GetRawInputData(lParam, 0x10000003, inputBuffer, ref size, headerSize);
        if (count == uint.MaxValue || count < headerSize) return IntPtr.Zero;
        int type = Marshal.ReadInt32(inputBuffer);
        long now = clock.ElapsedMilliseconds;
        if (type == 0 && count >= headerSize + 6)
        {
            int flags = (ushort)Marshal.ReadInt16(inputBuffer, (int)headerSize + 4);
            if (flags != 0) RecordMouseButtons(flags, now);
        }
        if (type == 1 && count >= headerSize + 8)
        {
            int offset = (int)headerSize;
            int scan = (ushort)Marshal.ReadInt16(inputBuffer, offset);
            int flags = (ushort)Marshal.ReadInt16(inputBuffer, offset + 2);
            int key = (ushort)Marshal.ReadInt16(inputBuffer, offset + 6);
            HandleKeyboardInput(key, scan, flags, now);
        }
        return IntPtr.Zero; // WPF/DefWindowProc completes WM_INPUT cleanup.
    }

    private void RecordMouseButtons(int flags, long now)
    {
        lastActivityAt = mouseButtonAt = now;
        // RAWMOUSE assigns one down/up pair of bits to each button. Wheel deltas use other bits.
        for (int button = 0; button < 5; button++)
        {
            int down = 1 << (2 * button), held = 1 << button;
            if ((flags & down) != 0 && (mouseButtonsDown & held) == 0)
            {
                mouseButtonsDown |= held;
                if (mouseBubbleOption.IsChecked && !menu.IsOpen) bubbles.EmitMouse(button, now);
            }
            if ((flags & (down << 1)) != 0) mouseButtonsDown &= ~held;
        }
    }

    private void RecordStrike(int key, int scan, int flags, long now)
    {
        // NumPad Enter and right-hand modifiers can share a virtual key with a different key.
        int physicalKey = scan == 0 ? 0x100000 | key : ((flags & 6) << 16) | scan;
        if ((flags & 1) != 0)
        {
            if (strikeKey == physicalKey) strikeHeld = false;
            return;
        }
        Point position;
        Pose paw;
        bool repeat = strikeHeld && physicalKey == strikeKey;
        if (!repeat) typingWithMouse = false;
        if (!KeyPositions.TryLetter(key, out position, out paw))
        {
            position = KeyboardFeedback.Position(key, scan, flags);
            paw = key == 0x20 ? keyPose : (position.X < KeyboardDeck.Space.X ? Pose.Left : Pose.Right);
        }
        if (!repeat || !repeatingStrike || now - strokeAt >= 112) strokeAt = now;
        repeatingStrike = repeat;
        strikeHeld = true;
        strikeKey = physicalKey;
        strikeX = position.X; strikeY = position.Y;
        keyPose = paw;
        keyAt = lastActivityAt = now;
    }

    private double StrikePressure(long now)
    {
        long age = Math.Max(0, now - strokeAt);
        if (age < 40) return .18 + .82 * age / 40.0;
        if (strikeHeld && !repeatingStrike) return 1;
        return 1 - .88 * Math.Min(1, Math.Max(0, age - 66) / 44.0);
    }

    private void HandleKeyboardInput(int key, int scan, int flags, long pressedAt)
    {
        if (!KeyboardFeedback.IsPhysicalKey(key, scan, flags)) return;
        bool down = (flags & 1) == 0;
        RecordStrike(key, scan, flags, pressedAt);
        if (key == 0x14)
        {
            if (down && !capsHeld) capsOn = !capsOn;
            capsHeld = down;
        }
        if (key == 0x10 || key == 0xA0 || key == 0xA1)
        {
            if (scan == 0x36 || key == 0xA1) rightShift = down;
            else leftShift = down;
        }
        if (!down || !bubbleOption.IsChecked || menu.IsOpen || dragging) return;
        if (repeatingStrike && pressedAt < nextRepeatBubbleAt) return;
        nextRepeatBubbleAt = pressedAt + (key == 0x08 || key == 0x2E ? 190 : 110);
        string label = KeyboardFeedback.Label(key, scan, flags, leftShift || rightShift, capsOn);
        if (string.IsNullOrEmpty(label)) return;
        Point origin = new Point(strikeX, strikeY);
        int generation = bubbleGeneration;
        BubbleFocus.Check(delegate(bool allowed)
        {
            long now = clock.ElapsedMilliseconds;
            if (!allowed || generation != bubbleGeneration || now - pressedAt > 480 || menu.IsOpen || dragging) return;
            bubbles.EmitKey(label, origin, pressedAt);
            bubbles.Advance(now);
        });
    }

    private void UpdatePose(object sender, EventArgs args)
    {
        int frameTick = Environment.TickCount;
        // A dispatcher gap also catches standby configurations that skip the power broadcast.
        bool longGap = unchecked((uint)(frameTick - lastFrameTick)) > 15000;
        lastFrameTick = frameTick;
        if (longGap || source == null || source.IsDisposed || source.CompositionTarget == null)
        {
            QueueRecovery();
            return;
        }
        if (recoveryTimer.IsEnabled) return;
        long now = clock.ElapsedMilliseconds;
        Native.PixelPoint cursor;
        bool head = false;
        if (Native.GetCursorPos(out cursor) && ActualWidth > 0 && ActualHeight > 0)
        {
            // Measure actual pointer travel. Clicking or scrolling in place doesn't draw the cat's gaze.
            bool moved = havePointer && Math.Abs((long)cursor.X - previousPointer.X) + Math.Abs((long)cursor.Y - previousPointer.Y) >= 2;
            if (!havePointer || moved)
            {
                if (moved)
                {
                    Vector delta = new Vector((double)cursor.X - previousPointer.X, (double)cursor.Y - previousPointer.Y);
                    delta = source.CompositionTarget.TransformFromDevice.Transform(delta);
                    RecordMouseTravel(delta.X, delta.Y, now);
                }
                previousPointer = cursor;
                havePointer = true;
            }
            Point p = PointFromScreen(new Point(cursor.X, cursor.Y));
            Point eye = rig.EyeAnchor;
            UpdatePointerTarget(p.X - ActualWidth * eye.X, p.Y - ActualHeight * eye.Y, ActualWidth, moved, now);
            Point original = rig.OriginalPoint(new Point(p.X / ActualWidth, p.Y / ActualHeight));
            head = !dragging && !menu.IsOpen && artwork.IsHead(original.X, original.Y);
        }
        else { pointerNear = false; nearbyMotionAt = -10000; }
        long idleFor = now - lastActivityAt;
        Native.LastInput input = new Native.LastInput { Size = (uint)Marshal.SizeOf(typeof(Native.LastInput)) };
        if (Native.GetLastInputInfo(ref input))
            idleFor = Math.Min(idleFor, (long)unchecked((uint)Environment.TickCount - input.Tick));
        UpdatePet(now, idleFor, head);
    }

    private void UpdatePointerTarget(double dx, double dy, double width, bool moved, long now)
    {
        double distance = Math.Sqrt(dx * dx + dy * dy);
        // A slightly larger exit radius keeps a cursor near the boundary from flickering in and out.
        pointerNear = distance <= width * (pointerNear ? 1.12 : 1.0);
        if (!pointerNear) { nearbyMotionAt = -10000; return; }
        if (moved) nearbyMotionAt = now;
        double scale = distance + width * .27;
        pointerX = dx / scale;
        pointerY = dy / scale;
    }

    private void RecordMouseTravel(double dx, double dy, long now)
    {
        pendingMouseX += dx;
        pendingMouseY += dy;
        lastActivityAt = mouseAt = now;
    }

    private void MoveDeskMouse(double dt)
    {
        if (rig.IsGripping && (pendingMouseX != 0 || pendingMouseY != 0))
        {
            // Limit a single jump across monitors, while keeping the direction of travel.
            double step = Math.Max(Math.Abs(pendingMouseX), Math.Abs(pendingMouseY));
            double scale = Math.Min(.11, .36 * Math.Max(1, Math.Min(50, dt)) / step);
            drawnMouseX = MouseRig.LimitSlideX(drawnMouseX + pendingMouseX * scale);
            drawnMouseY = MouseRig.LimitSlideY(drawnMouseY + pendingMouseY * scale);
            rig.SetMouseOffset(drawnMouseX, drawnMouseY);
            bubbles.SetMouseOrigin(drawnMouseX, drawnMouseY);
        }
        pendingMouseX = pendingMouseY = 0;
    }

    private void UpdatePet(long now, long idleFor, bool head)
    {
        bubbles.Advance(now);
        double dt = lastBodyAt < 0 ? 32 : now - lastBodyAt;
        lastBodyAt = now;
        bool drowsy = idleFor >= SleepAfter - DrowsyDuration && !dragging && !menu.IsOpen;
        bool striking = now - keyAt <= 155 || (strikeHeld && now - keyAt < 1500);
        bool atKeyboard = striking || now - keyAt < 650;
        bool resting = drowsy || dragging || menu.IsOpen;
        if (resting || atKeyboard || keyAt > mouseAt)
        {
            head = false;
            petting = false;
            lastHeadAt = now - 1000;
        }
        if (head)
        {
            if (headEnteredAt < 0) headEnteredAt = now;
            lastHeadAt = now;
            if (!petting && now - headEnteredAt >= 96)
            {
                petting = true;
                petStartedAt = now;
            }
        }
        else
        {
            headEnteredAt = -1;
            if (dragging || menu.IsOpen || now - lastHeadAt >= 225) petting = false;
        }
        Pose desired = Pose.Idle;
        if (drowsy) desired = idleFor >= SleepAfter ? Pose.Sleep : Pose.Drowsy;
        else if (petting)
        {
            bool halfClosed = now - petStartedAt < 82 || now - lastHeadAt >= 135;
            desired = halfClosed ? Pose.Blink : Pose.Pet;
        }
        else if (!dragging && !menu.IsOpen)
        {
            bool usingMouse = mouseButtonsDown != 0 || now - Math.Max(mouseAt, mouseButtonAt) <= 240;
            if (striking)
            {
                // Finish this stroke with the same typing paw, even if the pointer stops first.
                typingWithMouse |= usingMouse;
                desired = typingWithMouse ? Pose.TypingWithMouse : keyPose;
            }
            else if (usingMouse) desired = Pose.Mouse;
        }
        IdleGesture previousIdle = idleGesture;
        double actionProgress = UpdateIdleMove(now, idleFor, desired);
        bool changedPose = desired != pose;
        if (changedPose) { rig.SetPose(desired); pose = desired; }
        MoveDeskMouse(dt);
        if (changedPose || idleGesture != previousIdle) SetPoseTitle();
        rig.SetIdleMove(idleGesture == null ? "None" : idleGesture.Name, actionProgress);
        UpdateBlink(now, !drowsy && !petting);
        rig.SetStrike(strikeX, strikeY, StrikePressure(now));
        UpdateAttention(now, resting, atKeyboard);
        bool typing = atKeyboard && !resting && !petting;
        // When the paws are busy, most of a quick glance is in the eyes; the neck stays nearer the keys.
        double neckX = typing ? .57 * targetX : targetX;
        double neckY = typing ? .57 * targetY + .43 * .86 : targetY;
        double follow = 1 - Math.Exp(-dt / 215.0);
        headX += (neckX - headX) * follow;
        headY += (neckY - headY) * follow;
        rub += ((petting ? 1 : 0) - rub) * (1 - Math.Exp(-dt / 175.0));
        double depth = desired == Pose.Sleep ? 1 : drowsy ? .65 * (idleFor - (SleepAfter - DrowsyDuration)) / DrowsyDuration : 0;
        sleepDepth += (depth - sleepDepth) * (1 - Math.Exp(-dt / (drowsy ? 380.0 : 160.0)));
        rig.Apply(headX, headY, rub, now / 1000.0, sleepDepth);
    }

    private double UpdateIdleMove(long now, long idleFor, Pose desired)
    {
        if (idleFor < previousIdleFor)
        {
            idleGesture = null;
            nextIdleAfter = idleRandom.Next(5500, 9001);
        }
        previousIdleFor = idleFor;
        if (desired != Pose.Idle || dragging || menu.IsOpen || idleFor < 2500)
        {
            idleGesture = null;
            return 0;
        }
        if (idleGesture != null && now - idleStarted >= idleGesture.Duration)
        {
            idleGesture = null;
            nextIdleAfter = idleFor + idleRandom.Next(6500, 9501);
        }
        IdleGesture next = IdleActions[nextIdleAction];
        if (idleGesture == null && idleFor >= nextIdleAfter && idleFor + next.Duration < SleepAfter - DrowsyDuration)
        {
            idleGesture = next;
            nextIdleAction = (nextIdleAction + 1) % IdleActions.Length;
            idleStarted = now;
        }
        return idleGesture == null ? 0 : (now - idleStarted) / (double)idleGesture.Duration;
    }

    private void UpdateBlink(long now, bool awake)
    {
        if (!awake)
        {
            nextBlinkAt = -1;
            rig.SetBlink(0);
            return;
        }
        if (nextBlinkAt < 0 || now - nextBlinkAt >= 260)
            nextBlinkAt = now + idleRandom.Next(2800, 6201);
        long age = now - nextBlinkAt;
        // Close quickly, hold briefly, then lift the lids more slowly.
        double closure = age < 0 ? 0 : Math.Min(1, Math.Min(age / 70.0, (260 - age) / 142.0));
        rig.SetBlink(closure * closure * (3 - 2 * closure));
    }

    private void UpdateAttention(long now, bool resting, bool typing)
    {
        bool watching = !resting && pointerNear && now - nearbyMotionAt < (typing ? 300 : 1000);
        targetX = targetY = 0;
        if (watching) { targetX = pointerX; targetY = pointerY; }
        else if (typing && !resting) { targetX = keyPose == Pose.Left ? -.18 : .18; targetY = .92; }
        double eyeX = targetX * 10, eyeY = targetY * 5.6;
        double response = watching ? 45 : typing ? 95 : 185;
        double blend = lastGazeAt < 0 ? 1 : 1 - Math.Exp(-(now - lastGazeAt) / response);
        lastGazeAt = now;
        double x = Math.Abs(eyeX - gaze.X) < .015 ? eyeX : gaze.X + (eyeX - gaze.X) * blend;
        double y = Math.Abs(eyeY - gaze.Y) < .015 ? eyeY : gaze.Y + (eyeY - gaze.Y) * blend;
        gaze = new Vector(x, y);
        rig.SetEyes(x, y);
        int tenthsX = (int)Math.Round(x * 10), tenthsY = (int)Math.Round(y * 10);
        if (tenthsX != reportedGazeX || tenthsY != reportedGazeY)
        {
            reportedGazeX = tenthsX;
            reportedGazeY = tenthsY;
            AutomationProperties.SetHelpText(this, string.Format(CultureInfo.InvariantCulture, "Gaze X={0:F1} Y={1:F1}", tenthsX / 10.0, tenthsY / 10.0));
        }
    }

    private static string PoseLabel(Pose value)
    {
        string[] names = { "待机", "右爪打字", "左爪打字", "移动鼠标", "眯眼享受摸头", "半闭眼", "打瞌睡", "睡着了", "左爪打字，右爪用鼠标" };
        return "布偶猫桌宠 · " + names[(int)value];
    }

    private void SetPoseTitle()
    {
        Title = idleGesture == null ? PoseLabel(pose) : "布偶猫桌宠 · " + idleGesture.Label;
        AutomationProperties.SetName(this, Title);
    }

    private void StartDrag(object sender, MouseButtonEventArgs e)
    {
        if (source == null || !Native.GetCursorPos(out dragStart) || !Native.GetWindowRect(source.Handle, out dragBounds)) return;
        dragging = CaptureMouse();
        e.Handled = true;
    }

    private void UpdateDrag(object sender, MouseEventArgs e)
    {
        if (!dragging) return;
        Native.PixelPoint cursor;
        if (Native.GetCursorPos(out cursor))
            MovePixels(dragBounds.Left + cursor.X - dragStart.X, dragBounds.Top + cursor.Y - dragStart.Y);
    }

    private void EndDrag(object sender, MouseButtonEventArgs e)
    {
        if (!dragging) return;
        ReleaseMouseCapture();
        dragging = false;
        ClampToMonitor();
        e.Handled = true;
    }

    private void SetPetSize(int width, MenuItem choice)
    {
        foreach (MenuItem item in sizes) item.IsChecked = item == choice;
        Native.Rect before;
        if (!Native.GetWindowRect(source.Handle, out before)) return;
        Width = width;
        Height = width / artwork.Aspect;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
        {
            Native.Rect after;
            if (Native.GetWindowRect(source.Handle, out after))
                MovePixels(before.Left + (before.Right - before.Left - after.Right + after.Left) / 2, before.Bottom - after.Bottom + after.Top);
            ClampToMonitor();
        }));
    }

    private void MovePixels(int x, int y)
    {
        const uint NoSizeNoZOrderNoActivation = 0x1 | 0x4 | 0x10;
        Native.SetWindowPos(source.Handle, IntPtr.Zero, x, y, 0, 0, NoSizeNoZOrderNoActivation);
    }

    private void ClampToMonitor()
    {
        if (source == null) return;
        Native.MonitorInfo monitor = new Native.MonitorInfo { Size = Marshal.SizeOf(typeof(Native.MonitorInfo)) };
        Native.Rect b;
        if (!Native.GetMonitorInfo(Native.MonitorFromWindow(source.Handle, 2), ref monitor) || !Native.GetWindowRect(source.Handle, out b)) return;
        Native.Rect w = monitor.Work;
        int x = Math.Max(w.Left, Math.Min(w.Right - (b.Right - b.Left), b.Left));
        int y = Math.Max(w.Top, Math.Min(w.Bottom - (b.Bottom - b.Top), b.Top));
        if (x != b.Left || y != b.Top) MovePixels(x, y);
    }
}

internal static class Native
{
    [DllImport("wtsapi32.dll")] internal static extern bool WTSRegisterSessionNotification(IntPtr window, uint flags);
    [DllImport("wtsapi32.dll")] internal static extern bool WTSUnRegisterSessionNotification(IntPtr window);
    [DllImport("user32.dll")] internal static extern short GetKeyState(int key);
    [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
    [StructLayout(LayoutKind.Sequential)] internal struct LastInput { internal uint Size, Tick; }
    [DllImport("user32.dll")] internal static extern bool GetLastInputInfo(ref LastInput input);
    [StructLayout(LayoutKind.Sequential)] internal struct PixelPoint { internal int X, Y; }
    [StructLayout(LayoutKind.Sequential)] internal struct Rect { internal int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] internal struct MonitorInfo { internal int Size; internal Rect Bounds, Work; internal uint Flags; }
    [StructLayout(LayoutKind.Sequential)] internal struct RawHeader { internal uint Type, Size; internal IntPtr Device, WParam; }
    [StructLayout(LayoutKind.Sequential)] internal struct RawDevice { internal ushort Page, Usage; internal uint Flags; internal IntPtr Target; }

    [DllImport("user32.dll", SetLastError = true)] internal static extern bool RegisterRawInputDevices(RawDevice[] devices, uint count, uint elementSize);
    [DllImport("user32.dll")] internal static extern uint GetRawInputData(IntPtr input, uint command, IntPtr data, ref uint size, uint headerSize);
    [DllImport("user32.dll")] internal static extern bool GetCursorPos(out PixelPoint pos);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int left, int top, int width, int height, uint flags);
    [DllImport("user32.dll")] internal static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] internal static extern int SetWindowLong(IntPtr window, int index, int value);
    [DllImport("user32.dll")] internal static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Auto)] internal static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
}
