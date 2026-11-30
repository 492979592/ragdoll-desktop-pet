using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

internal static class KeyboardFeedback
{
    // The legend identifies a cap on the cat's compact keyboard. Keys outside the
    // pictured deck use a nearby cap in the corresponding part of the keyboard.
    private sealed class Key
    {
        internal readonly string Label, Legend;
        internal Key(string label, string legend) { Label = label; Legend = legend; }
    }

    private static readonly Dictionary<int, Key> Named = new Dictionary<int, Key> {
        {0x03,new Key("中断","Esc")}, {0x08,new Key("退格","Bksp")}, {0x09,new Key("Tab","Tab")},
        {0x0C,new Key("清除","K")}, {0x0D,new Key("回车","Enter")}, {0x13,new Key("Pause","Del")},
        {0x14,new Key("Caps","Caps")}, {0x15,new Key("假名/韩文","Alt")}, {0x16,new Key("IME 开","Alt")},
        {0x17,new Key("Junja","Alt")}, {0x18,new Key("Final","Alt")}, {0x19,new Key("汉字","Alt")},
        {0x1A,new Key("IME 关","Alt")}, {0x1B,new Key("Esc","Esc")}, {0x1C,new Key("转换","Alt")},
        {0x1D,new Key("无转换","Alt")}, {0x1E,new Key("接受","Alt")}, {0x1F,new Key("模式","Alt")},
        {0x20,new Key("空格","SPACE")}, {0x21,new Key("PgUp","]")}, {0x22,new Key("PgDn","Enter")},
        {0x23,new Key("End","'")}, {0x24,new Key("Home","[")}, {0x25,new Key("←",",")},
        {0x26,new Key("↑","'")}, {0x27,new Key("→","/")}, {0x28,new Key("↓",".")},
        {0x29,new Key("选择","Menu")}, {0x2A,new Key("打印","Bksp")}, {0x2B,new Key("执行","Enter")},
        {0x2C,new Key("PrtSc","Bksp")}, {0x2D,new Key("Ins","Bksp")}, {0x2E,new Key("删除","Del")},
        {0x2F,new Key("帮助","Esc")}, {0x5B,new Key("左 Win","Win")}, {0x5C,new Key("右 Win","Menu")},
        {0x5D,new Key("菜单","Menu")}, {0x5F,new Key("睡眠","Del")},
        {0x6A,new Key("Num *","=")}, {0x6B,new Key("Num +","\\")}, {0x6C,new Key("Num ,","/")},
        {0x6D,new Key("Num -","Bksp")}, {0x6E,new Key("Num .","/")}, {0x6F,new Key("Num /","-")},
        {0x90,new Key("NumLock","0")}, {0x91,new Key("ScrLk","=")},
        {0xA6,new Key("后退","1")}, {0xA7,new Key("前进","2")}, {0xA8,new Key("刷新","3")},
        {0xA9,new Key("停止","4")}, {0xAA,new Key("搜索","5")}, {0xAB,new Key("收藏","6")},
        {0xAC,new Key("主页","7")}, {0xAD,new Key("静音","7")}, {0xAE,new Key("音量−","8")},
        {0xAF,new Key("音量+","9")}, {0xB0,new Key("下一曲","=")}, {0xB1,new Key("上一曲","0")},
        {0xB2,new Key("停止","-")}, {0xB3,new Key("播放/暂停","-")}, {0xB4,new Key("邮件","1")},
        {0xB5,new Key("媒体","2")}, {0xB6,new Key("应用 1","3")}, {0xB7,new Key("应用 2","4")}
    };

    private const string NumberShift = ")!@#$%^&*(";
    private static readonly int[] OemKeys = { 0xBA,0xBB,0xBC,0xBD,0xBE,0xBF,0xC0,0xDB,0xDC,0xDD,0xDE,0xE2 };
    private const string OemPlain = ";=,-./`[\\]'\\", OemShift = ":+<_>?~{|}\"|";
    private static readonly string[] PadCaps = { ".", "M", ",", ".", "K", "L", ";", "I", "O", "P" };
    private static readonly string[] FunctionCaps = { "1","2","3","4","5","6","7","8","9","0","-","=" };
    private static readonly bool HasStatelessTranslation = Environment.OSVersion.Version >= new Version(10,0,14393);

    internal static bool IsPhysicalKey(int key, int scan, int flags)
    {
        if (key <= 0 || key >= 0xFF || (key < 7 && key != 3) || key == 0xE5 || key == 0xE7 || scan == 0xFF)
            return false;
        // Print Screen and Pause may carry synthetic E0 Shift and E1 Ctrl prefixes.
        if ((flags & 2) != 0 && (key == 0x10 || key == 0xA0 || key == 0xA1)) return false;
        if ((flags & 4) != 0 && (key == 0x11 || key == 0xA2 || key == 0xA3)) return false;
        return true;
    }

    private static bool RightSide(int key, int scan, int flags)
    {
        return key == 0xA1 || key == 0xA3 || key == 0xA5 || (key == 0x10 && scan == 0x36)
            || ((key == 0x11 || key == 0x12) && (flags & 2) != 0);
    }

