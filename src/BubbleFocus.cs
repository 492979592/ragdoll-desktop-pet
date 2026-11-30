using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Threading;

internal static class BubbleFocus
{
    [StructLayout(LayoutKind.Sequential)]
    private struct GuiInfo
    {
        internal uint Size, Flags;
        internal IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        internal int Left, Top, Right, Bottom;
    }

    private sealed class Request
    {
        internal GuiInfo Focus;
        internal int Tick;
        internal Dispatcher Owner;
        private Action<bool> result;
        private readonly Timer expiry;

        internal Request(GuiInfo focus, Action<bool> callback)
        {
            Focus = focus;
            Tick = Environment.TickCount;
            Owner = Dispatcher.CurrentDispatcher;
            result = callback;
            // Release the waiting callback even if the foreign UIA provider gets stuck.
            expiry = new Timer(delegate { TakeCallback(); }, null, Timeout.Infinite, Timeout.Infinite);
            expiry.Change(380, Timeout.Infinite);
        }

        internal Action<bool> TakeCallback()
        {
            Action<bool> callback = Interlocked.Exchange(ref result, null);
            expiry.Dispose();
            return callback;
        }
    }

    private sealed class Lane
    {
        internal readonly Queue<Request> Pending = new Queue<Request>();
        internal bool Running;
    }
    private static readonly Lane nativeEdits = new Lane();
    private static readonly Lane accessibleControls = new Lane();

    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo info);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wParam,
        IntPtr lParam, uint flags, uint timeoutMs, out UIntPtr result);

    private static GuiInfo FocusNow()
    {
        GuiInfo f = new GuiInfo { Size = (uint)Marshal.SizeOf(typeof(GuiInfo)) };
        if (!GetGUIThreadInfo(0, ref f)) return new GuiInfo();
        if (f.Focus == IntPtr.Zero) f.Focus = f.Active;
        return f;
    }

    private static bool SameFocus(GuiInfo a, GuiInfo b)
    {
        return a.Focus != IntPtr.Zero && a.Focus == b.Focus && a.Active == b.Active;
    }

    private static bool IsNativeEdit(IntPtr window)
    {
        StringBuilder name = new StringBuilder(160);
        GetClassName(window, name, name.Capacity);
        string cls = name.ToString();
        return cls.Equals("Edit", StringComparison.OrdinalIgnoreCase) ||
            cls.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase) ||
            cls.StartsWith("WindowsForms10.EDIT.", StringComparison.OrdinalIgnoreCase) ||
            cls.StartsWith("WindowsForms10.RichEdit", StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasPasswordStyle(IntPtr window) { return (GetWindowLong(window, -16) & 0x20) != 0; }

    private static bool IsPlainNativeEdit(IntPtr window)
    {
        if (HasPasswordStyle(window)) return false;
        UIntPtr maskCharacter;
        // EM_GETPASSWORDCHAR returns the masking glyph or zero. It never returns edit contents.
        const uint abortIfHungOrDestroyed = 0x0002 | 0x0020;
        return SendMessageTimeout(window, 0x00D2, IntPtr.Zero, IntPtr.Zero, abortIfHungOrDestroyed,
            35, out maskCharacter) != IntPtr.Zero && maskCharacter == UIntPtr.Zero;
    }

    private static bool IsPlainAccessibleControl()
    {
        // A browser/WPF control may share its HWND with sibling controls. Use the actually
        // focused accessible element and fetch only its password flag in one UIA round trip.
        CacheRequest cache = new CacheRequest { AutomationElementMode = AutomationElementMode.None };
        cache.Add(AutomationElement.IsPasswordProperty);
        using (cache.Activate())
        {
            AutomationElement element = AutomationElement.FocusedElement;
            return element != null && !element.Cached.IsPassword;
        }
    }

    // Called on the pet UI thread. Accessibility providers are queried only on a pool MTA.
    internal static void Check(Action<bool> result)
    {
        GuiInfo focus = FocusNow();
        if (focus.Focus == IntPtr.Zero) { result(false); return; }
        bool edit = IsNativeEdit(focus.Focus);
        if (edit && HasPasswordStyle(focus.Focus)) { result(false); return; }
        Lane lane = edit ? nativeEdits : accessibleControls;
        Request request = new Request(focus, result);
        lock (lane)
        {
            // Keep pending previews bounded even if an application's provider stops responding.
            if (lane.Pending.Count == 8) lane.Pending.Dequeue().TakeCallback();
            lane.Pending.Enqueue(request);
            if (lane.Running) return;
            lane.Running = true;
        }
        ThreadPool.QueueUserWorkItem(Run, lane);
    }

    private static bool IsFresh(Request request)
    {
        return unchecked((uint)(Environment.TickCount - request.Tick)) <= 380;
    }

    private static void Run(object state)
    {
        Lane lane = (Lane)state;
        bool edit = lane == nativeEdits;
        for (;;)
        {
            Request request;
            lock (lane)
            {
                if (lane.Pending.Count == 0) { lane.Running = false; return; }
                request = lane.Pending.Dequeue();
            }
            if (!IsFresh(request) || !SameFocus(request.Focus, FocusNow())) continue;
            bool allow = false;
            try
            {
                allow = edit ? IsPlainNativeEdit(request.Focus.Focus) : IsPlainAccessibleControl();
            }
            // Providers run across process boundaries. An unavailable or broken provider
            // must only suppress a bubble, never terminate the pet.
            catch (Exception) { allow = false; }

            if (!IsFresh(request) || request.Owner.HasShutdownStarted) continue;
            request.Owner.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            {
                GuiInfo current = FocusNow();
                Action<bool> callback = request.TakeCallback();
                if (callback != null) callback(allow && IsFresh(request) && SameFocus(current, request.Focus) &&
                    (!edit || !HasPasswordStyle(current.Focus)));
            }));
        }
    }
}
