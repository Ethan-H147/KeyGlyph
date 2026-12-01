# KeyGlyph

KeyGlyph is a Windows 11 tray app that expands text abbreviations and types Unicode symbols without using the clipboard.

## Quick start

From the project folder, run with the .NET 8 SDK:

```powershell
dotnet run --project src/KeyGlyph -c Release
```

- **Text replacements.** Open **Replacements → Set up my email**, enter your address, and save. Type `personalemail1` to insert it. Each abbreviation can expand instantly or after Space.
- **Alphabet typing.** Press **F8** to enter Greek mode (`A` → α, `Shift+A` → Α). Press F8 again to exit. Choose Russian Cyrillic under **Preset packs**, or edit individual keys under **Keyboard layout**.
- **Symbol shortcuts.** In **Preset packs → Pack shortcuts**, choose the modifier for Greek or math. Pick **Custom…** to combine keys. Add or reorder individual shortcuts under **Bindings**.
- **Preferences.** Set startup behavior or exclude apps from text replacements. Pause or resume KeyGlyph with `Ctrl+Alt+F12` or the tray menu.

Closing Settings leaves KeyGlyph running. Double-click the tray icon to reopen it. Use **Bindings → Export JSON** to back up your library, including replacement text.

Run checks with `dotnet run --project tests/KeyGlyph.Checks -c Release`.
