#ifndef PublishDir
  #define PublishDir "..\outputs\publish"
#endif
#ifndef AppVer
  #error Run scripts\build.ps1, which passes the version from the project file.
#endif
[Setup]
AppId={{0D7C39A2-5159-4B02-96CE-1E4BC9B49C02}
AppName=Snap Quest Photo Print
AppVersion={#AppVer}
VersionInfoVersion={#AppVer}
AppPublisher=SnapQuest
DefaultDirName={autopf}\Snap Quest Photo Print
DefaultGroupName=Snap Quest Photo Print
OutputBaseFilename=SnapQuestPhotoPrint-Setup-{#AppVer}
OutputDir=..\outputs\installer
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=admin
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
MinVersion=10.0.17763
UninstallDisplayIcon={app}\Snap Quest Photo Print.exe

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Snap Quest Photo Print"; Filename: "{app}\Snap Quest Photo Print.exe"
Name: "{autodesktop}\Snap Quest Photo Print"; Filename: "{app}\Snap Quest Photo Print.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Snap Quest Photo Print.exe"; Description: "Launch Snap Quest Photo Print"; Flags: postinstall nowait skipifsilent
