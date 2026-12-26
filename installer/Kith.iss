#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

#define AppName "Kith"
#define AppPublisher "Manarshi Kumar Roy"
#define AppExeName "Kith.exe"

[Setup]
AppId={{A8D9B6C4-4F7A-4B3D-9B62-2C8A9B5D1E71}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={autopf}\Kith
DefaultGroupName=Kith
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
SetupIconFile=..\Assets\kith.ico
UninstallDisplayIcon={app}\{#AppExeName}
OutputDir=..\artifacts
OutputBaseFilename=Kith-v{#AppVersion}-win-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
LicenseFile=Kith-EULA.txt
CloseApplications=yes
RestartApplications=no
UsePreviousAppDir=yes
Uninstallable=yes

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "..\artifacts\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Kith"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"
Name: "{autodesktop}\Kith"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "Launch Kith"; Flags: postinstall nowait skipifsilent
