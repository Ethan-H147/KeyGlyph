using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using KeyGlyph.Input;
using KeyGlyph.Models;
using KeyGlyph.Storage;
using KeyGlyph.Views;

namespace KeyGlyph;

public partial class App : Application
{
    private SettingsStore _store = null!;
    private Mutex? _instance;
    private EventWaitHandle? _openRequest;
    private RegisteredWaitHandle? _openListener;
    private TrayHost? _tray;
    private MainWindow? _settingsWindow;
    private DateTime _lastInputNotice;
    private QuickHotkeys _quickHotkeys = null!;
    private bool _quickActionOpen;
    private int _readingSelection;
    internal string? QuickShortcutWarning => _quickHotkeys.Warning;
    internal KeyboardEngine Keyboard { get; private set; } = null!;
    internal LibrarySettings Settings { get; private set; } = null!;
    internal WindowsTheme Theme { get; private set; } = null!;
    internal bool FirstRun { get; private set; }
    internal bool Exiting { get; private set; }
    internal event Action? SettingsChanged;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bool trayOnly = e.Args.Contains("--tray", StringComparer.OrdinalIgnoreCase);
        try
        {
            _openRequest = new(false, EventResetMode.AutoReset, @"Local\KeyGlyph.OpenSettings");
            _instance = new(false, @"Local\KeyGlyph.Instance", out bool first);
            if (!first)
            {
                if (!trayOnly) _openRequest.Set();
                Shutdown();
                return;
            }
            var recoveredCopy = OpenLibrary(new(SettingsStore.DefaultPath));
            _tray = new(this);
            _openListener = ThreadPool.RegisterWaitForSingleObject(_openRequest, (_, _) =>
                Dispatcher.BeginInvoke(new Action(OpenSettings)), null, Timeout.Infinite, executeOnlyOnce: false);
            if (!trayOnly) OpenSettings();
            if (recoveredCopy is not null) Notify($"Restored presets. Your previous file is saved at {recoveredCopy}.");
            if (QuickShortcutWarning is { } warning) Notify(warning);
            try
            {
                string? command = Settings.RunAtStartup ? StartupRegistration.Command() : null;
                if (StartupRegistration.Read() != command) StartupRegistration.Write(command);
            }
            catch (Exception ex) when (IsSettingsError(ex)) { Notify($"Could not update Run at Startup. {ex.Message}"); }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"KeyGlyph could not start.\n\n{ex.GetBaseException().Message}", "KeyGlyph", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    internal string? OpenLibrary(SettingsStore store)
    {
        Theme = new(this);
        Theme.Start();
        _store = store;
        FirstRun = !File.Exists(store.FilePath);
        Settings = store.LoadOrCreate(out var recoveredCopy);
        Keyboard = new(Settings, Dispatcher);
        _quickHotkeys = new();
        _quickHotkeys.Configure(Settings);
        _quickHotkeys.Invoked += (action, target) => Dispatcher.BeginInvoke(new Action(() => OpenQuickAction(action, target)));
        Keyboard.PauseChanged += SyncPause;
        Keyboard.InputFailed += InputFailed;
        Keyboard.AlphabetModeChanged += () =>
        {
            SettingsChanged?.Invoke();
            if (_settingsWindow?.IsVisible != true) _tray?.Notify(Keyboard.AlphabetActive ? $"{Settings.Alphabet} typing on. Press {Settings.AlphabetToggleKey} to exit." : "Alphabet mode off.");
        };
        return recoveredCopy;
    }

    private async void OpenQuickAction(QuickAction action, InputTarget target)
    {
        if (Exiting || Keyboard.Paused || _quickActionOpen || target != InputTarget.Current()) return;
        _quickActionOpen = true;
        try
        {
            if (action == QuickAction.Insert)
            {
                var menu = new InsertMenu(Settings, target.Window);
                if (menu.ShowDialog() == true && menu.Output is { } output)
                {
                    // Browsers restore focus to their renderer after the owned window closes.
                    // Wait only while the source is regaining focus; never activate a different app.
                    bool inserted = false;
                    for (int attempt = 0; attempt < 40; attempt++)
                    {
                        var window = NativeMethods.GetForegroundWindow();
                        if (window != 0 && window != target.Window) break;
                        if (InputTarget.Current() == target && NativeMethods.GetAsyncKeyState(0x0D) >= 0)
                        {
                            inserted = Keyboard.Insert(target, output);
                            break;
                        }
                        await Task.Delay(15);
                    }
                    if (!inserted && !Exiting) Notify("Couldn’t insert at the original cursor. Focus the field and open the menu again.");
                }
            }
            else
            {
                (string text, string? hint) = ("", "The app didn’t provide selected text in time. You can paste it below.");
                if (Interlocked.Exchange(ref _readingSelection, 1) == 0)
                {
                    var read = Task.Run(() =>
                    {
                        try { return target.ReadSelection(); }
                        finally { Interlocked.Exchange(ref _readingSelection, 0); }
                    });
                    try { (text, hint) = await read.WaitAsync(TimeSpan.FromSeconds(3)); }
                    catch (TimeoutException) { }
                }
                if (Exiting || Keyboard.Paused || target != InputTarget.Current()) return;
                var editor = new ReplacementEditor(null, null, "", text) { Title = "Save selection as replacement" };
                new WindowInteropHelper(editor).Owner = target.Window;
                if (hint != null) editor.ShowError(hint);
                editor.ShowDialog();
            }
        }
        finally { _quickActionOpen = false; }
    }

    internal void OpenSettings()
    {
        if (Exiting) return;
        _settingsWindow ??= new MainWindow(this);
        MainWindow = _settingsWindow;
        _settingsWindow.Show();
        if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
        var dialog = _settingsWindow.OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible);
        (dialog ?? _settingsWindow).Activate();
    }

