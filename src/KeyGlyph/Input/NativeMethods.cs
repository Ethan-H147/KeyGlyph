using System;
using System.Runtime.InteropServices;

namespace KeyGlyph.Input;

internal static class NativeMethods
{
    public const uint KeyUp = 0x0002, Extended = 0x0001, Unicode = 0x0004;
    public const int Caps = 0x14, LeftShift = 0xA0, RightShift = 0xA1, LeftCtrl = 0xA2,
        RightCtrl = 0xA3, LeftAlt = 0xA4, RightAlt = 0xA5, LeftWin = 0x5B, RightWin = 0x5C;
    public const int MenuMask = 0xFF, Packet = 0xE7;
    public static readonly nuint Tag = 0x4B47594C;

    [StructLayout(LayoutKind.Sequential)]
    internal struct HookData
    {
        public uint VirtualKey, ScanCode, Flags, Time;
        public nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KeyboardInput
    {
        public ushort VirtualKey, Scan;
        public uint Flags, Time;
        public nuint ExtraInfo;
    }

    // INPUT is a union. Its native size is determined by MOUSEINPUT even for keyboard events.
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Explicit)]
    internal struct InputUnion
    {
        [FieldOffset(0)] public KeyboardInput Keyboard;
        [FieldOffset(0)] private MouseInput _mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct InputEvent
    {
        public uint Type;
        public InputUnion Data;
    }

    internal delegate nint HookProc(int code, nint message, nint data);

    [StructLayout(LayoutKind.Sequential)]
    internal struct GuiInfo
    {
        public int Size, Flags;
        public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public int Left, Top, Right, Bottom;
    }
    [DllImport("user32.dll")] internal static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo info);
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint window, out uint process);

    [DllImport("user32.dll", SetLastError = true, EntryPoint = "SetWindowsHookExW")]
    public static extern nint SetWindowsHookEx(int hookType, HookProc callback, nint module, uint threadId);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")]
    public static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    public static extern nint GetModuleHandle(string? module);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint SendInput(uint count, [In] InputEvent[] inputs, int inputSize);
    [DllImport("user32.dll", EntryPoint = "MapVirtualKeyW")]
    public static extern uint MapVirtualKey(uint code, uint mapType);
    [DllImport("user32.dll")]
    public static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")]
    public static extern nint GetForegroundWindow();
    [DllImport("dwmapi.dll")]
    public static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
