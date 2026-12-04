using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;

namespace KeyGlyph.Models;

public enum TypingAlphabet { Greek, Cyrillic }

public sealed record TextReplacement(string Trigger, string Output, bool AfterSpace = false, bool Enabled = true)
{
    [JsonIgnore] public string Timing => AfterSpace ? "After Space" : "Instant";
    [JsonIgnore] public string Preview => SymbolBinding.Preview(Output);
}

public sealed record AlphabetKeyOverride
{
    public required TypingAlphabet Alphabet { get; init; }
    public required System.Windows.Input.Key Key { get; init; }
    public bool Shift { get; init; }
    public required string Output { get; init; }
}

public sealed record SymbolBinding
{
    public required string Id { get; init; }
    public required Shortcut Shortcut { get; init; }
    public required string Output { get; init; }
    public required string Name { get; init; }
    public required string Category { get; init; }
    public bool Enabled { get; init; } = true;
    [JsonIgnore] public string ShortcutText => Shortcut.ToString();
    [JsonIgnore] public string OutputPreview => Preview(Output);
    internal static string Preview(string output) => output == " " ? "␠" : output.ReplaceLineEndings("↵").Replace('\t', '⇥');
}

public sealed record LibrarySettings
{
    public const int CurrentVersion = 1;
    public const int MaxOutputLength = 1024;
    public required int Version { get; init; }
    public bool Paused { get; init; }
    public Shortcut? InsertMenuShortcut { get; init; } = Shortcut.InsertMenu;
    public Shortcut? SaveSelectionShortcut { get; init; } = Shortcut.SaveSelection;
    public System.Windows.Input.Key AlphabetToggleKey { get; init; } = System.Windows.Input.Key.F8;
    public TypingAlphabet Alphabet { get; init; } = TypingAlphabet.Greek;
    public ChordModifiers GreekModifier { get; init; } = ChordModifiers.Ctrl | ChordModifiers.Alt;
    public ChordModifiers MathModifier { get; init; } = ChordModifiers.CapsLock;
    public bool RunAtStartup { get; init; }
    public required IReadOnlyList<SymbolBinding> Bindings { get; init; }
    public IReadOnlyList<AlphabetKeyOverride> AlphabetOverrides { get; init; } = [];
    public IReadOnlyList<TextReplacement> Replacements { get; init; } = [];
    public bool ReplacementsEnabled { get; init; } = true;
    public IReadOnlyList<string> ReplacementExcludedApps { get; init; } = [];

