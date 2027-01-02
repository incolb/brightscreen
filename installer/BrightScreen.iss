; BrightScreen Windows Installer (Inno Setup 6)
; Zero-admin per-user standalone Windows installation matching VS Code / Telegram / CareUEyes standards.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif

[Setup]
AppId={{B8E4C7A2-6F1D-4E9B-9A3C-5D2F1E8B7A01}
AppName=BrightScreen
AppVersion={#AppVersion}
VersionInfoVersion={#AppVersion}.0
AppVerName=BrightScreen {#AppVersion}
AppPublisher=BrightScreen
AppPublisherURL=https://github.com/incolb/brightscreen
AppSupportURL=https://github.com/incolb/brightscreen
AppUpdatesURL=https://github.com/incolb/brightscreen/releases
DefaultDirName={autopf}\BrightScreen
DefaultGroupName=BrightScreen
AllowNoIcons=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\release
OutputBaseFilename=BrightScreen-v{#AppVersion}-win-x64-Setup
SetupIconFile=..\src\BrightScreen\Assets\BrightScreenWarm.ico
UninstallDisplayIcon={app}\BrightScreenWarm.ico
UninstallDisplayName=BrightScreen
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=force
RestartApplications=no
ChangesAssociations=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "autostart"; Description: "Launch BrightScreen automatically when Windows starts"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\publish\BrightScreen.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\src\BrightScreen\Assets\BrightScreen.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\src\BrightScreen\Assets\BrightScreenWarm.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\src\BrightScreen\Assets\BrightScreenMono.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[InstallDelete]
; Remove legacy root Start Menu shortcut if upgrading from script-only install
Type: files; Name: "{userprograms}\BrightScreen.lnk"

[Icons]
Name: "{group}\BrightScreen"; Filename: "{app}\BrightScreen.exe"; WorkingDir: "{app}"; IconFilename: "{app}\BrightScreenWarm.ico"; AppUserModelID: "BrightScreen.DisplayControl"; Comment: "BrightScreen — Fast Display Brightness, Contrast & Color Control"
Name: "{group}\{cm:UninstallProgram,BrightScreen}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\BrightScreen"; Filename: "{app}\BrightScreen.exe"; WorkingDir: "{app}"; IconFilename: "{app}\BrightScreenWarm.ico"; AppUserModelID: "BrightScreen.DisplayControl"; Comment: "BrightScreen — Fast Display Brightness, Contrast & Color Control"; Tasks: desktopicon

[Registry]
; Clean up legacy non-Inno uninstall key so Settings -> Apps never shows duplicates
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Uninstall\BrightScreen"; Flags: deletekey

; Register native Windows App Path (allows Win+R -> BrightScreen & Shell app discovery)
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\App Paths\BrightScreen.exe"; ValueType: string; ValueName: ""; ValueData: "{app}\BrightScreen.exe"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\App Paths\BrightScreen.exe"; ValueType: string; ValueName: "Path"; ValueData: "{app}"; Flags: uninsdeletekey

; Optional Windows Startup registration
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "BrightScreen"; ValueData: """{app}\BrightScreen.exe"" --minimized"; Tasks: autostart; Flags: uninsdeletevalue

[Run]
Filename: "{app}\BrightScreen.exe"; Description: "{cm:LaunchProgram,BrightScreen}"; Flags: nowait postinstall skipifsilent
