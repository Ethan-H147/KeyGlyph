using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using KeyGlyph.Views;
using static KeyGlyph.Checks.DesktopChecks;
using static KeyGlyph.Input.NativeMethods;

namespace KeyGlyph.Checks;

// Optional checks launch isolated profiles with a local page or a scratch text file.
internal static class EditorChecks
{
    public static async Task Run(bool chrome, bool code, bool quickOnly = false)
    {
        var folder = Directory.CreateTempSubdirectory("KeyGlyph-editors-");
        try
        {
            if (chrome) await CheckChrome(folder.FullName, quickOnly);
            if (code) await CheckCode(folder.FullName);
        }
        finally
        {
            string temp = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
            if (string.Equals(folder.Parent?.FullName, temp, StringComparison.OrdinalIgnoreCase)
                && folder.Name.StartsWith("KeyGlyph-editors-", StringComparison.Ordinal))
            {
                // Browser subprocesses can briefly retain handles after the last window closes.
                for (int attempt = 0; ; attempt++)
                {
                    try { folder.Delete(recursive: true); break; }
                    catch (IOException) when (attempt < 10) { await Task.Delay(200); }
                }
            }
        }
    }

    private static async Task CheckChrome(string folder, bool quickOnly)
    {
        string exe = Locate(@"Google\Chrome\Application\chrome.exe", Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData);
        string html = Path.Combine(folder, "input.html");
        File.WriteAllText(html, """
            <!doctype html><meta charset="utf-8"><title>KeyGlyph typing check</title>
            <label>KeyGlyph test output <textarea aria-label="KeyGlyph test output" autofocus></textarea></label>
            <div id="message" role="textbox" aria-label="Message" contenteditable="true"></div>
            <script>
              const message = document.getElementById('message');
              message.oninput = () => { document.title = 'Message [' + message.textContent.replaceAll('\u00a0', ' ') + ']'; };
            </script>
            """);
        using var process = Start(exe, "--user-data-dir=" + Path.Combine(folder, "chrome"), "--no-first-run",
            "--no-default-browser-check", "--disable-background-networking", "--disable-sync", "--disable-extensions",
            "--force-renderer-accessibility", "--app=" + new Uri(html).AbsoluteUri);
        try
        {
            nint window = await Ready(process, "KeyGlyph typing check");
            var root = AutomationElement.FromHandle(window);
            var query = new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
                new PropertyCondition(AutomationElement.NameProperty, "KeyGlyph test output"));
            AutomationElement? field = null;
            await Until(() => (field = root.FindFirst(TreeScope.Descendants, query)) is not null, "Waiting for the Chrome text field");
            field!.SetFocus();
            var value = (ValuePattern)field.GetCurrentPattern(ValuePattern.Pattern);
            if (quickOnly)
            {
                var settings = ((App)System.Windows.Application.Current).Settings;
                TypeWordInto(window, "use this phrase");
                await Until(() => value.Current.Value == "use this phrase", "Type the sample phrase in Chrome");
                SendTo(window, (LeftCtrl, true), ('A', true), ('A', false), (LeftCtrl, false));
                var editor = await OpenQuick<ReplacementEditor>(window, settings.SaveSelectionShortcut!.Value);
                Program.Require(((TextBox)editor.FindName("OutputBox")).Text == "use this phrase", "Capture highlighted text from Chrome");
                editor.Close();
                await Until(() => GetForegroundWindow() == window, "Return to the browser");
                var beforeMenu = KeyGlyph.Input.InputTarget.Current();
                var menu = await OpenQuick<InsertMenu>(window, settings.InsertMenuShortcut!.Value);
                var handle = new WindowInteropHelper(menu).Handle;
                TypeWordInto(handle, "integral");
                await Until(() => ((TextBox)menu.FindName("Query")).Text.Equals("integral", StringComparison.OrdinalIgnoreCase)
                    && ((ListBox)menu.FindName("Results")).SelectedIndex == 0, "Find the integral symbol");
                SendTo(handle, (0x0D, true), (0x0D, false));
                await Until(() => value.Current.Value == "∫", "Insert over the original browser selection",
                    () => $"{value.Current.Value}, picked {menu.Output}, same target {beforeMenu == KeyGlyph.Input.InputTarget.Current()}, field focused {field.Current.HasKeyboardFocus}");
                Console.WriteLine("Passed Chrome selection capture and insertion.");
                return;
            }
            SendTo(window, (0x20, true), (0x20, false));
            await Until(() => value.Current.Value == " ", "Chrome ordinary typing before remapping", () => value.Current.Value);
            TypeSample(window);
            await Until(() => value.Current.Value == " αΑλ😀 ", "Chrome text field", () => value.Current.Value);
            SendTo(window, (0x09, true), (0x09, false));
            var message = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Message"));
            await Until(() => message?.Current.HasKeyboardFocus == true, "Focus the editable browser message");
            TypeWordInto(window, "ex\bm1");
            await Until(() => Title(process).Contains("Message [me@example.test]"), "Corrected instant replacement in a browser message", () => Title(process));
            TypeWordInto(window, " six\bg sig ");
            await Until(() => Title(process).Contains("Message [me@example.test Ω Ω ]"), "Consecutive after-Space replacements in a browser message", () => Title(process));
            Console.WriteLine("Passed Chrome text-field check.");
        }
        finally { await Close(process); }
    }

    private static async Task CheckCode(string folder)
    {
        string exe = Locate(@"Microsoft VS Code\Code.exe", Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
            Environment.SpecialFolder.LocalApplicationData, localPrefix: "Programs");
        string profile = Path.Combine(folder, "code");
        Directory.CreateDirectory(Path.Combine(profile, "User"));
        File.WriteAllText(Path.Combine(profile, "User", "settings.json"), """
            {"workbench.startupEditor":"none","workbench.tips.enabled":false,"telemetry.telemetryLevel":"off","update.mode":"none","files.trimTrailingWhitespace":false}
            """);
        string file = Path.Combine(folder, "keyglyph-typing-check.txt");
        File.WriteAllText(file, "");
        using var process = Start(exe, "--user-data-dir=" + profile, "--extensions-dir=" + Path.Combine(folder, "extensions"),
            "--disable-extensions", "--skip-welcome", "--skip-release-notes", "--new-window", file);
        try
        {
            nint window = await Ready(process, Path.GetFileName(file), 65);
            SendTo(window, (LeftCtrl, true), ('1', true), ('1', false), (LeftCtrl, false));
            await Task.Delay(250);
            TypeSample(window);
            await Until(() => Title(process).Contains('●'), "VS Code did not mark the scratch file as edited", () => Title(process));
            SendTo(window, (LeftCtrl, true), ('S', true), ('S', false), (LeftCtrl, false));
            await Until(() => File.ReadAllText(file) == "αΑλ😀 ", "VS Code saved text", () => File.ReadAllText(file));
            Console.WriteLine("Passed VS Code editor and saved-file check.");
        }
        finally { await Close(process); }
    }

    private static void TypeSample(nint window)
    {
        SendTo(window, (LeftCtrl, true), (LeftAlt, true), ('A', true), ('A', false), (LeftAlt, false), (LeftCtrl, false));
        SendTo(window, (LeftCtrl, true), (LeftAlt, true), (RightShift, true), ('A', true), ('A', false), (RightShift, false), (LeftAlt, false), (LeftCtrl, false));
        SendTo(window, (RightAlt, true), (0x77, true), (0x77, false), (RightAlt, false));
        SendTo(window, (0x20, true), (0x20, false));
    }

    private static string Locate(string relative, Environment.SpecialFolder first, Environment.SpecialFolder second, Environment.SpecialFolder third, string localPrefix = "") =>
        new[] { first, second, third }.Select(place => Path.Combine(Environment.GetFolderPath(place),
            place == Environment.SpecialFolder.LocalApplicationData ? localPrefix : "", relative))
            .FirstOrDefault(File.Exists) ?? throw new FileNotFoundException($"The optional editor check needs {relative}.");

    private static Process Start(string executable, params string[] args)
    {
        var info = new ProcessStartInfo(executable) { UseShellExecute = false };
        foreach (string arg in args) info.ArgumentList.Add(arg);
        return Process.Start(info)!;
    }

    private static string Title(Process process) { process.Refresh(); return process.MainWindowTitle; }
    private static async Task<nint> Ready(Process process, string title, int seconds = 20)
    {
        await Until(() => Title(process).Contains(title, StringComparison.Ordinal), "Waiting for the isolated editor window", () => Title(process), seconds);
        nint window = process.MainWindowHandle;
        await Focus(window);
        return window;
    }

    private static async Task Close(Process process)
    {
        if (process.HasExited) return;
        process.CloseMainWindow();
        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(4)); }
        catch (TimeoutException) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); }
    }
}
