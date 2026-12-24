#ifndef Architecture
  #define Architecture "x64"
#endif
#if Architecture == "x64"
  #define NativeArch "x64os"
#elif Architecture == "arm64"
  #define NativeArch "arm64"
#else
  #error Choose x64 or arm64
#endif

#define InputDir           "..\bin\publish\win-" + Architecture
#define MyAppName          "BCUninstaller"
#define MyAppExeName       "BCUninstaller.exe"
#define MainExePath        InputDir + '\' + MyAppExeName
#define MyAppPublisher     "Marcin Szeniak"
#define MyAppURL           "https://github.com/crazysmile-PhD/Bulk-Crap-Uninstaller"
#define MyAppCopyright     "Copyright " + GetDateTimeString('yyyy','','') + " " + MyAppPublisher
#define MyAppVersion       GetVersionNumbersString(MainExePath)

[Setup]
AppId={{f4fef76c-1aa9-441c-af7e-d27f58d898d1}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}

AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}

AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}

DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}

WizardImageFile=assets\bigImage.bmp
WizardSmallImageFile=assets\smallImage.bmp
SetupIconFile=assets\logo.ico

AllowNoIcons=yes
DisableDirPage=no
LicenseFile={#InputDir}\Licence.txt
OutputBaseFilename={#MyAppName}_{#MyAppVersion}_{#Architecture}_setup

Compression=lzma2
SolidCompression=yes
MinVersion=10.0.26100
ArchitecturesAllowed={#NativeArch}
ArchitecturesInstallIn64BitMode={#NativeArch}
PrivilegesRequired=admin

VersionInfoCompany={#MyAppPublisher}

VersionInfoCopyright={#MyAppCopyright}
VersionInfoProductName={#MyAppName}
VersionInfoProductTextVersion={#MyAppVersion}
VersionInfoTextVersion={#MyAppVersion}

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"
Name: "pl"; MessagesFile: "compiler:Languages\Polish.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "sl"; MessagesFile: "compiler:Languages\Slovenian.isl"
Name: "nl"; MessagesFile: "compiler:Languages\Dutch.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "bpt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "it"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "hu"; MessagesFile: "compiler:Languages\Hungarian.isl"
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "vi"; MessagesFile: "lang\Vietnamese.isl"
Name: "uk"; MessagesFile: "lang\Ukrainian.isl"
Name: "hi"; MessagesFile: "lang\Hindi.isl"
Name: "zh_cn"; MessagesFile: "lang\ChineseSimplified.isl"

[Files]
Source: "{#InputDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[InstallDelete]
; Only remove known retired application files. Never delete whole architecture directories.
Name: "{app}\BCU-launcher.exe"; Type: files
Name: "{app}\WinUpdateHelper.exe"; Type: files
Name: "{app}\WinUpdateHelper.dll"; Type: files
Name: "{app}\WinUpdateHelper.deps.json"; Type: files
Name: "{app}\WinUpdateHelper.runtimeconfig.json"; Type: files
Name: "{app}\WinUpdateHelper.pdb"; Type: files
Name: "{app}\Interop.WUApiLib.dll"; Type: files
Name: "{app}\CleanLogs.bat"; Type: files
Name: "{app}\NBug.dll"; Type: files
Name: "{app}\es.exe"; Type: files
Name: "{app}\ObjectListView.dll"; Type: files
Name: "{app}\Resources\MicrosoftProgram_Install_and_Uninstall.meta.diagcab"; Type: files

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent shellexec
