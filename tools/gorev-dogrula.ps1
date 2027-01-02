<#
Görevler sayfasını demo verisiyle açar; seçim ile tamamlamanın ayrılığını, 14.00–16.00 zaman ayırmayı,
geri almayı, aramayı, silme sorusunu, klavye odağını ve yeniden açmayı dener. Fareyi kullanmaz; tuşlar
yalnız bu pencereye ileti olarak gider. Yaklaşık 15 saniye sürer ve ekran görüntüsü almaz.
-ArkaPlanda pencereyi öne almaz: tuşların yerine düğmeleri kullanır, klavye odağını denetlemez.
Veri ve ayarlar geçici klasördedir; kullanıcının kayıtlarına dokunmaz.
#>
param([string]$Uygulama = "$PSScriptRoot\..\src\Planlayici.App\bin\Debug\net10.0-windows\Planlayici.App.exe", [switch]$ArkaPlanda)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class Tus
{
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr wide, IntPtr extra);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr window);
    public static void Close(IntPtr window) { PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero); } // WM_CLOSE

    public static void Press(IntPtr window, int key)
    {
        PostMessage(window, 0x0100, (IntPtr)key, (IntPtr)1); // WM_KEYDOWN
        PostMessage(window, 0x0101, (IntPtr)key, (IntPtr)unchecked((int)0xC0000001)); // WM_KEYUP
    }
}
'@

$element = [Windows.Automation.AutomationElement]
$invoke = [Windows.Automation.InvokePattern]::Pattern
$value = [Windows.Automation.ValuePattern]::Pattern
$select = [Windows.Automation.SelectionItemPattern]::Pattern
$toggle = [Windows.Automation.TogglePattern]::Pattern
$expand = [Windows.Automation.ExpandCollapsePattern]::Pattern
$tr = [Globalization.CultureInfo]::GetCultureInfo('tr-TR')
$results = New-Object System.Collections.Generic.List[object]
$quiz = 'Quiz notlarını düzenle'
$sponsor = 'Sponsor e-postasını gönder'
$undated = 'Uğrak taslağını çiz' # "Tarihsiz" başlığının ilk görevi

