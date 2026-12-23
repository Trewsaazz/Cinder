#define AppName "Cinder"
[Setup]
AppId={{B1A99167-C2A0-4552-955D-E71D4D5CDEFE}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=EASystems
DefaultDirName={autopf}\Cinder
DefaultGroupName=Cinder
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\Cinder.exe
SetupIconFile={#RepoDir}\src\Cinder.App\Assets\Cinder.ico
OutputDir={#OutputDir}
OutputBaseFilename=Cinder-Setup-{#AppVersion}-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=commandline
CloseApplications=yes
RestartApplications=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#StageDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Cinder"; Filename: "{app}\Cinder.exe"
Name: "{autodesktop}\Cinder"; Filename: "{app}\Cinder.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Cinder.exe"; Description: "{cm:LaunchProgram,Cinder}"; Flags: nowait postinstall skipifsilent
