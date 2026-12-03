#define MyAppName "Easy-ClipBoard"
#define MyAppVersion "1.7.0"
#define MyAppExeName "Easy-ClipBoard.exe"

[Setup]
AppId={{8D5A54D1-646E-45AF-B38E-6A2642DAA02B}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=Easy-ClipBoard
#ifdef StoreBuild
; Microsoft Store runs EXE installers as SYSTEM: install per-machine so the app
; lands in Program Files instead of the SYSTEM profile.
DefaultDirName={autopf}\Easy-ClipBoard
PrivilegesRequired=admin
#else
DefaultDirName={localappdata}\Programs\Easy-ClipBoard
PrivilegesRequired=lowest
#endif
DefaultGroupName=Easy-ClipBoard
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=release
#ifdef StoreBuild
OutputBaseFilename=Easy-ClipBoard-Setup-{#MyAppVersion}-store-win-x64
#else
OutputBaseFilename=Easy-ClipBoard-Setup-{#MyAppVersion}-win-x64
#endif
SetupIconFile=assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "dist-installer\Easy-ClipBoard.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "dist-installer\app.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "dist-installer\*.dll"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Easy-ClipBoard"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\Uninstall Easy-ClipBoard"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Easy-ClipBoard"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch Easy-ClipBoard"; Flags: nowait postinstall skipifsilent

[Code]
procedure CurStepChanged(CurStep: TSetupStep);
var
  RunValue, InstalledExe: String;
begin
  // Repair a stale portable-path Run value so a reinstall never reboots into
  // an older build. Do not create the entry when auto-start is turned off.
  if CurStep = ssPostInstall then begin
    InstalledExe := '"' + ExpandConstant('{app}\{#MyAppExeName}') + '"';
    if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Easy-ClipBoard', RunValue)
      and (Pos('Easy-ClipBoard', RunValue) > 0)
      and (CompareText(RunValue, InstalledExe) <> 0) then
      RegWriteStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Easy-ClipBoard', InstalledExe);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  RunValue: String;
  InstalledExe: String;
begin
  if CurUninstallStep = usUninstall then begin
    InstalledExe := '"' + ExpandConstant('{app}\{#MyAppExeName}') + '"';
    if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Easy-ClipBoard', RunValue)
      and (CompareText(RunValue, InstalledExe) = 0) then
      RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Easy-ClipBoard');
  end;
end;
