using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KeyGlyph.Input;
using KeyGlyph.Models;
using KeyGlyph.Storage;
using KeyGlyph.Views;
using Forms = System.Windows.Forms;
using static KeyGlyph.Input.NativeMethods;
using static KeyGlyph.Checks.Program;

namespace KeyGlyph.Checks;

// Opt-in desktop check. Only the two foreground windows created by this check receive keys.
internal static class DesktopChecks
{
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SendMessageTimeout(nint hwnd, uint msg, nuint wParam, StringBuilder text, uint flags, uint timeout, out nuint result);

    public static int Receive()
    {
        using var form = new Forms.Form { Text = "KeyGlyph input check", Width = 450, Height = 130, StartPosition = Forms.FormStartPosition.CenterScreen };
        using var box = new Forms.TextBox { Dock = Forms.DockStyle.Fill, Multiline = true };
        box.KeyDown += (_, e) => { if (e.KeyCode is Forms.Keys.A or Forms.Keys.F8) { box.AppendText("[down]"); e.SuppressKeyPress = false; e.Handled = true; } };
        box.KeyUp += (_, e) => { if (e.KeyCode is Forms.Keys.A or Forms.Keys.F8) box.AppendText("[up]"); };
        form.Controls.Add(box);
        form.Shown += (_, _) =>
        {
            form.Activate();
            box.Focus();
            Console.WriteLine($"{form.Handle.ToInt64()} {box.Handle.ToInt64()}");
            Console.Out.Flush();
        };
        Forms.Application.Run(form);
        return 0;
    }

