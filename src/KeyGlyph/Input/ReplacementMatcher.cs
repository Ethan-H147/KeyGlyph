using System;
using System.Collections.Generic;
using KeyGlyph.Models;

namespace KeyGlyph.Input;

// Track configured prefixes only. Punctuation can continue one trigger and start another.
internal sealed class ReplacementMatcher
{
    private sealed class Node
    {
        internal readonly Dictionary<char, Node> Children = new();
        internal TextReplacement? Rule;
    }

    private readonly Node _root = new();
    private List<Node> _positions = new(), _next = new();
    private bool _previousWord;
    internal static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_';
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

    internal void Reset()
    {
        _positions.Clear();
        _previousWord = false;
    }

    internal TextReplacement? Advance(char c)
    {
        if (c == ' ')
        {
            TextReplacement? spaced = null;
            foreach (var node in _positions)
                if (node.Rule is { AfterSpace: true } rule) { spaced = rule; break; }
            Reset();
            return spaced;
        }
        char key = char.ToLowerInvariant(c);
        _next.Clear();
        foreach (var node in _positions)
            if (node.Children.TryGetValue(key, out var child)) _next.Add(child);
        bool word = IsWord(c);
        if ((!word || !_previousWord) && _root.Children.TryGetValue(key, out var first)) _next.Add(first);
        (_positions, _next) = (_next, _positions);
        _previousWord = word;
        foreach (var node in _positions)
            if (node.Rule is { AfterSpace: false } instant)
            {
                _positions.Clear();
                return instant;
            }
        return null;
    }
}
