; Inno Setup 6 betiği. Derlemek için: ISCC.exe kurulum\Planlayici.iss
; Önce tools\paketle.ps1 çalıştırılmalı; uygulama dosyalarını dagitim\Planlayici\uygulama klasöründen alır.
#ifndef Surum
  #define Surum "1.5.0"
#endif

[Setup]
AppId={{6E0D2C0F-5D0B-4F0E-9B77-3C5B6C1A7F42}
AppName=Planlayıcı
AppVersion={#Surum}
AppPublisher=Planlayıcı
AppPublisherURL=https://github.com/emin-cool/planlayici
DisableDirPage=yes
DefaultDirName={localappdata}\Programs\Planlayici
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dagitim
OutputBaseFilename=Planlayici-Windows
SetupIconFile=..\src\Planlayici.App\Planlayici.ico
UninstallDisplayIcon={app}\Planlayici.App.exe
WizardStyle=modern

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"

[CustomMessages]
en.Ac=Open Planlayıcı
tr.Ac=Planlayıcı'yı aç
en.Yabanci=This folder contains other files. Nothing was changed: %1
tr.Yabanci=Bu klasörde başka dosyalar var, dokunulmadı: %1

[InstallDelete]
; Eski sürümden kalan dosyalar. Kayıtlar burada değil, %LocalAppData%\Planlayici klasöründedir.
Type: filesandordirs; Name: "{app}\*"
; ZIP'teki Kur.cmd ile kurulmuş eski sürümün kaldırma kısayolu.
Type: files; Name: "{autoprograms}\Planlayıcı'yı kaldır.lnk"

[Files]
Source: "..\dagitim\Planlayici\uygulama\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\Planlayıcı"; Filename: "{app}\Planlayici.App.exe"

[Registry]
; Uygulama içinden açılan "Windows ile başlat" kaydı kaldırırken silinir.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "Planlayici"; Flags: dontcreatekey uninsdeletevalue

[Run]
Filename: "{app}\Planlayici.App.exe"; Description: "{cm:Ac}"; Flags: nowait postinstall skipifsilent
; Uygulamanın içinden güncellenince sessiz kurulumun sonunda yeniden açılır.
Filename: "{app}\Planlayici.App.exe"; Flags: nowait; Check: YenidenAcilsin

[UninstallRun]
Filename: "{app}\Planlayici.App.exe"; Parameters: "--kapat"; RunOnceId: "Kapat"

[Code]
function YenidenAcilsin: Boolean;
begin
  Result := WizardSilent and (ExpandConstant('{param:YENIDENAC|0}') = '1');
end;

function HasFiles(Folder: String): Boolean;
var
  Find: TFindRec;
begin
  Result := False;
  if FindFirst(Folder + '\*', Find) then
  try
    repeat
      if (Find.Name <> '.') and (Find.Name <> '..') then Result := True;
    until Result or not FindNext(Find);
  finally
    FindClose(Find);
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
  Exe: String;
begin
  Result := '';
  Exe := ExpandConstant('{app}\Planlayici.App.exe');
  if FileExists(Exe) then
  begin
    Exec(Exe, '--kapat', '', SW_HIDE, ewWaitUntilTerminated, Code);
    Sleep(2000);
  end
  else if HasFiles(ExpandConstant('{app}')) then
    // Kurulum klasörü temizlendiği için yabancı dosyaların üstüne kurulmaz.
    Result := FmtMessage(CustomMessage('Yabanci'), [ExpandConstant('{app}')]);
end;
