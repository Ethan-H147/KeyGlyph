using System.Collections.Generic;
using System.Runtime.InteropServices;
using static KeyGlyph.Input.NativeMethods;

namespace KeyGlyph.Input;

internal static class UnicodeSender
{
    private static readonly int[] ModifierOrder = [LeftCtrl, RightCtrl, LeftShift, RightShift, LeftAlt, RightAlt];
    private static readonly int InputSize = Marshal.SizeOf<InputEvent>();
    private const HeldKeys AltKeys = HeldKeys.LeftAlt | HeldKeys.RightAlt;

    internal static InputEvent[] Plan(string text, HeldKeys held, int backspaces = 0)
    {
        var inputs = new List<InputEvent>(text.Length * 2 + 16);
        if ((held & (HeldKeys.AltGrCtrl | HeldKeys.InitialCtrl)) != 0) held |= HeldKeys.LeftCtrl;
        bool maskAlt = (held & AltKeys) != 0;
        if (maskAlt) AddMenuMask(inputs);
        for (int i = ModifierOrder.Length - 1; i >= 0; i--)
        {
            int key = ModifierOrder[i];
            if ((held & ShortcutState.Modifier(key)) != 0) inputs.Add(KeyEvent(key, true));
        }
        for (int i = 0; i < backspaces; i++)
        {
            inputs.Add(KeyEvent(0x08, false));
            inputs.Add(KeyEvent(0x08, true));
        }
        foreach (char unit in text)
        {
            inputs.Add(Event(0, unit, Unicode));
            inputs.Add(Event(0, unit, Unicode | KeyUp));
        }
        foreach (int key in ModifierOrder)
            if ((held & ShortcutState.Modifier(key)) != 0) inputs.Add(KeyEvent(key, false));
        if (maskAlt) AddMenuMask(inputs);
        return inputs.ToArray();
    }

    public static bool Type(string text, HeldKeys held, int backspaces = 0) => Send(Plan(text, held, backspaces));
    public static bool TapCaps() => Send([KeyEvent(Caps, false), KeyEvent(Caps, true)]);
    public static bool MaskAlt(HeldKeys held) => (held & AltKeys) == 0 ||
        Send([KeyEvent(MenuMask, false), KeyEvent(MenuMask, true)]);

    private static void AddMenuMask(List<InputEvent> inputs)
    {
        // An otherwise solitary Alt release can move focus to an application's menu.
        inputs.Add(KeyEvent(MenuMask, false));
        inputs.Add(KeyEvent(MenuMask, true));
    }

    private static InputEvent KeyEvent(int vk, bool up)
    {
        uint flags = vk is RightAlt or RightCtrl ? Extended : 0;
        return Event((ushort)vk, (ushort)(MapVirtualKey((uint)vk, 0) & 0xFF), flags | (up ? KeyUp : 0));
    }

    private static InputEvent Event(ushort vk, ushort scan, uint flags) => new()
    {
        Type = 1, Data = new InputUnion { Keyboard = new KeyboardInput { VirtualKey = vk, Scan = scan, Flags = flags, ExtraInfo = Tag } }
    };

    private static bool Send(InputEvent[] batch)
    {
        int sent = (int)SendInput((uint)batch.Length, batch, InputSize);
        if (sent == batch.Length) return true;
        if (sent > 0)
        {
            var cleanup = Repair(batch, sent);
            if (cleanup.Length > 0) SendInput((uint)cleanup.Length, cleanup, InputSize);
        }
        return false;
    }

    // After a short write, close an unfinished packet and restore only released modifiers.
    // Replaying the text would duplicate the prefix already delivered to the application.
    internal static InputEvent[] Repair(InputEvent[] batch, int sent)
    {
        var cleanup = new List<InputEvent>();
        var released = new HashSet<int>();
        for (int i = 0; i < sent; i++)
        {
            var key = batch[i].Data.Keyboard;
            if (ShortcutState.Modifier(key.VirtualKey) == 0) continue;
            if ((key.Flags & KeyUp) != 0) released.Add(key.VirtualKey);
            else released.Remove(key.VirtualKey);
        }
        var last = batch[sent - 1].Data.Keyboard;
        if (ShortcutState.Modifier(last.VirtualKey) == 0 && (last.Flags & KeyUp) == 0)
            cleanup.Add(Event(last.VirtualKey, last.Scan, last.Flags | KeyUp));
        foreach (int vk in ModifierOrder)
            if (released.Contains(vk)) cleanup.Add(KeyEvent(vk, false));
        if (System.Array.Exists(batch, e => e.Data.Keyboard.VirtualKey is LeftAlt or RightAlt)) AddMenuMask(cleanup);
        return cleanup.ToArray();
    }
}
