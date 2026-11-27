#define AppName "Govee H617A SignalRGB Controller"
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#define AppPublisher "novaknight-collab"
#define AppExeName "H617AController.exe"

[Setup]
AppId={{A74D2F4A-1F0A-4B2D-9A7B-617A20261127}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={autopf}\H617AController
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
OutputDir=installer-output
OutputBaseFilename=H617AController-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=admin
UninstallDisplayIcon={app}\{#AppExeName}
SetupLogging=yes

[Files]
Source: "publish\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\Govee H617A Controller"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"
Name: "{autodesktop}\Govee H617A Controller"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Tasks]
Name: "startup"; Description: "Start the controller automatically when I sign in to Windows"; GroupDescription: "Startup options:"; Flags: checkedonce
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"

[Run]
Filename: "{app}\{#AppExeName}"; Description: "Launch Govee H617A Controller now"; Flags: postinstall nowait skipifsilent

[Registry]
Root: HKCU; Subkey: "Software\novaknight-collab\H617AController"; ValueType: string; ValueName: "InstallPath"; ValueData: "{app}"; Flags: uninsdeletekey

[Code]
procedure CreateStartupShortcut();
var
  ShortcutPath: string;
begin
  ShortcutPath := ExpandConstant('{userstartup}\Govee H617A Controller.lnk');
  CreateShellLink(ShortcutPath, 'Govee H617A Controller - automatic Bluetooth connection',
    ExpandConstant('{app}\H617AController.exe'), '', ExpandConstant('{app}'),
    ExpandConstant('{app}\H617AController.exe'), 0, SW_SHOWNORMAL);
end;

procedure DeleteStartupShortcut();
var
  ShortcutPath: string;
begin
  ShortcutPath := ExpandConstant('{userstartup}\Govee H617A Controller.lnk');
  if FileExists(ShortcutPath) then DeleteFile(ShortcutPath);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    if WizardIsTaskSelected('startup') then
      CreateStartupShortcut()
    else
      DeleteStartupShortcut();
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    DeleteStartupShortcut();
end;
