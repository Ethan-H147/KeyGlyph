# Build the Windows installer

From the repository root on Windows with the .NET 10 SDK and Inno Setup 6 installed:

```powershell
dotnet publish src/KeyGlyph -c Release -r win-x64 --self-contained true -p:RuntimeFrameworkVersion=10.0.15 -p:DebugType=None -p:DebugSymbols=false -o artifacts/publish
ISCC.exe installer/KeyGlyph.iss
```

Use an empty publish directory. The output is `artifacts/KeyGlyph-Setup-x64.exe`. For a new release, update the app and installer versions together and select the current serviced runtime patch.
