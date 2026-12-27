#ifndef AppVersion
  #define AppVersion "0.2.0"
#endif
[Setup]
AppName=Zyren Hub
AppVersion={#AppVersion}
SetupIconFile=..\src\ZyrenHub.App\Assets\zyren.ico
UninstallDisplayIcon={app}\ZyrenHub.App.exe
CloseApplications=force
DefaultDirName={autopf}\Zyren Hub
DefaultGroupName=Zyren Hub
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=ZyrenHub-Setup
[Files]
Source: "..\src\ZyrenHub.App\bin\x64\Release\net10.0-windows10.0.26100.0\win-x64\*"; DestDir: "{app}"; Flags: recursesubdirs
[Icons]
Name: "{group}\Zyren Hub"; Filename: "{app}\ZyrenHub.App.exe"; IconFilename: "{app}\Assets\zyren.ico"
Name: "{autodesktop}\Zyren Hub"; Filename: "{app}\ZyrenHub.App.exe"; IconFilename: "{app}\Assets\zyren.ico"
[Run]
Filename: "{cmd}"; Parameters: "/c winget install --id namazso.PawnIO -e --silent --accept-package-agreements --accept-source-agreements"; Flags: runhidden waituntilterminated; StatusMsg: "Instaluję sterownik czujników PawnIO..."
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -Command ""$a=New-ScheduledTaskAction -Execute '{app}\ZyrenHub.App.exe' -Argument '--zadanie'; $p=New-ScheduledTaskPrincipal -UserId ([Security.Principal.WindowsIdentity]::GetCurrent().Name) -LogonType Interactive -RunLevel Highest; $s=New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit 0 -MultipleInstances Parallel -Priority 4; Register-ScheduledTask -TaskName 'Zyren Hub' -Action $a -Principal $p -Settings $s -Force"""; Flags: runhidden waituntilterminated
Filename: "{app}\ZyrenHub.App.exe"; Description: "Uruchom Zyren Hub"; Flags: nowait postinstall skipifsilent
Filename: "{app}\ZyrenHub.App.exe"; Flags: nowait; Check: WizardSilent
[UninstallRun]
Filename: "schtasks.exe"; Parameters: "/delete /tn ""Zyren Hub"" /f"; Flags: runhidden; RunOnceId: "Zadanie"
