; Windows installer for YtMusicPlayer (Inno Setup 6).
; Built by build/publish-windows.ps1, which passes the version and the published app folder:
;   ISCC /DAppVersion=1.0.0 /DSourceDir=<published app> /DOutputDir=<where Setup.exe goes> YtMusicPlayer.iss
;
; - Installs for the current user (no administrator rights, no UAC prompt) into
;   %LOCALAPPDATA%\Programs\YtMusicPlayer, so an update is just running the new Setup.exe.
; - The app's data (library database, settings, backups) is NOT in the install folder but in the
;   user's AppData, and downloads are in Music: installing, updating and uninstalling never touch them.
; - AppId must never change: it is how a new version finds and replaces the installed one.

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\artifacts\windows"
#endif
#ifndef OutputDir
  #define OutputDir "..\artifacts"
#endif

#define AppName "YtMusicPlayer"
#define AppExe "YtMusicPlayer.exe"
#define AppUrl "https://github.com/ZhuMaks/YtMusicPlayer"

[Setup]
AppId={{387C16DF-B68E-41F3-B99F-5C802125A62B}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=ZhuMaks
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
OutputDir={#OutputDir}
OutputBaseFilename={#AppName}-{#AppVersion}-Setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
; A running app is closed before its files are replaced.
CloseApplications=force
RestartApplications=no
#if FileExists(AddBackslash(SourceDir) + "appicon.ico")
SetupIconFile={#SourceDir}\appicon.ico
#endif

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "uk"; MessagesFile: "compiler:Languages\Ukrainian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
