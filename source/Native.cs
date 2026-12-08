using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace KeyLens {
    internal static class Native {
        public const int WM_HOTKEY = 0x0312, WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
        public const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_NOREPEAT = 0x4000;
        public const int WH_KEYBOARD_LL = 13;
        public delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
        [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; public Rectangle Rectangle { get { return Rectangle.FromLTRB(Left, Top, Right, Bottom); } } }
        [StructLayout(LayoutKind.Sequential)] public struct Kbd { public uint vkCode, scanCode, flags, time; public UIntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; public Point(int x, int y) { X=x; Y=y; } }
        [StructLayout(LayoutKind.Sequential)] public struct MouseInput { public int dx, dy; public uint data, flags, time; public UIntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] public struct KeyInput { public ushort vk, scan; public uint flags, time; public UIntPtr extra; }
        [StructLayout(LayoutKind.Explicit)] public struct InputUnion { [FieldOffset(0)] public MouseInput mouse; [FieldOffset(0)] public KeyInput key; }
        [StructLayout(LayoutKind.Sequential)] public struct Input { public uint type; public InputUnion value; }
        [DllImport("user32.dll", SetLastError=true)] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int maximum);
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll", SetLastError=true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc callback, IntPtr module, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string module);
        [DllImport("user32.dll", SetLastError=true)] public static extern uint SendInput(uint count, Input[] inputs, int size);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wp, IntPtr lp);
        [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint from, uint to, bool attach);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr window,int command);
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        public static void SetDpi() { try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { SetProcessDPIAware(); } }
        public static IntPtr Root(IntPtr window) { return GetAncestor(window, 2); }
        public static Rectangle Bounds(IntPtr window) { Rect r; return GetWindowRect(window, out r) ? r.Rectangle : Rectangle.Empty; }
        public static int Pid(IntPtr window) { uint pid; GetWindowThreadProcessId(window, out pid); return (int)pid; }
        public static string Title(IntPtr window) { var b = new StringBuilder(512); GetWindowText(window,b,b.Capacity); return b.ToString(); }
        public static bool IsForeground(IntPtr window) { return IsWindow(window) && Root(GetForegroundWindow()) == Root(window) && !IsIconic(window); }
        public static bool PointBelongsTo(IntPtr window, int x, int y) { return Root(WindowFromPoint(new Point(x,y))) == Root(window); }
        public static bool Click(IntPtr window, int x, int y) {
            if (!IsForeground(window) || !PointBelongsTo(window,x,y)) return false;
            Rectangle screen = SystemInformation.VirtualScreen;
            int ax = (int)Math.Round((x-screen.Left) * 65535.0 / Math.Max(1,screen.Width-1));
            int ay = (int)Math.Round((y-screen.Top) * 65535.0 / Math.Max(1,screen.Height-1));
            var inputs = new Input[3];
            inputs[0].value.mouse = new MouseInput { dx=ax, dy=ay, flags=0x8000|0x4000|0x0001 };
            inputs[1].value.mouse = new MouseInput { flags=0x0002 };
            inputs[2].value.mouse = new MouseInput { flags=0x0004 };
            return SendInput(3,inputs,Marshal.SizeOf(typeof(Input))) == 3;
        }
        public static bool SendKeysForTest(params ushort[] keys) {
            var inputs = new Input[keys.Length * 2];
            for(int i=0;i<keys.Length;i++) inputs[i] = new Input { type=1, value = new InputUnion { key = new KeyInput { vk=keys[i] } } };
            for(int i=0;i<keys.Length;i++) inputs[keys.Length+i] = new Input { type=1, value = new InputUnion { key = new KeyInput { vk=keys[keys.Length-i-1], flags=2 } } };
            return SendInput((uint)inputs.Length,inputs,Marshal.SizeOf(typeof(Input))) == inputs.Length;
        }
    }
}
