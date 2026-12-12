[Setup]
AppId={{BAE8054F-CFF1-423A-BC90-F3B4455C83A8}
AppName=RuiGram Desktop
AppVersion=7.4.1-rc.{#GetEnv("GITHUB_RUN_NUMBER")}
AppPublisher=RuiGram
DefaultDirName={localappdata}\Programs\RuiGram
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
SetupIconFile=..\Resources\winrc\ruigram.ico
OutputDir={#GetEnv("GITHUB_WORKSPACE")}\dist
OutputBaseFilename=RuiGram-Windows-Setup
UninstallDisplayIcon={app}\RuiGram.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
[Files]
Source: "..\..\out\Release\RuiGram.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\LICENSE"; DestDir: "{app}"
Source: "..\..\LEGAL"; DestDir: "{app}"
[Icons]
Name: "{autoprograms}\RuiGram"; Filename: "{app}\RuiGram.exe"
