using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

// Run in an isolated process and a private, non-interactive desktop. No message is
// broadcast to the machine and raw-input registration changes affect only this process.
static class ResumeCheck
{
    const int Power = 0x218, Session = 0x2b1;
    const BindingFlags Members = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    [StructLayout(LayoutKind.Sequential)]
    struct Device { public ushort Page, Usage; public uint Flags; public IntPtr Target; }
    [DllImport("user32.dll", SetLastError=true)]
    static extern bool RegisterRawInputDevices(Device[] devices, uint count, uint size);
    [DllImport("user32.dll", SetLastError=true)]
    static extern uint GetRegisteredRawInputDevices([Out] Device[] devices, ref uint count, uint size);
    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr parameter, IntPtr data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CreateDesktop(string name,IntPtr device,IntPtr mode,uint flags,uint access,IntPtr security);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct StartupInfo {
        public int Size; public string Reserved,Desktop,Title;
        public int X,Y,Width,Height,XChars,YChars,Fill,Flags;
        public short Show,ReservedSize; public IntPtr ReservedBytes,Input,Output,Error;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInfo { public IntPtr Process,Thread; public uint Id,ThreadId; }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateProcess(string file,System.Text.StringBuilder command,IntPtr processAttributes,
        IntPtr threadAttributes,bool inheritHandles,uint flags,IntPtr environment,string directory,
        ref StartupInfo startup,out ProcessInfo result);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll",SetLastError=true)] static extern uint WaitForSingleObject(IntPtr handle,uint milliseconds);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetExitCodeProcess(IntPtr handle,out int code);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool TerminateProcess(IntPtr handle,int code);
    static readonly uint DeviceSize = (uint)Marshal.SizeOf(typeof(Device));
    static Application app;
    static readonly HashSet<Window> opened = new HashSet<Window>();

    static Window Pet {
        get {
            Window window=app.MainWindow;
            if (window!=null && window.IsLoaded) return window;
            throw new InvalidOperationException("Pet window is no longer present.");
        }
    }
    static object Field(object target,string name) { return target.GetType().GetField(name,Members).GetValue(target); }
    static object Field(string name) { return Field(Pet,name); }
    static object Invoke(string name,params object[] args) { return Pet.GetType().GetMethod(name,Members).Invoke(Pet,args); }
    static IntPtr Handle { get { return new WindowInteropHelper(Pet).Handle; } }
    static long Now { get { return ((Stopwatch)Field("clock")).ElapsedMilliseconds; } }
    static void Check(bool condition,string message) { if (!condition) throw new InvalidOperationException(message); }
    static void Message(int message,int kind) {
        SendMessage(Handle,message,(IntPtr)kind,message==Session?(IntPtr)Process.GetCurrentProcess().SessionId:IntPtr.Zero);
    }

    static void Pump(int ms)
    {
        var frame = new DispatcherFrame();
        var stop = new DispatcherTimer(DispatcherPriority.Send) { Interval=TimeSpan.FromMilliseconds(ms) };
        stop.Tick += delegate { stop.Stop(); frame.Continue=false; };
        stop.Start();
        Dispatcher.PushFrame(frame);
    }
    static bool HasInputs()
    {
        uint count=0;
        if (GetRegisteredRawInputDevices(null,ref count,DeviceSize)==uint.MaxValue) throw new Win32Exception();
        if (count==0) return false;
        var list=new Device[count];
        if (GetRegisteredRawInputDevices(list,ref count,DeviceSize)==uint.MaxValue) throw new Win32Exception();
        bool mouse=false,keyboard=false;
        foreach (var device in list)
        {
            if (device.Target!=Handle || device.Page!=1 || (device.Flags&0x100)==0) continue;
            if (device.Usage==2) mouse=true;
            if (device.Usage==6) keyboard=true;
        }
        return mouse && keyboard;
    }
    static void LoseInputTargets()
    {
        var removed=new[] {new Device {Page=1,Usage=2,Flags=1},new Device {Page=1,Usage=6,Flags=1}};
        if (!RegisterRawInputDevices(removed,2,DeviceSize)) throw new Win32Exception();
        Check(!HasInputs(),"Could not simulate stale raw-input registrations.");
    }
    static void Cycle(string label,bool suspend,int notification,int reason)
    {
        Window start=Pet;
        Rect bounds=new Rect(start.Left,start.Top,start.Width,start.Height);
        Invoke("HandleKeyboardInput",(int)'A',0x1e,0,Now);
        Invoke("RecordMouseButtons",1,Now);
        Check((bool)Field("strikeHeld") && (int)Field("mouseButtonsDown")!=0,"Pre-sleep input fixture failed.");
        if (suspend) Message(Power,4);
        ((DispatcherTimer)Field("timer")).Stop();
        LoseInputTargets();
        Message(notification,reason);

        var budget=Stopwatch.StartNew();
        while (budget.ElapsedMilliseconds<6500)
        {
            Pump(70);
            if (!(bool)Field("strikeHeld") && (int)Field("mouseButtonsDown")==0 &&
                ((DispatcherTimer)Field("timer")).IsEnabled && HasInputs()) break;
        }
        Check(!(bool)Field("strikeHeld") && (int)Field("mouseButtonsDown")==0,label+": stale pre-sleep press remained latched.");
        Check(HasInputs(),label+": keyboard/mouse registrations were not restored to the current HWND.");
        long frame=(long)Field("lastBodyAt"); Pump(180);
        Check((long)Field("lastBodyAt")>frame,label+": animation stopped after wake.");
        Check(new Rect(Pet.Left,Pet.Top,Pet.Width,Pet.Height)==bounds,label+": window placement changed.");
        Check(!((MenuItem)Field("bubbleOption")).IsChecked && ((MenuItem)Field("mouseBubbleOption")).IsChecked,
              label+": bubble preferences changed.");

        Invoke("HandleKeyboardInput",(int)'P',0x19,0,Now);
        Invoke("UpdatePet",Now,0L,false);
        Check(Field("pose").ToString()=="Left",label+": first key after wake did not move its paw.");
        Invoke("HandleKeyboardInput",(int)'P',0x19,1,Now);
        Invoke("RecordMouseButtons",1,Now+1);
        Invoke("UpdatePet",Now+1,0L,false);
        var mouse=Field(Field("rig"),"mouse");
        Check((bool)mouse.GetType().GetProperty("IsGripping",Members).GetValue(mouse,null),
              label+": first click after wake did not grip the mouse.");
        Invoke("RecordMouseButtons",2,Now+2);
        Console.WriteLine("PASS "+label);
    }
    static int Run(string program)
    {
        try
        {
            var assembly=Assembly.LoadFrom(program);
            Console.WriteLine("Testing "+assembly.GetName().Version);
            app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
            EventManager.RegisterClassHandler(typeof(Window),FrameworkElement.LoadedEvent,
                new RoutedEventHandler(delegate(object sender,RoutedEventArgs e) {
                    var pet=(Window)sender;
                    if (pet.GetType().Name=="PetWindow" && e.OriginalSource==pet) opened.Add(pet);
                }));
            var art=Activator.CreateInstance(assembly.GetType("Artwork",true),true);
            var window=(Window)Activator.CreateInstance(assembly.GetType("PetWindow",true),Members,null,new[]{art},null);
            window.Opacity=0; window.IsHitTestVisible=false; window.Topmost=false;
            window.Left=SystemParameters.WorkArea.Left+28; window.Top=SystemParameters.WorkArea.Top+26;
            window.Width=window.Height=180;
            window.Show(); Pump(220);
            ((MenuItem)Field("bubbleOption")).IsChecked=false;
            Check(HasInputs(),"Startup is missing raw-input registrations.");
            Cycle("suspend to automatic resume",true,Power,18);
            Cycle("ordinary resume without suspend",false,Power,7);
            Cycle("unlock without power messages",false,Session,8);
            int previouslyOpened=opened.Count;
            Message(Power,18); Message(Power,7); Message(Session,8); Pump(1300);
            Check(opened.Count==previouslyOpened+1 && HasInputs() && app.Windows.Count==1,
                  "A burst of notifications should restore exactly one window and its input targets.");

            var previous=Pet;
            previous.GetType().GetField("lastFrameTick",Members).SetValue(previous,unchecked(Environment.TickCount-20000));
            var gap=Stopwatch.StartNew();
            while (ReferenceEquals(Pet,previous) && gap.ElapsedMilliseconds<6500) Pump(70);
            Check(!ReferenceEquals(Pet,previous) && HasInputs(),"Missed resume broadcast: timer gap did not restore the window.");
            previous=Pet;
            long start=Now;
            Invoke("UpdatePet",start+59999,59999L,false);
            Check(Field("pose").ToString()=="Drowsy","Slept before one minute after wake.");
            Invoke("UpdatePet",start+60000,60000L,false);
            Check(Field("pose").ToString()=="Sleep","One-minute cat sleep no longer works after PC wake.");
            Pump(700);
            Check(ReferenceEquals(Pet,previous),"One-minute in-app sleep must not recreate the window.");
            previouslyOpened=opened.Count;
            Message(Power,18); Pet.Close(); Pump(1000);
            Check(opened.Count==previouslyOpened && app.Windows.Count==0,"Recovery resurrected a pet that the user closed.");
            Console.WriteLine("PASS coalesced notifications, missed broadcast, one-minute cat sleep, and exit during pending recovery.");
            return 0;
        }
        catch(Exception ex) { Console.Error.WriteLine(ex.GetBaseException()); return 1; }
        finally {
            if (app!=null && !app.Dispatcher.HasShutdownStarted) {
                app.Shutdown();
                app.Dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
                if (!app.Dispatcher.HasShutdownStarted) Dispatcher.Run();
            }
        }
    }
    [STAThread] static int Main(string[] args)
    {
        if(args.Length==2 && args[0]=="--private-desktop") return Run(args[1]);
        string name="RagdollTest-"+Guid.NewGuid().ToString("N");
        IntPtr desktop=CreateDesktop(name,IntPtr.Zero,IntPtr.Zero,0,0x10000000,IntPtr.Zero);
        if(desktop==IntPtr.Zero) { Console.Error.WriteLine(new Win32Exception()); return 1; }
        try {
            var startup=new StartupInfo { Size=Marshal.SizeOf(typeof(StartupInfo)),Desktop=name };
            var runner=Assembly.GetExecutingAssembly().Location;
            var command=new System.Text.StringBuilder("\""+runner+"\" --private-desktop \""+args[0]+"\"");
            ProcessInfo child;
            if (!CreateProcess(runner,command,IntPtr.Zero,IntPtr.Zero,true,0,IntPtr.Zero,null,ref startup,out child))
                throw new Win32Exception();
            try {
                uint wait=WaitForSingleObject(child.Process,90000);
                if (wait==258) {
                    TerminateProcess(child.Process,1);
                    throw new TimeoutException("Isolated test timed out.");
                }
                int code;
                if (wait!=0 || !GetExitCodeProcess(child.Process,out code)) throw new Win32Exception();
                return code;
            } finally {CloseHandle(child.Thread); CloseHandle(child.Process);}
        } finally { CloseDesktop(desktop); }
    }
}
