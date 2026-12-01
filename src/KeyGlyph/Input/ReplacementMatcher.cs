using System;
using System.Collections.Generic;
using KeyGlyph.Models;

namespace KeyGlyph.Input;

// Only a position in the configured trigger tree is retained between keystrokes.
internal sealed class ReplacementMatcher
{
    private sealed class Node
    {
        internal readonly Dictionary<char, Node> Children = new();
        internal TextReplacement? Rule;
    }

    private readonly Node _root = new();
    private Node? _position;
    internal bool Active => _root.Children.Count != 0;
    internal HashSet<string> ExcludedApps { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal ReplacementMatcher(LibrarySettings settings) : this(settings.ReplacementsEnabled ? settings.Replacements : [])
        => ExcludedApps.UnionWith(settings.ReplacementExcludedApps);
    internal ReplacementMatcher(IEnumerable<TextReplacement> entries)
    {
        foreach (var rule in entries)
        {
            if (!rule.Enabled) continue;
            var node = _root;
            foreach (char letter in rule.Trigger)
            {
                char key = char.ToLowerInvariant(letter);
                if (!node.Children.TryGetValue(key, out var child)) node.Children[key] = child = new();
                node = child;
            }
            node.Rule = rule;
        }
        Reset();
    }

    internal void Reset() => _position = _root;

    internal TextReplacement? Advance(char c)
    {
        if (c == ' ' && _position?.Rule is { AfterSpace: true } spaced)
        {
            Reset();
            return spaced;
        }
        if (!char.IsLetterOrDigit(c) && c != '_') { Reset(); return null; }
        _position = _position?.Children.GetValueOrDefault(char.ToLowerInvariant(c));
        if (_position?.Rule is not { AfterSpace: false } instant) return null;
        _position = null;
        return instant;
    }
}