    internal bool TryChange(Func<LibrarySettings, LibrarySettings> update, out string error, bool applyPause = false)
    {
        try
        {
            var next = update(Settings).Checked();
            var map = ReferenceEquals(Settings.Bindings, next.Bindings) && Settings.Alphabet == next.Alphabet
                && ReferenceEquals(Settings.AlphabetOverrides, next.AlphabetOverrides) ? null : new BindingMap(next);
            bool startupChanged = next.RunAtStartup != Settings.RunAtStartup;
            string? previousCommand = null;
            if (startupChanged)
            {
                previousCommand = StartupRegistration.Read();
                StartupRegistration.Write(next.RunAtStartup ? StartupRegistration.Command() : null);
            }
            bool replacementsChanged = !ReferenceEquals(Settings.Replacements, next.Replacements) ||
                Settings.ReplacementsEnabled != next.ReplacementsEnabled ||
                !ReferenceEquals(Settings.ReplacementExcludedApps, next.ReplacementExcludedApps);
            bool hotkeysChanged = Settings.InsertMenuShortcut != next.InsertMenuShortcut ||
                Settings.SaveSelectionShortcut != next.SaveSelectionShortcut;
            bool updateHotkeys = hotkeysChanged || next.Paused != Settings.Paused;
            try
            {
                if (updateHotkeys && !_quickHotkeys.Configure(next) && hotkeysChanged)
                    throw new InvalidDataException(_quickHotkeys.Warning);
                if (replacementsChanged) Keyboard.SetReplacements(new(next));
                SettingsStore.Write(_store.FilePath, next);
            }
            catch
            {
                if (updateHotkeys) _quickHotkeys.Configure(Settings);
                if (replacementsChanged) Keyboard.SetReplacements(new(Settings));
                if (startupChanged) StartupRegistration.Write(previousCommand);
                throw;
            }
            if (Settings.AlphabetToggleKey != next.AlphabetToggleKey) Keyboard.SetAlphabetKey(next.AlphabetToggleKey);
            if (map is not null) Keyboard.SetBindings(map);
            if (applyPause) Keyboard.Paused = next.Paused;
            Settings = next;
        }
        catch (Exception ex) when (IsSettingsError(ex))
        {
            error = ex.Message;
            return false;
        }
        SettingsChanged?.Invoke();
        error = string.Empty;
        return true;
    }

    internal static bool IsSettingsError(Exception ex) => ex is IOException or UnauthorizedAccessException
        or InvalidDataException or NotSupportedException or System.Text.Json.JsonException or System.Security.SecurityException;

    internal void TogglePause()
    {
        if (!TryChange(s => s with { Paused = !Keyboard.Paused }, out var error, applyPause: true)) Notify(error);
    }

    private void SyncPause()
    {
        bool paused = Keyboard.Paused;
        if (Settings.Paused == paused) return;
        if (!TryChange(s => s with { Paused = paused }, out var error))
        {
            Keyboard.Paused = Settings.Paused;
            Notify(error);
        }
    }

    internal void ToggleStartup()
    {
        if (!TryChange(s => s with { RunAtStartup = !s.RunAtStartup }, out var error)) Notify(error);
    }

    private void InputFailed()
    {
        if (DateTime.UtcNow - _lastInputNotice < TimeSpan.FromSeconds(8)) return;
        _lastInputNotice = DateTime.UtcNow;
        Notify("Windows could not deliver the shortcut. Check the target app’s privilege level and Unicode input support.");
    }

    private void Notify(string message)
    {
        _settingsWindow?.ShowNotice(message, true);
        if (_settingsWindow?.IsVisible != true) _tray?.Notify(message);
    }

    internal void ExitApp() { Exiting = true; Shutdown(); }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        Exiting = true;
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Exiting = true;
        _openListener?.Unregister(null);
        _tray?.Dispose();
        _quickHotkeys?.Dispose();
        Theme?.Dispose();
        Keyboard?.Dispose();
        _openRequest?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }
}
