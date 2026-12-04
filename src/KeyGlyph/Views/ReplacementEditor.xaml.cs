using System;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using KeyGlyph.Models;

namespace KeyGlyph.Views;

public partial class ReplacementEditor : Window
{
    private readonly App _app = (App)Application.Current;
    private readonly TextReplacement? _original;
    internal TextReplacement? Saved { get; private set; }
    internal ReplacementEditor(Window? owner, TextReplacement? original, string trigger, string output,
        bool afterSpace = false, bool enabled = true)
    {
        InitializeComponent();
        if (owner != null) Owner = owner;
        _original = original;
        DeleteRule.Visibility = original is null ? Visibility.Collapsed : Visibility.Visible;
        Title = original is not null ? "Edit replacement" : trigger == "personalemail1" ? "Set up personal email" : "Add replacement";
        TriggerBox.Text = trigger;
        OutputBox.Text = output;
        Spaced.IsChecked = original?.AfterSpace ?? afterSpace;
        EnabledBox.IsChecked = original?.Enabled ?? enabled;
        Loaded += (_, _) => (trigger.Length > 0 ? OutputBox : TriggerBox).Focus();
    }
    private void WindowReady(object? sender, EventArgs e)
    {
        WindowLayout.Prepare(this);
        _app.Keyboard.SetLayoutEditor(new WindowInteropHelper(this).Handle);
    }
    private void WindowClosed(object? sender, EventArgs e) => _app.Keyboard.SetLayoutEditor(0);
    private void SaveClick(object sender, RoutedEventArgs e)
    {
        var rule = new TextReplacement(TriggerBox.Text.Trim(), OutputBox.Text, Spaced.IsChecked == true, EnabledBox.IsChecked == true);
        if (_app.TryChange(s => s with { Replacements = _original == null ? [..s.Replacements, rule] :
            s.Replacements.Select(r => r == _original ? rule : r).ToArray() }, out var error))
        {
            Saved = rule;
            DialogResult = true;
        }
        else ShowError(error);
    }
    private void DeleteClick(object sender, RoutedEventArgs e)
    {
        if (_original == null || !ConfirmDialog.Ask(this, "Delete replacement?", $"Remove “{_original.Trigger}” from your library?", "Delete replacement")) return;
        if (_app.TryChange(s => s with { Replacements = s.Replacements.Where(r => r != _original).ToArray() }, out var error)) DialogResult = true;
        else ShowError(error);
    }
    internal void ShowError(string error) { Error.Text = error; Error.Visibility = Visibility.Visible; }
}
