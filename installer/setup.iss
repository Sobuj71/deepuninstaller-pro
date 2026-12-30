#ifndef MyAppVersion
  #define MyAppVersion "2.8.1"
#endif

#define MyAppName "DeepUninstaller Pro"
#define MyAppPublisher "DeepUninstaller Systems"
#define MyAppExeName "DeepUninstallerPro.exe"
#define MyAppURL "https://github.com/Sobuj71/deepuninstaller-pro"
#define DotNet8DesktopUrl "https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe"

[Setup]
AppId={{8F4C2E91-7B3A-4D15-9C62-5E1A8F3D0B24}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=Output
OutputBaseFilename=DeepUninstallerPro-Setup
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\src\DeepUninstaller\Assets\app_icon.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: checkedonce

[Files]
Source: "..\publish\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent runascurrentuser

[Code]
var
  DownloadPage: TDownloadWizardPage;
  NeedsDotNet8: Boolean;

function IsDotNet8DesktopInstalled(): Boolean;
var
  Names: TArrayOfString;
  I: Integer;
  RegPath: String;
begin
  Result := False;
  RegPath := 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App';
  if RegGetValueNames(HKLM, RegPath, Names) then
  begin
    for I := 0 to GetArrayLength(Names) - 1 do
    begin
      if Pos('8.', Names[I]) = 1 then
      begin
        Result := True;
        Exit;
      end;
    end;
  end;

  if RegGetValueNames(HKLM32, RegPath, Names) then
  begin
    for I := 0 to GetArrayLength(Names) - 1 do
    begin
      if Pos('8.', Names[I]) = 1 then
      begin
        Result := True;
        Exit;
      end;
    end;
  end;
end;

function OnDownloadProgress(const Url, FileName: String; const Progress, ProgressMax: Int64): Boolean;
begin
  if Progress = ProgressMax then
    Log(Format('Successfully downloaded %s', [FileName]));
  Result := True;
end;

procedure InitializeWizard;
begin
  NeedsDotNet8 := not IsDotNet8DesktopInstalled();
  DownloadPage := CreateDownloadPage(
    'Installing Prerequisite',
    'Microsoft .NET 8 Desktop Runtime (x64) is required to run {#MyAppName}.',
    @OnDownloadProgress
  );
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  ResultCode: Integer;
  DotNetInstaller: String;
begin
  Result := True;
  if (CurPageID = wpReady) and NeedsDotNet8 then
  begin
    DownloadPage.Clear;
    DownloadPage.Add('{#DotNet8DesktopUrl}', 'windowsdesktop-runtime-8-x64.exe', '');
    DownloadPage.Show;
    try
      try
        DownloadPage.Download;
        DotNetInstaller := ExpandConstant('{tmp}\windowsdesktop-runtime-8-x64.exe');
        if not Exec(DotNetInstaller, '/install /quiet /norestart', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
        begin
          MsgBox('Failed to launch .NET 8 Desktop Runtime installer. Please install .NET 8 Desktop Runtime manually.', mbError, MB_OK);
          Result := False;
        end
        else if (ResultCode <> 0) and (ResultCode <> 3010) and (ResultCode <> 1638) then
        begin
          MsgBox(Format('.NET 8 Desktop Runtime installer exited with code %d.', [ResultCode]), mbError, MB_OK);
          Result := False;
        end
        else
        begin
          NeedsDotNet8 := False;
        end;
      except
        if DownloadPage.AbortedByUser then
          Log('User aborted .NET 8 download.')
        else
          MsgBox('Could not download .NET 8 Desktop Runtime. Check your internet connection and try again.' + #13#10 + GetExceptionMessage, mbError, MB_OK);
        Result := False;
      end;
    finally
      DownloadPage.Hide;
    end;
  end;
end;
