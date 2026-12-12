; Hangar installer (Inno Setup 6). Build: tools\build-setup.ps1
; Installs just for the current user, no admin prompt.

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\artifacts\publish"
#endif

[Setup]
AppId={{8FF324EA-DA59-54F8-B22D-2A7B6AADD1F0}
AppName=Hangar
AppVersion={#AppVersion}
AppVerName=Hangar {#AppVersion}
AppPublisher=Malthen
AppPublisherURL=https://github.com/mustafamelihcetin/Hangar
DefaultDirName={autopf}\Hangar
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\artifacts
OutputBaseFilename=Hangar-Setup-{#AppVersion}
SetupIconFile=..\src\Hangar\Assets\hangar.ico
UninstallDisplayIcon={app}\Hangar.exe
UninstallDisplayName=Hangar
WizardStyle=modern dynamic
DisableWelcomePage=yes
DisableReadyPage=yes
DisableDirPage=yes
DisableProgramGroupPage=yes
ShowLanguageDialog=auto
Compression=lzma2/ultra64
SolidCompression=yes
CloseApplications=force
RestartApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Hangar"; Filename: "{app}\Hangar.exe"
Name: "{autodesktop}\Hangar"; Filename: "{app}\Hangar.exe"

[Run]
Filename: "{app}\Hangar.exe"; Description: "{cm:LaunchProgram,Hangar}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}"
