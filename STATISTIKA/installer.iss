#define MyAppName "СТАТИСТИКА — Fisher Online"
#define MyAppVersion "0.2.1"
#define MyAppPublisher "STATISTIKA"
[Setup]
AppId={{A1B2C3D4-E5F6-47A8-9012-STATISTIKA021}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\\STATISTIKA
DefaultGroupName={#MyAppName}
OutputDir=..\\Output
OutputBaseFilename=STATISTIKA-Setup-0.2.1
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=admin
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\\STATISTIKA.exe
[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\\Russian.isl"
[Tasks]
Name: "desktopicon"; Description: "Создать ярлык на рабочем столе"; GroupDescription: "Дополнительные значки:"; Flags: checkedonce
[Files]
Source: "..\\publish\\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{group}\\СТАТИСТИКА"; Filename: "{app}\\STATISTIKA.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\\СТАТИСТИКА"; Filename: "{app}\\STATISTIKA.exe"; WorkingDir: "{app}"; Tasks: desktopicon
[Run]
Filename: "{app}\\STATISTIKA.exe"; Description: "Запустить СТАТИСТИКУ"; Flags: postinstall nowait skipifsilent
