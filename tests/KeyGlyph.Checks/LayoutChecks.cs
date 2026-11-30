using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using KeyGlyph.Models;
using KeyGlyph.Storage;
using KeyGlyph.Views;
using Key = System.Windows.Input.Key;
using Forms = System.Windows.Forms;
using static KeyGlyph.Checks.Program;

namespace KeyGlyph.Checks;

internal static class LayoutChecks
{
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, int dx, int dy, uint data, nuint extra);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(System.Drawing.Point point);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);

    internal static async Task DragRows(Window window, App app, SettingsStore store)
    {
        var grid = Control<DataGrid>(window, "BindingsGrid");
        var hwnd = new WindowInteropHelper(window).Handle;
        if (KeyGlyph.Input.NativeMethods.GetForegroundWindow() != hwnd)
        {
            var original = Forms.Cursor.Position;
            window.Topmost = true;
            try
            {
                Settle(window);
                var title = Control<TextBlock>(window, "BindingCount").PointToScreen(new Point(3, 3));
                var point = new System.Drawing.Point((int)title.X, (int)title.Y);
                Require(GetAncestor(WindowFromPoint(point), 2) == hwnd, "Only the test window may receive the activation click");
                Forms.Cursor.Position = point;
                mouse_event(2, 0, 0, 0, 0);
                mouse_event(4, 0, 0, 0, 0);
                await Task.Delay(100);
            }
            finally { window.Topmost = false; Forms.Cursor.Position = original; }
        }
        await DesktopChecks.Focus(hwnd);
        async Task Drag(int from, int target, bool after, bool scrollToEdge = false)
        {
            grid.SelectedIndex = from;
            Settle(window);
            System.Drawing.Point At(int index, double fraction)
            {
                var row = (DataGridRow)grid.ItemContainerGenerator.ContainerFromIndex(index);
                var point = row.PointToScreen(new Point(30, row.ActualHeight * fraction));
                return new((int)point.X, (int)point.Y);
            }
            var start = At(from, .5);
            var end = At(target, after ? .8 : .2);
            if (scrollToEdge)
            {
                var bottom = grid.PointToScreen(new Point(30, grid.ActualHeight - 8));
                end = new((int)bottom.X, (int)bottom.Y);
            }
            await Task.Run(async () =>
            {
                var original = Forms.Cursor.Position;
                void Move(System.Drawing.Point to)
                {
                    Require(KeyGlyph.Input.NativeMethods.GetForegroundWindow() == hwnd && GetAncestor(WindowFromPoint(to), 2) == hwnd,
                        "Drag check stopped because the test grid is not in front");
                    Forms.Cursor.Position = to;
                }
                Move(start);
                mouse_event(2, 0, 0, 0, 0);
                try
                {
                    await Task.Delay(100);
                    Move(new(start.X + 16, start.Y));
                    await Task.Delay(120);
                    Move(end);
                    await Task.Delay(scrollToEdge ? 1100 : 120);
                }
                finally { mouse_event(4, 0, 0, 0, 0); }
                await Task.Delay(150);
                Forms.Cursor.Position = original;
            });
        }
        await Drag(0, 2, true);
        await DesktopChecks.Until(() => app.Settings.Bindings[2].Id == "lower.alpha", "Drag Alpha below Gamma");
        await Drag(2, 1, false);
        await DesktopChecks.Until(() => app.Settings.Bindings[1].Id == "lower.alpha", "Drag Alpha above Gamma",
            () => string.Join(", ", app.Settings.Bindings.Take(5).Select(b => b.Id)));
        Require(SettingsStore.Read(store.FilePath).Bindings[1].Id == "lower.alpha", "Dragged order persists");
        int visibleRows = grid.Items.Cast<object>().Count(item =>
            grid.ItemContainerGenerator.ContainerFromItem(item) is DataGridRow row &&
            row.TranslatePoint(new Point(), grid).Y < grid.ActualHeight);
        await Drag(1, 2, true, scrollToEdge: true);
        await DesktopChecks.Until(() => app.Settings.Bindings.Take(visibleRows + 1).All(b => b.Id != "lower.alpha"), "Drag past the initial viewport");
        var search = Control<TextBox>(window, "SearchBox");
        search.Text = "Alpha";
        Settle(window);
        await Drag(1, 0, false);
        await DesktopChecks.Until(() => ((SymbolBinding)grid.Items[0]).Id == "upper.alpha", "Reorder filtered rows");
        search.Clear();
        Click(Control<Button>(window, "RestoreOrder"));
        Require(SettingsStore.Read(store.FilePath).Bindings.Select(b => b.Id).SequenceEqual(Presets.CreateDefaults().Bindings.Select(b => b.Id)), "One click restores the saved preset order");
        Console.WriteLine("Verified native upward and downward row dragging, persistence, and one-click restore.");
    }

    internal static void Library(Window window, App app, TrayHost tray, SettingsStore store)
    {
        bool originalTheme = app.Theme.Light;
        foreach (bool light in new[] { true, false })
        {
            app.Theme.Apply(light);
            Settle(window);
            var background = ((SolidColorBrush)window.Background).Color;
            var input = Control<TextBox>(window, "SearchBox");
            var text = ((SolidColorBrush)input.Foreground).Color;
            Require(background.R == background.G && background.G == background.B && (background.R > 200) == light, "Open window follows theme");
            Require(text.R == text.B && (text.R < 70) == light, "Search text follows theme");
            Require((tray.Menu.ForeColor.R < 70) == light || Forms.SystemInformation.HighContrast, "Tray follows theme");
            DesktopChecks.Snapshot(window, light ? "bindings-light" : "bindings-dark");
        }
        app.Theme.Apply(originalTheme);
        var grid = Control<DataGrid>(window, "BindingsGrid");
        AtSizesAndScales(window, () =>
        {
            Control<RadioButton>(window, "BindingsNav").IsChecked = true;
            SearchField(window);
            Settle(window);
            var tableScroll = Child<ScrollViewer>(grid);
            Require(tableScroll.ScrollableWidth < 2, $"The default binding columns overflow. Window {window.ActualWidth}, viewport {tableScroll.ViewportWidth}, extent {tableScroll.ExtentWidth}, DPI {VisualTreeHelper.GetDpi(grid).DpiScaleX}.");
            Separated(window, "BindingsNav", "KeyboardNav", "PacksNav", "PauseButton");
            Separated(window, "SearchShell", "ImportButton", "ExportButton");
            Control<RadioButton>(window, "KeyboardNav").IsChecked = true;
            Settle(window);
            var page = Control<KeyboardLayout>(window, "KeyboardPage");
            var board = Control<StackPanel>(page, "Board");
            Require(page.IsVisible && board.Children.Count == 6 && Children<Button>(board).All(b => Right(b, window) <= window.ActualWidth && b.ActualWidth >= 25), "Keyboard fits window");
            Control<RadioButton>(window, "PacksNav").IsChecked = true;
            window.UpdateLayout();
            var packs = Control<ItemsControl>(window, "PackList");
            foreach (var card in packs.Items.Cast<object>())
            {
                var host = (FrameworkElement)packs.ItemContainerGenerator.ContainerFromItem(card);
                var labels = Children<TextBlock>(host).Where(label => label.Text is "Greek Lowercase" or "Greek Uppercase" or "Common Math & Logic");
                var reset = Children<Button>(host).First(b => Equals(b.Content, "Reset"));
                var name = labels.Single();
                Require(Right(name, window) <= Left(reset, window) + 1, "A pack name overlaps its actions.");
            }
        });
        CheckKeyboard(window, app);
        Control<RadioButton>(window, "PacksNav").IsChecked = true;
        window.UpdateLayout();
        var choices = Control<WrapPanel>(window, "ToggleKeys").Children.OfType<RadioButton>().ToArray();
        Require(choices.Single(b => Equals(b.Content, "F8")).IsChecked == true, "F8 is selected by default");
        foreach (string choice in new[] { "Off", "F8" })
        {
            var button = choices.Single(b => Equals(b.Content, choice));
            ((ISelectionItemProvider)new RadioButtonAutomationPeer(button).GetPattern(PatternInterface.SelectionItem)).Select();
            Require((choice == "Off" ? System.Windows.Input.Key.None : System.Windows.Input.Key.F8) == app.Settings.AlphabetToggleKey, "Greek toggle selection saved");
        }
        var packList = Control<ItemsControl>(window, "PackList");
        var greekChoices = Control<WrapPanel>(window, "GreekModifiers").Children.OfType<RadioButton>().ToArray();
        var mathChoices = Control<WrapPanel>(window, "MathModifiers").Children.OfType<RadioButton>().ToArray();
        foreach (var modifier in new[] { ChordModifiers.CapsLock, ChordModifiers.RightAlt, ChordModifiers.CapsLock, ChordModifiers.Ctrl | ChordModifiers.Alt })
        {
            var button = greekChoices.Single(b => Equals(b.Tag, modifier));
            ((ISelectionItemProvider)new RadioButtonAutomationPeer(button).GetPattern(PatternInterface.SelectionItem)).Select();
            var saved = SettingsStore.Read(store.FilePath);
            Require(saved.GreekModifier == modifier && saved.Bindings.Single(b => b.Id == "lower.alpha").Shortcut.Modifiers == modifier, "Pack selector saves Greek shortcuts");
            Require(mathChoices.Single(b => b.IsChecked == true).Tag.Equals(saved.MathModifier), "Math selector reflects swaps");
        }
        window.UpdateLayout();
        Click(Children<Button>(packList).Single(b => Equals(b.Content, "Enable all")));
        Require(app.Settings.Bindings.All(b => b.Enabled), "Enable math pack from settings");
        window.UpdateLayout();
        var mathCard = (FrameworkElement)packList.ItemContainerGenerator.ContainerFromIndex(2);
        Click(Children<Button>(mathCard).Single(b => Equals(b.Content, "Reset")));
        Require(app.Settings.Bindings.Count(b => b.Enabled) == 49, "Reset math pack from settings");
        Control<RadioButton>(window, "BindingsNav").IsChecked = true;
        Control<TextBox>(window, "SearchBox").Text = "Alpha";
        Settle(window);
        Require(grid.Items.Count == 2, "Two Greek alpha search results");
        var scroller = Child<ScrollViewer>(grid);
        Require(Math.Abs(grid.Columns.Sum(c => c.ActualWidth) - scroller.ViewportWidth) < 4, $"The filtered table underfills the available space. Columns {grid.Columns.Sum(c => c.ActualWidth)}, viewport {scroller.ViewportWidth}.");
        DesktopChecks.Snapshot(window, "filtered-bindings");
        Click(Control<Button>(window, "ClearSearch"));
        grid.SelectedIndex = 0;
        window.UpdateLayout();
        for (int i = 0; i < 2; i++)
        {
            var row = (DataGridRow)grid.ItemContainerGenerator.ContainerFromIndex(0);
            var toggle = Child<CheckBox>(row);
            var provider = (IToggleProvider)new CheckBoxAutomationPeer(toggle).GetPattern(PatternInterface.Toggle);
            provider.Toggle();
            window.UpdateLayout();
            Require(app.Settings.Bindings[0].Enabled == (i == 1), "The accessible switch must update the saved binding.");
        }
        grid.SelectedIndex = 0;
        window.UpdateLayout();
        var cancel = AnswerConfirmation(window, false, "delete-confirmation");
        Click(Control<Button>(window, "DeleteButton"));
        cancel.GetAwaiter().GetResult();
        Require(app.Settings.Bindings.Count == 64, "Cancelling deletion preserves the row");
        var undo = Control<Button>(window, "UndoDeleteButton");
        Require(!undo.IsVisible, "Cancelling deletion does not offer Undo");
        var original = app.Settings.Bindings.Single(b => b.Id == "upper.alpha");
        var edited = original with { Output = "Α😀", Enabled = false, Category = "My letters" };
        Require(app.TryChange(s => s.Upsert(edited).MoveBinding(edited.Id, "lower.beta", true), out var editError), editError);
        var beforeDelete = app.Settings.Bindings.ToArray();
        var search = Control<TextBox>(window, "SearchBox");
        search.Text = "Alpha";
        grid.SelectedItem = edited;
        var accept = AnswerConfirmation(window, true, null);
        Click(Control<Button>(window, "DeleteButton"));
        accept.GetAwaiter().GetResult();
        Require(undo.IsVisible && !SettingsStore.Read(store.FilePath).Bindings.Any(b => b.Id == edited.Id), "Confirmed deletion saves and offers Undo");
        Click(undo);
        Require(SettingsStore.Read(store.FilePath).Bindings.SequenceEqual(beforeDelete), "Undo restores every saved binding and the original unfiltered order");
        Require(Equals(grid.SelectedItem, edited) && search.Text == "Alpha" && !undo.IsVisible, "Undo selects the restored result and preserves the search");
        search.Clear();
        Require(app.TryChange(s => s.Upsert(original).RestoreBindingOrder(), out editError), editError);
        grid.UnselectAll();
        var pause = tray.Menu.Items.OfType<Forms.ToolStripMenuItem>().Single(item => item.ShortcutKeyDisplayString == "Ctrl+Alt+F12");
        pause.PerformClick();
        Require(app.Settings.Paused && Control<TextBlock>(window, "StatusText").Text.Contains("paused") && pause.Text?.Contains("Resume") == true, "Tray and settings agree on pause");
        pause.PerformClick();
        Require(!app.Settings.Paused && pause.Text?.Contains("Pause") == true, "Resume from the tray");
        var point = window.PointToScreen(new Point(30, 48));
        tray.Menu.Show(new System.Drawing.Point((int)point.X, (int)point.Y));
        try
        {
            Require(tray.Menu.Visible && tray.Menu.Items.OfType<Forms.ToolStripMenuItem>().Count() == 4, "Tray menu actions");
            var startup = tray.Menu.Items.OfType<Forms.ToolStripMenuItem>().Single(item => item.Text?.Contains("startup") == true);
            Require(startup.Checked == app.Settings.RunAtStartup, "Tray startup check state");
            string? folder = Environment.GetEnvironmentVariable("KEYGLYPH_CHECK_IMAGES");
            if (!string.IsNullOrWhiteSpace(folder))
            {
                using var image = new System.Drawing.Bitmap(tray.Menu.Width, tray.Menu.Height);
                tray.Menu.DrawToBitmap(image, new System.Drawing.Rectangle(0, 0, image.Width, image.Height));
                image.Save(Path.Combine(folder, "tray-menu.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
        }
        finally { tray.Menu.Close(); }
        Console.WriteLine("Verified binding and pack actions, cancel deletion, accessibility toggle, and tray menu.");
    }

    private static void CheckKeyboard(Window window, App app)
    {
        Control<RadioButton>(window, "KeyboardNav").IsChecked = true;
        var page = Control<KeyboardLayout>(window, "KeyboardPage");
        var layers = Control<WrapPanel>(page, "Layers");
        void Layer(string title) => layers.Children.OfType<RadioButton>().Single(b => Equals(b.Content, title)).IsChecked = true;
        Button Keycap(Key key) => Children<Button>(page).Single(b => Equals(b.Tag, key));
        string Output(Key key)
        {
            Settle(window);
            Click(Keycap(key));
            return Control<TextBlock>(page, "DetailTitle").Text;
        }
        void EditOutput(string? output)
        {
            var edit = window.Dispatcher.InvokeAsync(() =>
            {
                var dialog = window.OwnedWindows.OfType<LayoutKeyEditor>().Single();
                try
                {
                    if (output is not null) Control<TextBox>(dialog, "OutputBox").Text = output;
                    Click(Control<Button>(dialog, output is null ? "RestoreKey" : "Save"));
                }
                finally { if (dialog.IsVisible) dialog.Close(); }
            }, DispatcherPriority.Background);
            Click(Control<Button>(page, "EditKey"));
            edit.Task.GetAwaiter().GetResult();
        }
        Require(Output(Key.A).EndsWith("α") && Output(Key.V).EndsWith("ς"), "Greek layout mirrors lowercase and final sigma");
        var originalBindings = app.Settings.Bindings;
        Output(Key.A);
        EditOutput("β😀");
        Require(Output(Key.A).EndsWith("β😀"), "Custom alphabet output appears immediately");
        Layer("Ctrl + Alt");
        Require(Output(Key.A).EndsWith("α") && !Control<Button>(page, "EditKey").IsVisible, "Ctrl+Alt independently keeps alpha");
        Layer("Greek + Shift");
        Require(Output(Key.A).EndsWith("Α"), "Shift has its own assignment");
        EditOutput("Ω");
        Require(Output(Key.A).EndsWith("Ω"), "Custom Shift key saved");
        EditOutput(null);
        Require(Output(Key.A).EndsWith("Α"), "Restore one key");
        Layer("Greek");
        Require(Output(Key.A).EndsWith("β😀"), "Restoring Shift preserves lowercase");
        Control<RadioButton>(window, "PacksNav").IsChecked = true;
        Require(Control<RadioButton>(window, "ChooseGreek").IsChecked == true, "Greek initially selected");
        Control<RadioButton>(window, "ChooseCyrillic").IsChecked = true;
        Require(app.Settings.Alphabet == TypingAlphabet.Cyrillic, "Cyrillic selected through Settings");
        Control<RadioButton>(window, "KeyboardNav").IsChecked = true;
        Require(Output(Key.Z).EndsWith("я") && Output(Key.Oem3).EndsWith("ё"), "Map follows alphabet choice");
        EditOutput("");
        Require(Output(Key.Oem3) == "`", "Clear a Cyrillic assignment");
        Layer("Cyrillic + Shift");
        Require(Output(Key.Z).EndsWith("Я"), "Uppercase Cyrillic preview");
        Output(Key.F8);
        Layer("Cyrillic");
        Require(Control<TextBlock>(page, "DetailText").Text.Contains("Alphabet toggle"), "F8 has an alphabet-neutral label");
        Control<RadioButton>(window, "PacksNav").IsChecked = true;
        Control<RadioButton>(window, "ChooseGreek").IsChecked = true;
        Control<RadioButton>(window, "KeyboardNav").IsChecked = true;
        var confirmation = AnswerConfirmation(window, true, null);
        Click(Control<Button>(page, "ResetLayout"));
        confirmation.GetAwaiter().GetResult();
        Require(Output(Key.A).EndsWith("α") && app.Settings.AlphabetOverrides.All(e => e.Alphabet == TypingAlphabet.Cyrillic)
            && app.Settings.AlphabetOverrides.Count == 1 && ReferenceEquals(originalBindings, app.Settings.Bindings), "Reset only the selected alphabet");
        Require(app.TryChange(s => s.ResetAlphabet(TypingAlphabet.Cyrillic), out var resetError), resetError);
        Output(Key.A);
        bool light = app.Theme.Light;
        foreach (bool theme in new[] { true, false })
        {
            app.Theme.Apply(theme);
            Settle(window);
            DesktopChecks.Snapshot(window, theme ? "keyboard-light" : "keyboard-dark");
        }
        app.Theme.Apply(light);
        Layer("Greek + Shift");
        Require(Output(Key.A).EndsWith("Α"), "Shift preview selects uppercase");
        var saved = app.Settings;
        var alpha = saved.Bindings.First(b => b.Id == "lower.alpha");
        var custom = alpha with { Id = "layout-check", Name = "Extra key", Shortcut = new(ChordModifiers.RightAlt, Key.NumPad7), Output = "😀" };
        Require(app.TryChange(s => s.Upsert(alpha with { Enabled = false }).Upsert(custom) with { AlphabetToggleKey = Key.F9 }, out var error), error);
        Layer("Greek");
        Require(Output(Key.A).EndsWith("α") && Control<TextBlock>(page, "ModeHint").Text.Contains("F9"), "Alphabet preview keeps alpha after disabling its shortcut");
        Layer("Ctrl + Alt");
        Require(Output(Key.A) == "A", "Shortcut preview reflects a disabled chord");
        Layer("Right Alt");
        Require(Output(Key.NumPad7).EndsWith("😀"), "Other bound keys show custom outputs");
        Require(app.TryChange(s => s.Upsert(alpha with { Shortcut = new(ChordModifiers.RightAlt, Key.B), Output = "α!" }), out error), error);
        Require(Output(Key.B).EndsWith("α!"), "Shortcut layer follows edited trigger");
        Layer("Greek");
        Require(Output(Key.A).EndsWith("α"), "Greek alphabet keeps its own output after editing the shortcut");
        Require(!app.Keyboard.AlphabetActive, "Preview leaves typing mode untouched");
        Require(app.TryChange(_ => saved, out error), error);
    }

    internal static void SearchField(Window window)
    {
        var search = Control<TextBox>(window, "SearchBox");
        var hint = Control<TextBlock>(window, "SearchHint");
        search.Clear();
        window.UpdateLayout();
        double hintStart = Left(hint, window);
        search.Focus();
        search.Text = "ASgj αΩ";
        window.UpdateLayout();
        var first = search.GetRectFromCharacterIndex(0);
        double textStart = search.TranslatePoint(first.TopLeft, window).X;
        Require(Math.Abs(textStart - hintStart) < 3, $"Search hint begins at {hintStart:F1} but typed text begins at {textStart:F1}.");
        CheckLine(search, 0);
        CheckLine(search, search.Text.Length - 1);
        Require(Control<StackPanel>(window, "EmptyPanel").IsVisible, "No-match state");
        search.Clear();
    }

    internal static void Editor(Window editor)
    {
        var output = Control<TextBox>(editor, "OutputBox");
        var name = Control<TextBox>(editor, "NameBox");
        var category = Control<TextBox>(editor, "CategoryBox");
        var picker = Control<ListBox>(editor, "Picker");
        output.Text = "Ágj αΩ😀\r\nβ → ∞";
        name.Text = "Ágj · Alpha";
        category.Text = "Symbols";
        AtSizesAndScales(editor, () =>
        {
            CheckLine(output, 0);
            CheckLine(output, output.Text.Length - 1);
            CheckLine(name, 0);
            CheckLine(category, category.Text.Length - 1);
            var save = Control<Button>(editor, "SaveButton");
            Require(save.IsVisible && save.TranslatePoint(new Point(0, save.ActualHeight), editor).Y <= editor.ActualHeight, "Dialog actions must stay in view.");
            var scroll = Control<ScrollViewer>(editor, "EditorScroll");
            Require(scroll.ScrollableWidth < 2, "Editor should scroll vertically at small sizes.");
            var last = (ListBoxItem)picker.ItemContainerGenerator.ContainerFromIndex(picker.Items.Count - 1);
            Require(Right(last, editor) <= Right(picker, editor) + 1, "Picker tile overflows the editor.");
        });
        Control<RadioButton>(editor, "Math").IsChecked = true;
        Require(output.Text == "Ágj αΩ😀\r\nβ → ∞", "Changing the picker group must preserve custom text");
        name.Clear();
        picker.SelectedItem = picker.Items.Cast<SymbolBinding>().Single(b => b.Output == "∞");
        Require(output.Text == "∞" && name.Text == "Infinity", "The picker fills the output and name");
        output.Text = "±";
        Require((picker.SelectedItem as SymbolBinding)?.Output == "±", "Picker highlights a typed symbol");
        Click(Control<Button>(editor, "SaveButton"));
        Require(Control<TextBlock>(editor, "ErrorText").IsVisible && Control<Button>(editor, "RecordButton").IsKeyboardFocused,
            "Validation must identify and focus the missing shortcut");
        Click(Control<Button>(editor, "RecordButton"));
        Require(!Control<Button>(editor, "SaveButton").IsEnabled, "Recording disables Save");
        Click(Control<Button>(editor, "RecordButton"));
        Console.WriteLine("Verified editor fields, multiline Unicode, keyboard picker selection, and validation.");
    }

    private static void AtSizesAndScales(Window window, Action check)
    {
        var originalDpi = VisualTreeHelper.GetDpi(window);
        double width = window.Width, height = window.Height;
        try
        {
            foreach (double scale in new[] { 1d, 1.25d, 1.5d, 2d })
            {
                VisualTreeHelper.SetRootDpi(window, new DpiScale(scale, scale));
                foreach (bool compact in new[] { false, true })
                {
                    window.Width = compact ? window.MinWidth : width;
                    window.Height = compact ? window.MinHeight : height;
                    Settle(window);
                    Require(Math.Abs(VisualTreeHelper.GetDpi((Visual)window.Content).DpiScaleX - scale) < .01, "The requested WPF DPI was not applied.");
                    check();
                }
            }
        }
        finally
        {
            VisualTreeHelper.SetRootDpi(window, originalDpi);
            window.Width = width; window.Height = height; Settle(window);
        }
        Console.WriteLine($"{window.Title} passed default and minimum window sizes at 100%, 125%, 150%, and 200% WPF scaling.");
    }

    private static void Settle(Window window)
    {
        window.UpdateLayout();
        var frame = new DispatcherFrame();
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
        window.UpdateLayout();
    }

    private static void CheckLine(TextBox box, int index)
    {
        var host = (ScrollViewer)box.Template.FindName("PART_ContentHost", box);
        var content = (ScrollContentPresenter)host.Template.FindName("PART_ScrollContentPresenter", host);
        var viewport = content.TransformToAncestor(box).TransformBounds(new Rect(content.RenderSize));
        var line = box.GetRectFromCharacterIndex(index);
        Require(!line.IsEmpty && line.Height > 0 && line.Top >= viewport.Top - 1 && line.Bottom <= viewport.Bottom + 1,
            $"{box.Name} clips a text line. Line {line}, visible area {viewport}.");
    }

    internal static async Task FileDialogs(MainWindow window, SettingsStore store)
    {
        string path = Path.Combine(Path.GetDirectoryName(store.FilePath)!, "ui-export.json");
        byte[] original = File.ReadAllBytes(store.FilePath);
        PrepareDialog(window.ExportDialog, path);
        PrepareDialog(window.ImportDialog, path);
        var save = AcceptFile(window, "Export bindings");
        Click(Control<Button>(window, "ExportButton"));
        await save;
        Require(File.Exists(path) && File.ReadAllBytes(path).SequenceEqual(original), "Export must write the complete library to the chosen file.");
        var exported = SettingsStore.Read(path);
        var custom = exported.Bindings.Single(b => b.Name == "Desktop check");
        SettingsStore.Write(path, exported.Upsert(custom with { Name = "Imported from the dialog" }));
        var open = AcceptFile(window, "Import bindings");
        var confirm = AnswerConfirmation(window, true, null);
        Click(Control<Button>(window, "ImportButton"));
        await Task.WhenAll(open, confirm);
        Require(SettingsStore.Read(store.FilePath).Bindings.Any(b => b.Name == "Imported from the dialog"), "Import and export through the Windows file dialogs");
        Console.WriteLine("Verified native file pickers and replacement confirmation using a temporary file.");
    }

    internal static async Task EditExisting(Window owner)
    {
        var grid = Control<DataGrid>(owner, "BindingsGrid");
        grid.SelectedItem = grid.Items.Cast<SymbolBinding>().Single(b => b.Id == "upper.alpha");
        var edit = owner.Dispatcher.InvokeAsync(() =>
        {
            var dialog = owner.OwnedWindows.OfType<BindingEditor>().Single();
            try
            {
                Settle(dialog);
                var picker = Control<ListBox>(dialog, "Picker");
                Require(Control<RadioButton>(dialog, "Upper").IsChecked == true && (picker.SelectedItem as SymbolBinding)?.Output == "Α", "Edit opens on the current symbol");
                DesktopChecks.Snapshot(dialog, "edit-binding");
                Control<TextBox>(dialog, "NameBox").Text = "Desktop check";
                Click(Control<Button>(dialog, "SaveButton"));
            }
            finally { if (dialog.IsVisible) dialog.Close(); }
        }, DispatcherPriority.Background);
        Click(Control<Button>(owner, "EditButton"));
        await edit;
    }

    private static void PrepareDialog(Microsoft.Win32.FileDialog dialog, string path)
    {
        dialog.ClientGuid = new Guid("06504199-3448-44CF-AF85-D7B16BBAA22A");
        dialog.AddToRecent = false;
        dialog.InitialDirectory = dialog.DefaultDirectory = Path.GetDirectoryName(path)!;
        dialog.FileName = path;
        dialog.FileOk += (_, e) => e.Cancel = !string.Equals(Path.GetFullPath(dialog.FileName), path, StringComparison.OrdinalIgnoreCase);
    }

    private static Task AcceptFile(Window owner, string title)
    {
        nint ownerHandle = new WindowInteropHelper(owner).Handle;
        return Task.Run(async () =>
        {
            nint dialog = 0;
            await DesktopChecks.Until(() =>
            {
                dialog = FindWindow("#32770", title);
                if (dialog == 0 || GetWindow(dialog, 4) != ownerHandle) return false;
                GetWindowThreadProcessId(dialog, out uint processId);
                return processId == Environment.ProcessId;
            }, $"Waiting for {title}", seconds: 8);
            try
            {
                nint button = GetDlgItem(dialog, 1);
                Require(button != 0, "The native file dialog needs an OK button");
                await DesktopChecks.Until(() => IsWindowVisible(dialog), "Waiting for the native file dialog to open");
                await Task.Delay(200);
                PostMessage(button, 0x00F5, 0, 0);
                await DesktopChecks.Until(() => !IsWindowVisible(dialog), $"Windows did not finish {title}", seconds: 6);
            }
            catch
            {
                nint prompt = FindWindow("#32770", title);
                if (prompt != 0 && GetWindow(prompt, 4) == dialog)
                {
                    nint no = GetDlgItem(prompt, 7);
                    if (no != 0) PostMessage(no, 0x00F5, 0, 0);
                    else PostMessage(prompt, 0x10, 0, 0);
                    await Task.Delay(150);
                }
                PostMessage(dialog, 0x10, 0, 0);
                throw;
            }
        });
    }


    private static async Task AnswerConfirmation(Window owner, bool accept, string? snapshot)
    {
        await Dispatcher.Yield(DispatcherPriority.Background);
        ConfirmDialog? dialog = null;
        await DesktopChecks.Until(() => (dialog = owner.OwnedWindows.OfType<ConfirmDialog>().FirstOrDefault(w => w.IsVisible)) is not null,
            "Waiting for KeyGlyph confirmation", seconds: 8);
        try
        {
            dialog!.UpdateLayout();
            if (snapshot is not null) DesktopChecks.Snapshot(dialog, snapshot);
            Click(Control<Button>(dialog, accept ? "AcceptAction" : "CancelAction"));
        }
        finally { if (dialog!.IsVisible) dialog.Close(); }
    }

    private static void Separated(Window window, params string[] names)
    {
        double end = 0;
        foreach (string name in names)
        {
            var item = Control<FrameworkElement>(window, name);
            Require(Left(item, window) >= end - 1 && Right(item, window) <= window.ActualWidth + 1, $"{name} overlaps another control or the window edge.");
            end = Right(item, window);
        }
    }

    private static double Left(FrameworkElement item, Window owner) => item.TranslatePoint(new Point(), owner).X;
    private static double Right(FrameworkElement item, Window owner) => item.TranslatePoint(new Point(item.ActualWidth, 0), owner).X;
    private static T Control<T>(FrameworkElement root, string name) where T : FrameworkElement => (T)root.FindName(name);
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    private static T Child<T>(DependencyObject parent) where T : DependencyObject => Children<T>(parent).First();
    private static System.Collections.Generic.IEnumerable<T> Children<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var nested in Children<T>(child)) yield return nested;
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindow(string className, string title);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, uint command);
    [DllImport("user32.dll")] private static extern nint GetDlgItem(nint hwnd, int id);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);
    [DllImport("user32.dll")] private static extern bool PostMessage(nint hwnd, uint msg, nint wParam, nint lParam);
}
