using System;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using KeyGlyph.Models;

namespace KeyGlyph.Views;

public partial class LayoutKeyEditor : Window
{
    private readonly App _app = (App)Application.Current;
    private readonly TypingAlphabet _alphabet;
    private readonly Shortcut _chord;
    private readonly string _initialOutput;

    internal LayoutKeyEditor(Window owner, TypingAlphabet alphabet, Shortcut chord, string output)
    {
        InitializeComponent();
        Owner = owner;
        _alphabet = alphabet;
        _chord = chord;
        _initialOutput = output;
        Heading.Text = $"{alphabet} · {chord}";
        OutputBox.Text = output;
        RestoreKey.IsEnabled = _app.Settings.AlphabetOverrides.Any(e => e.Alphabet == alphabet &&
            e.Key == chord.Key && e.Shift == (chord.Modifiers == ChordModifiers.Shift));
        Loaded += (_, _) => { OutputBox.Focus(); OutputBox.SelectAll(); };
    }

    private void WindowReady(object? sender, EventArgs e)
    {
        WindowLayout.Prepare(this);
        _app.Keyboard.SetLayoutEditor(new WindowInteropHelper(this).Handle);
    }

    private void WindowClosed(object? sender, EventArgs e) => _app.Keyboard.SetLayoutEditor(0);
    private void SaveClick(object sender, RoutedEventArgs e) => Apply(OutputBox.Text);
    private void RestoreClick(object sender, RoutedEventArgs e) => Apply(null);

    private void Apply(string? output)
    {
        if (output == _initialOutput) { DialogResult = true; return; }
        if (_app.TryChange(s => s.SetAlphabetOutput(_alphabet, _chord.Key, _chord.Modifiers == ChordModifiers.Shift, output), out var error))
            DialogResult = true;
        else
        {
            ErrorText.Text = error;
            ErrorText.Visibility = Visibility.Visible;
            OutputBox.Focus();
        }
    }
}
