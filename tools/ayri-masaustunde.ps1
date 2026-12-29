<#
Verilen denetim betiğini ayrı ve görünmeyen bir Windows masaüstünde çalıştırır: açılan pencereler ekrana gelmez,
odağı almaz, bastığın tuşlar da denetime karışmaz. Gerçek fare kullanan takvim-dogrula.ps1 burada çalışmaz.
Örnek: tools\ayri-masaustunde.ps1 -Betik gorev-dogrula.ps1
#>
param([Parameter(Mandatory)][string]$Betik, [string]$Uygulama = "$PSScriptRoot\..\src\Planlayici.App\bin\Debug\net10.0-windows\Planlayici.App.exe")
$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

public static class AyriMasaustu
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Startup { public int Size; public string R1, Desktop, Title; public int X, Y, W, H, CW, CH, Fill, Flags; public short Show, R2; public IntPtr R3, In, Out, Err; }
    [StructLayout(LayoutKind.Sequential)] struct Info { public IntPtr Process, Thread; public int Pid, Tid; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr security);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcess(string app, StringBuilder command, IntPtr a, IntPtr b, bool inherit, uint flags, IntPtr environment, string folder, ref Startup startup, out Info info);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr process, out int code);
    [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr process, uint code);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

    public static int Run(string command)
    {
        var name = "Planlayici-" + Guid.NewGuid().ToString("N");
        var desktop = CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, 0x01FF, IntPtr.Zero);
        if (desktop == IntPtr.Zero) throw new Win32Exception();
        try
        {
            var startup = new Startup { Desktop = name };
            startup.Size = Marshal.SizeOf(typeof(Startup));
            Info info;
            if (!CreateProcess(null, new StringBuilder(command), IntPtr.Zero, IntPtr.Zero, false, 0x08000000, IntPtr.Zero, null, ref startup, out info)) throw new Win32Exception();
            try
            {
                if (WaitForSingleObject(info.Process, 120000) != 0) { TerminateProcess(info.Process, 1); return -1; }
                int code; GetExitCodeProcess(info.Process, out code);
                return code;
            }
            finally { CloseHandle(info.Thread); CloseHandle(info.Process); }
        }
        finally { CloseDesktop(desktop); }
    }
}
'@
$output = Join-Path ([IO.Path]::GetTempPath()) "planlayici-$([Guid]::NewGuid().ToString('N')).txt"
$exe = (Resolve-Path $Uygulama).Path
$inner = "& '$($PSScriptRoot.Replace("'", "''"))\$Betik' -Uygulama '$($exe.Replace("'", "''"))' | Out-File -Encoding utf8 -Width 200 '$output'; exit `$LASTEXITCODE"
$encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($inner))
try {
    $code = [AyriMasaustu]::Run("powershell.exe -NoProfile -ExecutionPolicy Bypass -EncodedCommand $encoded")
    if (Test-Path $output) { Get-Content $output -Encoding UTF8 }
    exit $code
}
finally { Remove-Item $output -ErrorAction SilentlyContinue }
