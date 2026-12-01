using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using KeyGlyph.Models;
using static KeyGlyph.Input.NativeMethods;

namespace KeyGlyph.Input;

[Flags]
internal enum HeldKeys
{
    None = 0, LeftCtrl = 1, RightCtrl = 2, LeftShift = 4, RightShift = 8,
    LeftAlt = 16, RightAlt = 32, LeftWin = 64, RightWin = 128, AltGrCtrl = 256, InitialCtrl = 512
}

internal sealed record MappedSymbol(string Output, string Name, string Category, Shortcut? BindingShortcut)
{
    public string OutputPreview => SymbolBinding.Preview(Output);
}

internal sealed class BindingMap
{
    private readonly Dictionary<Shortcut, MappedSymbol> _shortcuts;
    private readonly Dictionary<Shortcut, MappedSymbol> _letters = new();
    private readonly Dictionary<Shortcut, MappedSymbol?> _overrides = new();
    public bool UsesCaps { get; }
    public BindingMap(LibrarySettings settings) : this(settings.Bindings, settings.Alphabet)
    {
        foreach (var edit in settings.AlphabetOverrides.Where(e => e.Alphabet == settings.Alphabet))
        {
            var chord = new Shortcut(edit.Shift ? ChordModifiers.Shift : ChordModifiers.None, edit.Key);
            _overrides[chord] = edit.Output.Length == 0 ? null
                : new(edit.Output, "Custom output", edit.Alphabet.ToString(), null);
        }
    }

    public BindingMap(IEnumerable<SymbolBinding> bindings, TypingAlphabet alphabet = TypingAlphabet.Greek)
    {
        var enabled = bindings.Where(b => b.Enabled).ToArray();
        _shortcuts = enabled.ToDictionary(b => b.Shortcut, b => new MappedSymbol(b.Output, b.Name, b.Category, b.Shortcut));
        if (alphabet == TypingAlphabet.Cyrillic)
        {
            foreach (var (key, letter, name) in CyrillicLayout.Letters)
            {
                _letters[new(ChordModifiers.None, key)] = new(letter.ToString(), name, "Cyrillic lowercase", null);
                _letters[new(ChordModifiers.Shift, key)] = new(char.ToUpperInvariant(letter).ToString(), name, "Cyrillic uppercase", null);
            }
        }
        else
        {
            foreach (var (name, key, lower, upper) in Presets.GreekLetters)
            {
                _letters[new(ChordModifiers.None, key)] = new(lower, name, "Greek lowercase", null);
                if (upper is not null)
                    _letters[new(ChordModifiers.Shift, key)] = new(upper, name, "Greek uppercase", null);
            }
        }
        UsesCaps = _shortcuts.Keys.Any(k => (k.Modifiers & ChordModifiers.CapsLock) != 0);
    }
    public MappedSymbol? Resolve(Shortcut chord, bool alphabetMode)
    {
        if (alphabetMode && _overrides.TryGetValue(chord, out var custom)) return custom;
        return _shortcuts.GetValueOrDefault(chord) ?? (alphabetMode ? _letters.GetValueOrDefault(chord) : null);
    }
}

internal enum KeyAction { Pass, Swallow, TypeText, ToggleAlphabet, TogglePause, TapCaps, Recorded, CancelRecording, InvalidRecording }
internal readonly record struct Decision(KeyAction Action, Shortcut Chord = default, string? Text = null);

internal sealed class ShortcutState
{
    // A key keeps its original routing until key-up, even across a pause or library change.
    private enum Route : byte { Up, Passed, Claimed }
    private readonly Route[] _routes = new Route[256];
    private bool _capsDown, _capsOwned, _capsUsed;
    public Key AlphabetToggleKey { get; set; }
    public volatile bool AlphabetActive;
    public HeldKeys Held { get; private set; }
    public bool CapsHeld => _capsDown;
    public void Claim(int vk) => _routes[vk] = Route.Claimed;

    public static HeldKeys Modifier(int vk) => vk switch
    {
        LeftCtrl => HeldKeys.LeftCtrl, RightCtrl => HeldKeys.RightCtrl,
        LeftShift => HeldKeys.LeftShift, RightShift => HeldKeys.RightShift,
        LeftAlt => HeldKeys.LeftAlt, RightAlt => HeldKeys.RightAlt,
        LeftWin => HeldKeys.LeftWin, RightWin => HeldKeys.RightWin, _ => HeldKeys.None
    };

