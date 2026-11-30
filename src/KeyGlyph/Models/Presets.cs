using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace KeyGlyph.Models;

public enum PackAction { Enable, Disable, Reset }
public enum ShortcutGroup { Greek, Math }

public sealed class PresetPack(string title, string sample, ShortcutGroup group, IReadOnlyList<SymbolBinding> defaults)
{
    public ShortcutGroup Group { get; } = group;
    public string Title { get; } = title;
    public string Sample { get; } = sample;
    public IReadOnlyList<SymbolBinding> Defaults { get; } = defaults;
    private readonly HashSet<string> _ids = defaults.Select(b => b.Id).ToHashSet();
    public bool Contains(SymbolBinding binding) => _ids.Contains(binding.Id);
    internal ChordModifiers Modifiers(LibrarySettings settings) =>
        settings.ModifierFor(Group) | (Defaults[0].Shortcut.Modifiers & ChordModifiers.Shift);

    public LibrarySettings Apply(LibrarySettings settings, PackAction action)
    {
        var existing = settings.Bindings.ToDictionary(b => b.Id);
        foreach (var factory in Defaults)
        {
            var original = factory with { Shortcut = factory.Shortcut with { Modifiers = Modifiers(settings) } };
            if (action == PackAction.Reset) existing[original.Id] = original;
            else if (existing.TryGetValue(original.Id, out var current))
                existing[original.Id] = current with { Enabled = action == PackAction.Enable };
            else if (action == PackAction.Enable)
                existing[original.Id] = original with { Enabled = true };
        }
        return (settings with { Bindings = existing.Values.ToArray() }).Checked();
    }
}

public static class Presets
{
    public static readonly IReadOnlyList<ChordModifiers> ModifierChoices =
        [ChordModifiers.CapsLock, ChordModifiers.RightAlt, ChordModifiers.Ctrl | ChordModifiers.Alt];
    internal static readonly IReadOnlyList<(string Name, Key Key, string Lower, string? Upper)> GreekLetters =
    [
        ("Alpha", Key.A, "α", "Α"), ("Beta", Key.B, "β", "Β"), ("Gamma", Key.G, "γ", "Γ"),
        ("Delta", Key.D, "δ", "Δ"), ("Epsilon", Key.E, "ε", "Ε"), ("Zeta", Key.Z, "ζ", "Ζ"),
        ("Eta", Key.H, "η", "Η"), ("Theta", Key.Q, "θ", "Θ"), ("Iota", Key.I, "ι", "Ι"),
        ("Kappa", Key.K, "κ", "Κ"), ("Lambda", Key.L, "λ", "Λ"), ("Mu", Key.M, "μ", "Μ"),
        ("Nu", Key.N, "ν", "Ν"), ("Xi", Key.X, "ξ", "Ξ"), ("Omicron", Key.O, "ο", "Ο"),
        ("Pi", Key.P, "π", "Π"), ("Rho", Key.R, "ρ", "Ρ"), ("Sigma", Key.S, "σ", "Σ"),
        ("Tau", Key.T, "τ", "Τ"), ("Upsilon", Key.U, "υ", "Υ"), ("Phi", Key.F, "φ", "Φ"),
        ("Chi", Key.C, "χ", "Χ"), ("Psi", Key.Y, "ψ", "Ψ"), ("Omega", Key.W, "ω", "Ω"),
        ("Final sigma", Key.V, "ς", null)
    ];

    private static readonly (string Id, string Name, Key Key, string Output)[] Math =
    [
        ("plus-minus", "Plus or minus", Key.P, "±"), ("not-equal", "Not equal", Key.N, "≠"),
        ("less-equal", "Less than or equal", Key.OemComma, "≤"), ("greater-equal", "Greater than or equal", Key.OemPeriod, "≥"),
        ("approx", "Approximately equal", Key.A, "≈"), ("infinity", "Infinity", Key.I, "∞"),
        ("sum", "Summation", Key.S, "∑"), ("integral", "Integral", Key.J, "∫"),
        ("partial", "Partial derivative", Key.D, "∂"), ("nabla", "Nabla", Key.G, "∇"),
        ("forall", "For all", Key.F, "∀"), ("exists", "There exists", Key.E, "∃"),
        ("element", "Element of", Key.M, "∈"), ("arrow", "Right arrow", Key.R, "→"),
        ("implies", "Implies", Key.T, "⇒")
    ];

    public static readonly IReadOnlyList<PresetPack> All =
    [
        GreekPack(false), GreekPack(true),
        new("Common Math & Logic", "±  ∑  ∞", ShortcutGroup.Math, Math.Select(e => new SymbolBinding
        {
            Id = $"math.{e.Id}", Name = e.Name, Category = "Math & logic", Output = e.Output,
            Shortcut = new(ChordModifiers.CapsLock, e.Key), Enabled = false
        }).ToArray())
    ];

    private static readonly Dictionary<string, int> DefaultPositions = All.SelectMany(pack => pack.Defaults)
        .Select((binding, index) => (binding.Id, index)).ToDictionary(entry => entry.Id, entry => entry.index);

    internal static int DefaultPosition(string id) => DefaultPositions.GetValueOrDefault(id, int.MaxValue);

    public static LibrarySettings CreateDefaults() => new LibrarySettings
    {
        Version = LibrarySettings.CurrentVersion, Bindings = All.SelectMany(pack => pack.Defaults).ToArray()
    }.Checked();

    private static PresetPack GreekPack(bool upper)
    {
        string id = upper ? "upper" : "lower";
        string category = upper ? "Greek uppercase" : "Greek lowercase";
        var mods = ChordModifiers.Ctrl | ChordModifiers.Alt | (upper ? ChordModifiers.Shift : 0);
        var entries = GreekLetters.Where(e => !upper || e.Upper is not null).Select(e => new SymbolBinding
        {
            Id = $"{id}.{e.Name.ToLowerInvariant().Replace(' ', '-')}", Name = e.Name, Category = category,
            Output = upper ? e.Upper! : e.Lower, Shortcut = new(mods, e.Key)
        }).ToList();
        return new(upper ? "Greek Uppercase" : "Greek Lowercase", upper ? "Α  Β  Γ" : "α  β  γ", ShortcutGroup.Greek, entries);
    }
}
