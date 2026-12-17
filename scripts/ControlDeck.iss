[Setup]
AppId=ControlDeck.Tenkayro
AppName=ControlDeck
AppVersion={#AppVersion}
AppPublisher=Tenkayro
AppPublisherURL=https://github.com/Tenkayro/ControlDeck
AppUpdatesURL=https://github.com/Tenkayro/ControlDeck/releases
VersionInfoCompany=Tenkayro
VersionInfoVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\ControlDeck
DefaultGroupName=ControlDeck
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
WizardStyle=modern dark
SetupIconFile=..\projects\windows\ControlDeck.ico
UninstallDisplayIcon={app}\ControlDeck.exe
OutputBaseFilename=ControlDeck-Setup
Compression=lzma2/max
SolidCompression=yes
CloseApplications=yes
RestartApplications=no

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"

[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion; Excludes: "*.pdb"

[Icons]
Name: "{autoprograms}\ControlDeck"; Filename: "{app}\ControlDeck.exe"
Name: "{autodesktop}\ControlDeck"; Filename: "{app}\ControlDeck.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\ControlDeck.exe"; Description: "Launch ControlDeck"; Flags: nowait postinstall skipifsilent
Filename: "{app}\ControlDeck.exe"; Flags: nowait runasoriginaluser skipifnotsilent; Check: IsInAppUpdate

[Code]
function IsInAppUpdate: Boolean;
begin
  Result := ExpandConstant('{param:ControlDeckUpdate|0}') = '1';
end;

function HasRuntime(const Test: String): Boolean;
var
  ResultCode: Integer;
begin
  Result := Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -NonInteractive -Command "if (' + Test + ') { exit 0 } else { exit 1 }"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0);
end;

function InstallRuntime(const Url, FileName, Hash, Parameters: String; Elevate: Boolean;
  var NeedsRestart: Boolean): Boolean;
var
  ResultCode: Integer;
  Path: String;
begin
  DownloadTemporaryFile(Url, FileName, Hash, nil);
  Path := ExpandConstant('{tmp}\') + FileName;
  if Elevate then
    Result := ShellExec('runas', Path, Parameters, '', SW_SHOW, ewWaitUntilTerminated, ResultCode)
  else
    Result := Exec(Path, Parameters, '', SW_SHOW, ewWaitUntilTerminated, ResultCode);
  if Result and (ResultCode = 3010) then
    NeedsRestart := True;
  Result := Result and ((ResultCode = 0) or (ResultCode = 3010));
end;

function HasWebView2: Boolean;
var
  Version: String;
  Key: String;
begin
  Key := 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';
  Result := (RegQueryStringValue(HKLM32, Key, 'pv', Version) and (Version <> '') and (Version <> '0.0.0.0')) or
            (RegQueryStringValue(HKCU, Key, 'pv', Version) and (Version <> '') and (Version <> '0.0.0.0'));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if not HasWebView2 then
  begin
    Result := 'Install Microsoft Edge WebView2 Runtime from https://developer.microsoft.com/microsoft-edge/webview2/ and retry.';
    Exit;
  end;
  try
    if not HasRuntime('(Get-ChildItem (Join-Path $env:ProgramW6432 ''dotnet\shared\Microsoft.AspNetCore.App'') -Name -ErrorAction SilentlyContinue | Where-Object { $_ -match ''^10\.0\.\d+$'' -and [version]$_ -ge [version]''10.0.16'' })') then
      if not InstallRuntime('https://builds.dotnet.microsoft.com/dotnet/aspnetcore/Runtime/10.0.16/aspnetcore-runtime-10.0.16-win-x64.exe',
        'aspnetcore-runtime.exe', 'd1e9bacc8bd5eed0dc246bc5cb612a5d3251edb0e3ef4cd7c9f5b4f27f6f8903',
        '/install /quiet /norestart', True, NeedsRestart) then
      begin
        Result := 'Installation of the Microsoft ASP.NET Core Runtime failed.';
        Exit;
      end;
    if not HasRuntime('(Get-AppxPackage Microsoft.WindowsAppRuntime.2 | Where-Object { $_.Architecture -eq ''X64'' -and $_.Version -ge [version]''2.7.2.0'' })') then
      if not InstallRuntime('https://aka.ms/windowsappsdk/2.7/2.7.2/windowsappruntimeinstall-x64.exe',
        'windowsappruntimeinstall.exe', '868f590fb7c3d714f00de4131b2c2b7108147fe3f52e4c6cb00a343918305f4f',
        '--quiet', False, NeedsRestart) then
        Result := 'Installation of the Microsoft Windows App Runtime failed.';
  except
    Result := GetExceptionMessage;
  end;
end;
