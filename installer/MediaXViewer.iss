; MediaX Viewer installer (Inno Setup 6.3+ / 7)
; Build with build.ps1, or:  ISCC.exe /DMyAppVersion=1.0.0 /DSourceDir=..\artifacts\publish installer\MediaXViewer.iss

#define MyAppName "MediaX Viewer"
#define MyAppExe "MediaXViewer.exe"
#define MyAppUrl "https://github.com/Horth168/MediaX-Viewer"
#ifndef MyAppVersion
  #define MyAppVersion "1.1.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\artifacts\publish"
#endif

[Setup]
AppId={{8C1E3D9A-4B7F-4E2A-9D61-2F5B7A0C3E11}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher=MediaX Viewer contributors
AppPublisherURL={#MyAppUrl}
AppSupportURL={#MyAppUrl}/issues
AppUpdatesURL={#MyAppUrl}/releases
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
; Installs for the current user without an administrator prompt by default; the first page
; lets the user choose "all users" (requires administrator rights) instead.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\artifacts
OutputBaseFilename=MediaXViewer-Setup
SetupIconFile=..\assets\MediaXViewer.ico
UninstallDisplayIcon={app}\{#MyAppExe}
UninstallDisplayName={#MyAppName}
LicenseFile=..\LICENSE
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ChangesAssociations=yes
CloseApplications=yes
RestartApplications=no
VersionInfoVersion={#MyAppVersion}.0
VersionInfoProductName={#MyAppName}
VersionInfoDescription={#MyAppName} Setup

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "folderverb"; Description: "Add ""Browse with MediaX Viewer"" to the folder right-click menu"; GroupDescription: "File Explorer integration:"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"; Comment: "View photos, videos and music"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"; Tasks: desktopicon

[Registry]
; ---- ProgIDs (one per media kind)
Root: HKA; Subkey: "Software\Classes\MediaXViewer.Image"; ValueType: string; ValueName: ""; ValueData: "MediaX Viewer Image"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\MediaXViewer.Image"; ValueType: string; ValueName: "FriendlyTypeName"; ValueData: "MediaX Viewer Image"
Root: HKA; Subkey: "Software\Classes\MediaXViewer.Image\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\icons\FilePhoto.ico"",0"
Root: HKA; Subkey: "Software\Classes\MediaXViewer.Image\shell\open"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "{#MyAppName}"
Root: HKA; Subkey: "Software\Classes\MediaXViewer.Image\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExe}"" ""%1"""

Root: HKA; Subkey: "Software\Classes\MediaXViewer.Video"; ValueType: string; ValueName: ""; ValueData: "MediaX Viewer Video"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\MediaXViewer.Video"; ValueType: string; ValueName: "FriendlyTypeName"; ValueData: "MediaX Viewer Video"
Root: HKA; Subkey: "Software\Classes\MediaXViewer.Video\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\icons\FileVideo.ico"",0"
Root: HKA; Subkey: "Software\Classes\MediaXViewer.Video\shell\open"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "{#MyAppName}"
Root: HKA; Subkey: "Software\Classes\MediaXViewer.Video\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExe}"" ""%1"""

Root: HKA; Subkey: "Software\Classes\MediaXViewer.Audio"; ValueType: string; ValueName: ""; ValueData: "MediaX Viewer Audio"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\MediaXViewer.Audio"; ValueType: string; ValueName: "FriendlyTypeName"; ValueData: "MediaX Viewer Audio"
Root: HKA; Subkey: "Software\Classes\MediaXViewer.Audio\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\icons\FileAudio.ico"",0"
Root: HKA; Subkey: "Software\Classes\MediaXViewer.Audio\shell\open"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "{#MyAppName}"
Root: HKA; Subkey: "Software\Classes\MediaXViewer.Audio\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExe}"" ""%1"""

; ---- Application registration (Open with list)
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExe}"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "{#MyAppName}"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExe}\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExe}"",0"
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExe}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExe}"" ""%1"""

; ---- Capabilities (Settings > Apps > Default apps)
Root: HKA; Subkey: "Software\MediaXViewer"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\MediaXViewer\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "{#MyAppName}"
Root: HKA; Subkey: "Software\MediaXViewer\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "View photos (including iPhone HEIC), videos and music."
Root: HKA; Subkey: "Software\MediaXViewer\Capabilities"; ValueType: string; ValueName: "ApplicationIcon"; ValueData: """{app}\{#MyAppExe}"",0"
Root: HKA; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "{#MyAppName}"; ValueData: "Software\MediaXViewer\Capabilities"; Flags: uninsdeletevalue

; ---- App Paths (lets "MediaXViewer" be started from Run / the command line)
Root: HKA; Subkey: "Software\Microsoft\Windows\CurrentVersion\App Paths\{#MyAppExe}"; ValueType: string; ValueName: ""; ValueData: "{app}\{#MyAppExe}"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Microsoft\Windows\CurrentVersion\App Paths\{#MyAppExe}"; ValueType: string; ValueName: "Path"; ValueData: "{app}"

; ---- Optional folder verb
Root: HKA; Subkey: "Software\Classes\Directory\shell\MediaXViewer.Browse"; ValueType: string; ValueName: ""; ValueData: "Browse with MediaX Viewer"; Flags: uninsdeletekey; Tasks: folderverb
Root: HKA; Subkey: "Software\Classes\Directory\shell\MediaXViewer.Browse"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\{#MyAppExe}"",0"; Tasks: folderverb
Root: HKA; Subkey: "Software\Classes\Directory\shell\MediaXViewer.Browse\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExe}"" ""%1"""; Tasks: folderverb

; ---- "Convert to JPG" verb for the HEIC family (DropTarget COM server hosted by the exe)
; The parent keys come first: Inno uninstalls in reverse order, so they are removed (only if empty) after the verb.
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.heic"; Flags: uninsdeletekeyifempty
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.heic\shell"; Flags: uninsdeletekeyifempty
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.heif"; Flags: uninsdeletekeyifempty
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.heif\shell"; Flags: uninsdeletekeyifempty
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.avif"; Flags: uninsdeletekeyifempty
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.avif\shell"; Flags: uninsdeletekeyifempty
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.webp"; Flags: uninsdeletekeyifempty
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.webp\shell"; Flags: uninsdeletekeyifempty
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.heic\shell\MediaXViewer.ConvertJpg"; ValueType: string; ValueName: ""; ValueData: "Convert to JPG"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.heic\shell\MediaXViewer.ConvertJpg"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\{#MyAppExe}"",0"
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.heic\shell\MediaXViewer.ConvertJpg"; ValueType: string; ValueName: "MultiSelectModel"; ValueData: "Player"
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.heic\shell\MediaXViewer.ConvertJpg\DropTarget"; ValueType: string; ValueName: "CLSID"; ValueData: "{{6B1E8F3A-9C2D-4E7B-A5F1-3D8C0E2B7A94}"
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.heif\shell\MediaXViewer.ConvertJpg"; ValueType: string; ValueName: ""; ValueData: "Convert to JPG"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.heif\shell\MediaXViewer.ConvertJpg"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\{#MyAppExe}"",0"
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.heif\shell\MediaXViewer.ConvertJpg"; ValueType: string; ValueName: "MultiSelectModel"; ValueData: "Player"
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.heif\shell\MediaXViewer.ConvertJpg\DropTarget"; ValueType: string; ValueName: "CLSID"; ValueData: "{{6B1E8F3A-9C2D-4E7B-A5F1-3D8C0E2B7A94}"
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.avif\shell\MediaXViewer.ConvertJpg"; ValueType: string; ValueName: ""; ValueData: "Convert to JPG"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.avif\shell\MediaXViewer.ConvertJpg"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\{#MyAppExe}"",0"
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.avif\shell\MediaXViewer.ConvertJpg"; ValueType: string; ValueName: "MultiSelectModel"; ValueData: "Player"
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.avif\shell\MediaXViewer.ConvertJpg\DropTarget"; ValueType: string; ValueName: "CLSID"; ValueData: "{{6B1E8F3A-9C2D-4E7B-A5F1-3D8C0E2B7A94}"
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.webp\shell\MediaXViewer.ConvertJpg"; ValueType: string; ValueName: ""; ValueData: "Convert to JPG"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.webp\shell\MediaXViewer.ConvertJpg"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\{#MyAppExe}"",0"
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.webp\shell\MediaXViewer.ConvertJpg"; ValueType: string; ValueName: "MultiSelectModel"; ValueData: "Player"
Root: HKA; Subkey: "Software\Classes\SystemFileAssociations\.webp\shell\MediaXViewer.ConvertJpg\DropTarget"; ValueType: string; ValueName: "CLSID"; ValueData: "{{6B1E8F3A-9C2D-4E7B-A5F1-3D8C0E2B7A94}"
Root: HKA; Subkey: "Software\Classes\CLSID\{{6B1E8F3A-9C2D-4E7B-A5F1-3D8C0E2B7A94}"; ValueType: string; ValueName: ""; ValueData: "MediaX Viewer Convert"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\CLSID\{{6B1E8F3A-9C2D-4E7B-A5F1-3D8C0E2B7A94}\LocalServer32"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExe}"" -Embedding"

#include "associations.iss"

[Run]
Filename: "{app}\{#MyAppExe}"; Description: "Launch {#MyAppName}"; Flags: nowait postinstall skipifsilent
Filename: "ms-settings:defaultapps"; Description: "Open Windows Default apps to make MediaX Viewer your default viewer"; Flags: shellexec postinstall skipifsilent unchecked nowait

[UninstallDelete]
; Application caches only - never user media.
Type: filesandordirs; Name: "{localappdata}\MediaXViewer\thumbs"
Type: filesandordirs; Name: "{localappdata}\MediaXViewer\logs"
Type: files; Name: "{localappdata}\MediaXViewer\settings.json"
Type: dirifempty; Name: "{localappdata}\MediaXViewer"

[Code]
// Close a running MediaX Viewer before uninstalling so its files can be removed.
function InitializeUninstall(): Boolean;
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM {#MyAppExe} /F', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Result := True;
end;
