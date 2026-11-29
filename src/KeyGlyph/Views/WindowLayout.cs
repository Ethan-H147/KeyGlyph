using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using KeyGlyph.Input;
using Forms = System.Windows.Forms;

namespace KeyGlyph.Views;

internal static class WindowLayout
{
    internal static void Prepare(Window window)
    {
        ((App)Application.Current).Theme.UpdateCaption(window);
        var anchor = window.Owner ?? window;
        var screen = Forms.Screen.FromHandle(new WindowInteropHelper(anchor).Handle);
        var dpi = VisualTreeHelper.GetDpi(anchor);
        double availableWidth = screen.WorkingArea.Width / dpi.DpiScaleX;
        double availableHeight = screen.WorkingArea.Height / dpi.DpiScaleY;
        window.MinWidth = Math.Min(window.MinWidth, availableWidth);
        window.MinHeight = Math.Min(window.MinHeight, availableHeight);
        window.Width = Math.Min(window.Width, availableWidth);
        window.Height = Math.Min(window.Height, availableHeight);
    }
}
