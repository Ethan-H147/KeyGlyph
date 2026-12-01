using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using KeyGlyph.Input;
using KeyGlyph.Models;

namespace KeyGlyph.Views;

public partial class KeyboardLayout : UserControl
{
    private readonly record struct Layer(TypingAlphabet? Alphabet, ChordModifiers Modifiers)
    {
        public string Title => Alphabet.HasValue
            ? (Modifiers == ChordModifiers.Shift ? $"{Alphabet} + Shift" : Alphabet.ToString()!)
            : Shortcut.FormatModifiers(Modifiers);
    }

    private static readonly Key[][] Rows =
    [
        [Key.Escape, Key.F1, Key.F2, Key.F3, Key.F4, Key.F5, Key.F6, Key.F7, Key.F8, Key.F9, Key.F10, Key.F11, Key.F12],
        [Key.Oem3, Key.D1, Key.D2, Key.D3, Key.D4, Key.D5, Key.D6, Key.D7, Key.D8, Key.D9, Key.D0, Key.OemMinus, Key.OemPlus, Key.Back],
        [Key.Tab, Key.Q, Key.W, Key.E, Key.R, Key.T, Key.Y, Key.U, Key.I, Key.O, Key.P, Key.Oem4, Key.Oem6, Key.Oem5],
        [Key.CapsLock, Key.A, Key.S, Key.D, Key.F, Key.G, Key.H, Key.J, Key.K, Key.L, Key.Oem1, Key.Oem7, Key.Return],
        [Key.LeftShift, Key.Z, Key.X, Key.C, Key.V, Key.B, Key.N, Key.M, Key.OemComma, Key.OemPeriod, Key.Oem2, Key.RightShift],
        [Key.LeftCtrl, Key.LWin, Key.LeftAlt, Key.Space, Key.RightAlt, Key.RWin, Key.Apps, Key.RightCtrl]
    ];
    private static readonly HashSet<Key> OnBoard = Rows.SelectMany(row => row).ToHashSet();

    private LibrarySettings? _settings;
    private BindingMap _map = null!;
    private Layer _layer = new(TypingAlphabet.Greek, ChordModifiers.None);
    private Key _selected = Key.A;
    private readonly Dictionary<Key, Button> _buttons = new();

    public KeyboardLayout() => InitializeComponent();

    private App App => (App)Application.Current;

    private void AlphabetClick(object sender, RoutedEventArgs e)
    {
        var alphabet = sender == ChooseGreek ? TypingAlphabet.Greek : TypingAlphabet.Cyrillic;
        if (!App.TryChange(s => s with { Alphabet = alphabet }, out var error))
        {
            Draw();
            ((MainWindow)Window.GetWindow(this)).ShowNotice(error, true);
        }
    }

