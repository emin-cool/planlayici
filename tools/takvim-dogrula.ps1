<#
Takvim penceresini demo verisiyle açar; sürükleme, süre değiştirme, Esc, Enter, geri alma, seri sorusu,
kaydedilmemiş değişiklik ve yeniden açmayı dener. Fare gerçektir; tuşlar yalnız bu pencereye ileti
olarak gider, çünkü sisteme basılan yapay tuşlar bazı bilgisayarlarda Ekran Alıntısı Aracı'nı açıyor.
Yaklaşık 20 saniye sürer; bu sırada klavye ve fareye dokunma. Ekran görüntüsü almaz.
Veri ve ayarlar geçici klasördedir; kullanıcının kayıtlarına dokunmaz.
#>
param([string]$Uygulama = "$PSScriptRoot\..\src\Planlayici.App\bin\Debug\net10.0-windows\Planlayici.App.exe")

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class Girdi
{
    [StructLayout(LayoutKind.Sequential)] public struct Pt { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct MouseIn { public int X, Y; public uint Data, Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] struct In { public uint Type; public MouseIn M; }

    [DllImport("user32.dll")] static extern uint SendInput(uint count, In[] inputs, int size);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr wide, IntPtr extra);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Pt point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window, uint flags);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, System.Text.StringBuilder text, int size);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr window);
    public static void Close(IntPtr window) { PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero); } // WM_CLOSE
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out Pt point);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

    public static IntPtr RootAt(int x, int y) { return GetAncestor(WindowFromPoint(new Pt { X = x, Y = y }), 2); }

    // Yalnız sınıf ve süreç adı; başka uygulamanın başlığı okunmaz.
    public static string Describe(IntPtr window)
    {
        uint process; GetWindowThreadProcessId(window, out process);
        var name = new System.Text.StringBuilder(256); GetClassName(window, name, 256);
        return name + " / " + System.Diagnostics.Process.GetProcessById((int)process).ProcessName;
    }

    static In Mouse(double x, double y, uint flags)
    {
        int left = GetSystemMetrics(76), top = GetSystemMetrics(77), width = GetSystemMetrics(78), height = GetSystemMetrics(79);
        var i = new In();
        i.M.X = (int)(((long)(x - left) * 65536L + 32768) / width);
        i.M.Y = (int)(((long)(y - top) * 65536L + 32768) / height);
        i.M.Flags = 0x0001 | 0x8000 | 0x4000 | flags; // MOVE | ABSOLUTE | VIRTUALDESK
        return i;
    }

    static void Send(List<In> list) { SendInput((uint)list.Count, list.ToArray(), Marshal.SizeOf(typeof(In))); }

    public static void Press(IntPtr window, int key)
    {
        PostMessage(window, 0x0100, (IntPtr)key, (IntPtr)1); // WM_KEYDOWN
        PostMessage(window, 0x0101, (IntPtr)key, (IntPtr)unchecked((int)0xC0000001)); // WM_KEYUP
    }

    // Hareket tek pakettir; gerçek fare araya giremez.
    public static void DragTo(double x, double y, double toX, double toY)
    {
        var list = new List<In> { Mouse(x, y, 0), Mouse(x, y, 2) };
        for (var i = 1; i <= 6; i++) list.Add(Mouse(x + (toX - x) * i / 6, y + (toY - y) * i / 6, 0));
        Send(list);
    }

    public static void Drop(double x, double y) { Send(new List<In> { Mouse(x, y, 4) }); }
}
'@

