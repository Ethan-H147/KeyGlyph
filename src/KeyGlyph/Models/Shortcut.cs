using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using System.Windows.Input;

namespace KeyGlyph.Models;

[Flags]
public enum ChordModifiers { None = 0, Ctrl = 1, Alt = 2, Shift = 4, RightAlt = 8, CapsLock = 16 }

public readonly record struct Shortcut(ChordModifiers Modifiers, Key Key)
{
    public static readonly Shortcut Pause = new(ChordModifiers.Ctrl | ChordModifiers.Alt, Key.F12);
    public static readonly Shortcut InsertMenu = new(ChordModifiers.Ctrl | ChordModifiers.Alt, Key.Space);
    public static readonly Shortcut SaveSelection = new(ChordModifiers.Ctrl | ChordModifiers.Alt, Key.Insert);
    private const ChordModifiers Supported = ChordModifiers.Ctrl | ChordModifiers.Alt | ChordModifiers.Shift
        | ChordModifiers.RightAlt | ChordModifiers.CapsLock;

    [JsonIgnore]
    public bool IsValid => Modifiers != 0 && (Modifiers & ~Supported) == 0 && IsTrigger(Key);

    public static bool IsTrigger(Key key) => key is
        >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9 or >= Key.F1 and <= Key.F24 or
        >= Key.NumPad0 and <= Key.Divide or >= Key.Oem1 and <= Key.Oem102 or
        Key.Space or Key.Tab or Key.Return or Key.Back or Key.Delete or Key.Insert or
        Key.Home or Key.End or Key.PageUp or Key.PageDown or Key.Left or Key.Right or Key.Up or Key.Down;

    [JsonIgnore] public IReadOnlyList<string> KeyNames => GetKeyNames();

    public override string ToString() => string.Join(" + ", GetKeyNames());

    public static string FormatModifiers(ChordModifiers modifiers) => string.Join(" + ", ModifierNames(modifiers));

    private List<string> GetKeyNames()
    {
        var parts = ModifierNames(Modifiers);
        parts.Add(Key switch
        {
            >= Key.D0 and <= Key.D9 => ((int)Key - (int)Key.D0).ToString(),
            Key.OemComma => ",", Key.OemPeriod => ".", Key.OemPlus => "=", Key.OemMinus => "−",
            Key.Oem1 => ";", Key.Oem2 => "/", Key.Oem3 => "`", Key.Oem4 => "[", Key.Oem5 => "\\",
            Key.Oem6 => "]", Key.Oem7 => "'", Key.Oem102 => "OEM 102", Key.Return => "Enter",
            Key.Prior => "Page Up", Key.Next => "Page Down", Key.Back => "Backspace", _ => Key.ToString()
        });
        return parts;
    }

    private static List<string> ModifierNames(ChordModifiers modifiers)
    {
        var parts = new List<string>(6);
        if (modifiers.HasFlag(ChordModifiers.Ctrl)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ChordModifiers.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ChordModifiers.RightAlt)) parts.Add("Right Alt");
        if (modifiers.HasFlag(ChordModifiers.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(ChordModifiers.CapsLock)) parts.Add("Caps Lock");
        return parts;
    }
}
