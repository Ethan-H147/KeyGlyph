using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using KeyGlyph.Input;
using KeyGlyph.Models;

namespace KeyGlyph.Views;

public partial class BindingEditor : Window
{
    private readonly App _app;
    private readonly string _id;
    private Shortcut? _shortcut;
    private bool _recording;
    private bool _syncingPicker;
    private int _session;
    private string? _suggestedName;
    internal string? SavedId { get; private set; }

    internal BindingEditor(App app, SymbolBinding? existing)
    {
        _app = app;
        _id = existing?.Id ?? Guid.NewGuid().ToString("N");
        InitializeComponent();
        if (existing is not null)
        {
            Title = Heading.Text = "Edit binding";
            _shortcut = existing.Shortcut;
            OutputBox.Text = existing.Output;
            NameBox.Text = existing.Name;
            CategoryBox.Text = existing.Category;
            EnabledBox.IsChecked = existing.Enabled;
        }
        var initialPack = Presets.All.FirstOrDefault(pack => pack.Defaults.Any(b => b.Output == OutputBox.Text));
        (initialPack == Presets.All[1] ? Upper : initialPack == Presets.All[2] ? Math : Lower).IsChecked = true;
        UpdateRecorder();
    }

    private void WindowReady(object? sender, EventArgs e) => WindowLayout.Prepare(this);
    private void WindowDeactivated(object? sender, EventArgs e) => StopRecording();
    private void WindowClosed(object? sender, EventArgs e) => StopRecording();
    private void RecorderLostFocus(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e) => StopRecording();

    private void RecordClick(object sender, RoutedEventArgs e)
    {
        if (_recording) { StopRecording(); return; }
        RecordButton.Focus();
        _recording = true;
        int session = ++_session;
        ErrorText.Visibility = Visibility.Collapsed;
        _app.Keyboard.Record(new WindowInteropHelper(this).Handle, result =>
        {
            if (!_recording || _session != session) return;
            if (result.Action == KeyAction.InvalidRecording)
            {
                RecorderHint.Text = result.Chord == Shortcut.Pause ? $"{Shortcut.Pause} is reserved for pause and resume."
                    : "Hold a modifier, then press a letter, digit, punctuation, function, or navigation key.";
                return;
            }
            if (result.Action == KeyAction.Recorded) _shortcut = result.Chord;
            StopRecording();
        });
        UpdateRecorder();
    }

    private void StopRecording()
    {
        if (!_recording) return;
        _recording = false;
        _session++;
        _app.Keyboard.EndRecording();
        UpdateRecorder();
    }

    private void UpdateRecorder()
    {
        RecordedText.Text = _recording ? "Listening for keys…" : _shortcut?.ToString() ?? "Record a shortcut";
        RecordAction.Text = _recording ? "Cancel" : _shortcut.HasValue ? "Change" : "";
        RecordButton.SetResourceReference(Control.BorderBrushProperty, _recording ? "AccentBrush" : "LineBrush");
        RecorderHint.Text = _recording ? "Hold the modifiers and press a key. Esc cancels."
            : "Use Ctrl, Alt, Shift, Right Alt, or Caps Lock with a key.";
        SaveButton.IsEnabled = !_recording;
    }

    private void PickerChanged(object sender, RoutedEventArgs e)
    {
        int index = sender == Upper ? 1 : sender == Math ? 2 : 0;
        _syncingPicker = true;
        Picker.ItemsSource = Presets.All[index].Defaults;
        SelectCurrentOutput();
        _syncingPicker = false;
    }

    private void OutputChanged(object sender, TextChangedEventArgs e)
    {
        if (Picker?.ItemsSource is null) return;
        _syncingPicker = true;
        SelectCurrentOutput();
        _syncingPicker = false;
    }

    private void SelectCurrentOutput() => Picker.SelectedItem = Picker.Items.Cast<SymbolBinding>().FirstOrDefault(b => b.Output == OutputBox.Text);

    private void ChooseSymbol(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingPicker || Picker.SelectedItem is not SymbolBinding selected) return;
        OutputBox.Text = selected.Output;
        if (string.IsNullOrWhiteSpace(NameBox.Text) || NameBox.Text == _suggestedName)
        {
            NameBox.Text = selected.Name;
            _suggestedName = selected.Name;
        }
    }

    private void SaveClick(object sender, RoutedEventArgs e)
    {
        if (_shortcut is not Shortcut shortcut) { ShowError("Record a shortcut first.", RecordButton); return; }
        if (OutputBox.Text.Length == 0) { ShowError("Enter the text this shortcut should type.", OutputBox); return; }
        if (string.IsNullOrWhiteSpace(NameBox.Text)) { ShowError("Enter a name for this binding.", NameBox); return; }
        if (string.IsNullOrWhiteSpace(CategoryBox.Text)) { ShowError("Enter a category for this binding.", CategoryBox); return; }
        var binding = new SymbolBinding
        {
            Id = _id, Shortcut = shortcut, Output = OutputBox.Text, Name = NameBox.Text.Trim(),
            Category = CategoryBox.Text.Trim(), Enabled = EnabledBox.IsChecked == true
        };
        if (!_app.TryChange(s => s.Upsert(binding), out var error)) { ShowError(error); return; }
        SavedId = _id;
        DialogResult = true;
    }

    private void ShowError(string message, FrameworkElement? field = null)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
        field?.Focus();
        field?.BringIntoView();
    }
}
