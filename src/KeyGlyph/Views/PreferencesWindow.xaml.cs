using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using KeyGlyph.Input;
using KeyGlyph.Models;

namespace KeyGlyph.Views;

public partial class PreferencesWindow : Window
{
    private readonly App _app;
    private Shortcut? _insert, _selection;
    private Button? _recorder;
    internal PreferencesWindow(Window owner, App app)
    {
        InitializeComponent();
        Owner = owner;
        _app = app;
        _insert = app.Settings.InsertMenuShortcut;
        _selection = app.Settings.SaveSelectionShortcut;
        RefreshShortcuts();
        ShortcutHelp.Text = app.QuickShortcutWarning;
        Startup.IsChecked = app.Settings.RunAtStartup;
        Allow.IsChecked = app.Settings.ReplacementsEnabled;
        Exclusions.Text = string.Join(Environment.NewLine, app.Settings.ReplacementExcludedApps);
        SourceInitialized += (_, _) => { WindowLayout.Prepare(this); app.Keyboard.SetLayoutEditor(new WindowInteropHelper(this).Handle); };
        Deactivated += (_, _) => StopRecording();
        Closed += (_, _) => { StopRecording(); app.Keyboard.SetLayoutEditor(0); };
    }
    private void RefreshShortcuts()
    {
        InsertShortcut.Content = _insert?.ToString() ?? "Set shortcut";
        SelectionShortcut.Content = _selection?.ToString() ?? "Set shortcut";
    }
    private void RecordShortcut(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        bool cancel = _recorder == button;
        StopRecording();
        if (cancel) return;
        _recorder = button;
        button.Focus();
        button.Content = "Listening…";
        SavePreferences.IsEnabled = false;
        ShortcutHelp.Text = "Hold Ctrl, Alt, or Shift and press a key. Esc cancels.";
        _app.Keyboard.Record(new WindowInteropHelper(this).Handle, result =>
        {
            if (_recorder != button) return;
            if (result.Action == KeyAction.InvalidRecording) return;
            if (result.Action == KeyAction.Recorded && (result.Chord.Modifiers & (ChordModifiers.RightAlt | ChordModifiers.CapsLock)) != 0)
            {
                StopRecording();
                ShortcutHelp.Text = "Choose Ctrl, Alt, or Shift for a quick shortcut.";
                return;
            }
            if (result.Action == KeyAction.Recorded)
            {
                if (button == InsertShortcut) _insert = result.Chord;
                else _selection = result.Chord;
            }
            StopRecording();
        });
    }
    private void StopRecording()
    {
        if (_recorder == null) return;
        _recorder = null;
        _app.Keyboard.EndRecording();
        SavePreferences.IsEnabled = true;
        ShortcutHelp.Text = "";
        RefreshShortcuts();
    }
    private void RecorderLostFocus(object sender, KeyboardFocusChangedEventArgs e) => StopRecording();
    private void DisableInsert(object sender, RoutedEventArgs e) { _insert = null; RefreshShortcuts(); }
    private void DisableSelection(object sender, RoutedEventArgs e) { _selection = null; RefreshShortcuts(); }
    private void SaveClick(object sender, RoutedEventArgs e)
    {
        var apps = Exclusions.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (_app.TryChange(s => s with { RunAtStartup = Startup.IsChecked == true,
            InsertMenuShortcut = _insert, SaveSelectionShortcut = _selection,
            ReplacementsEnabled = Allow.IsChecked == true, ReplacementExcludedApps = apps }, out var error))
            DialogResult = true;
        else Error.Text = error;
    }

    private void ChooseApp(object sender, RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.OpenFileDialog { Filter = "Windows apps (*.exe)|*.exe", Title = "Exclude an app from text replacements" };
        if (picker.ShowDialog(this) != true) return;
        var names = Exclusions.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Exclusions.Text = string.Join(Environment.NewLine, names.Append(picker.SafeFileName).Distinct(StringComparer.OrdinalIgnoreCase));
    }

    private void ExportLibrary(object sender, RoutedEventArgs e) => ((MainWindow)Owner).ExportLibrary(this);
    private void ImportLibrary(object sender, RoutedEventArgs e)
    {
        if (((MainWindow)Owner).ImportLibrary(this)) Close();
    }
}
