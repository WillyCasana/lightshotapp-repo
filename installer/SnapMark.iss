#define MyAppName "PointSnap"
#define MyAppVersion "1.1.0"
#define MyAppPublisher "PointSnap"
; The exe keeps its SnapMark name: the Run key, existing shortcuts and upgrade continuity depend on it.
#define MyAppExeName "SnapMark.exe"
#define MyAppSourceDir "..\publish\win-x64"

[Setup]
; Same AppId as the former LigthShotApp/SnapMark installers, so installing PointSnap upgrades it in place
; (one entry in Apps & features, previous install folder reused) instead of installing side by side.
AppId={{9B76C83A-A78C-4AE2-A4E4-20E31CF67383}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=PointSnap-Setup-{#MyAppVersion}
SetupIconFile=..\assets\SnapMark.ico
Compression=lzma
SolidCompression=yes
WizardStyle=modern
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
CloseApplications=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[InstallDelete]
; Leftovers from the LigthShotApp name
Type: files; Name: "{app}\LigthShotApp.exe"
Type: files; Name: "{autoprograms}\LigthShotApp.lnk"
Type: files; Name: "{autodesktop}\LigthShotApp.lnk"
; Shortcuts from the SnapMark name (replaced by PointSnap shortcuts below)
Type: files; Name: "{autoprograms}\SnapMark.lnk"
Type: files; Name: "{autodesktop}\SnapMark.lnk"

[Files]
Source: "{#MyAppSourceDir}\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent
