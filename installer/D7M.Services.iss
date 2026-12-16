; D7M Services installer (Inno Setup 6)
; Build: powershell -File build.ps1   (publishes the app, then compiles this script)

#ifndef AppVersion
  #define AppVersion "1.0.3"
#endif

[Setup]
AppId={{B7D5E3A1-7C2E-4C1D-9E5A-D7D7D7000001}
AppName=D7M Services
AppVersion={#AppVersion}
AppVerName=D7M Services {#AppVersion}
AppPublisher=D7M
AppPublisherURL=https://github.com/iYsood/setup_new_pc
AppSupportURL=https://github.com/iYsood/setup_new_pc/issues
DefaultDirName={autopf}\D7M Services
DefaultGroupName=D7M Services
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=D7M-Services-Setup-{#AppVersion}
SetupIconFile=..\src\D7M.Services\Assets\d7m.ico
UninstallDisplayIcon={app}\D7MServices.exe
UninstallDisplayName=D7M Services
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
WizardImageFile=wizard-large.bmp,wizard-large-250.bmp
WizardSmallImageFile=wizard-small.bmp,wizard-small-250.bmp
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
CloseApplications=yes
VersionInfoVersion={#AppVersion}
VersionInfoProductName=D7M Services

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "arabic"; MessagesFile: "compiler:Languages\Arabic.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\publish\{#AppVersion}\D7MServices.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\D7M Services"; Filename: "{app}\D7MServices.exe"
Name: "{autodesktop}\D7M Services"; Filename: "{app}\D7MServices.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\D7MServices.exe"; Description: "{cm:LaunchProgram,D7M Services}"; Flags: nowait postinstall skipifsilent shellexec
; Self-update runs the setup silently: start D7M again afterwards.
; An update installed while D7M closes passes /NORELAUNCH: it stays closed.
Filename: "{app}\D7MServices.exe"; Flags: nowait shellexec; Check: WizardSilent and not NoRelaunch

[UninstallDelete]
; Download cache, logs and WebView data. Apps D7M installed (Apache, PHP, …) stay.
Type: filesandordirs; Name: "{localappdata}\D7M Services"

[Code]
function NoRelaunch: Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/NORELAUNCH') = 0 then Result := True;
end;
