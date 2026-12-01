using System;
using System.Linq;
using System.Windows;
using System.Windows.Interop;

namespace KeyGlyph.Views;

public partial class PreferencesWindow : Window
{
    private readonly App _app;
    internal PreferencesWindow(Window owner, App app)
    {
        InitializeComponent();
        Owner = owner;
        _app = app;
        Startup.IsChecked = app.Settings.RunAtStartup;
        Allow.IsChecked = app.Settings.ReplacementsEnabled;
        Exclusions.Text = string.Join(Environment.NewLine, app.Settings.ReplacementExcludedApps);
        SourceInitialized += (_, _) => { WindowLayout.Prepare(this); app.Keyboard.SetLayoutEditor(new WindowInteropHelper(this).Handle); };
        Closed += (_, _) => app.Keyboard.SetLayoutEditor(0);
    }
    private void SaveClick(object sender, RoutedEventArgs e)
    {
        var apps = Exclusions.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (_app.TryChange(s => s with { RunAtStartup = Startup.IsChecked == true,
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
