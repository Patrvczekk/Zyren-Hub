[Setup]
AppName=Zyren Hub
AppVersion=0.1.0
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
