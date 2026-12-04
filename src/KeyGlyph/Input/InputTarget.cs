using System;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using KeyGlyph.Models;
using static KeyGlyph.Input.NativeMethods;

namespace KeyGlyph.Input;

internal readonly record struct InputTarget(nint Window, nint Field, uint Process)
{
    internal static InputTarget? Current()
    {
        var window = GetForegroundWindow();
        uint thread = GetWindowThreadProcessId(window, out uint process);
        var info = new GuiInfo { Size = Marshal.SizeOf<GuiInfo>() };
        if (thread == 0 || process == Environment.ProcessId || !GetGUIThreadInfo(thread, ref info) ||
            info.Focus == 0 || (info.Flags & ~1) != 0) return null;
        return new(window, info.Focus, process);
    }

    // Read only the explicitly requested selection, before opening any KeyGlyph window.
    internal (string Text, string? Hint) ReadSelection()
    {
        const string unavailable = "This app didn’t share a selection. You can paste the text below.";
        if (Current() != this) return ("", unavailable);
        try
        {
            var focused = AutomationElement.FocusedElement;
            var element = focused;
            while (element != null && element != AutomationElement.RootElement)
            {
                if (element.Current.IsPassword) return ("", "Selected text is unavailable in a password field.");
                if (element.TryGetCurrentPattern(TextPattern.Pattern, out var pattern))
                {
                    var ranges = ((TextPattern)pattern).GetSelection();
                    if (ranges.Length > 1) return ("", "Select one continuous passage, or paste the text below.");
                    if (ranges.Length == 1)
                    {
                        string value = ranges[0].GetText(LibrarySettings.MaxOutputLength + 1);
                        if (value.Length > LibrarySettings.MaxOutputLength)
                            return ("", "The selection is too long. Use up to 1,024 characters.");
                        if (value.Length > 0 && Current() == this && focused == AutomationElement.FocusedElement)
                            return (value, null);
                    }
                    break;
                }
                if (element.Current.NativeWindowHandle == Window) break;
                element = TreeWalker.ControlViewWalker.GetParent(element);
            }
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or
            UnauthorizedAccessException or COMException or NotSupportedException) { }
        return ("", unavailable);
    }
}
