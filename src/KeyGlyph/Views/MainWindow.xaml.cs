using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using KeyGlyph.Models;
using KeyGlyph.Storage;
using Microsoft.Win32;

namespace KeyGlyph.Views;

public partial class MainWindow : Window
{
    private sealed record PackRow(PresetPack Pack, int Enabled)
    {
        public bool AllEnabled => Enabled == Pack.Defaults.Count;
        public string CountText => $"{Enabled} of {Pack.Defaults.Count} enabled";
        public string ActionText => AllEnabled ? "Disable all" : "Enable all";
        public string ActionName => $"{ActionText} bindings in {Pack.Title}";
    }

    private readonly App _app;
    private ObservableCollection<SymbolBinding> _rows = new();
    private ICollectionView _view = null!;
    private IReadOnlyList<SymbolBinding>? _displayed;
    private (SymbolBinding Binding, int Index)? _deletedBinding;
    private (TextReplacement Rule, int Index)? _deletedRule;
    private SymbolBinding? _firstExample;
    private string _query = "", _shortcutQuery = "";
    private bool _ready;
    internal OpenFileDialog ImportDialog { get; } = new()
    {
        Filter = "KeyGlyph bindings (*.json)|*.json|All files (*.*)|*.*", Title = "Import bindings",
        ClientGuid = new Guid("37EB899D-0B98-4CBB-A82E-4A7BBF26F9BC")
    };
    internal SaveFileDialog ExportDialog { get; } = new()
    {
        Filter = "KeyGlyph bindings (*.json)|*.json", FileName = "bindings.json", Title = "Export bindings",
        DefaultExt = ".json", ClientGuid = new Guid("4B15F142-198F-4A6E-B1A9-05B815548BBA")
    };

    internal MainWindow(App app)
    {
        _app = app;
        InitializeComponent();
        CreateModifierChoices(GreekModifiers, ShortcutGroup.Greek);
        CreateModifierChoices(MathModifiers, ShortcutGroup.Math);
        SizeChanged += (_, _) =>
        {
            BrandName.Visibility = ActualWidth < 890 ? Visibility.Collapsed : Visibility.Visible;
            StatusText.Visibility = StatusDivider.Visibility = ActualWidth < 790 ? Visibility.Collapsed : Visibility.Visible;
            var padding = new Thickness(ActualWidth < 720 ? 6 : 13, 6, ActualWidth < 720 ? 6 : 13, 6);
            foreach (var tab in new[] { BindingsNav, ReplacementsNav, KeyboardNav, PacksNav }) tab.Padding = padding;
        };
        _ready = true;
        BindingsNav.IsChecked = true;
        if (app.FirstRun && !app.Settings.Paused)
        {
            _firstExample = app.Settings.Bindings.FirstOrDefault(b => b.Enabled);
            if (_firstExample != null)
            {
                FirstTryHint.Text = $"Try a symbol. Click the box and press {_firstExample.Shortcut} to type {_firstExample.OutputPreview}.";
                FirstTry.Visibility = Visibility.Visible;
            }
        }
        _app.SettingsChanged += Refresh;
        Refresh();
    }

    private void DismissFirstTry(object sender, RoutedEventArgs e) => FirstTry.Visibility = Visibility.Collapsed;
    private void FirstTryChanged(object sender, TextChangedEventArgs e)
    {
        if (_firstExample != null && FirstTryBox.Text == _firstExample.Output)
        {
            FirstTry.Visibility = Visibility.Collapsed;
            ShowNotice($"You typed {_firstExample.OutputPreview}. This shortcut also works in other apps.");
        }
    }

