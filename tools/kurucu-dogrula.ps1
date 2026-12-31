<#
Kurulum programını sessizce kurar, uygulamayı demo profille açar, kaldırır. Gerçek kurulumu değiştirir;
yalnız GitHub'ın boş derleme makinesinde çalışır.
#>
param([Parameter(Mandatory)][string]$Kurucu)
$ErrorActionPreference = 'Stop'
if (-not $env:GITHUB_ACTIONS) { throw 'Bu betik yalnız derleme makinesinde çalışır.' }
$Kurucu = (Resolve-Path $Kurucu).Path
$target = "$env:LOCALAPPDATA\Programs\Planlayici"
$data = Join-Path $env:RUNNER_TEMP 'planlayici-veri'

[void](New-Item -ItemType Directory -Force $target)
Set-Content "$target\belge.txt" 'x'
$p = Start-Process $Kurucu '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait -PassThru
if ($p.ExitCode -eq 0 -or -not (Test-Path "$target\belge.txt")) { throw 'Yabancı dosyaların üstüne kurdu.' }
Remove-Item "$target\belge.txt"

foreach ($round in 1..2) { # ikinci tur güncellemedir
    $p = Start-Process $Kurucu '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait -PassThru
    if ($p.ExitCode -ne 0 -or -not (Test-Path "$target\Planlayici.App.exe")) { throw "Kurulamadı: $($p.ExitCode)" }
}
$options = "--demo --normal-pencere --veri-klasoru `"$data`" --ayar-dosyasi `"$data\ayar.json`""
$app = Start-Process "$target\Planlayici.App.exe" $options -PassThru
foreach ($i in 1..40) { Start-Sleep -Milliseconds 500; $app.Refresh(); if ($app.HasExited -or $app.MainWindowHandle -ne 0) { break } }
if ($app.HasExited) { throw "Uygulama kapandı: $($app.ExitCode)" }
if ($app.MainWindowHandle -eq 0) { throw 'Pencere açılmadı.' }
Start-Process "$target\Planlayici.App.exe" "$options --kapat" -Wait
if (-not $app.WaitForExit(10000)) { throw 'Uygulama kapanmadı.' }

# Uygulamanın içinden güncelleme: sessiz kurulum bitince uygulama kendiliğinden açılır. -Wait açılan uygulamayı da
# bekleyeceği için yalnız kurucunun bitmesi beklenir.
$p = Start-Process $Kurucu '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/YENIDENAC=1' -PassThru
[void]$p.Handle # çıkış kodu okunabilsin
if (-not $p.WaitForExit(120000) -or $p.ExitCode -ne 0) { throw 'Uygulama içinden güncelleme kurulamadı.' }
foreach ($i in 1..40) { Start-Sleep -Milliseconds 500; if (Get-Process Planlayici.App -ErrorAction SilentlyContinue) { break } }
if (-not (Get-Process Planlayici.App -ErrorAction SilentlyContinue)) { throw 'Güncellemeden sonra uygulama açılmadı.' }
Start-Sleep 3
Start-Process "$target\Planlayici.App.exe" '--kapat' -Wait
foreach ($i in 1..20) { if (-not (Get-Process Planlayici.App -ErrorAction SilentlyContinue)) { break }; Start-Sleep -Milliseconds 500 }
if (Get-Process Planlayici.App -ErrorAction SilentlyContinue) { throw 'Güncellenen uygulama kapanmadı.' }

$p = Start-Process "$target\unins000.exe" '/VERYSILENT', '/SUPPRESSMSGBOXES' -Wait -PassThru
Start-Sleep 3
if ($p.ExitCode -ne 0 -or (Test-Path "$target\Planlayici.App.exe")) { throw 'Kaldırılamadı.' }
'Kuruldu, güncellendi, açıldı, kapandı, uygulama içinden güncellendi ve yeniden açıldı, kaldırıldı.'
