#ifndef AppVersion
  #define AppVersion "0.2.0"
#endif
[Setup]
AppName=Zyren Hub
AppVersion={#AppVersion}
SetupIconFile=..\src\ZyrenHub.App\Assets\app.ico
UninstallDisplayIcon={app}\ZyrenHub.App.exe
CloseApplications=force
DefaultDirName={autopf}\Zyren Hub
DefaultGroupName=Zyren Hub
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=ZyrenHub-Setup
[Files]
Source: "..\src\ZyrenHub.App\bin\x64\Release\net10.0-windows10.0.26100.0\win-x64\*"; DestDir: "{app}"; Flags: recursesubdirs
[Icons]
Name: "{group}\Zyren Hub"; Filename: "{app}\ZyrenHub.App.exe"
Name: "{autodesktop}\Zyren Hub"; Filename: "{app}\ZyrenHub.App.exe"
[Run]
Filename: "{app}\ZyrenHub.App.exe"; Description: "Uruchom Zyren Hub"; Flags: nowait postinstall skipifsilent
Filename: "{app}\ZyrenHub.App.exe"; Flags: nowait; Check: WizardSilent
