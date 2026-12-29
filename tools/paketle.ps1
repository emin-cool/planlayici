<#
Release derler, tüm testleri çalıştırır, dagitim\Planlayici klasörünü ve ZIP dosyasını üretir, içeriği denetler.
-KendiKendineYeten: .NET'i pakete ekler; gereken çalışma zamanı paketleri yoksa nuget.org'dan indirilir (yaklaşık 70 MB).
Hiçbir şey yayınlamaz. Paket imzasızdır.
#>
param([switch]$KendiKendineYeten)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..").Path
$out = "$root\dagitim\Planlayici"
$zip = "$root\dagitim\Planlayici-win-x64.zip"
$work = Join-Path ([IO.Path]::GetTempPath()) "planlayici-paket-$([Guid]::NewGuid().ToString('N'))"
function Run { & dotnet @args; if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) başarısız oldu." } }
try {
    Run test "$root\Planlayici.slnx" -c Release --artifacts-path $work --nologo -v q
    if (Test-Path $out) { Remove-Item $out -Recurse -Force }
    if (Test-Path $zip) { Remove-Item $zip }
    Run publish "$root\src\Planlayici.App\Planlayici.App.csproj" -c Release -r win-x64 --self-contained $KendiKendineYeten.IsPresent.ToString().ToLower() `
        --artifacts-path "$work\yayin" -o "$out\uygulama" -p:DebugType=none -p:DebugSymbols=false --nologo -v q
    Copy-Item "$root\kurulum\Kur.cmd", "$root\kurulum\Kur.ps1", "$root\kurulum\Kaldir.ps1", "$root\kurulum\Ortak.ps1", "$root\kurulum\OKUBENI.txt" $out

    # Kişisel veri, demo veritabanı, referans görsel, izin ya da OAuth dosyası pakete girmemeli.
    $allowedJson = 'Planlayici.App.deps.json', 'Planlayici.App.runtimeconfig.json'
    $bad = @(Get-ChildItem $out -Recurse -File | Where-Object {
        $_.Extension -in '.db', '.bin', '.pdb', '.log', '.sqlite' -or
        ($_.Extension -eq '.json' -and $_.Name -notin $allowedJson) -or
        ($_.Extension -in '.png', '.jpg' -and $_.Name -ne 'gol.png') -or
        $_.Name -match 'client_secret|token|credentials' })
    if ($bad) { throw "Pakette olmaması gereken dosya var: $($bad.Name -join ', ')" }
    $leaks = @(Get-ChildItem $out -Recurse -File -Include '*.json', '*.ps1', '*.cmd', '*.txt', 'Planlayici.*' |
        Where-Object { $bytes = [IO.File]::ReadAllBytes($_.FullName)
            $text = [Text.Encoding]::UTF8.GetString($bytes) + [Text.Encoding]::Unicode.GetString($bytes)
            $text.Contains($env:USERPROFILE) -or $text.Contains($root) })
    if ($leaks) { throw "Dosyada bu bilgisayarın yolu geçiyor: $($leaks.Name -join ', ')" }

    Compress-Archive "$out\*" $zip
    "Klasör: $out"
    "ZIP:    $zip ({0:0.0} MB)" -f ((Get-Item $zip).Length / 1MB)
    "SHA256: $((Get-FileHash $zip).Hash)"
}
finally { if (Test-Path $work) { Remove-Item $work -Recurse -Force } }
