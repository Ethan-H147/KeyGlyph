# KeyGlyph

KeyGlyph is a Windows 11 tray app for typing Greek, Russian Cyrillic, and custom Unicode symbols in the focused app. It uses native Windows input and leaves the clipboard untouched.

## Run from source

On Windows 11 with the .NET 8 SDK, run this command from the project folder.

```powershell
dotnet run --project src/KeyGlyph -c Release
```

Closing Settings sends KeyGlyph to the tray. Double-click its tray icon to reopen Settings.

## Type and customize

- **Press F8** to enter alphabet mode and press it again for ordinary typing. In the default Greek layout, `A` types α and `Shift+A` types Α. Choose Russian Cyrillic or a different toggle key under **Preset packs → Alphabet mode**.
- **Edit the F8 layout** under **Keyboard layout**. Choose the alphabet or its **+ Shift** layer, select a key, and click **Edit key**. Restore one key in the editor or use **Restore default layout** for both layers of that alphabet.
- **Choose pack shortcuts** under **Preset packs → Pack shortcuts**. Assign Caps Lock, Right Alt, or Ctrl + Alt to Greek letters or math symbols. Choosing an occupied modifier swaps the packs. Hold the Greek modifier with `A` for α, or add Shift for Α. Tapping Caps Lock alone still toggles capitalization.
- **Reorder bindings** by dragging a row and dropping it at the insertion line. **Restore default order** puts existing presets back in factory order, followed by your custom bindings in their current relative order.
- **Pause or resume** all shortcuts with `Ctrl+Alt+F12` or the tray menu.

Settings are saved in `%AppData%\KeyGlyph\bindings.json`. Use **Import JSON** and **Export JSON** to move your library between PCs.

## Run checks

```powershell
dotnet run --project tests/KeyGlyph.Checks -c Release
```