    private void Refresh()
    {
        var settings = _app.Settings;
        if (ReplacementsNav.IsChecked == true) ReplacementLibrary.ShowLibrary(settings);
        if (KeyboardNav.IsChecked == true) KeyboardPage.ShowLibrary(settings);
        if (!ReferenceEquals(_displayed, settings.Bindings))
        {
            string? selected = (BindingsGrid.SelectedItem as SymbolBinding)?.Id;
            if (_displayed is not null && _rows.Select(r => r.Id).SequenceEqual(settings.Bindings.Select(r => r.Id)))
            {
                for (int i = 0; i < _rows.Count; i++)
                    if (_rows[i] != settings.Bindings[i]) _rows[i] = settings.Bindings[i];
            }
            else
            {
                _rows = new(settings.Bindings);
                _view = CollectionViewSource.GetDefaultView(_rows);
                _view.Filter = Matches;
                BindingsGrid.ItemsSource = _view;
            }
            _displayed = settings.Bindings;
            if (selected is not null) BindingsGrid.SelectedItem = _rows.FirstOrDefault(b => b.Id == selected && Matches(b));
            PackList.ItemsSource = Presets.All.Select(p => new PackRow(p, _rows.Count(b => b.Enabled && p.Contains(b)))).ToArray();
        }
        StatusDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, settings.Paused ? "WarningBrush" : "ActiveBrush");
        RefreshModifiers(GreekModifiers, settings.GreekModifier);
        RefreshModifiers(MathModifiers, settings.MathModifier);
        StatusText.Text = settings.Paused ? "Shortcuts paused" : _app.Keyboard.AlphabetActive ? $"{settings.Alphabet} typing" : "Shortcuts active";
        PauseAction.Text = settings.Paused ? "Resume" : "Pause";
        string action = settings.Paused ? "Resume shortcuts" : "Pause shortcuts";
        PauseButton.ToolTip = $"{action} ({Shortcut.Pause})";
        AutomationProperties.SetName(PauseButton, action);
        UpdateSelection();
    }

    private bool Matches(object item)
    {
        if (_query.Length == 0) return true;
        var row = (SymbolBinding)item;
        return row.Name.Contains(_query, StringComparison.OrdinalIgnoreCase) ||
            row.Output.Contains(_query, StringComparison.OrdinalIgnoreCase) ||
            row.Category.Contains(_query, StringComparison.OrdinalIgnoreCase) ||
            (_shortcutQuery.Length > 0 && Compact(row.ShortcutText).Contains(_shortcutQuery, StringComparison.OrdinalIgnoreCase));
    }

    private static string Compact(string value) => value.Replace(" ", "").Replace("+", "");

    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (!_ready) return;
        _query = SearchBox.Text.Trim();
        _shortcutQuery = Compact(_query);
        SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearSearch.Visibility = SearchBox.Text.Length == 0 ? Visibility.Hidden : Visibility.Visible;
        _view.Refresh();
        UpdateSelection();
    }

    private void ClearClick(object sender, RoutedEventArgs e) { SearchBox.Clear(); SearchBox.Focus(); }
    private void FocusSearch(object sender, MouseButtonEventArgs e) => SearchBox.Focus();
    private void EmptyClick(object sender, RoutedEventArgs e)
    {
        if (_query.Length > 0) ClearClick(sender, e);
        else OpenEditor(null);
    }
    private void SelectionChanged(object sender, SelectionChangedEventArgs e) { if (_ready) UpdateSelection(); }

    private void UpdateSelection()
    {
        var row = BindingsGrid.SelectedItem as SymbolBinding;
        SelectionBar.Visibility = row is null ? Visibility.Collapsed : Visibility.Visible;
        int count = BindingsGrid.Items.Count;
        EmptyPanel.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyState.Text = _query.Length > 0 ? "No matching bindings" : "No bindings yet";
        EmptyAction.Content = _query.Length > 0 ? "Clear search" : "Add binding";
        BindingCount.Text = _query.Length == 0 ? $"{_rows.Count(b => b.Enabled)} of {_rows.Count} bindings enabled"
            : $"{count} {(count == 1 ? "match" : "matches")} in {_rows.Count} bindings";
        if (row is null) return;
        var codes = row.Output.EnumerateRunes().Take(7).ToArray();
        ResultCount.Text = $"{row.Name}  ·  " + string.Join("  ", codes.Take(6).Select(r => $"U+{r.Value:X4}"))
            + (codes.Length > 6 ? "  …" : "");
    }

    private void Navigate(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        bool library = BindingsNav.IsChecked == true;
        BindingsPage.Visibility = library ? Visibility.Visible : Visibility.Collapsed;
        ReplacementLibrary.Visibility = ReplacementsNav.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (ReplacementsNav.IsChecked == true) ReplacementLibrary.ShowLibrary(_app.Settings);
        PacksPage.Visibility = PacksNav.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        KeyboardPage.Visibility = KeyboardNav.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (KeyboardNav.IsChecked == true) KeyboardPage.ShowLibrary(_app.Settings);
        NoticeBar.Visibility = Visibility.Collapsed;
    }

    private void CreateModifierChoices(WrapPanel panel, ShortcutGroup group)
    {
        foreach (var modifier in Presets.ModifierChoices)
        {
            string label = Shortcut.FormatModifiers(modifier);
            var choice = new RadioButton
            {
                Content = label, GroupName = panel.Name, Tag = modifier, Style = (Style)FindResource("Tab"),
                Margin = new Thickness(0, 0, 3, 0)
            };
            AutomationProperties.SetName(choice, $"{group} shortcut: {label}");
            choice.Checked += (_, _) =>
            {
                if (!_ready || _app.Settings.ModifierFor(group) == modifier) return;
                if (!_app.TryChange(s => s.SetPackModifier(group, modifier), out var error))
                {
                    Refresh();
                    ShowNotice(error, true);
                }
                else ShowNotice($"Greek letters use {Shortcut.FormatModifiers(_app.Settings.GreekModifier)}. Math and logic use {Shortcut.FormatModifiers(_app.Settings.MathModifier)}.");
            };
            panel.Children.Add(choice);
        }
        var custom = new Button { Content = "Custom…", Style = (Style)FindResource("Quiet") };
        AutomationProperties.SetName(custom, $"Customize {group} shortcut");
        custom.Click += (_, _) => new PackModifierEditor(this, _app, group).ShowDialog();
        panel.Children.Add(custom);
    }

    private static void RefreshModifiers(WrapPanel panel, ChordModifiers selected)
    {
        foreach (var choice in panel.Children.OfType<RadioButton>()) choice.IsChecked = (ChordModifiers)choice.Tag == selected;
        var custom = panel.Children.OfType<Button>().Single();
        custom.Content = Presets.ModifierChoices.Contains(selected) ? "Custom…" : Shortcut.FormatModifiers(selected) + "…";
    }

    private void PauseClick(object sender, RoutedEventArgs e) => _app.TogglePause();
    private void PreferencesClick(object sender, RoutedEventArgs e)
    {
        if (new PreferencesWindow(this, _app).ShowDialog() == true) ShowNotice("Preferences saved.");
    }

    private void EnabledChanged(object sender, RoutedEventArgs e)
    {
        var check = (CheckBox)sender;
        bool enabled = check.IsChecked == true;
        if (!_ready || check.DataContext is not SymbolBinding row || row.Enabled == enabled) return;
        if (!_app.TryChange(s => s.Upsert(row with { Enabled = enabled }), out var error))
        {
            check.GetBindingExpression(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty)?.UpdateTarget();
            ShowNotice(error, true);
        }
        else NoticeBar.Visibility = Visibility.Collapsed;
    }

    private void TogglePack(object sender, RoutedEventArgs e)
    {
        var row = (PackRow)((FrameworkElement)sender).DataContext;
        ApplyPack(row, row.AllEnabled ? PackAction.Disable : PackAction.Enable);
    }
    private void ResetPack(object sender, RoutedEventArgs e) => ApplyPack((PackRow)((FrameworkElement)sender).DataContext, PackAction.Reset);
    private void ApplyPack(PackRow row, PackAction action)
    {
        if (!_app.TryChange(s => row.Pack.Apply(s, action), out var error)) ShowNotice(error, true);
        else ShowNotice($"{row.Pack.Title} {action switch { PackAction.Enable => "enabled", PackAction.Disable => "disabled", _ => "restored to its defaults" }}.");
    }

    private void AddClick(object sender, RoutedEventArgs e) => OpenEditor(null);
    private void EditClick(object sender, RoutedEventArgs e) { if (BindingsGrid.SelectedItem is SymbolBinding row) OpenEditor(row); }
    private void RowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(BindingsGrid, source) is DataGridRow row
            && row.Item is SymbolBinding item && !IsSwitch(source)) OpenEditor(item);
    }
    private static bool IsSwitch(DependencyObject? element)
    {
        while (element is Visual && element is not DataGridCell)
        {
            if (element is CheckBox) return true;
            element = VisualTreeHelper.GetParent(element);
        }
        return false;
    }
    private void GridKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && BindingsGrid.SelectedItem is SymbolBinding row)
        {
            e.Handled = true;
            OpenEditor(row);
        }
    }

    private void WindowKeyDown(object sender, KeyEventArgs e)
    {
        if (ReplacementsNav.IsChecked == true && e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            ReplacementLibrary.FocusSearch();
            e.Handled = true;
            return;
        }
        if (BindingsNav.IsChecked != true) return;
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && SearchBox.IsKeyboardFocused && SearchBox.Text.Length > 0)
        {
            SearchBox.Clear();
            e.Handled = true;
        }
    }

    private void OpenEditor(SymbolBinding? existing)
    {
        var editor = new BindingEditor(_app, existing) { Owner = this };
        if (editor.ShowDialog() != true) return;
        var saved = _rows.FirstOrDefault(b => b.Id == editor.SavedId);
        if (saved is not null && Matches(saved)) { BindingsGrid.SelectedItem = saved; BindingsGrid.ScrollIntoView(saved); }
        ShowNotice(existing is null ? "Binding added." : "Binding saved.");
    }

    private void DeleteClick(object sender, RoutedEventArgs e)
    {
        if (BindingsGrid.SelectedItem is not SymbolBinding row) return;
        if (!ConfirmDialog.Ask(this, "Delete binding?", $"Remove “{row.Name}” ({row.Shortcut}) from your library?", "Delete binding")) return;
        int index = _rows.IndexOf(row);
        if (!_app.TryChange(s => s with { Bindings = s.Bindings.Where(b => b.Id != row.Id).ToArray() }, out var error)) ShowNotice(error, true);
        else ShowNotice($"Deleted “{row.Name}”.", deleted: (row, index));
    }

    private void UndoDeleteClick(object sender, RoutedEventArgs e)
    {
        if (_deletedRule is { } entry)
        {
            if (!_app.TryChange(s =>
            {
                var rules = s.Replacements.ToList();
                rules.Insert(Math.Min(entry.Index, rules.Count), entry.Rule);
                return s with { Replacements = rules };
            }, out var message)) ShowNotice(message, true, deletedRule: entry);
            else ShowNotice($"Restored “{entry.Rule.Trigger}”.");
            return;
        }
        if (_deletedBinding is not { } deleted) return;
        if (!_app.TryChange(s =>
        {
            var bindings = s.Bindings.ToList();
            bindings.Insert(Math.Clamp(deleted.Index, 0, bindings.Count), deleted.Binding);
            return s with { Bindings = bindings };
        }, out var error))
        {
            ShowNotice(error, true, deleted);
            return;
        }
        if (Matches(deleted.Binding))
        {
            BindingsGrid.SelectedItem = deleted.Binding;
            BindingsGrid.ScrollIntoView(deleted.Binding);
        }
        ShowNotice($"Restored “{deleted.Binding.Name}”.");
    }

    private void ImportClick(object sender, RoutedEventArgs e)
        => ImportLibrary(this);
    internal bool ImportLibrary(Window owner)
    {
        var dialog = ImportDialog;
        if (dialog.ShowDialog(owner) != true) return false;
        try
        {
            var imported = SettingsStore.Read(dialog.FileName);
            string startup = imported.RunAtStartup ? "on" : "off";
            string pause = imported.Paused ? "paused" : "active";
            if (!ConfirmDialog.Ask(owner, "Replace your library?", $"Replace your current library with {imported.Bindings.Count} bindings and {imported.Replacements.Count} text replacements? Shortcuts will be {pause} and Run at Startup will be {startup}. Selected alphabet: {imported.Alphabet}. Toggle key: {(imported.AlphabetToggleKey == Key.None ? "Off" : imported.AlphabetToggleKey.ToString())}.", "Replace library")) return false;
            if (!_app.TryChange(_ => imported, out var error, applyPause: true)) ReportLibraryResult(owner, error, true);
            else { ReportLibraryResult(owner, "Library imported."); return true; }
        }
        catch (Exception ex) when (App.IsSettingsError(ex)) { ReportLibraryResult(owner, $"Import failed. {ex.Message}", true); }
        return false;
    }

    private void ExportClick(object sender, RoutedEventArgs e)
        => ExportLibrary(this);
    internal void ExportLibrary(Window owner)
    {
        var dialog = ExportDialog;
        if (dialog.ShowDialog(owner) != true) return;
        try { SettingsStore.Write(dialog.FileName, _app.Settings); ReportLibraryResult(owner, $"Exported {_rows.Count} bindings to {dialog.FileName}."); }
        catch (Exception ex) when (App.IsSettingsError(ex)) { ReportLibraryResult(owner, $"Export failed. {ex.Message}", true); }
    }

    private void ReportLibraryResult(Window owner, string message, bool error = false)
    {
        ShowNotice(message, error);
        if (owner is PreferencesWindow preferences) preferences.Error.Text = message;
    }

    internal void ShowNotice(string text, bool error = false, (SymbolBinding Binding, int Index)? deleted = null, (TextReplacement Rule, int Index)? deletedRule = null)
    {
        _deletedBinding = deleted;
        _deletedRule = deletedRule;
        UndoDeleteButton.Visibility = deleted.HasValue || deletedRule.HasValue ? Visibility.Visible : Visibility.Collapsed;
        Notice.Text = text;
        Notice.SetResourceReference(TextBlock.ForegroundProperty, error ? "WarningBrush" : "MutedBrush");
        NoticeBar.Visibility = Visibility.Visible;
    }

    private void DismissNotice(object sender, RoutedEventArgs e) => NoticeBar.Visibility = Visibility.Collapsed;
    private void WindowReady(object? sender, EventArgs e) => WindowLayout.Prepare(this);
    private void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (_app.Exiting) return;
        e.Cancel = true;
        Hide();
    }
}
