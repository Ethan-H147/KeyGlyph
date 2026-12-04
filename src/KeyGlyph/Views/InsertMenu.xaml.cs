using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using KeyGlyph.Models;

namespace KeyGlyph.Views;

public partial class InsertMenu : Window
{
    private sealed record Entry(string Name, string Output, string Detail, string Mark, string Shortcut);
    private readonly Entry[] _entries;
    internal string? Output { get; private set; }

    internal InsertMenu(LibrarySettings settings, nint owner)
    {
        _entries = settings.Bindings.Select(b => new Entry(b.Name, b.Output, b.Category,
            b.Output.Length <= 3 ? b.OutputPreview : "⋯", b.Enabled ? b.ShortcutText : ""))
            .Concat(settings.Replacements.Where(r => r.Enabled).Select(r => new Entry(r.Trigger, r.Output, r.Preview, "¶", ""))).ToArray();
        InitializeComponent();
        new WindowInteropHelper(this).Owner = owner;
        SourceInitialized += (_, _) =>
        {
            WindowLayout.Prepare(this);
            ((App)Application.Current).Keyboard.SetLayoutEditor(new WindowInteropHelper(this).Handle);
        };
        Closed += (_, _) => ((App)Application.Current).Keyboard.SetLayoutEditor(0);
        Loaded += (_, _) => { Refresh(); Activate(); Query.Focus(); };
        Deactivated += (_, _) => { if (IsVisible && !_closing) Close(); };
        Closing += (_, _) => _closing = true;
    }

    private bool _closing;
    private void QueryChanged(object sender, TextChangedEventArgs e) { if (IsLoaded) Refresh(); }
    private void Refresh()
    {
        string query = Query.Text.Trim();
        string[] terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var matches = _entries.Where(item => terms.All(term => item.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
            || item.Output.Contains(term, StringComparison.OrdinalIgnoreCase) || item.Detail.Contains(term, StringComparison.OrdinalIgnoreCase)
            || item.Shortcut.Contains(term, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(item => item.Name.Equals(query, StringComparison.OrdinalIgnoreCase) || item.Output == query)
            .ThenByDescending(item => item.Name.StartsWith(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        Results.ItemsSource = matches;
        Results.SelectedIndex = matches.Length == 0 ? -1 : 0;
        if (Results.SelectedItem is { } first) Results.ScrollIntoView(first);
        Hint.Visibility = Query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Visibility = matches.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
    private void ResultChanged(object sender, SelectionChangedEventArgs e) => InsertButton.IsEnabled = Results.SelectedItem != null;
    private void Accept()
    {
        if (Results.SelectedItem is not Entry item) return;
        Output = item.Output;
        DialogResult = true;
    }
    private void InsertClick(object sender, RoutedEventArgs e) => Accept();
    private void ResultDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(Results, source) is ListBoxItem) Accept();
    }
    private void MenuKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { e.Handled = true; Close(); }
        else if (e.Key == Key.Enter) { e.Handled = true; Accept(); }
        else if (e.Key is Key.Up or Key.Down && Results.Items.Count > 0)
        {
            e.Handled = true;
            Results.SelectedIndex = Math.Clamp(Results.SelectedIndex + (e.Key == Key.Up ? -1 : 1), 0, Results.Items.Count - 1);
            Results.ScrollIntoView(Results.SelectedItem);
        }
    }
}
