using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using KeyGlyph.Models;
using Microsoft.Win32;
using static KeyGlyph.Input.NativeMethods;

namespace KeyGlyph.Input;

internal sealed class KeyboardEngine : IDisposable
{
    private sealed record Capture(nint Window, Action<Decision> Receive);
    private readonly Dispatcher _ui;
    private readonly Thread _thread;
    private readonly HookProc _callback;
    private readonly ShortcutState _state = new();
    private readonly TextExpansion _expansion = new();
    private Dispatcher? _pump;
    private nint _hook;
    private BindingMap _bindings;
    private int _paused, _noticePending;
    private Capture? _capture;
    private nint _layoutEditor;
    public event Action? AlphabetModeChanged;
    public bool AlphabetActive => _state.AlphabetActive;
    public event Action? PauseChanged;
    public event Action? InputFailed;
    public bool Paused { get => Volatile.Read(ref _paused) != 0; set { Volatile.Write(ref _paused, value ? 1 : 0); if (value) _pump?.Invoke(() => { _state.AlphabetActive = false; _expansion.Reset(); }); } }

    public KeyboardEngine(LibrarySettings settings, Dispatcher ui)
    {
        _ui = ui;
        _bindings = new(settings);
        _state.AlphabetToggleKey = settings.AlphabetToggleKey;
        Paused = settings.Paused;
        _callback = OnKey;
        using var ready = new ManualResetEventSlim();
        Exception? error = null;
        _thread = new Thread(() =>
        {
            try
            {
                _pump = Dispatcher.CurrentDispatcher;
                _hook = SetWindowsHookEx(13, _callback, GetModuleHandle(null), 0);
                if (_hook == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
                _expansion.Configure(new(settings));
                RefreshHeldKeys();
            }
            catch (Exception ex) { error = ex; }
            finally { ready.Set(); }
            try { if (error is null) Dispatcher.Run(); }
            finally { _expansion.Dispose(); if (_hook != 0) UnhookWindowsHookEx(_hook); }
        }) { IsBackground = true, Name = "KeyGlyph keyboard" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait();
        if (error is not null) throw new InvalidOperationException("Windows could not start the shortcut listener.", error);
        SystemEvents.SessionSwitch += SessionSwitched;
        SystemEvents.PowerModeChanged += PowerChanged;
    }

    public void SetAlphabetKey(System.Windows.Input.Key key) => _pump!.Invoke(() =>
    {
        _state.AlphabetToggleKey = key;
        _state.AlphabetActive = false;
    });

    public void SetBindings(BindingMap map) => Volatile.Write(ref _bindings, map);
    public void SetReplacements(ReplacementMatcher matcher) => _pump!.Invoke(() => _expansion.Configure(matcher));
    public void Record(nint window, Action<Decision> receive) => Volatile.Write(ref _capture, new(window, receive));
    public void EndRecording() => Volatile.Write(ref _capture, null);
    public void SetLayoutEditor(nint window) => Volatile.Write(ref _layoutEditor, window);
    internal bool Insert(InputTarget target, string text) => _pump!.Invoke(() =>
    {
        if (Paused || target != InputTarget.Current()) return false;
        _expansion.Reset();
        return UnicodeSender.Type(text, _state.Held);
    });

    private void RefreshHeldKeys()
    {
        _expansion.Reset();
        _state.Seed(vk => GetAsyncKeyState(vk) < 0);
    }

    // Releases on the lock screen or during sleep may never reach this desktop's hook.
    private void SessionSwitched(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect)
            _pump?.BeginInvoke(new Action(RefreshHeldKeys));
    }
    private void PowerChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) _pump?.BeginInvoke(new Action(RefreshHeldKeys));
    }

    private nint OnKey(int code, nint message, nint pointer)
    {
        if (code < 0) return CallNextHookEx(0, code, message, pointer);
        var data = Marshal.PtrToStructure<HookData>(pointer);
        bool down = (data.Flags & 0x80) == 0;
        int vk = (int)data.VirtualKey;
        if (data.ExtraInfo == Tag)
        {
            // A physical key-up may already have been queued ahead of our restore event.
            if (down && ShortcutState.Modifier(vk) != 0 && !_state.ShouldRestore(vk)) return 1;
            return CallNextHookEx(0, code, message, pointer);
        }
        // Some input providers emit the generic modifier VKs instead of their sided forms.
        vk = vk switch
        {
            0x10 => (data.ScanCode & 0xFF) == 0x36 ? RightShift : LeftShift,
            0x11 => (data.Flags & Extended) != 0 ? RightCtrl : LeftCtrl,
            0x12 => (data.Flags & Extended) != 0 ? RightAlt : LeftAlt, _ => vk
        };
        var capture = Volatile.Read(ref _capture);
        bool recording = capture is not null && capture.Window == GetForegroundWindow();
        var editor = Volatile.Read(ref _layoutEditor);
        bool editing = editor != 0 && editor == GetForegroundWindow();
        var decision = _state.Process(vk, data.ScanCode, down, Volatile.Read(ref _bindings), Paused || editing, recording);
        TextReplacement? replacement = null;
        if (down)
        {
            if (decision.Action == KeyAction.Pass && !Paused && !_state.CapsHeld && !_state.AlphabetActive && !recording && !editing)
                replacement = _expansion.Match(vk, data.ScanCode, _state.Held);
            else _expansion.Reset();
        }
        if (decision.Action == KeyAction.Pass && replacement is null) return CallNextHookEx(0, code, message, pointer);
        bool sent = true;
        if (replacement is not null)
        {
            _state.Claim(vk);
            int erase = replacement.Trigger.Length - (replacement.AfterSpace ? 0 : 1);
            sent = UnicodeSender.Type(replacement.Output + (replacement.AfterSpace ? " " : ""), _state.Held, erase);
        }
        switch (decision.Action)
        {
            case KeyAction.ToggleAlphabet:
                _ui.BeginInvoke(new Action(() => AlphabetModeChanged?.Invoke()));
                break;
            case KeyAction.TypeText:
                sent = UnicodeSender.Type(decision.Text!, _state.Held);
                break;
            case KeyAction.TapCaps:
                sent = UnicodeSender.TapCaps();
                break;
            case KeyAction.TogglePause:
                int previous;
                do { previous = Volatile.Read(ref _paused); }
                while (Interlocked.CompareExchange(ref _paused, 1 - previous, previous) != previous);
                sent = UnicodeSender.MaskAlt(_state.Held);
                _ui.BeginInvoke(new Action(() => PauseChanged?.Invoke()));
                break;
            case KeyAction.Recorded:
            case KeyAction.CancelRecording:
            case KeyAction.InvalidRecording:
                sent = UnicodeSender.MaskAlt(_state.Held);
                if (decision.Action != KeyAction.InvalidRecording)
                    Interlocked.CompareExchange(ref _capture, null, capture);
                _ui.BeginInvoke(new Action(() => capture!.Receive(decision)));
                break;
        }
        if (!sent && Interlocked.Exchange(ref _noticePending, 1) == 0)
            _ui.BeginInvoke(new Action(() => { Interlocked.Exchange(ref _noticePending, 0); InputFailed?.Invoke(); }));
        return 1;
    }

    public void Dispose()
    {
        SystemEvents.SessionSwitch -= SessionSwitched;
        SystemEvents.PowerModeChanged -= PowerChanged;
        EndRecording();
        _pump?.BeginInvokeShutdown(DispatcherPriority.Send);
        _thread.Join();
    }
}
