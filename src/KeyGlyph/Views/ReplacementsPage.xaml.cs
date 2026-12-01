using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KeyGlyph.Models;

namespace KeyGlyph.Views;

public partial class ReplacementsPage : UserControl
{
    private App App => (App)Application.Current;
    private MainWindow Owner => (MainWindow)Window.GetWindow(this);
    public ReplacementsPage() => InitializeComponent();
    internal void ShowLibrary(LibrarySettings settings)
    {
        var selected = (Rules.SelectedItem as TextReplacement)?.Trigger;
        string query = Search.Text.Trim();
        var rows = settings.Replacements.Where(r => r.Trigger.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            r.Output.Contains(query, StringComparison.OrdinalIgnoreCase)).OrderBy(r => r.Trigger, StringComparer.OrdinalIgnoreCase).ToArray();
        Rules.ItemsSource = rows;
        Rules.SelectedItem = rows.FirstOrDefault(r => r.Trigger == selected);
        bool empty = settings.Replacements.Count == 0;
        Welcome.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        Rules.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        Toolbar.Visibility = RowActions.Visibility = Rules.Visibility;
        NoMatch.Visibility = !empty && rows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (empty) TestPanel.Visibility = Visibility.Collapsed;
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Summary.Text = empty ? "Expand an abbreviation into text as you type." :
            $"{settings.Replacements.Count(r => r.Enabled)} of {settings.Replacements.Count} enabled" + (settings.Paused || !settings.ReplacementsEnabled ? "  ·  Paused" : "");
    }
    internal void FocusSearch() { if (Search.IsVisible) { Search.Focus(); Search.SelectAll(); } }
    private void SearchChanged(object sender, TextChangedEventArgs e) { if (IsLoaded) ShowLibrary(App.Settings); }
    private void SelectedRuleChanged(object sender, SelectionChangedEventArgs e) { if (EditRule != null) EditRule.IsEnabled = Rules.SelectedItem != null; }
    private void OpenEditor(TextReplacement? existing, string trigger, string output, bool afterSpace = false, bool enabled = true)
    {
        int index = existing == null ? -1 : App.Settings.Replacements.ToList().IndexOf(existing);
        var dialog = new ReplacementEditor(Owner, existing, trigger, output, afterSpace, enabled);
        if (dialog.ShowDialog() != true) return;
        if (dialog.Saved is { } saved)
        {
            Search.Clear();
            Rules.SelectedItem = saved;
            Rules.ScrollIntoView(saved);
            Owner.ShowNotice($"Saved “{saved.Trigger}”.");
        }
        else if (existing != null) Owner.ShowNotice($"Deleted “{existing.Trigger}”.", deletedRule: (existing, index));
    }
    private void AddClick(object sender, RoutedEventArgs e) => OpenEditor(null, "", "");
    private void EmailClick(object sender, RoutedEventArgs e) => OpenEditor(null, "personalemail1", "");
    private void EditClick(object sender, RoutedEventArgs e)
    {
        if (Rules.SelectedItem is TextReplacement rule) OpenEditor(rule, rule.Trigger, rule.Output);
    }
    private void DuplicateClick(object sender, RoutedEventArgs e)
    {
        if (Rules.SelectedItem is TextReplacement rule)
            OpenEditor(null, "", rule.Output, rule.AfterSpace, rule.Enabled);
    }
    private void GridKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; EditClick(sender, e); }
    }
    private void EditDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(Rules, source) is DataGridRow &&
            Rules.CurrentColumn is DataGridTextColumn) EditClick(sender, e);
    }
    private void ToggleClick(object sender, RoutedEventArgs e)
    {
        var check = (CheckBox)sender;
        var rule = (TextReplacement)check.DataContext;
        if (!App.TryChange(s => s with { Replacements = s.Replacements.Select(r => r == rule ? r with { Enabled = !r.Enabled } : r).ToArray() }, out var error))
        {
            check.GetBindingExpression(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty)?.UpdateTarget();
            Owner.ShowNotice(error, true);
        }
    }
    private void TryClick(object sender, RoutedEventArgs e)
    {
        TestPanel.Visibility = TestPanel.IsVisible ? Visibility.Collapsed : Visibility.Visible;
        if (TestPanel.IsVisible) TestBox.Focus();
    }
    private void TestText(object sender, TextCompositionEventArgs e) => e.Handled = TryExample(e.Text);
    private void TestKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.None) e.Handled = TryExample(" ");
    }
    private bool TryExample(string typed)
    {
        if (App.Settings.Paused || !App.Settings.ReplacementsEnabled || App.Keyboard.AlphabetActive || typed.Length != 1 || TestBox.SelectionLength != 0) return false;
        int end = TestBox.CaretIndex;
        bool spaced = typed == " ";
        string prefix = TestBox.Text[..end] + (spaced ? "" : typed);
        var rule = App.Settings.Replacements.Where(r => r.Enabled && r.AfterSpace == spaced &&
            prefix.EndsWith(r.Trigger, StringComparison.OrdinalIgnoreCase) &&
            (prefix.Length == r.Trigger.Length || !Input.ReplacementMatcher.IsWord(r.Trigger[0]) ||
             !Input.ReplacementMatcher.IsWord(prefix[prefix.Length - r.Trigger.Length - 1])))
            .MaxBy(r => r.Trigger.Length);
        if (rule == null) return false;
        int start = prefix.Length - rule.Trigger.Length;
        TestBox.Select(start, end - start);
        string output = rule.Output + (spaced ? " " : "");
        TestBox.SelectedText = output;
        TestBox.Select(start + output.Length, 0);
        return true;
    }
}
