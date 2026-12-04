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

    private sealed class MatchState
    {
        internal readonly List<Node> Positions = new();
        internal bool PreviousWord;
    }

    private readonly Node _root = new();
    // Reuse a bounded history of prefix states so Backspace needs no record of the text typed.
    private readonly MatchState[] _states = new MatchState[65];
    private int _current, _undoDepth;
    internal static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_';
    internal bool Active => _root.Children.Count != 0;
    internal HashSet<string> ExcludedApps { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal ReplacementMatcher(LibrarySettings settings) : this(settings.ReplacementsEnabled ? settings.Replacements : [])
        => ExcludedApps.UnionWith(settings.ReplacementExcludedApps);
    internal ReplacementMatcher(IEnumerable<TextReplacement> entries)
    {
        for (int i = 0; i < _states.Length; i++) _states[i] = new();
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
    }

    internal void Reset()
    {
        _undoDepth = 0;
        _states[_current].Positions.Clear();
        _states[_current].PreviousWord = false;
    }

    internal TextReplacement? Advance(char c)
    {
        if (c == '\b')
        {
            if (_undoDepth == 0) Reset();
            else
            {
                _current = (_current + _states.Length - 1) % _states.Length;
                _undoDepth--;
            }
            return null;
        }
        if (char.IsControl(c) || !char.IsAscii(c))
        {
            // Navigation, composition and non-ASCII graphemes have editor-specific deletion behavior.
            Reset();
            _states[_current].PreviousWord = IsWord(c);
            return null;
        }
        var previous = _states[_current];
        _current = (_current + 1) % _states.Length;
        _undoDepth = Math.Min(_undoDepth + 1, _states.Length - 1);
        var current = _states[_current];
        current.Positions.Clear();
        current.PreviousWord = IsWord(c);
        if (c == ' ')
        {
            foreach (var node in previous.Positions)
                if (node.Rule is { AfterSpace: true } rule)
                {
                    Reset();
                    return rule;
                }
            return null;
        }
        char key = char.ToLowerInvariant(c);
        foreach (var node in previous.Positions)
            if (node.Children.TryGetValue(key, out var child)) current.Positions.Add(child);
        if ((!current.PreviousWord || !previous.PreviousWord) && _root.Children.TryGetValue(key, out var first))
            current.Positions.Add(first);
        foreach (var node in current.Positions)
            if (node.Rule is { AfterSpace: false } instant)
            {
                Reset();
                current.PreviousWord = IsWord(instant.Output[^1]);
                return instant;
            }
        return null;
    }
}
