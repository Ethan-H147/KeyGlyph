using System;
using System.Drawing;
using System.Windows;
using Forms = System.Windows.Forms;

namespace KeyGlyph;

internal sealed class TrayHost : IDisposable
{
    private readonly App _app;
    internal Forms.ContextMenuStrip Menu { get; } = new();
    private readonly Forms.ToolStripMenuItem _pause, _startup;
    private readonly Icon _icon;
    private readonly Forms.NotifyIcon _tray;

    public TrayHost(App app)
    {
        _app = app;
        var asset = Application.GetResourceStream(new Uri("pack://application:,,,/KeyGlyph;component/Assets/KeyGlyph.ico"));
        using var stream = asset.Stream;
        using var source = new Icon(stream, Forms.SystemInformation.SmallIconSize);
        _icon = (Icon)source.Clone();
        ApplyTheme();
        app.Theme.Changed += ApplyTheme;
        Menu.Items.Add("&Open settings", null, (_, _) => app.OpenSettings());
        _pause = (Forms.ToolStripMenuItem)Menu.Items.Add("", null, (_, _) => app.TogglePause());
        _pause.ShortcutKeyDisplayString = "Ctrl+Alt+F12";
        _startup = (Forms.ToolStripMenuItem)Menu.Items.Add("Run at &startup", null, (_, _) => app.ToggleStartup());
        Menu.Items.Add(new Forms.ToolStripSeparator());
        Menu.Items.Add("E&xit", null, (_, _) => app.ExitApp());
        foreach (Forms.ToolStripItem item in Menu.Items)
            if (item is Forms.ToolStripMenuItem) item.Padding = new Forms.Padding(4, 5, 4, 5);
        _tray = new Forms.NotifyIcon { Icon = _icon, ContextMenuStrip = Menu, Visible = true };
        _tray.DoubleClick += (_, _) => app.OpenSettings();
        app.SettingsChanged += Refresh;
        Refresh();
    }

    private void Refresh()
    {
        _pause.Text = _app.Settings.Paused ? "&Resume shortcuts" : "&Pause shortcuts";
        _startup.Checked = _app.Settings.RunAtStartup;
        _tray.Text = _app.Settings.Paused ? "KeyGlyph · Shortcuts paused" : _app.Keyboard.AlphabetActive ? $"KeyGlyph · {_app.Settings.Alphabet} typing ({_app.Settings.AlphabetToggleKey} to exit)" : "KeyGlyph · Shortcuts active";
    }

    public void Notify(string message) => _tray.ShowBalloonTip(5000, "KeyGlyph", message, Forms.ToolTipIcon.Info);
    public void Dispose()
    {
        _app.SettingsChanged -= Refresh;
        _app.Theme.Changed -= ApplyTheme;
        _tray.Visible = false;
        _tray.Dispose();
        Menu.Dispose();
        _icon.Dispose();
    }

    private void ApplyTheme()
    {
        if (Forms.SystemInformation.HighContrast)
        {
            Menu.RenderMode = Forms.ToolStripRenderMode.System;
            Menu.BackColor = System.Drawing.SystemColors.Menu;
            Menu.ForeColor = System.Drawing.SystemColors.MenuText;
            return;
        }
        var colors = new MenuColors(_app.Theme.Light);
        Menu.Renderer = new Forms.ToolStripProfessionalRenderer(colors) { RoundedEdges = false };
        Menu.BackColor = colors.ToolStripDropDownBackground;
        Menu.ForeColor = _app.Theme.Light ? Color.Black : Color.White;
    }

    private sealed class MenuColors(bool light) : Forms.ProfessionalColorTable
    {
        private static Color Gray(int value) => Color.FromArgb(value, value, value);
        public override Color ToolStripDropDownBackground => Gray(light ? 255 : 36);
        public override Color ImageMarginGradientBegin => ToolStripDropDownBackground;
        public override Color ImageMarginGradientMiddle => ToolStripDropDownBackground;
        public override Color ImageMarginGradientEnd => ToolStripDropDownBackground;
        public override Color MenuBorder => Gray(light ? 135 : 100);
        public override Color SeparatorDark => MenuBorder;
        public override Color SeparatorLight => ToolStripDropDownBackground;
        public override Color MenuItemSelected => Gray(light ? 222 : 62);
        public override Color MenuItemBorder => Gray(light ? 110 : 162);
        public override Color CheckBackground => Gray(light ? 207 : 145);
        public override Color CheckSelectedBackground => CheckBackground;
    }
}
