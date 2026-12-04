using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using KeyGlyph.Models;

namespace KeyGlyph.Input;

internal enum QuickAction { Insert = 1, SaveSelection }

internal sealed class QuickHotkeys : IDisposable
{
    private readonly HwndSource _source;
    private readonly Dictionary<QuickAction, Shortcut> _registered = new();
    internal event Action<QuickAction, InputTarget>? Invoked;
    internal string? Warning { get; private set; }

    internal QuickHotkeys()
    {
        _source = new HwndSource(new HwndSourceParameters("KeyGlyph quick shortcuts") { ParentWindow = -3, WindowStyle = 0 });
        _source.AddHook(OnMessage);
    }

    internal bool Configure(LibrarySettings settings)
    {
        foreach (var action in _registered.Keys)
            UnregisterHotKey(_source.Handle, (int)action);
        _registered.Clear();
        Warning = null;
        if (!settings.Paused)
        {
            Register(QuickAction.Insert, settings.InsertMenuShortcut);
            Register(QuickAction.SaveSelection, settings.SaveSelectionShortcut);
        }
        return Warning is null;
    }

    private void Register(QuickAction action, Shortcut? shortcut)
    {
        if (shortcut is not { } chord) return;
        uint modifiers = 0x4000; // MOD_NOREPEAT
        if (chord.Modifiers.HasFlag(ChordModifiers.Alt)) modifiers |= 1;
        if (chord.Modifiers.HasFlag(ChordModifiers.Ctrl)) modifiers |= 2;
        if (chord.Modifiers.HasFlag(ChordModifiers.Shift)) modifiers |= 4;
        if (RegisterHotKey(_source.Handle, (int)action, modifiers, (uint)KeyInterop.VirtualKeyFromKey(chord.Key)))
            _registered.Add(action, chord);
        else
            Warning = $"{chord} is unavailable. Choose another shortcut in Preferences.";
    }

    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == 0x0312 && _registered.ContainsKey((QuickAction)(int)wParam))
        {
            handled = true;
            if (InputTarget.Current() is { } target)
                Invoked?.Invoke((QuickAction)(int)wParam, target);
        }
        return 0;
    }

    public void Dispose()
    {
        foreach (var action in _registered.Keys) UnregisterHotKey(_source.Handle, (int)action);
        _source.Dispose();
    }
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint window, int id);
}
