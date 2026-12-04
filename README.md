# KeyGlyph

Type Greek, Russian Cyrillic, and Unicode symbols with keyboard shortcuts, or expand abbreviations into saved text. KeyGlyph runs in the Windows system tray.

**[Download KeyGlyph for Windows 11 (x64)](https://github.com/Ethan-H147/KeyGlyph/releases/latest/download/KeyGlyph-Setup-x64.exe)** · [Release notes](https://github.com/Ethan-H147/KeyGlyph/releases)

Run the installer and choose **Open KeyGlyph**. It installs for your Windows account and includes the .NET runtime.

![KeyGlyph keyboard layout showing the Greek alphabet, toggle key, and shortcut examples](docs/keyboard-layout.png)

## Quick start

- **Insert from your library.** Press Ctrl+Alt+Space in a text field, search for a symbol or saved replacement, and press Enter.
- **Save selected text.** Highlight a phrase and press Ctrl+Alt+Insert. Enter an abbreviation and save. Change either shortcut in **Preferences**.
- **Symbols.** Try the shortcut shown on first launch. Change pack modifiers under **Preset packs** or edit individual shortcuts under **Bindings**.
- **Alphabets.** Open **Keyboard layout**, choose Greek or Cyrillic, and press the **Toggle key** (F8 by default) to switch between alphabet mode and ordinary typing.
- **Text replacements.** Open **Replacements → Set up my email** or add your own abbreviation. Choose instant expansion or expansion after Space.
- **Pause.** Use the tray menu or press Ctrl+Alt+F12. Double-click the tray icon to reopen Settings.

Matching happens locally on your PC. **Preferences → Library backup** exports your bindings, layouts, preferences, and saved replacement text, including any personal addresses or signatures.

## Development

On Windows with the .NET 10 SDK, run `dotnet run --project src/KeyGlyph`. Run checks with `dotnet run --project tests/KeyGlyph.Checks -c Release`. The [installer recipe](installer/README.md) builds the Windows download.
