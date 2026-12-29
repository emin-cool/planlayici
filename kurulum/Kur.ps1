<#
Planlayıcı'yı yalnız bu kullanıcı için kurar ya da günceller; yönetici izni istemez.
Kayıtlar ayrı klasördedir (%LocalAppData%\Planlayici) ve kurulum onlara dokunmaz.
#>
param(
    [string]$Hedef = "$env:LOCALAPPDATA\Programs\Planlayici",
    [string]$Kisayollar = [Environment]::GetFolderPath('Programs'),
    [switch]$Sessiz, # sonunda uygulamayı açmaz
    [int]$Bekleme = 10 # açık uygulamanın kapanması için saniye
)
$ErrorActionPreference = 'Stop'
$kaynak = Join-Path $PSScriptRoot 'uygulama'
$exe = Join-Path $Hedef 'Planlayici.App.exe'

if (-not (Test-Path "$kaynak\Planlayici.App.exe")) { throw 'Uygulama dosyaları yok. Önce ZIP dosyasının tamamını bir klasöre çıkar.' }

# Kendi çalışma ortamını taşımayan paket, .NET 10 Masaüstü Çalışma Zamanı ister.
if (-not (Test-Path "$kaynak\coreclr.dll") -and -not (Test-Path "$env:ProgramFiles\dotnet\shared\Microsoft.WindowsDesktop.App\10.*")) {
    throw 'Önce ".NET 10 Desktop Runtime (x64)" kur: https://dotnet.microsoft.com/download/dotnet/10.0'
}

if ((Test-Path $Hedef) -and (Get-ChildItem $Hedef -Force | Select-Object -First 1) -and -not (Test-Path $exe)) {
    throw "Bu klasörde başka dosyalar var, dokunulmadı: $Hedef"
}

. "$PSScriptRoot\Ortak.ps1"
Close-Planner $exe $Bekleme

$yeni = "$Hedef.yeni"
$eski = "$Hedef.eski"
if (Test-Path $yeni) { Remove-Item $yeni -Recurse -Force }
if (Test-Path $eski) { Remove-Item $eski -Recurse -Force }
[void](New-Item -ItemType Directory -Force (Split-Path $Hedef))
Copy-Item $kaynak $yeni -Recurse
Copy-Item "$PSScriptRoot\Kaldir.ps1", "$PSScriptRoot\Ortak.ps1" $yeni

# Eski sürüm, yenisi yerine oturana kadar silinmez.
if (Test-Path $Hedef) { Rename-Item $Hedef $eski }
try { Rename-Item $yeni $Hedef }
catch { if (Test-Path $eski) { Rename-Item $eski $Hedef }; throw }
if (Test-Path $eski) { Remove-Item $eski -Recurse -Force }

$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut("$Kisayollar\Planlayıcı.lnk")
$link.TargetPath = $exe
$link.WorkingDirectory = $Hedef
$link.Save()
$link = $shell.CreateShortcut("$Kisayollar\Planlayıcı'yı kaldır.lnk")
$link.TargetPath = "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe"
$link.Arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$Hedef\Kaldir.ps1`""
$link.WorkingDirectory = $env:SystemRoot
$link.IconLocation = "$exe,0"
$link.Save()

"Kuruldu: $Hedef"
'Başlat menüsünden "Planlayıcı" yazarak açabilirsin.'
if (-not $Sessiz) { Start-Process $exe -WorkingDirectory $Hedef }
