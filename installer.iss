#define MyAppName "Easy-ClipBoard"
#define MyAppVersion "1.8.2"
#define MyAppExeName "Easy-ClipBoard.exe"

[Setup]
AppId={{8D5A54D1-646E-45AF-B38E-6A2642DAA02B}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=Easy-ClipBoard
; Per-user only. The Microsoft Store build is a separate MSIX package; there is
; deliberately no per-machine EXE variant any more.
DefaultDirName={localappdata}\Programs\Easy-ClipBoard
PrivilegesRequired=lowest
DefaultGroupName=Easy-ClipBoard
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=release
OutputBaseFilename=Easy-ClipBoard-Setup-{#MyAppVersion}-win-x64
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

[InstallDelete]
; Overwriting an existing .lnk can fail with "IPersistFile::Save failed; code
; 0x80070005" while the shell still has the old shortcut mapped. Removing them
; first makes reinstalls deterministic (verified by installing twice in a row).
Type: files; Name: "{group}\Easy-ClipBoard.lnk"
Type: files; Name: "{group}\Uninstall Easy-ClipBoard.lnk"
Type: files; Name: "{autodesktop}\Easy-ClipBoard.lnk"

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
