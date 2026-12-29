# Kur.ps1 ve Kaldir.ps1 birlikte kullanır.
function Get-Planner([string]$exe) {
    @(Get-Process -Name 'Planlayici.App' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe })
}

# Yalnız bu klasörden açılmış uygulamayı kapatır. Kaydedilmemiş değişiklik varsa uygulama sorar.
function Close-Planner([string]$exe, [int]$seconds = 10) {
    if ((Get-Planner $exe).Count -eq 0) { return }
    # Kapatma komutu klasöre göre değil profile göre gider; başka klasördeki bir kopya açıksa ona ulaşabilir.
    $others = @(Get-Process -Name 'Planlayici.App' -ErrorAction SilentlyContinue | Where-Object { $_.Path -ne $exe })
    if ($others.Count -eq 0) {
        Start-Process $exe '--kapat' -Wait
        Start-Process $exe '--demo --kapat' -Wait
    }
    foreach ($i in 1..(5 * $seconds)) {
        if ((Get-Planner $exe).Count -eq 0) { return }
        Start-Sleep -Milliseconds 200
    }
    throw 'Planlayıcı açık kaldı. Tepsi simgesinden Çıkış''ı seç, sonra yeniden dene.'
}
