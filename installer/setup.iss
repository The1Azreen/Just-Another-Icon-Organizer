; Built by build.ps1, which passes Version, Source and Output.
#define Name "Just Another Icon Organizer"
#define Exe "JustAnotherIconOrganizer.exe"
#define Running "JustAnotherIconOrganizer.Running"
#define RunKey "Software\Microsoft\Windows\CurrentVersion\Run"

[Setup]
AppId={{6B0C2B0E-6C0B-4E5C-9B0C-6A1E2F6D7A41}
AppName={#Name}
AppVersion={#Version}
AppVerName={#Name} {#Version}
AppPublisher=The1Azreen
AppPublisherURL=https://github.com/The1Azreen/Just-Another-Icon-Organizer
AppUpdatesURL=https://github.com/The1Azreen/Just-Another-Icon-Organizer/releases
VersionInfoVersion={#Version}
; For this user only, so Windows doesn't ask for an administrator.
PrivilegesRequired=lowest
DefaultDirName={autopf}\{#Name}
DefaultGroupName={#Name}
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir={#Output}
OutputBaseFilename=JustAnotherIconOrganizer-{#Version}-setup
SetupIconFile=..\src\IconOrganizer\Assets\app.ico
UninstallDisplayIcon={app}\{#Exe}
UninstallDisplayName={#Name}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; The app closes itself when asked; see CloseApp.
CloseApplications=no
; An update shouldn't turn "Start with Windows" on again after it was turned off in the app.
UsePreviousTasks=no

[Tasks]
Name: startup; Description: "Start with Windows (screen changes are only noticed while the app runs)"; Flags: unchecked
Name: desktopicon; Description: "Put a shortcut on the desktop"; Flags: unchecked

[Files]
Source: "{#Source}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\{#Name}"; Filename: "{app}\{#Exe}"
Name: "{autodesktop}\{#Name}"; Filename: "{app}\{#Exe}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "{#RunKey}"; ValueType: string; ValueName: "JustAnotherIconOrganizer"; ValueData: """{app}\{#Exe}"" --tray"; Tasks: startup

[Run]
Filename: "{app}\{#Exe}"; Description: "Open {#Name}"; Flags: nowait postinstall skipifsilent
; When the app updates itself it passes /reopen=window or /reopen=tray.
Filename: "{app}\{#Exe}"; Parameters: "{code:ReopenWith}"; Flags: nowait; Check: ShouldReopen

[Code]
function ShouldReopen(): Boolean;
begin
  Result := ExpandConstant('{param:reopen|}') <> '';
end;

function ReopenWith(Param: String): String;
begin
  Result := '';
  if ExpandConstant('{param:reopen|}') = 'tray' then
    Result := '--tray';
end;

{ Asks a running copy to close, so it can put back icons of rolled up groups first. True when none is left. }
function CloseApp(): Boolean;
var
  Exe: String;
  Code, Tries: Integer;
begin
  Exe := ExpandConstant('{app}\{#Exe}');
  if CheckForMutexes('{#Running}') and FileExists(Exe) then
  begin
    Exec(Exe, '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code);
    for Tries := 1 to 60 do
    begin
      if not CheckForMutexes('{#Running}') then Break;
      Sleep(250);
    end;
    Sleep(500);
  end;
  Result := not CheckForMutexes('{#Running}');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if not CloseApp() then
    Result := '{#Name} is still running. Close it first: right-click its icon next to the clock and choose Quit.';
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Value: String;
begin
  if Step <> usUninstall then Exit;
  CloseApp();
  { Another copy of the app may have set this for itself. }
  if RegQueryStringValue(HKEY_CURRENT_USER, '{#RunKey}', 'JustAnotherIconOrganizer', Value)
    and (Pos(Lowercase(ExpandConstant('{app}\')), Lowercase(Value)) > 0) then
    RegDeleteValue(HKEY_CURRENT_USER, '{#RunKey}', 'JustAnotherIconOrganizer');
end;
