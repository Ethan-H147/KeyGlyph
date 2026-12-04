using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Input;
using KeyGlyph.Input;
using KeyGlyph.Models;
using KeyGlyph.Storage;
using static KeyGlyph.Input.NativeMethods;

namespace KeyGlyph.Checks;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            if (args.Contains("--receiver")) return DesktopChecks.Receive();
            CheckPresets();
            CheckPackModifiers();
            CheckReplacements();
            CheckBindingOrder();
            CheckStore();
            CheckRouting();
            CheckAlphabetTyping();
            CheckInjection();
            Console.WriteLine("Passed preset, persistence, shortcut routing, and native input batch checks.");
            bool chrome = args.Contains("--chrome"), code = args.Contains("--vscode");
            bool ui = args.Contains("--ui") || args.Contains("--settings");
            bool quick = args.Contains("--quick-actions");
            if (quick || args.Contains("--desktop") || ui || chrome || code) DesktopChecks.Run(chrome, code, ui, args.Contains("--ui"), quick);
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    internal static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
    private static void Reject<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }

    private static void CheckPresets()
    {
        var settings = Presets.CreateDefaults();
        Require(settings.Bindings.Count == 64 && settings.Bindings.Count(b => b.Enabled) == 49, "Factory library counts");
        Require(Presets.All[0].Defaults.Select(b => b.Output).ToHashSet().SetEquals("αβγδεζηθικλμνξοπρσςτυφχψω".Select(c => c.ToString())), "Lowercase alphabet");
        Require(string.Concat(Presets.All[1].Defaults.Select(b => b.Output)) == "ΑΒΓΔΕΖΗΘΙΚΛΜΝΞΟΠΡΣΤΥΦΧΨΩ", "Uppercase alphabet");
        Require(string.Concat(Presets.All[2].Defaults.Select(b => b.Output)) == "±≠≤≥≈∞∑∫∂∇∀∃∈→⇒", "Math pack coverage");
        var first = settings.Bindings[0];
        var math = Presets.All[2];
        var changed = settings.Upsert(first with { Name = "Edited alpha" });
        changed = math.Apply(changed, PackAction.Enable);
        Require(changed.Bindings.All(b => b.Enabled) && changed.Bindings[0].Name == "Edited alpha", "Independent pack enable");
        var custom = first with { Id = "custom", Enabled = false, Output = "😀𝛼", Name = "Custom" };
        changed = changed.Upsert(custom);
        Reject<InvalidDataException>(() => changed.Upsert(custom with { Enabled = true }));
        var removed = changed with { Bindings = changed.Bindings.Where(b => b.Id != first.Id).ToArray() };
        var restored = Presets.All[0].Apply(removed, PackAction.Reset);
        Require(restored.Bindings.Contains(first) && restored.Bindings.Contains(custom), "Pack reset preserves custom bindings and restores missing members");
        Reject<InvalidDataException>(() => restored.Upsert(first with { Shortcut = Shortcut.Pause }));
        Reject<InvalidDataException>(() => restored.Upsert(first with { Shortcut = new(0, Key.A) }));
        Reject<InvalidDataException>(() => restored.Upsert(first with { Output = "\uD800" }));
        Reject<InvalidDataException>(() => restored.Upsert(first with { Name = " " }));
        var mathKey = math.Defaults[0];
        var conflict = settings.Upsert(custom with { Shortcut = mathKey.Shortcut, Enabled = true });
        Reject<InvalidDataException>(() => math.Apply(conflict, PackAction.Enable));
        Require(!conflict.Bindings.Single(b => b.Id == mathKey.Id).Enabled, "Rejected pack change is atomic");
    }

    private static void CheckPackModifiers()
    {
        var defaults = Presets.CreateDefaults();
        var original = defaults.Bindings.First(b => b.Id == "lower.alpha");
        var library = defaults.Upsert(original with { Output = "α!", Shortcut = original.Shortcut with { Key = Key.F4 } });
        var custom = original with { Id = "custom", Shortcut = new(ChordModifiers.RightAlt, Key.J) };
        library = library.Upsert(custom);
        var swapped = library.SetPackModifier(ShortcutGroup.Greek, ChordModifiers.CapsLock);
        var customPackKeys = ChordModifiers.CapsLock | ChordModifiers.RightAlt;
        var customPack = swapped.SetPackModifier(ShortcutGroup.Greek, customPackKeys);
        Require(new BindingMap(customPack).Resolve(new(customPackKeys | ChordModifiers.Shift, Key.A), false)?.Output == "Α", "Custom pack keys preserve uppercase routing");
        var map = new BindingMap(swapped);
        Require(map.Resolve(new(ChordModifiers.CapsLock, Key.F4), false)?.Output == "α!" &&
            map.Resolve(new(ChordModifiers.CapsLock | ChordModifiers.Shift, Key.A), false)?.Output == "Α", "Greek changes modifier and preserves edited triggers and outputs");
        Require(map.Resolve(new(ChordModifiers.None, Key.A), true)?.Output == "α", "Alphabet layout stays independent");
        Require(swapped.Bindings.Contains(custom) && swapped.Bindings.Select(b => b.Id).SequenceEqual(library.Bindings.Select(b => b.Id)), "Custom bindings and order survive a swap");
        var enabled = Presets.All[2].Apply(swapped, PackAction.Enable);
        Require(new BindingMap(enabled).Resolve(new(ChordModifiers.Ctrl | ChordModifiers.Alt, Key.A), false)?.Output == "≈", "Math retains its new modifier after enabling");
        Reject<InvalidDataException>(() => enabled.SetPackModifier(ShortcutGroup.Math, ChordModifiers.RightAlt));
        var missing = enabled with { Bindings = enabled.Bindings.Where(b => b.Id != original.Id).ToArray() };
        foreach (var action in new[] { PackAction.Reset, PackAction.Enable })
            Require(Presets.All[0].Apply(missing, action).Bindings.Single(b => b.Id == original.Id).Shortcut == new Shortcut(ChordModifiers.CapsLock, Key.A), "Restored entries use the chosen modifier");
    }

    private static void CheckReplacements()
    {
        var email = new TextReplacement("personalemail1", "me@example.test");
        var shortForm = new TextReplacement("sig", "Best,", true);
        var command = new TextReplacement(@"\uin", "∈");
        var phrase = new TextReplacement("r->s", "→", true);
        var library = (Presets.CreateDefaults() with { Replacements = [email, shortForm, command, phrase] }).Checked();
        var matcher = new ReplacementMatcher(library);
        TextReplacement? Type(string word)
        {
            TextReplacement? match = null;
            foreach (char c in word) match = matcher.Advance(c);
            return match;
        }
        Require(Type("PERSONALEMAIL1") == email, "Instant expansion ignores case");
        Require(Type(" xpersonalemail1") == null, "Abbreviations do not match inside a continuously typed word");
        Require(Type(" sig") == null && Type(" ") == shortForm, "Space expansion waits for the delimiter");
        Require(Type(@"word\uin") == command && Type(@" \uin") == command, "Backslash starts a command anywhere");
        Require(Type(" r->s ") == phrase, "Punctuation within a space-triggered abbreviation");
        Require(Type(" perxs\b\bsonalemail1") == email, "Correcting two letters preserves an instant abbreviation");
        Require(Type(" sigx\b ") == shortForm, "Backspace restores an abbreviation waiting for Space");
        Require(Type(" si \bg ") == shortForm, "Deleting an accidental space restores the prefix");
        Require(Type(" xz\bpersonalemail1") == null, "Backspace inside a word preserves its word boundary");
        Require(Type(" \\ux\bin") == command, "Correcting a punctuation-led abbreviation");
        Require(Type("sig ") == shortForm, "An instant replacement ending in a symbol allows the next abbreviation");
        Require(Type(" personal\temail1") == null, "Tab discards the prefix before focus changes");
        Require(Type(" si\t\bg ") == null, "Backspace cannot rewind navigation");
        Require(Type(new string('x', 100) + " perxs\b\bsonalemail1") == email, "Corrections work after the history wraps");
        Type("personal");
        matcher.Reset();
        Require(Type("email1") == null, "Reset discards partial matches");
        Type(" personalx");
        matcher.Reset();
        Require(Type("\bemail1") == null, "Backspace cannot restore a match from a different field");
        Require(!new ReplacementMatcher(library with { ReplacementsEnabled = false }).Active, "Independent expansion toggle");
        Reject<InvalidDataException>(() => (library with { Replacements = [email, email with { Trigger = email.Trigger.ToUpperInvariant() }] }).Checked());
        Reject<InvalidDataException>(() => (library with { Replacements = [email, email with { Trigger = "personal" }] }).Checked());
        Reject<InvalidDataException>(() => (library with { ReplacementExcludedApps = ["not/an/app"] }).Checked());
    }

    private static void CheckBindingOrder()
    {
        var initial = Presets.CreateDefaults();
        var alpha = initial.Bindings[0] with { Output = "λ", Enabled = false };
        var first = alpha with { Id = "custom-z" };
        var second = alpha with { Id = "custom-a" };
        var settings = initial with { Bindings = [first, initial.Bindings[2], second, alpha] };
        var moved = settings.MoveBinding(alpha.Id, first.Id, false);
        Require(moved.Bindings.SequenceEqual(new[] { alpha, first, initial.Bindings[2], second }), "Moving preserves all other rows and their values");
        Require(ReferenceEquals(moved, moved.MoveBinding(alpha.Id, first.Id, false)), "Adjacent insertion is a no-op");
        var reset = moved.RestoreBindingOrder();
        Require(reset.Bindings.SequenceEqual(new[] { alpha, initial.Bindings[2], first, second }), "Restore preserves custom order, edits, and missing presets");
    }

    private static void CheckAlphabetTyping()
    {
        var library = Presets.CreateDefaults();
        var edited = library.Upsert(library.Bindings.First(b => b.Id == "lower.beta") with { Enabled = false })
            .Upsert(library.Bindings.First(b => b.Id == "lower.alpha") with { Output = "α!" });
        var map = new BindingMap(edited.Bindings);
        var state = new ShortcutState();
        Decision Press(int vk, bool down = true, bool recording = false, bool paused = false) =>
            state.Process(vk, 0, down, map, paused, recording);
        Decision Tap(int vk)
        {
            var decision = Press(vk);
            Press(vk, false);
            return decision;
        }
        Require(Tap(0x77).Action == KeyAction.Pass, "Off leaves F8 available to apps");
        state.AlphabetToggleKey = library.AlphabetToggleKey;
        Require(Press(0x77, recording: true).Action == KeyAction.InvalidRecording && !state.AlphabetActive, "Recorder owns the key");
        Press(0x77, false);
        Require(Press(0x77).Action == KeyAction.ToggleAlphabet && Press(0x77).Action == KeyAction.Swallow && state.AlphabetActive, "One toggle per physical press");
        Require(Press(0x77, false).Action == KeyAction.Swallow, "Consume toggle release");
        Require(Tap('A').Text == "α" && Tap('V').Text == "ς" && Tap('B').Text == "β", "F8 ignores shortcut edits and disabled bindings");
        Press(LeftCtrl);
        Press(LeftAlt);
        Require(Tap('A').Text == "α!" && Tap('B').Action == KeyAction.Pass, "Ctrl+Alt uses its own bindings while F8 is on");
        Press(LeftAlt, false);
        Press(LeftCtrl, false);
        map = new BindingMap([]);
        Press(LeftShift);
        Require(Tap('A').Text == "Α", "Shift selects Greek uppercase");
        Press(LeftShift, false);
        Press(LeftCtrl);
        Require(Tap('C').Action == KeyAction.Pass && Tap(0x77).Action == KeyAction.Pass, "App command chords pass");
        Press(LeftCtrl, false);
        Require(Tap('1').Action == KeyAction.Pass && Tap(0x77).Action == KeyAction.ToggleAlphabet && Tap('A').Action == KeyAction.Pass, "Return to ordinary typing");
        Require(Press(0x77, paused: true).Action == KeyAction.Pass && !state.AlphabetActive, "Pause releases the toggle key");
        Reject<InvalidDataException>(() => (library with { AlphabetToggleKey = Key.A }).Checked());
        map = new BindingMap(library.Bindings, TypingAlphabet.Cyrillic);
        Press(0x77, false);
        Require(Tap(0x77).Action == KeyAction.ToggleAlphabet, "F8 enters Cyrillic mode");
        var letters = new HashSet<string>();
        foreach (var (key, _, _) in CyrillicLayout.Letters)
        {
            int vk = KeyInterop.VirtualKeyFromKey(key);
            var lower = Tap(vk).Text!;
            Press(LeftShift);
            Require(Tap(vk).Text == lower.ToUpperInvariant(), "Shift produces Cyrillic uppercase");
            Press(LeftShift, false);
            letters.Add(lower);
        }
        Require(letters.SetEquals("абвгдеёжзийклмнопрстуфхцчшщъыьэюя".Select(c => c.ToString())), "All 33 Russian letters");
        Require(Tap('F').Text == "а" && Tap('Z').Text == "я" && Tap(0xC0).Text == "ё", "Russian letter positions");
        Require(Tap(0x77).Action == KeyAction.ToggleAlphabet && Tap('F').Action == KeyAction.Pass, "Exit Cyrillic mode");
    }

    private static void CheckStore()
    {
        var temp = Directory.CreateTempSubdirectory("KeyGlyph-store-");
        try
        {
            string path = Path.Combine(temp.FullName, "bindings.json");
            var store = new SettingsStore(path);
            var original = store.LoadOrCreate(out var copy);
            Require(copy is null && File.ReadAllText(path).Contains("α"), "Readable first-run JSON");
            Require(original.AlphabetToggleKey == Key.F8 && SettingsStore.Read(path).AlphabetToggleKey == Key.F8, "New libraries default to F8");
            File.WriteAllText(path, """{"version":1,"bindings":[]}""");
            Require(SettingsStore.Read(path).AlphabetToggleKey == Key.F8, "Older libraries inherit F8");
            Require(SettingsStore.Read(path).InsertMenuShortcut == Shortcut.InsertMenu, "Older libraries gain the insert menu");
            File.WriteAllText(path, """{"version":1,"bindings":[{"id":"mine","name":"Mine","category":"Custom","output":"!","shortcut":{"modifiers":"Ctrl, Alt","key":"Space"}}]}""");
            var existingShortcut = SettingsStore.Read(path);
            Require(existingShortcut.InsertMenuShortcut == null && existingShortcut.Bindings.Single().Enabled, "An existing binding keeps its quick shortcut");
            SettingsStore.Write(path, existingShortcut);
            Require(SettingsStore.Read(path).InsertMenuShortcut == null, "An Off shortcut survives export");
            Reject<InvalidDataException>(() => (original with { SaveSelectionShortcut = original.InsertMenuShortcut }).Checked());
            File.WriteAllText(path, """{"version":1,"greekToggleKey":"F7","bindings":[]}""");
            var legacy = SettingsStore.Read(path);
            Require(legacy.AlphabetToggleKey == Key.F7 && legacy.Alphabet == TypingAlphabet.Greek, "Legacy toggle is retained and Greek is the default");
            SettingsStore.Write(path, original with { AlphabetToggleKey = Key.None });
            Require(SettingsStore.Read(path).AlphabetToggleKey == Key.None, "An explicit Off choice persists");
            var settings = original.Upsert(original.Bindings[0] with { Output = "αβ😀", Name = "Exported alpha" }) with { Paused = true, RunAtStartup = true, AlphabetToggleKey = Key.F9, Alphabet = TypingAlphabet.Cyrillic };
            settings = settings.SetAlphabetOutput(TypingAlphabet.Greek, Key.A, false, "custom")
                .SetAlphabetOutput(TypingAlphabet.Cyrillic, Key.A, true, "");
            SettingsStore.Write(path, settings);
            string exported = Path.Combine(temp.FullName, "export.json");
            SettingsStore.Write(exported, SettingsStore.Read(path));
            Require(File.ReadAllBytes(path).SequenceEqual(File.ReadAllBytes(exported)), "Export and import round trip");
            var restored = SettingsStore.Read(exported);
            Require(restored.Alphabet == TypingAlphabet.Cyrillic, "Alphabet choice survives export and import");
            Require(restored.AlphabetOverrides.SequenceEqual(settings.AlphabetOverrides), "Custom outputs and unassigned keys survive import");
            Require(restored.Bindings.SequenceEqual(settings.Bindings) && restored.Paused && restored.RunAtStartup && restored.AlphabetToggleKey == Key.F9, "All fields survived");
            var bad = settings with { Bindings = [settings.Bindings[0], settings.Bindings[0]] };
            Reject<InvalidDataException>(() => SettingsStore.Write(path, bad));
            Require(SettingsStore.Read(path).Bindings.SequenceEqual(settings.Bindings), "Rejected save kept prior file");
            File.WriteAllText(path, "{damaged");
            store.LoadOrCreate(out copy);
            Require(copy is not null && File.ReadAllText(copy) == "{damaged", "Damaged JSON backed up before recovery");
            File.WriteAllText(path, """{"version":42,"futureProperty":true}""");
            Reject<NotSupportedException>(() => store.LoadOrCreate(out _));
            Require(File.ReadAllText(path).Contains("futureProperty"), "Future schema preserved");
        }
        finally { foreach (var file in temp.GetFiles()) file.Delete(); temp.Delete(); }
    }

    private static void CheckRouting()
    {
        var settings = Presets.CreateDefaults();
        var first = settings.Bindings[0];
        var map = new BindingMap(Presets.All[2].Apply(settings, PackAction.Enable).Bindings.Concat(
            [first with { Id = "right", Shortcut = new(ChordModifiers.RightAlt, Key.A), Output = "right" },
             first with { Id = "right-ctrl", Shortcut = new(ChordModifiers.RightAlt | ChordModifiers.Ctrl, Key.A), Output = "real ctrl" }]));
        var state = new ShortcutState();
        bool paused = false, recording = false;
        Decision Edge(int vk, bool down = true, uint scan = 0) => state.Process(vk, scan, down, map, paused, recording);
        void Is(int vk, bool down, KeyAction action) => Require(Edge(vk, down).Action == action, $"Routing VK {vk:X2}, down={down}, expected {action}");
        Is(LeftCtrl, true, KeyAction.Pass);
        Is(LeftAlt, true, KeyAction.Pass);
        Require(Edge('A').Text == "α", "Lowercase chord");
        Is('A', true, KeyAction.Swallow);
        paused = true;
        Is(LeftAlt, false, KeyAction.Pass);
        Is('A', false, KeyAction.Swallow);
        Is(LeftAlt, true, KeyAction.Pass);
        Is('A', true, KeyAction.Pass);
        paused = false;
        Is('A', true, KeyAction.Pass);
        Is('A', false, KeyAction.Pass);
        Is(RightShift, true, KeyAction.Pass);
        Require(Edge('A').Text == "Α", "Uppercase chord");
        Is('A', false, KeyAction.Swallow);
        Is(RightShift, false, KeyAction.Pass);
        Is(LeftWin, true, KeyAction.Pass);
        Is('A', true, KeyAction.Pass);
        Is('A', false, KeyAction.Pass);
        Is(LeftWin, false, KeyAction.Pass);
        paused = true;
        Is(0x7B, true, KeyAction.TogglePause);
        Is(0x7B, true, KeyAction.Swallow);
        Is(0x7B, false, KeyAction.Swallow);
        paused = false;
        Is(LeftAlt, false, KeyAction.Pass);
        Is(LeftCtrl, false, KeyAction.Pass);
        Is(Caps, true, KeyAction.Swallow);
        Is(Caps, false, KeyAction.TapCaps);
        Is(Caps, true, KeyAction.Swallow);
        Require(Edge('I').Text == "∞", "Caps Lock layer");
        Is(Caps, false, KeyAction.Swallow);
        Is('I', false, KeyAction.Swallow);
        Is(Caps, true, KeyAction.Swallow);
        Is('B', true, KeyAction.Pass);
        Is('B', false, KeyAction.Pass);
        Is(Caps, false, KeyAction.Swallow);
        paused = true;
        Is(Caps, true, KeyAction.Pass);
        paused = false;
        Is(Caps, false, KeyAction.Pass);
        Edge(LeftCtrl, scan: 0x21D);
        Is(RightAlt, true, KeyAction.Pass);
        Require(Edge('A').Text == "right", "AltGr companion is visible but not part of the chord");
        Is('A', false, KeyAction.Swallow);
        Is('B', true, KeyAction.Pass);
        Is('B', false, KeyAction.Pass);
        Is(RightCtrl, true, KeyAction.Pass);
        Require(Edge('A').Text == "real ctrl", "Physical Ctrl is retained with AltGr");
        Is('A', false, KeyAction.Swallow);
        Is(RightCtrl, false, KeyAction.Pass);
        Is(RightAlt, false, KeyAction.Pass);
        Edge(LeftCtrl, false, 0x21D);
        Require(!state.ShouldRestore(LeftCtrl) && !state.ShouldRestore(RightAlt), "Released modifiers must never be restored");
        recording = true;
        Is('B', true, KeyAction.InvalidRecording);
        Is('B', false, KeyAction.Swallow);
        Is(Caps, true, KeyAction.Swallow);
        var recorded = Edge('S');
        Require(recorded.Action == KeyAction.Recorded && recorded.Chord == new Shortcut(ChordModifiers.CapsLock, Key.S), "Recorder uses same matcher");
        recording = false;
        Is('S', false, KeyAction.Swallow);
        Is(Caps, false, KeyAction.Swallow);
        recording = true;
        Is(0x1B, true, KeyAction.CancelRecording);
        Is(0x1B, false, KeyAction.Swallow);
        recording = false;
        state.Seed(vk => vk is LeftCtrl or RightAlt);
        Require(Edge('A').Text == "right" && state.ShouldRestore(LeftCtrl), "AltGr held before startup");
        Is('A', false, KeyAction.Swallow);
        Edge(RightAlt, false);
        Edge(LeftCtrl, false, 0x21D);
        Require(state.Held == HeldKeys.None, "Pre-existing AltGr released cleanly");
        Is(LeftWin, true, KeyAction.Pass);
        state.Seed(_ => false);
        Require(state.Held == HeldKeys.None, "Unlock clears a stale Windows key");
    }

    private static void CheckInjection()
    {
        Require(Marshal.SizeOf<InputEvent>() == (IntPtr.Size == 8 ? 40 : 28), "Native INPUT ABI");
        var held = HeldKeys.RightAlt | HeldKeys.AltGrCtrl | HeldKeys.RightShift;
        var plan = UnicodeSender.Plan("A𝛼😀", held);
        var keys = plan.Select(e => e.Data.Keyboard).ToArray();
        Require(keys.All(k => k.ExtraInfo == Tag), "Every generated event is tagged");
        var packets = keys.Where(k => (k.Flags & Unicode) != 0).ToArray();
        Require(packets.Length == 10, "UTF-16 surrogate pairs");
        Require(new string(packets.Where(k => (k.Flags & KeyUp) == 0).Select(k => (char)k.Scan).ToArray()) == "A𝛼😀", "Unicode text order");
        for (int i = 0; i < packets.Length; i += 2)
            Require(packets[i].VirtualKey == 0 && packets[i].Flags == Unicode && packets[i + 1].Flags == (Unicode | KeyUp) && packets[i].Scan == packets[i + 1].Scan, "Packet pair");
        Require(keys[2].VirtualKey == RightAlt && keys[2].Flags == (KeyUp | Extended), "Release exact Alt side");
        Require(keys[^3].VirtualKey == RightAlt && keys[^3].Flags == Extended, "Restore exact Alt side");
        for (int count = 1; count < plan.Length; count++)
        {
            var complete = plan.Take(count).Concat(UnicodeSender.Repair(plan, count)).Select(e => e.Data.Keyboard).ToArray();
            foreach (int vk in new[] { LeftCtrl, RightShift, RightAlt })
            {
                var changes = complete.Where(k => k.VirtualKey == vk).ToArray();
                Require(changes.Length == 0 || (changes[^1].Flags & KeyUp) == 0, "Short write left a modifier released");
            }
            foreach (var group in complete.Where(k => k.VirtualKey is 0 or MenuMask).GroupBy(k => (k.VirtualKey, k.Scan)))
                Require(group.Count(k => (k.Flags & KeyUp) == 0) == group.Count(k => (k.Flags & KeyUp) != 0), "Short write left an unpaired input");
        }
    }
}