    public LibrarySettings Checked()
    {
        if (Version != CurrentVersion)
            throw new NotSupportedException($"Bindings file version {Version} is unsupported. This version of KeyGlyph reads version {CurrentVersion}.");
        if (AlphabetToggleKey != System.Windows.Input.Key.None && AlphabetToggleKey is < System.Windows.Input.Key.F1 or > System.Windows.Input.Key.F12)
            throw new InvalidDataException("Choose Off or F1 through F12 for the alphabet toggle.");
        if (!Enum.IsDefined(Alphabet)) throw new InvalidDataException("Choose Greek or Cyrillic for alphabet mode.");
        const ChordModifiers packKeys = ChordModifiers.CapsLock | ChordModifiers.RightAlt | ChordModifiers.Alt | ChordModifiers.Ctrl;
        if (GreekModifier == 0 || MathModifier == 0 || ((GreekModifier | MathModifier) & ~packKeys) != 0 || GreekModifier == MathModifier)
            throw new InvalidDataException("Each pack needs a different combination of Ctrl, Alt, Right Alt, or Caps Lock.");
        if (AlphabetOverrides is null || AlphabetOverrides.Count > 1024)
            throw new InvalidDataException("A library can contain up to 1,024 alphabet key assignments.");
        var positions = new HashSet<(TypingAlphabet, System.Windows.Input.Key, bool)>();
        foreach (var item in AlphabetOverrides)
        {
            if (item is null || !Enum.IsDefined(item.Alphabet) || !Shortcut.IsTrigger(item.Key) ||
                !positions.Add((item.Alphabet, item.Key, item.Shift)))
                throw new InvalidDataException("Each alphabet assignment needs a supported key and a unique position.");
            if (item.Output != string.Empty && !ValidOutput(item.Output))
                throw new InvalidDataException($"Enter valid Unicode text of up to {MaxOutputLength:N0} UTF-16 units.");
        }
        if (Bindings is null || Bindings.Count > 4096)
            throw new InvalidDataException("A library must contain a list of up to 4,096 bindings.");
        if (InsertMenuShortcut is not null && InsertMenuShortcut == SaveSelectionShortcut)
            throw new InvalidDataException("Choose different shortcuts for the insert menu and saving a selection.");
        foreach (var action in new[] { InsertMenuShortcut, SaveSelectionShortcut })
            if (action is { } chord && (!chord.IsValid || chord == Shortcut.Pause ||
                (chord.Modifiers & (ChordModifiers.CapsLock | ChordModifiers.RightAlt)) != 0))
                throw new InvalidDataException("Quick actions need a Ctrl, Alt, or Shift shortcut. The pause shortcut is reserved.");
        if (Replacements is null || Replacements.Count > 1024)
            throw new InvalidDataException("A library can contain up to 1,024 text replacements.");
        if (ReplacementExcludedApps == null || ReplacementExcludedApps.Count > 128 ||
            ReplacementExcludedApps.Any(n => string.IsNullOrWhiteSpace(n) || n.Length > 255 ||
                n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || !n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Use executable names such as game.exe, one per line (up to 128 apps).");
        var triggers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var instant = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in Replacements)
        {
            if (rule is null || string.IsNullOrEmpty(rule.Trigger) || rule.Trigger.Length is < 2 or > 48 ||
                !rule.Trigger.All(c => c is >= '!' and <= '~'))
                throw new InvalidDataException("Use 2–48 printable ASCII characters, including punctuation, without spaces.");
            if (!triggers.Add(rule.Trigger)) throw new InvalidDataException($"“{rule.Trigger}” is already in your library.");
            if (!ValidOutput(rule.Output)) throw new InvalidDataException("Enter replacement text of up to 1,024 characters.");
            if (rule.Enabled && !rule.AfterSpace) instant.Add(rule.Trigger);
        }
        foreach (var rule in Replacements.Where(r => r.Enabled))
            for (int i = 2; i < rule.Trigger.Length; i++)
                if (instant.Contains(rule.Trigger[..i]))
                    throw new InvalidDataException($"“{rule.Trigger[..i]}” expands before “{rule.Trigger}” is complete. Set the shorter one to After Space.");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var enabled = new Dictionary<Shortcut, string>();
        foreach (var binding in Bindings)
        {
            if (binding is null || string.IsNullOrWhiteSpace(binding.Id) || binding.Id.Length > 128 || !ids.Add(binding.Id))
                throw new InvalidDataException("Each binding needs a unique ID of up to 128 characters.");
            if (string.IsNullOrWhiteSpace(binding.Name) || binding.Name.Length > 120 ||
                string.IsNullOrWhiteSpace(binding.Category) || binding.Category.Length > 80)
                throw new InvalidDataException("Enter a name of up to 120 characters and a category of up to 80 characters.");
            if (!binding.Shortcut.IsValid || binding.Shortcut == Shortcut.Pause)
                throw new InvalidDataException($"Choose a supported shortcut for {binding.Name}. {Shortcut.Pause} is reserved for pause and resume.");
            if (!ValidOutput(binding.Output))
                throw new InvalidDataException($"Enter valid Unicode text of 1 to {MaxOutputLength:N0} UTF-16 units for {binding.Name}.");
            if (binding.Enabled && !enabled.TryAdd(binding.Shortcut, binding.Name))
                throw new InvalidDataException($"{binding.Shortcut} is assigned to both “{enabled[binding.Shortcut]}” and “{binding.Name}”. Disable one binding or choose another shortcut.");
            if (binding.Enabled && (binding.Shortcut == InsertMenuShortcut || binding.Shortcut == SaveSelectionShortcut))
                throw new InvalidDataException($"{binding.Shortcut} is also assigned to “{binding.Name}”. Choose a different shortcut in Preferences or change the binding.");
        }
        return this;
    }

    private static bool ValidOutput(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxOutputLength || value.Contains('\0')) return false;
        var remaining = value.AsSpan();
        while (!remaining.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(remaining, out _, out var consumed) != System.Buffers.OperationStatus.Done)
                return false;
            remaining = remaining[consumed..];
        }
        return true;
    }

    public LibrarySettings SetAlphabetOutput(TypingAlphabet alphabet, System.Windows.Input.Key key, bool shift, string? output)
    {
        var edits = AlphabetOverrides.Where(e => e.Alphabet != alphabet || e.Key != key || e.Shift != shift).ToList();
        if (output is not null) edits.Add(new() { Alphabet = alphabet, Key = key, Shift = shift, Output = output });
        return this with { AlphabetOverrides = edits };
    }

    public LibrarySettings ResetAlphabet(TypingAlphabet alphabet) => this with
    {
        AlphabetOverrides = AlphabetOverrides.Where(e => e.Alphabet != alphabet).ToArray()
    };

    public ChordModifiers ModifierFor(ShortcutGroup group) => group == ShortcutGroup.Greek ? GreekModifier : MathModifier;

    public LibrarySettings SetPackModifier(ShortcutGroup group, ChordModifiers modifier)
    {
        var previous = ModifierFor(group);
        if (modifier == previous) return this;
        var next = this with
        {
            GreekModifier = group == ShortcutGroup.Greek ? modifier : GreekModifier == modifier ? previous : GreekModifier,
            MathModifier = group == ShortcutGroup.Math ? modifier : MathModifier == modifier ? previous : MathModifier
        };
        var changedPacks = Presets.All.Where(p => p.Modifiers(this) != p.Modifiers(next)).ToArray();
        var bindings = Bindings.Select(b =>
        {
            var pack = changedPacks.FirstOrDefault(p => p.Contains(b));
            return pack is null ? b : b with { Shortcut = b.Shortcut with { Modifiers = pack.Modifiers(next) } };
        }).ToArray();
        return (next with { Bindings = bindings }).Checked();
    }

    public LibrarySettings MoveBinding(string id, string targetId, bool after)
    {
        var rows = Bindings.ToList();
        int from = rows.FindIndex(b => b.Id == id);
        int target = rows.FindIndex(b => b.Id == targetId);
        if (from < 0 || target < 0 || from == target) return this;
        int to = target + (after ? 1 : 0) - (from < target ? 1 : 0);
        if (to == from) return this;
        var moving = rows[from];
        rows.RemoveAt(from);
        rows.Insert(to, moving);
        return this with { Bindings = rows };
    }

    public LibrarySettings RestoreBindingOrder()
    {
        var ordered = Bindings.OrderBy(b => Presets.DefaultPosition(b.Id)).ToArray();
        return Bindings.SequenceEqual(ordered) ? this : this with { Bindings = ordered };
    }

    public LibrarySettings Upsert(SymbolBinding binding)
    {
        var rows = Bindings.ToList();
        int index = rows.FindIndex(row => row.Id == binding.Id);
        if (index < 0) rows.Add(binding);
        else rows[index] = binding;
        return (this with { Bindings = rows }).Checked();
    }
}