    private void ChooseToggleKey(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = ToggleKeyButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var key in new[] { Key.None }.Concat(Enumerable.Range((int)Key.F1, 12).Select(i => (Key)i)))
        {
            var item = new MenuItem { Header = key == Key.None ? "Off" : key.ToString(), IsChecked = key == App.Settings.AlphabetToggleKey };
            item.Click += (_, _) =>
            {
                if (!App.TryChange(s => s with { AlphabetToggleKey = key }, out var error))
                    ((MainWindow)Window.GetWindow(this)).ShowNotice(error, true);
            };
            menu.Items.Add(item);
        }
        ToggleKeyButton.ContextMenu = menu;
        menu.IsOpen = true;
    }

    internal void ShowLibrary(LibrarySettings settings)
    {
        if (ReferenceEquals(settings, _settings)) return;
        bool layoutChanged = !ReferenceEquals(settings.Bindings, _settings?.Bindings) || settings.Alphabet != _settings?.Alphabet
            || !ReferenceEquals(settings.AlphabetOverrides, _settings?.AlphabetOverrides);
        _settings = settings;
        if (layoutChanged)
        {
            _map = new BindingMap(settings);
            var layers = new List<Layer> { new(settings.Alphabet, ChordModifiers.None), new(settings.Alphabet, ChordModifiers.Shift) };
            layers.AddRange(settings.Bindings.Select(b => b.Shortcut.Modifiers).Distinct().Order()
                .Select(mods => new Layer(null, mods)));
            if (_layer.Alphabet.HasValue) _layer = _layer with { Alphabet = settings.Alphabet };
            if (!layers.Contains(_layer)) _layer = layers[0];
            Layers.Children.Clear();
            foreach (var layer in layers)
            {
                var tab = new RadioButton
                {
                    Content = layer.Title, Style = (Style)FindResource("Tab"), GroupName = "KeyboardPreviewLayer",
                    IsChecked = layer == _layer, Margin = new Thickness(0, 0, 3, 2)
                };
                tab.Checked += (_, _) => { _layer = layer; Draw(); };
                Layers.Children.Add(tab);
            }
        }
        Draw();
    }

    private void Draw()
    {
        var settings = _settings!;
        ChooseGreek.IsChecked = settings.Alphabet == TypingAlphabet.Greek;
        ChooseCyrillic.IsChecked = settings.Alphabet == TypingAlphabet.Cyrillic;
        ToggleKeyButton.Content = $"Toggle key: {(settings.AlphabetToggleKey == Key.None ? "Off" : settings.AlphabetToggleKey)}  ▾";
        var binding = settings.Bindings.FirstOrDefault(b => b.Enabled && b.Id == "lower.alpha") ??
            settings.Bindings.FirstOrDefault(b => b.Enabled);
        var exampleKey = binding?.Shortcut.Key ?? Key.A;
        var symbol = _map.Resolve(new Shortcut(ChordModifiers.None, exampleKey), true);
        ShortcutExample.Text = binding == null ? "No enabled shortcuts" : $"{binding.Shortcut} → {binding.OutputPreview}";
        ModeExample.Text = settings.AlphabetToggleKey == Key.None ? "Alphabet mode is off" :
            $"{settings.AlphabetToggleKey}, then {Label(exampleKey)} → {symbol?.OutputPreview ?? Label(exampleKey)}";
        ModeHint.Text = (settings.Paused ? "Shortcuts are paused. " : "") +
            (_layer.Alphabet.HasValue ? "Select a key to edit its output." : "Select a key to see its shortcut.");
        ResetLayout.Visibility = _layer.Alphabet.HasValue ? Visibility.Visible : Visibility.Collapsed;
        ResetLayout.IsEnabled = settings.AlphabetOverrides.Any(e => e.Alphabet == settings.Alphabet);
        LayerTitle.Text = _layer.Alphabet.HasValue ? (_layer.Modifiers == 0 ? $"{settings.Alphabet} lowercase" : $"{settings.Alphabet} uppercase")
            : $"Hold {Shortcut.FormatModifiers(_layer.Modifiers)}";
        if (!_layer.Alphabet.HasValue && !settings.Bindings.Any(b => b.Enabled && b.Shortcut.Modifiers == _layer.Modifiers))
            LayerTitle.Text = $"{_layer.Title} · No enabled bindings";
        Board.Children.Clear();
        ExtraKeys.Children.Clear();
        _buttons.Clear();
        foreach (var keys in Rows)
        {
            bool functionRow = keys[0] == Key.Escape;
            var row = new Grid { Margin = new Thickness(0, 0, 0, functionRow ? 5 : 0) };
            for (int i = 0; i < keys.Length; i++)
            {
                var key = keys[i];
                if (functionRow && key is Key.F1 or Key.F5 or Key.F9)
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.35, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Units(key), GridUnitType.Star) });
                var button = MakeKey(key, functionRow || keys[0] == Key.LeftCtrl);
                Grid.SetColumn(button, row.ColumnDefinitions.Count - 1);
                row.Children.Add(button);
            }
            Board.Children.Add(row);
        }
        var extra = settings.Bindings.Where(b => b.Enabled && b.Shortcut.Modifiers == _layer.Modifiers).Select(b => b.Shortcut.Key)
            .Concat(settings.AlphabetOverrides.Where(e => e.Alphabet == _layer.Alphabet && e.Shift == (_layer.Modifiers == ChordModifiers.Shift)).Select(e => e.Key))
            .Where(key => !OnBoard.Contains(key)).Distinct().Order();
        foreach (var key in extra)
        {
            var button = MakeKey(key, false);
            button.MinWidth = 68;
            ExtraKeys.Children.Add(button);
        }
        ExtraSection.Visibility = ExtraKeys.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SelectKey(_buttons.ContainsKey(_selected) ? _selected : Key.A);
    }

    private string? Command(Shortcut chord)
    {
        if (chord.Modifiers == 0 && chord.Key == _settings!.AlphabetToggleKey) return $"Toggle key · {_settings.Alphabet}";
        return chord == Shortcut.Pause ? "Pause or resume shortcuts" : null;
    }

    private Button MakeKey(Key key, bool compact)
    {
        var chord = new Shortcut(_layer.Modifiers, key);
        var binding = _map.Resolve(chord, _layer.Alphabet.HasValue);
        string? command = Command(chord);
        if (command is not null) binding = null;
        string label = Label(key);
        var face = new Grid();
        var legend = new TextBlock
        {
            Text = label, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = binding is null ? VerticalAlignment.Center : VerticalAlignment.Top
        };
        face.Children.Add(legend);
        if (binding is not null)
        {
            var glyph = new TextBlock
            {
                Text = binding.OutputPreview, FontSize = compact ? 16 : 23, Margin = new Thickness(0, 12, 0, 0),
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            glyph.SetResourceReference(TextBlock.FontFamilyProperty, "SymbolFont");
            face.Children.Add(glyph);
        }
        string description = command ?? (binding is null ? "No symbol assigned" : $"{binding.OutputPreview} · {binding.Name}");
        var button = new Button
        {
            Content = face, Tag = key, Height = compact && binding is null ? 32 : 49, MinHeight = 0,
            Margin = new Thickness(2), Padding = new Thickness(5, 2, 5, 2), BorderThickness = new Thickness(1, 1, 1, 2),
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
            ToolTip = $"{label} — {description}"
        };
        button.SetResourceReference(BackgroundProperty, command is not null ? "AccentBrush" : binding is null ? "BarBrush" : "RaisedBrush");
        button.SetResourceReference(ForegroundProperty, command is not null ? "AccentInkBrush" : binding is null ? "MutedBrush" : "InkBrush");
        button.SetResourceReference(BorderBrushProperty, "SoftLineBrush");
        AutomationProperties.SetName(button, $"{label}, {description}");
        button.Click += (_, _) => SelectKey(key);
        _buttons.Add(key, button);
        return button;
    }

    private void SelectKey(Key key)
    {
        if (_buttons.TryGetValue(_selected, out var old)) old.SetResourceReference(BorderBrushProperty, "SoftLineBrush");
        _selected = key;
        _buttons[key].SetResourceReference(BorderBrushProperty, "AccentBrush");
        var chord = new Shortcut(_layer.Modifiers, key);
        var binding = _map.Resolve(chord, _layer.Alphabet.HasValue);
        string? command = Command(chord);
        if (command is not null) binding = null;
        EditKey.Visibility = _layer.Alphabet.HasValue && Shortcut.IsTrigger(key) && command is null
            ? Visibility.Visible : Visibility.Collapsed;
        DetailTitle.Text = binding is null ? Label(key) : $"{Label(key)}   →   {binding.OutputPreview}";
        DetailText.Text = command ?? (binding is null ? "No symbol assigned on this layer."
            : binding.BindingShortcut is { } shortcut ? $"{binding.Name}   ·   {binding.Category}   ·   Binding shortcut: {shortcut}"
            : $"{binding.Name}   ·   {binding.Category}   ·   Alphabet mode");
    }

    private void EditKeyClick(object sender, RoutedEventArgs e)
    {
        if (_layer.Alphabet is not { } alphabet || EditKey.Visibility != Visibility.Visible) return;
        var chord = new Shortcut(_layer.Modifiers, _selected);
        new LayoutKeyEditor(Window.GetWindow(this), alphabet, chord, _map.Resolve(chord, true)?.Output ?? "").ShowDialog();
    }

    private void ResetLayoutClick(object sender, RoutedEventArgs e)
    {
        if (_layer.Alphabet is not { } alphabet) return;
        var owner = (MainWindow)Window.GetWindow(this);
        if (!ConfirmDialog.Ask(owner, $"Restore default {alphabet} layout?",
            $"Restore the standard {alphabet} keys for both lowercase and Shift. This removes your custom outputs for this alphabet.", "Restore defaults")) return;
        var app = (App)Application.Current;
        if (!app.TryChange(s => s.ResetAlphabet(alphabet), out var error)) owner.ShowNotice(error, true);
        else owner.ShowNotice($"Restored the default {alphabet} layout.");
    }

    private static double Units(Key key) => key switch
    {
        Key.Space => 6.25, Key.RightShift => 2.75, Key.LeftShift or Key.Return => 2.25,
        Key.Back => 2, Key.CapsLock => 1.75, Key.Tab or Key.Oem5 => 1.5,
        Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.Apps => 1.25,
        _ => 1
    };

    private static string Label(Key key) => key switch
    {
        Key.Escape => "Esc", Key.Back => "Backspace", Key.CapsLock => "Caps Lock",
        Key.LeftShift or Key.RightShift => "Shift", Key.LeftCtrl or Key.RightCtrl => "Ctrl",
        Key.LeftAlt => "Alt", Key.RightAlt => "Right Alt", Key.LWin or Key.RWin => "Win", Key.Apps => "Menu",
        _ => new Shortcut(ChordModifiers.None, key).ToString()
    };
}