function Check([string]$name, [bool]$ok, [string]$detail = '') {
    $results.Add([pscustomobject]@{ Sonuç = $(if ($ok) { 'GEÇTİ' } else { 'KALDI' }); Kontrol = $name; Ayrıntı = $detail })
}
function Until([scriptblock]$test) { # en çok 2 saniye bekler
    foreach ($i in 1..40) { if (& $test) { return $true }; Start-Sleep -Milliseconds 50 }
    return $false
}
function Find([string]$name) {
    $window.FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition $element::NameProperty, $name))
}
# Satırda yalnız gelecekteki zaman yazar; 16.00'dan sonra bugünün 14.00–16.00'sı görünmemelidir.
function Shows-Time([string]$text) { ((Row $quiz).Current.Name -like "*$text") -eq ((Get-Date).Hour -lt 16) }
# Adlar tek seferde alınır; küçük aydaki günlerle birlikte düğme çok, tek tek sormak yavaştır.
$names = New-Object Windows.Automation.CacheRequest
$names.Add($element::NameProperty)
function Buttons {
    $condition = New-Object Windows.Automation.PropertyCondition $element::ControlTypeProperty, ([Windows.Automation.ControlType]::Button)
    $scope = $names.Activate()
    try { $found = $window.FindAll('Descendants', $condition) } finally { $scope.Dispose() }
    foreach ($button in $found) { $button }
}
function Row([string]$title) { # ayrıntıyı açan bölüm; adı başlıkla başlar, bilgileri virgülden sonra gelir
    Buttons | Where-Object { $_.Cached.Name -eq $title -or $_.Cached.Name.StartsWith("$title,") } | Select-Object -First 1
}
function Top([string]$title) { (Row $title).Current.BoundingRectangle.Top }
function Box([string]$title) { Find "${title}: tamamlandı" }
function IsDone([string]$title) { (Box $title).GetCurrentPattern($toggle).Current.ToggleState -eq 'On' }
function Click([string]$name) { (Find $name).GetCurrentPattern($invoke).Invoke() }
function Open-Row([string]$title) { (Row $title).GetCurrentPattern($invoke).Invoke(); [void](Until { (Read-Field 'Başlık') -eq $title }) }
function Read-Field([string]$name) { $field = Find $name; if ($field) { $field.GetCurrentPattern($value).Current.Value } }
function Write-Field([string]$name, [string]$text) { (Find $name).GetCurrentPattern($value).SetValue($text) }
function Choose([string]$combo, [string]$option) {
    $box = Find $combo
    $box.GetCurrentPattern($expand).Expand()
    $condition = New-Object Windows.Automation.PropertyCondition $element::NameProperty, $option
    [void](Until { $box.FindFirst('Descendants', $condition) })
    $box.FindFirst('Descendants', $condition).GetCurrentPattern($select).Select()
    $box.GetCurrentPattern($expand).Collapse()
}
function Block([string]$title) {
    $condition = New-Object Windows.Automation.PropertyCondition $element::ClassNameProperty, 'EventBlock'
    foreach ($block in $window.FindAll('Descendants', $condition)) { if ($block.Current.Name.StartsWith("$title,")) { return $block } }
}
function Page([string]$name) { (Find $name).GetCurrentPattern($select).Select(); Start-Sleep -Milliseconds 250 }
function Press([int]$key) {
    [Tus]::Press($handle, $key)
    Start-Sleep -Milliseconds 200
}
function Close-Window { [Tus]::Close($handle) }
$folder = Join-Path ([IO.Path]::GetTempPath()) "planlayici-dogrula-$([Guid]::NewGuid().ToString('N'))"
$arguments = "--demo --veri-klasoru `"$folder`" --ayar-dosyasi `"$folder\ayar.json`""
# Pencere kapanınca uygulama tepside kalır; gerçek çıkış ayrıca istenir.
function Leave {
    $hidden = Until { -not [Tus]::IsWindowVisible($handle) }
    $stays = -not $process.HasExited
    Start-Process $Uygulama "$arguments --kapat" -Wait
    $hidden -and $stays -and $process.WaitForExit(5000)
}
function Open {
    [void](New-Item -ItemType Directory -Force $folder)
    if (-not (Test-Path "$folder\ayar.json")) { [IO.File]::WriteAllText("$folder\ayar.json", '{"ShowPanel":false}') }
    $script:process = Start-Process $Uygulama $arguments -PassThru
    $condition = New-Object Windows.Automation.AndCondition @(
        (New-Object Windows.Automation.PropertyCondition $element::ProcessIdProperty, $process.Id),
        (New-Object Windows.Automation.PropertyCondition $element::NameProperty, 'Planlayıcı – demo'))
    if (-not (Until { $script:window = $element::RootElement.FindFirst('Children', $condition); $window })) { throw 'Pencere açılmadı.' }
    $script:handle = [IntPtr]$window.Current.NativeWindowHandle
    [void](Until { Block 'Analiz' })
    if (-not $ArkaPlanda) { [void][Tus]::SetForegroundWindow($handle) }
    Page 'Yapılacaklar'
    [void](Until { Row $quiz })
}

# Öne alınmamış pencerede klavye odağı yoktur; arka planda tuşun yerine aynı işi yapan düğme kullanılır.
function Press-Or([int]$key, [string]$button) {
    if (-not $ArkaPlanda) { Press $key; return }
    $all = $window.FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition $element::NameProperty, $button))
    ($all | Where-Object { $_.Current.IsEnabled -and $_.Current.ClassName -eq 'Button' } | Select-Object -Last 1).GetCurrentPattern($invoke).Invoke()
    Start-Sleep -Milliseconds 200
}

