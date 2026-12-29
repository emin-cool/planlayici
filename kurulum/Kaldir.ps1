<#
Uygulamayı, kısayollarını ve varsa "Windows ile başlat" kaydını kaldırır.
Kayıtlar, ayarlar ve Google izinleri varsayılan olarak yerinde kalır; -VerileriSil onları da siler.
#>
param(
    [string]$Hedef = $PSScriptRoot,
    [string]$Kisayollar = [Environment]::GetFolderPath('Programs'),
    [string]$Veriler = "$env:LOCALAPPDATA\Planlayici",
    [switch]$VerileriSil
)
$ErrorActionPreference = 'Stop'
$exe = Join-Path $Hedef 'Planlayici.App.exe'
if (-not (Test-Path $exe) -or -not (Test-Path "$Hedef\Kaldir.ps1")) { throw "Burada kurulu Planlayıcı yok: $Hedef" }

. "$PSScriptRoot\Ortak.ps1"
Close-Planner $exe

# Açılış kaydı yalnız bu kurulumu gösteriyorsa silinir.
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$value = (Get-ItemProperty $run -ErrorAction SilentlyContinue).Planlayici
if ($value -and $value.StartsWith("`"$exe`"", [StringComparison]::OrdinalIgnoreCase)) { Remove-ItemProperty $run 'Planlayici' }

foreach ($name in 'Planlayıcı.lnk', "Planlayıcı'yı kaldır.lnk") {
    if (Test-Path "$Kisayollar\$name") { Remove-Item "$Kisayollar\$name" }
}
Set-Location $env:SystemRoot
Remove-Item $Hedef -Recurse -Force
'Planlayıcı kaldırıldı.'

if (-not (Test-Path $Veriler)) { return }
if ($VerileriSil) {
    if ((Read-Host "Tüm kayıtların kalıcı olarak silinecek: $Veriler  Onaylamak için SİL yaz") -ceq 'SİL') {
        Remove-Item $Veriler -Recurse -Force
        'Kayıtlar silindi.'
        return
    }
}
"Kayıtların duruyor: $Veriler"