    public static void Run(bool chrome, bool code, bool auditUi, bool checkDrag)
    {
        var directory = Directory.CreateTempSubdirectory("KeyGlyph-desktop-");
        try
        {
            var app = new CheckApp(new SettingsStore(Path.Combine(directory.FullName, "bindings.json")), chrome, code, auditUi, checkDrag) { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/KeyGlyph;component/Views/Theme.xaml", UriKind.Relative) });
            app.Run();
            if (app.Error is not null) throw new InvalidOperationException("Desktop check failed.", app.Error);
            Console.WriteLine(auditUi ? (checkDrag ? "Passed the desktop UI audit." : "Passed settings UI checks.") : "Passed settings, key recorder, tray lifetime, and cross-process Unicode typing checks.");
        }
        finally { foreach (var file in directory.GetFiles()) file.Delete(); directory.Delete(); }
    }

    private sealed class CheckApp(SettingsStore store, bool chrome, bool code, bool auditUi, bool checkDrag) : App
    {
        public Exception? Error { get; private set; }

        protected override async void OnStartup(StartupEventArgs e)
        {
            try
            {
                OpenLibrary(store);
                using var tray = new TrayHost(this);
                OpenSettings();
                var window = (KeyGlyph.Views.MainWindow)MainWindow;
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Snapshot(window, "bindings");
                if (auditUi)
                {
                    Require(Find<Border>(window, "FirstTry").IsVisible, "First launch offers a shortcut to try");
                    Find<TextBox>(window, "FirstTryBox").Text = Settings.Bindings.First(b => b.Enabled).Output;
                    Require(!Find<Border>(window, "FirstTry").IsVisible, "Trying the example completes setup");
                    Find<RadioButton>(window, "KeyboardNav").IsChecked = true;
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    Snapshot(window, "keyboard-overview");
                    Find<RadioButton>(window, "BindingsNav").IsChecked = true;
                    if (checkDrag) await LayoutChecks.DragRows(window, this, store);
                    LayoutChecks.Library(window, this, tray, store);
                    await CheckReplacementPage(window);
                }
                else LayoutChecks.SearchField(window);
                var grid = Find<DataGrid>(window, "BindingsGrid");
                Require(grid.Items.Count == 64, "Settings table");
                var search = Find<TextBox>(window, "SearchBox");
                search.Text = "ctrl alt shift a";
                Require(grid.Items.Count == 1, "Search shortcuts with spaces");
                search.Text = "";
                window.Close();
                Require(!window.IsVisible, "Close hides settings");
                OpenSettings();
                Require(window.IsVisible, "Tray can reopen the same settings window");
                Find<RadioButton>(window, "PacksNav").IsChecked = true;
                Require(Find<ItemsControl>(window, "PackList").Items.Count == 3, "Preset packs page");
                Snapshot(window, "packs");
                Find<RadioButton>(window, "BindingsNav").IsChecked = true;
                var driveEditor = Dispatcher.InvokeAsync(() => ExerciseEditor(window), DispatcherPriority.Background).Task.Unwrap();
                Click(Find<Button>(window, "AddButton"));
                await driveEditor;
                if (auditUi)
                {
                    await LayoutChecks.EditExisting(window);
                    await LayoutChecks.FileDialogs(window, store);
                    return;
                }
                Require(Settings.Bindings.Any(b => b.Name == "Desktop check" && b.Output == "λ😀"), "Saved recorder and Unicode output");
                Require(TryChange(s => Presets.All[2].Apply(s, PackAction.Enable), out var error), error);
                await CheckOtherProcess();
                if (chrome || code) await EditorChecks.Run(chrome, code);
                Require(SettingsStore.Read(store.FilePath).Bindings.Count == 65, "Edited library persisted");
            }
            catch (Exception ex) { Error = ex; }
            finally { ExitApp(); }
        }

        private async Task CheckReplacementPage(Window window)
        {
            Find<RadioButton>(window, "ReplacementsNav").IsChecked = true;
            var page = Find<ReplacementsPage>(window, "ReplacementLibrary");
            window.UpdateLayout();
            Snapshot(window, "replacements-first-run");
            var drive = Dispatcher.InvokeAsync(() =>
            {
                var dialog = window.OwnedWindows.OfType<ReplacementEditor>().Single();
                try
                {
                    Require(Find<TextBox>(dialog, "TriggerBox").Text == "personalemail1", "Email setup fills the trigger");
                    Find<TextBox>(dialog, "OutputBox").Text = "name@example.test";
                    Click(Find<Button>(dialog, "SaveRule"));
                }
                finally { if (dialog.IsVisible) dialog.Close(); }
            }, DispatcherPriority.ApplicationIdle);
            Click(Find<Button>(page, "EmailStart"));
            await drive.Task;
            Require(SettingsStore.Read(store.FilePath).Replacements.Single().Output == "name@example.test", "Email setup saved");
            var search = Find<TextBox>(page, "Search");
            search.Text = "none";
            Require(Find<DataGrid>(page, "Rules").Items.Count == 0, "Search replacements");
            search.Clear();
            Click(Find<Button>(page, "TryButton"));
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            window.UpdateLayout();
            Snapshot(window, "replacements-library");
            bool light = Theme.Light;
            Theme.Apply(!light);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Snapshot(window, "replacements-other-theme");
            Theme.Apply(light);
            var test = Find<TextBox>(page, "TestBox");
            test.Text = "personalemail";
            test.CaretIndex = test.Text.Length;
            var composition = new System.Windows.Input.TextComposition(System.Windows.Input.InputManager.Current, test, "1");
            test.RaiseEvent(new System.Windows.Input.TextCompositionEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, composition)
                { RoutedEvent = System.Windows.Input.TextCompositionManager.PreviewTextInputEvent });
            Require(test.Text == "name@example.test" && test.CaretIndex == test.Text.Length, "Try typing expands at the caret");
            var original = Settings.Replacements.ToArray();
            Find<DataGrid>(page, "Rules").SelectedIndex = 0;
            var remove = Dispatcher.InvokeAsync(() =>
            {
                var dialog = window.OwnedWindows.OfType<ReplacementEditor>().Single();
                var confirm = LayoutChecks.AnswerConfirmation(dialog, true, null);
                Click(Find<Button>(dialog, "DeleteRule"));
                confirm.GetAwaiter().GetResult();
            }, DispatcherPriority.ApplicationIdle);
            Click(Find<Button>(page, "EditRule"));
            await remove.Task;
            Require(Settings.Replacements.Count == 0, "Replacement deleted");
            Click(Find<Button>(window, "UndoDeleteButton"));
            Require(SettingsStore.Read(store.FilePath).Replacements.SequenceEqual(original), "Undo restores saved replacement");
            var prefs = Dispatcher.InvokeAsync(() =>
            {
                var dialog = window.OwnedWindows.OfType<PreferencesWindow>().Single();
                try
                {
                    Find<TextBox>(dialog, "Exclusions").Text = "game.exe";
                    Click(Find<Button>(dialog, "SavePreferences"));
                }
                finally { if (dialog.IsVisible) dialog.Close(); }
            }, DispatcherPriority.ApplicationIdle);
            Click(Find<Button>(window, "PreferencesButton"));
            await prefs.Task;
            Require(SettingsStore.Read(store.FilePath).ReplacementExcludedApps.Contains("game.exe"), "Preferences save exclusions");
            Require(TryChange(s => s with { Replacements = [] }, out var error), error);
            Find<RadioButton>(window, "BindingsNav").IsChecked = true;
        }

        private async Task ExerciseEditor(Window owner)
        {
            var editor = owner.OwnedWindows.OfType<BindingEditor>().Single();
            try
            {
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Snapshot(editor, "editor");
                if (auditUi) { LayoutChecks.Editor(editor); return; }
                var handle = new WindowInteropHelper(editor).Handle;
                await Focus(handle);
                Click(Find<Button>(editor, "RecordButton"));
                SendTo(handle, (RightAlt, true), (0x77, true), (0x77, false), (RightAlt, false));
                await Until(() => Find<TextBlock>(editor, "RecordedText").Text == "Right Alt + F8", "Recorder did not capture Right Alt + F8");
                Find<TextBox>(editor, "OutputBox").Text = "λ😀";
                Find<TextBox>(editor, "NameBox").Text = "Desktop check";
                Click(Find<Button>(editor, "SaveButton"));
            }
            finally { if (editor.IsVisible) editor.Close(); }
        }

        private async Task CheckOtherProcess()
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
            if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                start.ArgumentList.Add(typeof(DesktopChecks).Assembly.Location);
            start.ArgumentList.Add("--receiver");
            using var receiver = Process.Start(start)!;
            try
            {
                var handles = (await receiver.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(8)))!.Split(' ');
                nint window = (nint)long.Parse(handles[0]), edit = (nint)long.Parse(handles[1]);
                await Focus(window);
                Require(new[] { LeftCtrl, RightCtrl, LeftAlt, RightAlt, LeftShift, RightShift, LeftWin, RightWin, Caps }.All(vk => GetAsyncKeyState(vk) >= 0), "Release held modifiers before running the desktop check.");
                uint clipboardBefore = GetClipboardSequenceNumber();
                SendTo(window, (LeftCtrl, true), (LeftAlt, true), ('A', true));
                try
                {
                    await Until(() => ReadText(edit) == "α", "Lowercase alpha or suppression failed", () => ReadText(edit));
                    await Until(() => GetAsyncKeyState(LeftCtrl) < 0 && GetAsyncKeyState(LeftAlt) < 0, "Held modifiers were not restored");
                    SendTo(window, ('A', true)); // hardware auto-repeat
                }
                finally { Release(('A', false), (LeftAlt, false), (LeftCtrl, false)); }
                SendTo(window, (LeftCtrl, true), (LeftAlt, true), (RightShift, true), ('A', true), ('A', false), (RightShift, false), (LeftAlt, false), (LeftCtrl, false));
                await Until(() => ReadText(edit) == "αΑ", "Fast uppercase chord", () => ReadText(edit));
                SendTo(window, (RightAlt, true), (0x77, true), (0x77, false), (RightAlt, false));
                await Until(() => ReadText(edit) == "αΑλ😀", "Supplementary Unicode text", () => ReadText(edit));
                SendTo(window, (Caps, true), ('I', true), ('I', false), (Caps, false));
                await Until(() => ReadText(edit) == "αΑλ😀∞", "Caps Lock math binding", () => ReadText(edit));
                SendTo(window, (LeftCtrl, true), (LeftAlt, true), (0x7B, true), (0x7B, false), (LeftAlt, false), (LeftCtrl, false));
                await Until(() => Settings.Paused, "Global pause shortcut");
                SendTo(window, (RightAlt, true), (0x77, true), (0x77, false), (RightAlt, false));
                await Until(() => ReadText(edit).Contains("[down]") && ReadText(edit).EndsWith("[up]", StringComparison.Ordinal), "The paused temporary binding must reach the target");
                SendTo(window, (LeftCtrl, true), (LeftAlt, true), (0x7B, true), (0x7B, false), (LeftAlt, false), (LeftCtrl, false));
                await Until(() => !Settings.Paused, "Global resume shortcut");
                await Until(() => new[] { LeftCtrl, LeftAlt, RightShift, RightAlt }.All(vk => GetAsyncKeyState(vk) >= 0), "Modifiers remained down");
                Require(Settings.AlphabetToggleKey == System.Windows.Input.Key.F8, "F8 is ready without setup");
                var saved = Settings;
                Require(TryChange(s => Presets.All[1].Apply(Presets.All[0].Apply(s, PackAction.Disable), PackAction.Disable), out var packError), packError);
                SendTo(window, (0x77, true), (0x77, false));
                await Until(() => Keyboard.AlphabetActive, "Enter Greek typing");
                string prefix = ReadText(edit);
                SendTo(window, ('A', true), ('A', false), (LeftShift, true), ('A', true), ('A', false), (LeftShift, false));
                await Until(() => ReadText(edit) == prefix + "αΑ", "Greek typing in the other application", () => ReadText(edit));
                Require(TryChange(s => s.SetAlphabetOutput(TypingAlphabet.Greek, System.Windows.Input.Key.A, false, "Ω😀"), out var layoutError), layoutError);
                SendTo(window, ('A', true), ('A', false));
                await Until(() => ReadText(edit) == prefix + "αΑΩ😀", "Custom alphabet key takes effect while typing", () => ReadText(edit));
                Require(TryChange(s => s.ResetAlphabet(TypingAlphabet.Greek), out layoutError), layoutError);
                SendTo(window, ('A', true), ('A', false));
                await Until(() => ReadText(edit) == prefix + "αΑΩ😀α", "Reset alphabet takes effect while typing", () => ReadText(edit));
                Require(TryChange(s => s with { Alphabet = TypingAlphabet.Cyrillic }, out var alphabetError), alphabetError);
                SendTo(window, ('F', true), ('F', false), (LeftShift, true), ('Z', true), ('Z', false), (LeftShift, false));
                await Until(() => ReadText(edit) == prefix + "αΑΩ😀αаЯ", "Live switch to Cyrillic in the other application", () => ReadText(edit));
                SendTo(window, (0x77, true), (0x77, false));
                await Until(() => !Keyboard.AlphabetActive, "Exit Greek typing");
                SendTo(window, ('B', true), ('B', false));
                await Until(() => ReadText(edit) == prefix + "αΑΩ😀αаЯb", "Ordinary typing after the second F8");
                Require(clipboardBefore == GetClipboardSequenceNumber(), "Clipboard changed during the typing check");
                var rule = new TextReplacement("em1", "me@example.test");
                Require(TryChange(s => s with { Replacements = [rule, new("sig", "Ω", true), new(@"\uin", "∈")] }, out var snippetError), snippetError);
                void TypeWord(string word) => SendTo(window, word.SelectMany(c => new[] { ((int)char.ToUpperInvariant(c), true), ((int)char.ToUpperInvariant(c), false) }).ToArray());
                string initial = ReadText(edit);
                TypeWord(" em1");
                await Until(() => ReadText(edit) == initial + " me@example.test", "Instant replacement in another process", () => ReadText(edit));
                TypeWord(" sig ");
                await Until(() => ReadText(edit) == initial + " me@example.test Ω ", "Space replacement keeps its space");
                SendTo(window, (0xDC, true), (0xDC, false));
                TypeWord("uin");
                await Until(() => ReadText(edit).EndsWith("Ω ∈"), "Backslash expansion in another process");
                Require(TryChange(s => s with { ReplacementExcludedApps = [receiver.ProcessName + ".exe"] }, out snippetError), snippetError);
                TypeWord("em1");
                await Until(() => ReadText(edit).EndsWith("∈em1"), "Excluded process keeps literal input");
                Require(clipboardBefore == GetClipboardSequenceNumber(), "Replacement changed the clipboard");
                Require(TryChange(_ => saved, out packError), packError);
            }
            finally
            {
                if (!receiver.HasExited) receiver.CloseMainWindow();
                if (!receiver.WaitForExit(1500)) receiver.Kill();
            }
        }
    }

    private static T Find<T>(FrameworkElement root, string name) where T : FrameworkElement => (T)root.FindName(name);
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    internal static async Task Focus(nint window)
    {
        SetForegroundWindow(window);
        if (GetForegroundWindow() != window && HwndSource.FromHwnd(window)?.RootVisual is Window owned)
        {
            var cursor = Forms.Cursor.Position;
            bool topmost = owned.Topmost;
            try
            {
                owned.Topmost = true;
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                var origin = owned.PointToScreen(new Point(0, 0));
                var caption = new System.Drawing.Point((int)origin.X + 55, (int)origin.Y - 10);
                if (WindowFromPoint(caption) == window)
                {
                    Forms.Cursor.Position = caption;
                    mouse_event(2, 0, 0, 0, 0);
                    mouse_event(4, 0, 0, 0, 0);
                }
            }
            finally { owned.Topmost = topmost; Forms.Cursor.Position = cursor; }
        }
        await Until(() => GetForegroundWindow() == window, "The isolated test window could not take focus");
    }
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(System.Drawing.Point point);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, int dx, int dy, uint data, nuint extra);

    internal static void SendTo(nint expectedWindow, params (int Key, bool Down)[] edges)
    {
        Require(GetForegroundWindow() == expectedWindow, "The test window lost focus. Input stopped.");
        Send(edges);
    }

    private static void Release(params (int Key, bool Down)[] edges) => Send(edges);
    private static void Send((int Key, bool Down)[] edges)
    {
        var input = edges.Select(e => new InputEvent
        {
            Type = 1, Data = new InputUnion { Keyboard = new KeyboardInput
            {
                VirtualKey = (ushort)e.Key, Scan = (ushort)(MapVirtualKey((uint)e.Key, 0) & 0xFF),
                Flags = (e.Down ? 0 : KeyUp) | (e.Key is RightAlt or RightCtrl ? Extended : 0)
            }}
        }).ToArray();
        Require(SendInput((uint)input.Length, input, Marshal.SizeOf<InputEvent>()) == input.Length, "Test input could not be sent");
    }

    private static string ReadText(nint edit)
    {
        var text = new StringBuilder(256);
        Require(SendMessageTimeout(edit, 0x000D, 256, text, 2, 500, out _) != 0, "Test text box stopped responding");
        return text.ToString();
    }

    internal static async Task Until(Func<bool> ready, string message, Func<string>? actual = null, int seconds = 3)
    {
        var timer = Stopwatch.StartNew();
        while (!ready())
        {
            if (timer.Elapsed > TimeSpan.FromSeconds(seconds)) throw new InvalidOperationException(message + (actual is null ? "" : $" (received “{actual()}”)"));
            await Task.Delay(20);
        }
    }

    internal static void Snapshot(Window window, string name)
    {
        string? folder = Environment.GetEnvironmentVariable("KEYGLYPH_CHECK_IMAGES");
        if (string.IsNullOrWhiteSpace(folder)) return;
        window.UpdateLayout();
        var client = (FrameworkElement)VisualTreeHelper.GetChild(window, 0);
        var dpi = VisualTreeHelper.GetDpi(client);
        var image = new RenderTargetBitmap((int)Math.Ceiling(client.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(client.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        image.Render(client);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var file = File.Create(Path.Combine(folder, name + ".png"));
        encoder.Save(file);
    }
}
