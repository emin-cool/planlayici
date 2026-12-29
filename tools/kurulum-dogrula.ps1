<#
Üretilen paketi geçici klasörlerde kurar, boş profille açar, günceller ve kaldırır. Gerçek Başlat menüsüne,
kayıt defterine ve kullanıcının kayıtlarına dokunmaz. Önce tools\paketle.ps1 çalıştırılmalıdır.
#>
param([string]$Zip = "$PSScriptRoot\..\dagitim\Planlayici-win-x64.zip")
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$element = [Windows.Automation.AutomationElement]
$results = New-Object System.Collections.Generic.List[object]
function Check([string]$name, [bool]$ok, [string]$detail = '') {
    $results.Add([pscustomobject]@{ Sonuç = $(if ($ok) { 'GEÇTİ' } else { 'KALDI' }); Kontrol = $name; Ayrıntı = $detail })
}
function Shell([string]$file, [string]$more) { # ayrı süreçte; çıkış kodu döner
    $p = Start-Process powershell "-NoProfile -ExecutionPolicy Bypass -File `"$file`" $more" -PassThru -WindowStyle Hidden
    [void]$p.WaitForExit(30000)
    $p.ExitCode
}
function Open([string]$name) {
    $script:process = Start-Process "$target\Planlayici.App.exe" $arguments -PassThru
    $condition = New-Object Windows.Automation.AndCondition @(
        (New-Object Windows.Automation.PropertyCondition $element::ProcessIdProperty, $process.Id),
        (New-Object Windows.Automation.PropertyCondition $element::NameProperty, 'Planlayıcı'))
    foreach ($i in 1..100) {
        $script:window = $element::RootElement.FindFirst('Children', $condition)
        if ($window) { Start-Sleep -Milliseconds 500; return $true }
        Start-Sleep -Milliseconds 50
    }
    return $false
}
function Leave { Start-Process "$target\Planlayici.App.exe" "$arguments --kapat" -Wait; $process.WaitForExit(5000) }

$root = Join-Path ([IO.Path]::GetTempPath()) "planlayici-kurulum-$([Guid]::NewGuid().ToString('N'))"
$target = "$root\Programlar\Planlayici"; $menu = "$root\Menu"; $data = "$root\Veri"
[void](New-Item -ItemType Directory $menu, $data)
[IO.File]::WriteAllText("$data\gorunum.json", '{"ShowPanel":false}')
$arguments = "--veri-klasoru `"$data`" --ayar-dosyasi `"$data\gorunum.json`""
$where = "-Hedef `"$target`" -Kisayollar `"$menu`""
try {
    Expand-Archive $Zip "$root\paket"
    Check 'Temiz kurulum' ((Shell "$root\paket\Kur.ps1" "$where -Sessiz") -eq 0 -and (Test-Path "$target\Planlayici.App.exe"))
    Check 'Başlat menüsü kısayolları' (@(Get-ChildItem $menu -Filter *.lnk).Count -eq 2)

    $opened = Open
    $events = @(if ($opened) { $window.FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition $element::ClassNameProperty, 'EventBlock')) })
    Check 'Boş profil açılır, örnek kayıt yok' ($opened -and $events.Count -eq 0) "$($events.Count) etkinlik"

    # Başka klasördeki kopya: kurulum ona kapatma komutu göndermemeli (geçici profilde sınanır).
    Copy-Item $target "$root\Kopya" -Recurse
    [void](New-Item -ItemType Directory "$root\Veri2"); [IO.File]::WriteAllText("$root\Veri2\a.json", '{"ShowPanel":false}')
    $copy = Start-Process "$root\Kopya\Planlayici.App.exe" "--tepside --veri-klasoru `"$root\Veri2`" --ayar-dosyasi `"$root\Veri2\a.json`"" -PassThru
    Start-Sleep -Milliseconds 800
    Check 'Uygulama açıkken güncelleme dosyalara dokunmaz' ((Shell "$root\paket\Kur.ps1" "$where -Sessiz -Bekleme 1") -ne 0 -and -not $process.HasExited -and (Test-Path "$target\Planlayici.App.exe"))
    $sent = & {
        . "$root\paket\Ortak.ps1"
        $script:commands = 0
        function Start-Process { $script:commands++ } # gönderilecek kapatma komutlarını sayar
        try { Close-Planner "$target\Planlayici.App.exe" 1 } catch { }
        $script:commands
    }
    Check 'Başka klasörde kopya açıkken kapatma komutu göndermez' ($sent -eq 0 -and -not $copy.HasExited) "$sent komut"
    Start-Process "$root\Kopya\Planlayici.App.exe" "--veri-klasoru `"$root\Veri2`" --kapat" -Wait
    Check 'Çıkış' ((Leave) -and $copy.WaitForExit(5000))

    [IO.File]::WriteAllText("$target\eski-surumden.txt", 'x')
    $before = (Get-FileHash "$data\planlayici.db").Hash
    $code = Shell "$root\paket\Kur.ps1" "$where -Sessiz"
    Check 'Güncelleme eski dosyaları temizler, kayıtları korur' ($code -eq 0 -and -not (Test-Path "$target\eski-surumden.txt") -and (Get-FileHash "$data\planlayici.db").Hash -eq $before)
    Check 'Güncellemeden sonra açılır' ((Open) -and (Leave))

    $other = "$root\Baska"; [void](New-Item -ItemType Directory $other); [IO.File]::WriteAllText("$other\belge.txt", 'x')
    Check 'Dolu ve yabancı klasöre kurmaz' ((Shell "$root\paket\Kur.ps1" "-Hedef `"$other`" -Kisayollar `"$menu`" -Sessiz") -ne 0 -and (Test-Path "$other\belge.txt"))

    $code = Shell "$target\Kaldir.ps1" "-Kisayollar `"$menu`" -Veriler `"$data`""
    Check 'Kaldırma programı ve kısayolları siler' ($code -eq 0 -and -not (Test-Path $target) -and @(Get-ChildItem $menu).Count -eq 0)
    Check 'Kaldırma kayıtları korur' ((Test-Path "$data\planlayici.db") -and (Get-FileHash "$data\planlayici.db").Hash)
}
catch { Check 'Betik tamamlandı' $false "$($_.Exception.Message) (satır $($_.InvocationInfo.ScriptLineNumber))" }
finally {
    if ($copy -and -not $copy.HasExited) { Stop-Process -Id $copy.Id; [void]$copy.WaitForExit(3000) }
    if ($process -and -not $process.HasExited) { Stop-Process -Id $process.Id; [void]$process.WaitForExit(3000) }
    Remove-Item $root -Recurse -Force
}
$results | Format-Table -AutoSize -Wrap
$failed = @($results | Where-Object { $_.Sonuç -eq 'KALDI' }).Count
"$($results.Count - $failed)/$($results.Count) geçti"
exit $failed