    public void Seed(Func<int, bool> isDown)
    {
        Held = HeldKeys.None;
        Array.Clear(_routes);
        _capsOwned = _capsUsed = false;
        for (int vk = 1; vk < 255; vk++)
        {
            if (!isDown(vk)) continue;
            Held |= Modifier(vk);
            _routes[vk] = Route.Passed;
        }
        _capsDown = isDown(Caps);
        // An initial snapshot cannot distinguish physical left Ctrl from AltGr's companion.
        // Either kind of left-Ctrl release resolves it when that first press ends.
        if ((Held & (HeldKeys.LeftCtrl | HeldKeys.RightAlt)) == (HeldKeys.LeftCtrl | HeldKeys.RightAlt))
            Held = (Held & ~HeldKeys.LeftCtrl) | HeldKeys.InitialCtrl;
    }

    public bool ShouldRestore(int vk) => vk == LeftCtrl
        ? (Held & (HeldKeys.LeftCtrl | HeldKeys.AltGrCtrl | HeldKeys.InitialCtrl)) != 0
        : (Held & Modifier(vk)) != 0;

    public Decision Process(int vk, uint scan, bool down, BindingMap bindings, bool paused, bool recording)
    {
        if (vk is < 1 or > 254 || vk == Packet) return default;
        if (vk == Caps)
        {
            if (down && !_capsDown)
            {
                _capsDown = true;
                _capsOwned = recording || (!paused && bindings.UsesCaps);
                _capsUsed = Held != HeldKeys.None || recording;
            }
            bool owned = _capsOwned;
            bool tap = owned && !_capsUsed && !down;
            if (!down) { _capsDown = false; _capsOwned = false; }
            return new(tap ? KeyAction.TapCaps : owned ? KeyAction.Swallow : KeyAction.Pass);
        }
        if (down && _capsOwned) _capsUsed = true;

        // Windows marks the layout-generated Ctrl companion to AltGr with scan code 0x21D.
        // It is visible to the target, but is not a Ctrl the user chose for their shortcut.
        var modifier = vk == LeftCtrl && scan == 0x21D ? HeldKeys.AltGrCtrl : Modifier(vk);
        if (modifier != 0)
        {
            if (vk == LeftCtrl && !down) Held &= ~HeldKeys.InitialCtrl;
            if (down) Held |= modifier;
            else Held &= ~modifier;
            return default;
        }

        var route = _routes[vk];
        if (!down || route != Route.Up)
        {
            if (!down) _routes[vk] = Route.Up;
            return new(route == Route.Claimed ? KeyAction.Swallow : KeyAction.Pass);
        }

        var result = Decide(vk, bindings, paused, recording);
        _routes[vk] = result.Action == KeyAction.Pass ? Route.Passed : Route.Claimed;
        return result;
    }

    private Decision Decide(int vk, BindingMap bindings, bool paused, bool recording)
    {
        if ((Held & (HeldKeys.LeftWin | HeldKeys.RightWin)) != 0) return default;
        var mods = ChordModifiers.None;
        if ((Held & (HeldKeys.LeftCtrl | HeldKeys.RightCtrl)) != 0) mods |= ChordModifiers.Ctrl;
        if ((Held & (HeldKeys.InitialCtrl | HeldKeys.RightAlt)) == HeldKeys.InitialCtrl) mods |= ChordModifiers.Ctrl;
        if ((Held & (HeldKeys.LeftShift | HeldKeys.RightShift)) != 0) mods |= ChordModifiers.Shift;
        if ((Held & HeldKeys.LeftAlt) != 0) mods |= ChordModifiers.Alt;
        if ((Held & HeldKeys.RightAlt) != 0) mods |= ChordModifiers.RightAlt;
        if (_capsOwned) mods |= ChordModifiers.CapsLock;
        if (!recording && mods == 0 && (paused || AlphabetToggleKey == Key.None)) return default;
        var chord = new Shortcut(mods, KeyInterop.KeyFromVirtualKey(vk));
        if (recording)
        {
            if (chord.Key == Key.Escape) return new(KeyAction.CancelRecording);
            if (!chord.IsValid || chord == Shortcut.Pause) return new(KeyAction.InvalidRecording, chord);
            return new(KeyAction.Recorded, chord);
        }
        if (chord == Shortcut.Pause)
        {
            AlphabetActive = false;
            return new(KeyAction.TogglePause);
        }
        if (!paused && mods == 0 && AlphabetToggleKey != Key.None && chord.Key == AlphabetToggleKey)
        {
            AlphabetActive = !AlphabetActive;
            return new(KeyAction.ToggleAlphabet);
        }
        if (!paused && bindings.Resolve(chord, AlphabetActive && !_capsDown) is { } binding)
            return new(KeyAction.TypeText, chord, binding.Output);
        return default;
    }
}