[void][Girdi]::SetThreadDpiAwarenessContext([IntPtr](-4))
$element = [Windows.Automation.AutomationElement]
$invoke = [Windows.Automation.InvokePattern]::Pattern
$value = [Windows.Automation.ValuePattern]::Pattern
$select = [Windows.Automation.SelectionItemPattern]::Pattern
$tr = [Globalization.CultureInfo]::GetCultureInfo('tr-TR')
$results = New-Object System.Collections.Generic.List[object]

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
function Blocks {
    $condition = New-Object Windows.Automation.PropertyCondition $element::ClassNameProperty, 'EventBlock'
    foreach ($block in $window.FindAll('Descendants', $condition)) { $block }
}
function Block([string]$title) { Blocks | Where-Object { $_.Current.Name.StartsWith("$title,") } | Select-Object -First 1 }
function When([string]$title) { $block = Block $title; if ($block) { $block.Current.Name } }
function Click([string]$name) { (Find $name).GetCurrentPattern($invoke).Invoke() }
function Expected([string]$title, [int]$day, [string]$hours) {
    "$title, $($monday.AddDays($day).ToString('d MMMM dddd', $tr)), $hours"
}
function Guard([double]$x, [double]$y) { # yalnız kendi penceremize girdi gönder
    if ([Girdi]::GetForegroundWindow() -ne $handle) { [void][Girdi]::SetForegroundWindow($handle); Start-Sleep -Milliseconds 200 }
    if ([Girdi]::GetForegroundWindow() -ne $handle -or [Girdi]::RootAt($x, $y) -ne $handle) {
        $front = [Girdi]::Describe([Girdi]::GetForegroundWindow())
        $under = [Girdi]::Describe([Girdi]::RootAt($x, $y))
        throw "Girdi gönderilmedi ($x, $y). Öndeki: $front, noktadaki: $under"
    }
}
function Drag([double]$x, [double]$y, [double]$dx, [double]$dy, [bool]$escape = $false) {
    Guard $x $y
    [Girdi]::DragTo($x, $y, $x + $dx, $y + $dy)
    if ($escape) { Start-Sleep -Milliseconds 100; Press 0x1B }
    [Girdi]::Drop($x + $dx, $y + $dy)
    Start-Sleep -Milliseconds 250
}
function Press([int]$key) {
    [Girdi]::Press($handle, $key)
    Start-Sleep -Milliseconds 150
}
$folder = Join-Path ([IO.Path]::GetTempPath()) "planlayici-dogrula-$([Guid]::NewGuid().ToString('N'))"
$arguments = "--demo --veri-klasoru `"$folder`" --ayar-dosyasi `"$folder\ayar.json`""
# Pencere kapanınca uygulama tepside kalır; gerçek çıkış ayrıca istenir.
function Leave {
    $hidden = Until { -not [Girdi]::IsWindowVisible($handle) }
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
    Start-Sleep -Milliseconds 400
}