$today = [DateTime]::Today
$when = "$($today.ToString('d MMMM dddd', $tr)), 14:00–16:00"
try {
    Open
    Open-Row $quiz
    Check 'Satır ayrıntıyı açar, görevi tamamlamaz' ((Read-Field 'Başlık') -eq $quiz -and -not (IsDone $quiz)) (Row $quiz).Current.Name

    (Box $sponsor).GetCurrentPattern($toggle).Toggle()
    $moved = Until { (IsDone $sponsor) -and (Top $sponsor) -gt (Top 'Ders programına bak') }
    Check 'Kutu tamamlar, görev alta iner, açık ayrıntı değişmez' ($moved -and (Read-Field 'Başlık') -eq $quiz)
    Click 'Geri al'
    Check 'Geri al tamamlamayı kaldırır' (Until { -not (IsDone $sponsor) -and (Top $sponsor) -lt (Top 'Ders programına bak') })

    Click 'Takvimde zaman ayır'
    [void](Until { Find 'Ayrılacak saat' })
    Write-Field 'Ayrılacak saat' '14'
    Choose 'Süre' '2 saat'
    Check 'Seçilen aralık yazıyla görünür' (Until { Find $when }) $when
    $save = Find 'Zamanı ayır'
    $save.GetCurrentPattern($invoke).Invoke()
    $save.GetCurrentPattern($invoke).Invoke()
    Check 'Zaman ayrılır ve satırda görünür' (Until { Shows-Time "Takvimde $($today.ToString('d MMM', $tr)) 14:00" }) (Row $quiz).Current.Name

    Page 'Takvim'
    $condition = New-Object Windows.Automation.AndCondition @( # bloğun içindeki metin de aynı adı taşır
        (New-Object Windows.Automation.PropertyCondition $element::ClassNameProperty, 'EventBlock'),
        (New-Object Windows.Automation.PropertyCondition $element::NameProperty, "$quiz, $when"))
    $count = $window.FindAll('Descendants', $condition).Count
    Check 'Çift basılan kaydet tek etkinlik üretir' ($count -eq 1) "$count etkinlik"

    (Block $quiz).GetCurrentPattern($invoke).Invoke() # Önce kart açılır, düzenleme oradan.
    Check 'Etkinliğe basınca kartı açılır' (Until { Find 'Düzenle' })
    Click 'Düzenle'
    $linked = Until { Find "Görev: $quiz" }
    if ($linked) { Click "Görev: $quiz" }
    Check 'Etkinlikten bağlı göreve dönülür' ($linked -and (Until { Find 'Görev ayrıntıları' }) -and (Read-Field 'Başlık') -eq $quiz)

    Close-Window
    Check 'Pencere tepsiye küçülür, Çıkış süreci bitirir' (Leave)
    Open
    Open-Row $quiz
    Check 'Yeniden açınca bağlı zaman durur' (Until { Find $when })

    (Box $quiz).GetCurrentPattern($toggle).Toggle()
    [void](Until { IsDone $quiz })
    Page 'Takvim'
    Check 'Tamamlamak etkinliği silmez' ([bool](Block $quiz))
    Page 'Yapılacaklar'

    Click 'Görevi sil'
    $asked = Until { Find 'Yalnız görevi sil' }
    Press-Or 0x1B 'Vazgeç'
    Check 'Bağlı etkinlik varsa silmeden önce sorar, Esc vazgeçer' ($asked -and (Until { -not (Find 'Yalnız görevi sil') }) -and (Row $quiz))
    Click 'Görevi sil'
    [void](Until { Find 'Görevi ve zamanı sil' })
    Click 'Görevi ve zamanı sil'
    $gone = Until { -not (Row $quiz) }
    Click 'Geri al'
    Check 'Silme tek adımda geri alınır' ($gone -and (Until { Row $quiz }) -and (Shows-Time 'Takvimde*14:00'))

    Write-Field 'Görev ara' 'FORMÜL'
    Check 'Arama alt görevi de bulur' (Until { (Row $quiz) -and -not (Row $sponsor) })
    if (-not $ArkaPlanda) { (Find 'Görev ara').SetFocus() }
    Press-Or 0x1B 'Aramayı temizle'
    Check 'Esc aramayı temizler' (Until { (Row $sponsor) -and (Read-Field 'Görev ara') -eq '' })

    Click 'Yeni görev'
    [void](Until { Find 'Başlık' })
    Start-Sleep -Milliseconds 200
    Write-Field 'Başlık' 'Deneme görevi'
    Press-Or 0x1B 'Paneli kapat'
    $asked = Until { Find 'Düzenlemeye dön' }
    Press-Or 0x1B 'Düzenlemeye dön'
    [void](Until { -not (Find 'Düzenlemeye dön') })
    Start-Sleep -Milliseconds 200
    $kept = (Read-Field 'Başlık') -eq 'Deneme görevi'
    Press-Or 0x0D 'Kaydet'
    Check 'Yarım görev sorulur, Enter kaydeder, yeni görev tarihsizlerin üstündedir' ($asked -and $kept -and (Until { (Row 'Deneme görevi') -and -not (Find 'Başlık') -and (Top 'Deneme görevi') -gt (Top $sponsor) -and (Top 'Deneme görevi') -lt (Top $undated) }))

    if (-not $ArkaPlanda) {
        (Box 'Deneme görevi').SetFocus()
        Start-Sleep -Milliseconds 100
        Press 0x20
        $done = Until { IsDone 'Deneme görevi' }
        Start-Sleep -Milliseconds 200
        $focused = (Box $undated).Current.HasKeyboardFocus
        Check 'Boşluk tamamlar, odak sıradaki göreve geçer' ($done -and $focused)
    }
}
catch {
    Check 'Betik tamamlandı' $false "$($_.Exception.Message) (satır $($_.InvocationInfo.ScriptLineNumber))"
}
finally {
    if ($process -and -not $process.HasExited) { Stop-Process -Id $process.Id; [void]$process.WaitForExit(3000) }
    if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
}

$results | Format-Table -AutoSize -Wrap
$failed = @($results | Where-Object { $_.Sonuç -eq 'KALDI' }).Count
"$($results.Count - $failed)/$($results.Count) geçti"
exit $failed
