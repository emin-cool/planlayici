<#
Masaüstü panelini, tepsiye küçülmeyi ve tek süreç davranışını demo verisiyle dener; boşta işlemci ve
bellek ölçer. Fareye ve klavyeye dokunmaz, odağı almaz, ekran görüntüsü çekmez, Explorer'a ileti göndermez.
Win+D, Explorer'ın yeniden başlaması ve ikinci ekran elle denenir: docs/ELLE-KONTROL.md.
Veri ve ayarlar geçici klasördedir. Yaklaşık 25 saniye sürer.
#>
param([string]$Uygulama = "$PSScriptRoot\..\src\Planlayici.App\bin\Debug\net10.0-windows\Planlayici.App.exe")

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public static class Masa
{
    public delegate bool EnumProc(IntPtr window, IntPtr parameter);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr parameter);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder text, int size);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr wide, IntPtr extra);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

    public static int Style(IntPtr window) { return GetWindowLong(window, -20); }
    public static string Owner(IntPtr window) { uint p; GetWindowThreadProcessId(window, out p); return p.ToString(); }
    public static string Class(IntPtr window) { var s = new StringBuilder(256); GetClassName(window, s, 256); return s.ToString(); }

    // Üstten alta görünen pencereler.
    public static List<IntPtr> Shown()
    {
        var list = new List<IntPtr>();
        EnumWindows((w, p) =>
        {
            int cloaked; DwmGetWindowAttribute(w, 14, out cloaked, 4);
            if (IsWindowVisible(w) && !IsIconic(w) && cloaked == 0) list.Add(w);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    public static IntPtr Find(uint process, string title)
    {
        var found = IntPtr.Zero;
        EnumWindows((w, p) =>
        {
            if (Owner(w) != process.ToString()) return true;
            var s = new StringBuilder(256); GetWindowText(w, s, 256);
            if (s.ToString() != title) return true;
            found = w;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    public static void Escape(IntPtr window)
    {
        PostMessage(window, 0x0100, (IntPtr)0x1B, (IntPtr)1);
        PostMessage(window, 0x0101, (IntPtr)0x1B, (IntPtr)unchecked((int)0xC0000001));
    }
}
'@

$element = [Windows.Automation.AutomationElement]
$invoke = [Windows.Automation.InvokePattern]::Pattern
$toggle = [Windows.Automation.TogglePattern]::Pattern
$select = [Windows.Automation.SelectionItemPattern]::Pattern
$results = New-Object System.Collections.Generic.List[object]
function Check([string]$name, [bool]$ok, [string]$detail = '') {
    $results.Add([pscustomobject]@{ Sonuç = $(if ($ok) { 'GEÇTİ' } else { 'KALDI' }); Kontrol = $name; Ayrıntı = $detail })
}
function Until([scriptblock]$test, [int]$times = 60) {
    foreach ($i in 1..$times) { if (& $test) { return $true }; Start-Sleep -Milliseconds 50 }
    return $false
}
function Find($window, [string]$name) {
    $element::FromHandle($window).FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition $element::NameProperty, $name))
}
function Box($window, [string]$title) { # görevin onay kutusu; adı "görev: tamamlandı" biçimindedir
    $condition = New-Object Windows.Automation.AndCondition @(
        (New-Object Windows.Automation.PropertyCondition $element::ControlTypeProperty, ([Windows.Automation.ControlType]::CheckBox)),
        (New-Object Windows.Automation.PropertyCondition $element::NameProperty, "${title}: tamamlandı"))
    $element::FromHandle($window).FindFirst('Descendants', $condition)
}
function State($box) { if ($box) { "$($box.GetCurrentPattern($toggle).Current.ToggleState)" } }

$folder = Join-Path ([IO.Path]::GetTempPath()) "planlayici-dogrula-$([Guid]::NewGuid().ToString('N'))"
[void](New-Item -ItemType Directory $folder)
[IO.File]::WriteAllText("$folder\ayar.json", '{}')
$arguments = "--demo --veri-klasoru `"$folder`" --ayar-dosyasi `"$folder\ayar.json`""
$transparent = 0x20
try {
    $before = [Masa]::GetForegroundWindow()
    $process = Start-Process $Uygulama "$arguments --tepside" -PassThru
    [void](Until { $script:panel = [Masa]::Find($process.Id, 'Planlayıcı masaüstü'); $panel -ne [IntPtr]::Zero -and [Masa]::IsWindowVisible($panel) } 200)
    $clicks = [Masa]::Find($process.Id, 'Planlayıcı masaüstü tıklama alanı')
    Start-Sleep -Milliseconds 800
    $main = [Masa]::Find($process.Id, 'Planlayıcı – demo')
    Check '--tepside yalnız paneli açar' ($panel -ne [IntPtr]::Zero -and ($main -eq [IntPtr]::Zero -or -not [Masa]::IsWindowVisible($main)))
    $front = [Masa]::GetForegroundWindow()
    Check 'Panel odağı almaz' ([Masa]::Owner($front) -ne "$($process.Id)") "önde: $([Masa]::Class($front))"
    Check 'Kilitliyken panel tıklamayı masaüstüne bırakır' (([Masa]::Style($panel) -band $transparent) -and $clicks -ne [IntPtr]::Zero)

    $order = [Masa]::Shown()
    $below = @($order | Select-Object -Skip ($order.IndexOf($panel) + 1) | Where-Object {
        [Masa]::Class($_) -notin 'Progman', 'WorkerW' -and (Get-Process -Id ([int][Masa]::Owner($_))).ProcessName -ne 'Planlayici.App' })
    Check 'Panel bütün uygulama pencerelerinin altında' ($below.Count -eq 0) "altta kalan: $($below.Count)"

    $second = Start-Process $Uygulama $arguments -PassThru
    Check 'İkinci açılış yeni süreç bırakmaz, pencereyi gösterir' ($second.WaitForExit(8000) -and (Until { $script:main = [Masa]::Find($process.Id, 'Planlayıcı – demo'); $main -ne [IntPtr]::Zero -and [Masa]::IsWindowVisible($main) }))

    Start-Sleep -Milliseconds 500
    (Find $main 'Yapılacaklar').GetCurrentPattern($select).Select()
    $title = 'Uğrak taslağını çiz'
    [void](Until { Box $main $title })
    (Box $panel $title).GetCurrentPattern($toggle).Toggle()
    Check 'Kilitli paneldeki tik uygulamada görünür' (Until { (State (Box $main $title)) -eq 'On' })
    (Box $main $title).GetCurrentPattern($toggle).Toggle()
    Check 'Uygulamadaki tik panelde görünür' (Until { (State (Box $panel $title)) -eq 'Off' })

    (Find $panel 'Düzenlemeyi aç').GetCurrentPattern($invoke).Invoke()
    Check 'Kilit simgesi düzenlemeyi açar' (Until { -not ([Masa]::Style($panel) -band $transparent) })
    Start-Sleep -Milliseconds 300
    (Find $panel 'Yeni görev').GetCurrentPattern($invoke).Invoke()
    $opened = Until { Find $panel 'Kaydet' }
    [Masa]::Escape($panel)
    $closed = Until { -not (Find $panel 'Kaydet') }
    $editing = -not ([Masa]::Style($panel) -band $transparent)
    [Masa]::Escape($panel)
    Check 'Esc önce düzenleyiciyi kapatır, sonra kilitler' ($opened -and $closed -and $editing -and (Until { [Masa]::Style($panel) -band $transparent }))

    [void]$element::FromHandle($main).GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close()
    Check 'Pencere kapanınca tepside kalır' ((Until { -not [Masa]::IsWindowVisible($main) }) -and -not $process.HasExited)

    Start-Sleep -Seconds 2
    $process.Refresh(); $start = $process.TotalProcessorTime.TotalSeconds
    Start-Sleep -Seconds 10
    $process.Refresh(); $busy = ($process.TotalProcessorTime.TotalSeconds - $start) * 10
    Check 'Boşta işlemci: tek çekirdeğin %2''sinden az' ($busy -lt 2) ('%{0:0.00} çekirdek, {1:0} MB özel bellek' -f $busy, ($process.PrivateMemorySize64 / 1MB))

    Start-Process $Uygulama "$arguments --kapat" -Wait
    Check 'Çıkış süreci ve paneli kapatır' ($process.WaitForExit(5000) -and [Masa]::Find($process.Id, 'Planlayıcı masaüstü') -eq [IntPtr]::Zero)
}
catch {
    Check 'Betik tamamlandı' $false "$($_.Exception.Message) (satır $($_.InvocationInfo.ScriptLineNumber))"
}
finally {
    if ($process -and -not $process.HasExited) { Stop-Process -Id $process.Id; [void]$process.WaitForExit(3000) }
    Remove-Item $folder -Recurse -Force
}

$results | Format-Table -AutoSize -Wrap
$failed = @($results | Where-Object { $_.Sonuç -eq 'KALDI' }).Count
"$($results.Count - $failed)/$($results.Count) geçti"
exit $failed
