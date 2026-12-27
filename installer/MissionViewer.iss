; Inno Setup 6 script for DCS Mission Viewer. Built by tools\package.ps1 (build.cmd setup / GitHub Actions).
; Per-user install without admin rights. Registers the app for .miz files; which app opens them on double-click
; is chosen by the user in Windows (Windows protects that choice, an installer cannot set it).

#ifndef MyAppVersion
  #define MyAppVersion "0.0.0"
#endif
#ifndef StageDir
  #define StageDir "..\dist\stage\MissionViewer"
#endif
#define MyAppName "DCS Mission Viewer"
#define MyAppExe "MissionViewer.exe"
#define MyAppUrl "https://github.com/blitzkneisser/dcs-mission-viewer"
#define ProgId "DCSMissionViewer.miz"

[Setup]
AppId={{CA5FEA81-766A-4FB8-AED8-19815776BF7D}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher=blitzkneisser
AppCopyright=Copyright (c) 2026 blitzkneisser, MIT License
AppPublisherURL={#MyAppUrl}
AppSupportURL={#MyAppUrl}/issues
AppUpdatesURL={#MyAppUrl}/releases
VersionInfoVersion={#MyAppVersion}
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\DCSMissionViewer
DisableDirPage=auto
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\{#MyAppExe}
UninstallDisplayName={#MyAppName}
SetupIconFile=..\app.ico
OutputDir=..\dist
OutputBaseFilename=MissionViewer-Setup-{#MyAppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
ChangesAssociations=yes

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#StageDir}\{#MyAppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#StageDir}\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#StageDir}\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Classes\{#ProgId}"; ValueType: string; ValueData: "DCS mission"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\{#ProgId}\DefaultIcon"; ValueType: string; ValueData: "{app}\{#MyAppExe},0"
Root: HKCU; Subkey: "Software\Classes\{#ProgId}\shell\open\command"; ValueType: string; ValueData: """{app}\{#MyAppExe}"" ""%1"""
Root: HKCU; Subkey: "Software\Classes\.miz\OpenWithProgids"; ValueType: string; ValueName: "{#ProgId}"; ValueData: ""; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\Applications\{#MyAppExe}"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "{#MyAppName}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Applications\{#MyAppExe}\SupportedTypes"; ValueType: string; ValueName: ".miz"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\Applications\{#MyAppExe}\shell\open\command"; ValueType: string; ValueData: """{app}\{#MyAppExe}"" ""%1"""
Root: HKCU; Subkey: "Software\DCSMissionViewer"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\DCSMissionViewer\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "{#MyAppName}"
Root: HKCU; Subkey: "Software\DCSMissionViewer\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "Shows the content of DCS World missions"
Root: HKCU; Subkey: "Software\DCSMissionViewer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".miz"; ValueData: "{#ProgId}"
Root: HKCU; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "{#MyAppName}"; ValueData: "Software\DCSMissionViewer\Capabilities"; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#MyAppExe}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; settings.ini stays; the chart overviews and the log can be made again
Type: filesandordirs; Name: "{app}\cache"
Type: files; Name: "{app}\update.log"
Type: files; Name: "{app}\{#MyAppExe}.old"
Type: files; Name: "{app}\{#MyAppExe}.new"
