#define AppName "Govee H617A SignalRGB Controller"
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#define AppPublisher "novaknight-collab"
#define AppExeName "H617AController.exe"

[Setup]
AppId={{A74D2F4A-1F0A-4B2D-9A7B-617A20261127}}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={autopf}\H617AController
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
OutputDir=..\installer-output
OutputBaseFilename=H617AController-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=admin
UninstallDisplayIcon={app}\{#AppExeName}
SetupLogging=yes

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion
Source: "..\H617A.js"; DestDir: "{userdocs}\WhirlwindFX\Plugins"; Flags: ignoreversion
Source: "..\H617A.qml"; DestDir: "{userdocs}\WhirlwindFX\Plugins"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Govee H617A Controller"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"
Name: "{autodesktop}\Govee H617A Controller"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon
Name: "{userstartup}\Govee H617A Controller"; Filename: "{app}\{#AppExeName}"; Parameters: "--background"; WorkingDir: "{app}"; Tasks: startup

[Tasks]
Name: "startup"; Description: "Start the controller automatically when I sign in to Windows"; GroupDescription: "Startup options:"; Flags: checkedonce
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"

[Run]
Filename: "{app}\{#AppExeName}"; Description: "Launch Govee H617A Controller now"; Flags: postinstall nowait skipifsilent
