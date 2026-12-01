using System;
using System.IO;
using System.Diagnostics;
using System.ComponentModel;
using System.Runtime.InteropServices;
using KeyGlyph.Models;
using static KeyGlyph.Input.NativeMethods;

namespace KeyGlyph.Input;

// Owned by the keyboard thread. Mouse clicks invalidate a partial match even in the same edit field.
internal sealed class TextExpansion : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct GuiInfo
    {
        public int Size, Flags;
        public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public int Left, Top, Right, Bottom;
    }
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo info);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] private static extern nint GetKeyboardLayout(uint thread);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ToUnicodeEx(uint key, uint scan, byte[] state, [Out] char[] buffer, int size, uint flags, nint layout);

    private ReplacementMatcher _matcher = new([]);
    private readonly byte[] _keys = new byte[256];
    private readonly char[] _chars = new char[8];
    private readonly HookProc _mouseCallback;
    private nint _mouseHook, _window, _field;
    private uint _lastProcess;
    private bool _excluded;
    internal TextExpansion() => _mouseCallback = OnMouse;
    internal void Configure(ReplacementMatcher matcher)
    {
        if (matcher.Active && _mouseHook == 0)
        {
            _mouseHook = SetWindowsHookEx(14, _mouseCallback, GetModuleHandle(null), 0);
            if (_mouseHook == 0) throw new IOException("Windows could not start text replacements.");
        }
        if (!matcher.Active) Dispose();
        _matcher = matcher;
        _lastProcess = 0;
        Reset();
    }

    private nint OnMouse(int code, nint message, nint data)
    {
        if (code >= 0 && message != 0x0200) Reset();
        return CallNextHookEx(0, code, message, data);
    }
    internal void Reset() => _matcher.Reset();
    internal TextReplacement? Match(int vk, uint scan, HeldKeys held)
    {
        if (!_matcher.Active) return null;
        if (vk is LeftShift or RightShift) return null;
        if (vk is < 0 or > 254 || (held & ~(HeldKeys.LeftShift | HeldKeys.RightShift)) != 0)
        { Reset(); return null; }
        nint window = GetForegroundWindow();
        uint thread = GetWindowThreadProcessId(window, out var pid);
        var info = new GuiInfo { Size = Marshal.SizeOf<GuiInfo>() };
        if (thread == 0 || pid == Environment.ProcessId || !GetGUIThreadInfo(thread, ref info) || info.Focus == 0 || (info.Flags & ~1) != 0)
        { Reset(); return null; }
        if (_matcher.ExcludedApps.Count > 0)
        {
            if (_lastProcess != pid || window != _window)
            {
                try
                {
                    using var process = Process.GetProcessById((int)pid);
                    _excluded = _matcher.ExcludedApps.Contains(process.ProcessName + ".exe");
                }
                catch (Exception ex) when (ex is Win32Exception or ArgumentException or InvalidOperationException) { _excluded = true; }
                _lastProcess = pid;
            }
            if (_excluded) { _window = window; Reset(); return null; }
        }
        if (window != _window || info.Focus != _field) Reset();
        _window = window;
        _field = info.Focus;
        _keys[0x10] = held == HeldKeys.None ? (byte)0 : (byte)128;
        int length = ToUnicodeEx((uint)vk, scan, _keys, _chars, _chars.Length, 4, GetKeyboardLayout(thread));
        // Trigger matching ignores case, so the Caps Lock toggle bit is immaterial.
        char typed = _chars[0];
        Array.Clear(_chars);
        if (length != 1) { Reset(); return null; }
        return _matcher.Advance(typed);
    }
    public void Dispose()
    {
        if (_mouseHook != 0) UnhookWindowsHookEx(_mouseHook);
        _mouseHook = 0;
    }
}
