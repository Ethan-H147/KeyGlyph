using System;
using System.Windows;
using System.Windows.Interop;
using KeyGlyph.Input;
using Microsoft.Win32;

namespace KeyGlyph.Views;

internal sealed class WindowsTheme(App app) : IDisposable
{
    private ResourceDictionary? _palette;
    internal bool Light { get; private set; }
    internal event Action? Changed;

    internal void Start()
    {
        SystemEvents.UserPreferenceChanged += PreferenceChanged;
        Refresh();
    }

    private void PreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (!app.Dispatcher.HasShutdownStarted) app.Dispatcher.BeginInvoke(new Action(Refresh));
    }

    private void Refresh()
    {
        var value = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
        Apply(value is not int setting || setting != 0);
    }

    internal void Apply(bool light)
    {
        if (_palette is null || Light != light)
        {
            Light = light;
            var name = light ? "Light" : "Dark";
            var next = new ResourceDictionary { Source = new Uri($"/KeyGlyph;component/Views/{name}.xaml", UriKind.Relative) };
            var resources = app.Resources.MergedDictionaries;
            if (_palette is null) resources.Add(next);
            else resources[resources.IndexOf(_palette)] = next;
            _palette = next;
        }
        foreach (Window window in app.Windows) UpdateCaption(window);
        Changed?.Invoke();
    }

    internal void UpdateCaption(Window window)
    {
        nint handle = new WindowInteropHelper(window).Handle;
        if (handle == 0) return;
        int dark = Light || SystemParameters.HighContrast ? 0 : 1;
        NativeMethods.DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
    }

    public void Dispose() => SystemEvents.UserPreferenceChanged -= PreferenceChanged;
}