    private static string Modifier(int key)
    {
        switch (key) {
            case 0x10: case 0xA0: case 0xA1: return "Shift";
            case 0x11: case 0xA2: case 0xA3: return "Ctrl";
            case 0x12: case 0xA4: case 0xA5: return "Alt";
            default: return null;
        }
    }

    // When NumLock is off, Windows reports navigation VKs for the unextended keypad scans.
    private static int PadNavigation(int key, int scan, int flags)
    {
        if ((flags & 6) != 0) return -1;
        switch (scan) {
            case 0x47: if(key==0x24)return 7; break; case 0x48: if(key==0x26)return 8; break;
            case 0x49: if(key==0x21)return 9; break; case 0x4B: if(key==0x25)return 4; break;
            case 0x4C: if(key==0x0C)return 5; break; case 0x4D: if(key==0x27)return 6; break;
            case 0x4F: if(key==0x23)return 1; break; case 0x50: if(key==0x28)return 2; break;
            case 0x51: if(key==0x22)return 3; break; case 0x52: if(key==0x2D)return 0; break;
            case 0x53: if(key==0x2E)return 10; break;
        }
        return -1;
    }

    internal static string Label(int key, int scan, int flags, bool shift, bool caps)
    {
        if (!IsPhysicalKey(key, scan, flags)) return null;
        if (key >= 'A' && key <= 'Z') return ((char)((caps ^ shift) ? key : key + 32)).ToString();
        if (key >= '0' && key <= '9')
            return Printable(key, scan, shift, shift ? NumberShift[key-'0'] : (char)key);
        int oem = Array.IndexOf(OemKeys,key);
        if (oem >= 0) return Printable(key,scan,shift,shift ? OemShift[oem] : OemPlain[oem]);
        string modifier = Modifier(key);
        if (modifier != null) return (RightSide(key,scan,flags) ? "右 " : "左 ") + modifier;
        if (key >= 0x70 && key <= 0x87) return "F" + (key-0x6F).ToString(CultureInfo.InvariantCulture);
        if (key >= 0x60 && key <= 0x69) return "Num " + (char)('0'+key-0x60);
        if (key == 0x0D && (flags & 2) != 0) return "Num Enter";
        Key named;
        if (Named.TryGetValue(key,out named)) {
            if (PadNavigation(key,scan,flags) >= 0) return "Num " + (key == 0x2E ? "Del" : named.Label);
            return named.Label;
        }
        // Driver-specific keys can still expose a localized physical key name.
        var name = new StringBuilder(64);
        int scanBits = ((scan & 255) << 16) | (((flags & 2) != 0) ? 1<<24 : 0);
        if (scan != 0 && GetKeyNameText(scanBits,name,name.Capacity) > 0) return name.ToString();
        return "键 " + key.ToString("X2",CultureInfo.InvariantCulture);
    }

    internal static Point Position(int key, int scan, int flags)
    {
        string legend = Modifier(key);
        int oem = Array.IndexOf(OemKeys,key), pad = PadNavigation(key,scan,flags);
        Key named;
        if ((key >= '0' && key <= '9') || (key >= 'A' && key <= 'Z')) legend = ((char)key).ToString();
        else if (oem >= 0) legend = key == 0xC0 ? "Esc" : OemPlain[oem].ToString();
        else if (key >= 0x70 && key <= 0x87) legend = FunctionCaps[(key-0x70)%12];
        else if (key >= 0x60 && key <= 0x69) legend = PadCaps[key-0x60];
        else if (pad >= 0) legend = pad == 10 ? "Del" : PadCaps[pad];
        else if (Named.TryGetValue(key,out named)) legend = named.Legend;
        Point point;
        if (legend != null && KeyboardDeck.TryPosition(legend,RightSide(key,scan,flags),out point)) return point;
        return KeyboardDeck.Space;
    }

    // Use only a synthetic Shift state and the no-state-change flag. This reads the
    // keycap symbol for the active layout without consuming dead keys or IME input.
    private static string Printable(int key, int scan, bool shift, char fallback)
    {
        if (HasStatelessTranslation) {
            IntPtr foreground = GetForegroundWindow();
            IntPtr layout = GetKeyboardLayout(GetWindowThreadProcessId(foreground,IntPtr.Zero));
            byte[] state = new byte[256];
            if (shift) state[0x10]=0x80;
            var symbol = new StringBuilder(8);
            int length = ToUnicodeEx((uint)key,(uint)scan,state,symbol,symbol.Capacity,4,layout);
            if (length != 0 && symbol.Length == 1 && !char.IsControl(symbol[0]) && !char.IsWhiteSpace(symbol[0]))
                return symbol[0].ToString();
        }
        return fallback.ToString();
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr processId);
    [DllImport("user32.dll")] private static extern IntPtr GetKeyboardLayout(uint thread);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetKeyNameText(int scan, StringBuilder name, int size);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] private static extern int ToUnicodeEx(uint key,uint scan,byte[] state,StringBuilder text,int capacity,uint options,IntPtr layout);
}
