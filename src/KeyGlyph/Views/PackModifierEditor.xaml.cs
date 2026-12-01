using System.Linq;
using System.Windows;
using System.Windows.Controls;
using KeyGlyph.Models;

namespace KeyGlyph.Views;

public partial class PackModifierEditor : Window
{
    private readonly App _app;
    private readonly ShortcutGroup _group;
    internal PackModifierEditor(Window owner, App app, ShortcutGroup group)
    {
        InitializeComponent();
        Owner = owner;
        _app = app;
        _group = group;
        Title = group == ShortcutGroup.Greek ? "Greek shortcut keys" : "Math shortcut keys";
        foreach (var key in new[] { ChordModifiers.Ctrl, ChordModifiers.Alt, ChordModifiers.RightAlt, ChordModifiers.CapsLock })
        {
            var check = new CheckBox { Content = Shortcut.FormatModifiers(key), Tag = key, Margin = new Thickness(0, 4, 12, 4),
                IsChecked = app.Settings.ModifierFor(group).HasFlag(key) };
            check.SetResourceReference(ForegroundProperty, "InkBrush");
            check.Click += (_, _) => UpdatePreview();
            Keys.Children.Add(check);
        }
        SourceInitialized += (_, _) => WindowLayout.Prepare(this);
        UpdatePreview();
    }
    private ChordModifiers Selected => Keys.Children.OfType<CheckBox>().Where(c => c.IsChecked == true)
        .Aggregate(ChordModifiers.None, (result, c) => result | (ChordModifiers)c.Tag);
    private void UpdatePreview()
    {
        var mods = Selected;
        Apply.IsEnabled = mods != 0;
        Preview.Text = mods == 0 ? "Choose at least one key" : Shortcut.FormatModifiers(mods) + " + letter";
        var other = _group == ShortcutGroup.Greek ? ShortcutGroup.Math : ShortcutGroup.Greek;
        Hint.Text = mods == _app.Settings.ModifierFor(other) ? "The two packs will swap modifier keys." :
            mods is ChordModifiers.Ctrl or ChordModifiers.Alt ? "This can take over common app shortcuts for letters in this pack." :
            _group == ShortcutGroup.Greek ? "Add Shift to type an uppercase letter." : "";
    }
    private void ApplyClick(object sender, RoutedEventArgs e)
    {
        if (_app.TryChange(s => s.SetPackModifier(_group, Selected), out var error)) DialogResult = true;
        else Hint.Text = error;
    }
}