$today = [DateTime]::Today
$monday = $today.AddDays(-(([int]$today.DayOfWeek + 6) % 7))
$cursor = New-Object Girdi+Pt
[void][Girdi]::GetCursorPos([ref]$cursor)
try {
    Open
    $hour = 60 * [Girdi]::GetDpiForWindow($handle) / 96
    $first = (Block 'Analiz').Current.BoundingRectangle
    $dayWidth = ((Block 'Koçluk').Current.BoundingRectangle.Left - $first.Left) / 5

    Drag ($first.Left + 30) ($first.Top + $first.Height / 2) (4 * $dayWidth) (2 * $hour)
    $want = Expected 'Analiz' 4 '12:00–13:00'
    Check 'Sürükleme günü ve saati değiştirir' (Until { (When 'Analiz') -eq $want }) (When 'Analiz')

    $r = (Block 'Koçluk').Current.BoundingRectangle
    Drag ($r.Left + 30) ($r.Bottom - 3) 0 (0.75 * $hour)
    $want = Expected 'Koçluk' 5 '10:00–11:45'
    Check 'Alt kenar süreyi 15 dakikalık adımla uzatır' (Until { (When 'Koçluk') -eq $want }) (When 'Koçluk')

    $r = (Block 'Koçluk').Current.BoundingRectangle
    Drag ($r.Left + 30) ($r.Top + 3) 0 (3 * $hour)
    $want = Expected 'Koçluk' 5 '11:30–11:45'
    Check 'Üst kenar 15 dakikanın altına inmez' (Until { (When 'Koçluk') -eq $want }) (When 'Koçluk')

    $r = (Block 'Kütüphane').Current.BoundingRectangle
    Drag ($r.Left + 30) ($r.Top + $r.Height / 2) $dayWidth $hour $true
    $want = Expected 'Kütüphane' 1 '14:00–15:00'
    Check 'Esc sürüklemeyi iptal eder' ((When 'Kütüphane') -eq $want -and -not (Find 'Paneli kapat')) (When 'Kütüphane')

    $r = (Block 'Fizik').Current.BoundingRectangle
    Drag ($r.Left + 30) ($r.Top + $r.Height / 2) $dayWidth 0
    $asked = Until { Find 'Tüm seri' }
    Press 0x1B
    $want = (Expected 'Fizik' 2 '10:00–11:00') + ', her hafta'
    Check 'Seri taşınırken sorar, Esc vazgeçer' ($asked -and (Until { -not (Find 'Tüm seri') }) -and (When 'Fizik') -eq $want) (When 'Fizik')

    # Cuma sütununda boş alan: 14.00–15.30
    $r = (Block 'Kütüphane').Current.BoundingRectangle
    Drag ($r.Left + 3 * $dayWidth + 30) ($r.Top + 3) 0 (1.5 * $hour - 8)
    $opened = Until { Find 'Başlangıç saati' }
    $times = if ($opened) { (Find 'Başlangıç saati').GetCurrentPattern($value).Current.Value + '–' + (Find 'Bitiş saati').GetCurrentPattern($value).Current.Value }
    Check 'Boş alanda çekilen aralık yeni etkinlik açar' ($times -eq '14:00–15:30') $times

    (Find 'Başlık').GetCurrentPattern($value).SetValue('Deneme kaydı')
    Press 0x1B
    $asked = Until { Find 'Düzenlemeye dön' }
    Press 0x1B
    $kept = (Until { -not (Find 'Düzenlemeye dön') }) -and (Find 'Başlık').GetCurrentPattern($value).Current.Value -eq 'Deneme kaydı'
    Check 'Kaydedilmemiş değişiklik sorulur, Esc düzenlemeye döner' ($asked -and $kept)

    [Girdi]::Close($handle)
    Check 'Pencere kapanırken de sorar' ((Until { Find 'Düzenlemeye dön' }) -and -not $process.HasExited)
    Click 'Düzenlemeye dön'
    [void](Until { -not (Find 'Düzenlemeye dön') })
    Start-Sleep -Milliseconds 200

    Press 0x0D # başlık alanında Enter
    $want = Expected 'Deneme kaydı' 4 '14:00–15:30'
    Check 'Enter kaydeder' (Until { (When 'Deneme kaydı') -eq $want }) (When 'Deneme kaydı')

    Click 'Geri al'
    $undone = Until { -not (Block 'Deneme kaydı') }
    Check 'Geri al eklemeyi kaldırır' $undone
    Click 'Geri al'
    $want = Expected 'Koçluk' 5 '10:00–11:45'
    Check 'İkinci geri alma bir önceki boyutu getirir' (Until { (When 'Koçluk') -eq $want }) (When 'Koçluk')

    (Find 'Ay').GetCurrentPattern($select).Select()
    [void](Until { (Block 'Spor') -and (Find 'Ay').GetCurrentPattern($select).Current.IsSelected })
    Start-Sleep -Milliseconds 400
    $r = (Block 'Spor').Current.BoundingRectangle
    Drag ($r.Left + 30) ($r.Top + $r.Height / 2) (2 * ($r.Width + 9)) 0
    $want = Expected 'Spor' 2 '18:00–19:00'
    Check 'Ay görünümünde sürükleme günü değiştirir' (Until { (When 'Spor') -eq $want }) (When 'Spor')

    [Girdi]::Close($handle)
    Check 'Pencere tepsiye küçülür, Çıkış süreci bitirir' (Leave)

    Open
    $kept = (When 'Analiz') -eq (Expected 'Analiz' 4 '12:00–13:00') -and
        (When 'Koçluk') -eq (Expected 'Koçluk' 5 '10:00–11:45') -and
        (When 'Spor') -eq (Expected 'Spor' 2 '18:00–19:00') -and -not (Block 'Deneme kaydı')
    Check 'Yeniden açınca kayıtlar aynen durur' $kept "$(When 'Analiz'); $(When 'Koçluk')"
}
catch {
    Check 'Betik tamamlandı' $false $_.Exception.Message
}
finally {
    if ($process -and -not $process.HasExited) { Stop-Process -Id $process.Id; [void]$process.WaitForExit(3000) }
    [void][Girdi]::SetCursorPos($cursor.X, $cursor.Y)
    if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
}

$results | Format-Table -AutoSize -Wrap
$failed = @($results | Where-Object { $_.Sonuç -eq 'KALDI' }).Count
"$($results.Count - $failed)/$($results.Count) geçti"
exit $failed
