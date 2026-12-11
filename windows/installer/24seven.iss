#ifndef BuildVersion
  #define BuildVersion "0.1.0.0"
#endif
#ifndef BuildCommit
  #define BuildCommit "local"
#endif
#ifndef PublishDir
  #define PublishDir "..\..\publish-windows"
#endif
#ifndef DistDir
  #define DistDir "..\..\dist"
#endif

#ifndef LanguageFile
  #define LanguageFile "compiler:Languages\Portuguese.isl"
#endif

[Setup]
AppId={{40B66625-517C-4D9D-9F70-6C8A6A51C8EE}
AppName=24seven
AppVersion={#BuildVersion}
AppVerName=24seven {#BuildVersion}
AppPublisher=24seven
AppPublisherURL=https://github.com/Dtyhimlad/24seven
AppSupportURL=https://github.com/Dtyhimlad/24seven/issues
DefaultDirName={localappdata}\Programs\24seven-preview
DefaultGroupName=24seven
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19045
OutputDir={#DistDir}
OutputBaseFilename=24seven-windows-x64-{#BuildCommit}
VersionInfoVersion={#BuildVersion}
VersionInfoDescription=Instalador 24seven
SetupIconFile=..\24seven.Windows\Assets\24seven.ico
UninstallDisplayIcon={app}\24seven.Windows.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
SetupLogging=yes
AppMutex=Local\24seven.Windows.Preview.Running
CloseApplications=yes
RestartApplications=no
UsePreviousAppDir=yes

[Languages]
Name: "portuguese"; MessagesFile: "{#LanguageFile}"

[Tasks]
Name: "desktopicon"; Description: "Criar atalho no ambiente de trabalho"; GroupDescription: "Atalhos adicionais:"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\24seven"; Filename: "{app}\24seven.Windows.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\24seven"; Filename: "{app}\24seven.Windows.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\24seven.Windows.exe"; Description: "Abrir 24seven"; Flags: nowait postinstall skipifsilent

[Code]
// Retain encrypted preferences and account data. Remove only this copy's startup entry.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Startup: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run',
      '24seven.Windows', Startup) then
    begin
      if CompareText(Startup, '"' + ExpandConstant('{app}\24seven.Windows.exe') + '"') = 0 then
        RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', '24seven.Windows');
    end;
  end;
end;
