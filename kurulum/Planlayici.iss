; Inno Setup 6 betiği. Derlemek için: ISCC.exe kurulum\Planlayici.iss
; Önce tools\paketle.ps1 çalıştırılmalı; uygulama dosyalarını dagitim\Planlayici\uygulama klasöründen alır.
[Setup]
AppId={{6E0D2C0F-5D0B-4F0E-9B77-3C5B6C1A7F42}
AppName=Planlayıcı
AppVersion=1.0.0
DefaultDirName={localappdata}\Programs\Planlayici
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dagitim
OutputBaseFilename=Planlayici-Kurulum
SetupIconFile=..\src\Planlayici.App\Planlayici.ico
UninstallDisplayIcon={app}\Planlayici.App.exe
WizardStyle=modern

[Languages]
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"

[InstallDelete]
; Eski sürümden kalan dosyalar. Kayıtlar burada değil, %LocalAppData%\Planlayici klasöründedir.
Type: filesandordirs; Name: "{app}\*"

[Files]
Source: "..\dagitim\Planlayici\uygulama\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\Planlayıcı"; Filename: "{app}\Planlayici.App.exe"

[Registry]
; Uygulama içinden açılan "Windows ile başlat" kaydı kaldırırken silinir.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "Planlayici"; Flags: dontcreatekey uninsdeletevalue

[Run]
Filename: "{app}\Planlayici.App.exe"; Description: "Planlayıcı'yı aç"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{app}\Planlayici.App.exe"; Parameters: "--kapat"; RunOnceId: "Kapat"

[Code]
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  if FileExists(ExpandConstant('{app}\Planlayici.App.exe')) then
  begin
    Exec(ExpandConstant('{app}\Planlayici.App.exe'), '--kapat', '', SW_HIDE, ewWaitUntilTerminated, Code);
    Sleep(2000);
  end;
  Result := '';
end;
