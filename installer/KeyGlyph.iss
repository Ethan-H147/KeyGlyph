#define AppVersion "0.2.0"
[Setup]
AppId={{02684ACA-E4A7-45BB-BEC3-1F6EC7450A9A}
AppName=KeyGlyph
AppVersion={#AppVersion}
VersionInfoVersion={#AppVersion}.0
AppPublisher=KeyGlyph
AppPublisherURL=https://github.com/Ethan-H147/KeyGlyph
DefaultDirName={localappdata}\Programs\KeyGlyph
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableDirPage=yes
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\KeyGlyph.exe
SetupIconFile=..\src\KeyGlyph\Assets\KeyGlyph.ico
OutputDir=..\artifacts
OutputBaseFilename=KeyGlyph-Setup-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Files]
Source: "..\artifacts\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\KeyGlyph"; Filename: "{app}\KeyGlyph.exe"

[Run]
Filename: "{app}\KeyGlyph.exe"; Description: "Open KeyGlyph"; Flags: nowait postinstall skipifsilent

[Code]
procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Command: String;
begin
  if (Step = usUninstall) and RegQueryStringValue(HKCU,
      'Software\Microsoft\Windows\CurrentVersion\Run', 'KeyGlyph', Command) then
    if CompareText(Command, '"' + ExpandConstant('{app}\KeyGlyph.exe') + '" --tray') = 0 then
      RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'KeyGlyph');
end;
