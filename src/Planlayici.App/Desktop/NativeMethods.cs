using System.Runtime.InteropServices;

namespace Planlayici.App;

internal static class NativeMethods
{
    public const int ExtendedStyleIndex = -20;
    public const int TopmostStyle = 0x00000008;
    public const int TransparentStyle = 0x00000020;
    public const int ToolWindowStyle = 0x00000080;
    public const int NoActivateStyle = 0x08000000;

    public const uint GetWindowNext = 2;

    public static readonly IntPtr InsertAtTop = IntPtr.Zero;
    public static readonly IntPtr InsertAtBottom = new(1);
    public static readonly IntPtr InsertTopmost = new(-1);
    public static readonly IntPtr InsertNotTopmost = new(-2);

    // SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_NOOWNERZORDER
    public const uint OrderOnly = 0x0001 | 0x0002 | 0x0010 | 0x0200;

    // SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER
    public const uint PlacementOnly = 0x0004 | 0x0010 | 0x0200;

    public const uint ForegroundChangedEvent = 0x0003;
    public const uint OutOfContext = 0x0000;

    public const int HotkeyMessage = 0x0312;
    public const uint NoRepeatModifier = 0x4000;

    public delegate void WinEventCallback(
        IntPtr hook, uint eventType, IntPtr window, int objectId, int childId, uint thread, uint time);

    public const uint TaskbarStateQuery = 4;
    public const uint TaskbarPositionQuery = 5;
    public const int TaskbarAutoHides = 1;

    [StructLayout(LayoutKind.Sequential)]
    public struct AppBarData
    {
        public int Size;
        public IntPtr Window;
        public uint CallbackMessage;
        public uint Edge; // 0 sol, 1 üst, 2 sağ, 3 alt
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public IntPtr Parameter;
    }

    /// <summary>Belgelenmiş görev çubuğu sorgusu; yalnız okuma iletileriyle kullanılır.</summary>
    [DllImport("shell32.dll")]
    public static extern nint SHAppBarMessage(uint message, ref AppBarData data);

    /// <summary>Tam ekran uygulama, oyun, sunum ya da kilitli ekran varken bildirim gösterilmez. Yalnız okur.</summary>
    public static bool CanInterrupt()
    {
        const int accepts = 5;
        const int quietHour = 6;
        const int storeApp = 7;
        return SHQueryUserNotificationState(out var state) != 0 || state is accepts or quietHour or storeApp;
    }

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);

    /// <summary>Yalnız okur; duvar kâğıdını değiştiren bir çağrı yoktur.</summary>
    public static string? WallpaperPath()
    {
        const uint readWallpaper = 0x0073;
        var path = new System.Text.StringBuilder(1024);
        return SystemParametersInfo(readWallpaper, (uint)path.Capacity, path, 0) ? path.ToString() : null;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint size, System.Text.StringBuilder value, uint flags);

    /// <summary>Explorer yeniden başlayınca üst düzey pencerelere yayımlanan ileti.</summary>
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegisterWindowMessageW")]
    public static extern int RegisterWindowMessage(string name);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool AllowSetForegroundWindow(int process);

    [DllImport("user32.dll")]
    public static extern IntPtr MonitorFromPoint(System.Drawing.Point point, uint flags);

    [DllImport("shcore.dll")]
    public static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);

    [DllImport("user32.dll")]
    public static extern IntPtr GetShellWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? className, string? title);

    [DllImport("user32.dll")]
    public static extern IntPtr GetTopWindow(IntPtr parent);

    [DllImport("user32.dll")]
    public static extern IntPtr GetWindow(IntPtr window, uint command);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    /// <summary>İşlenen iletinin fiziksel ekran konumu: alt 16 bit x, üst 16 bit y (işaretli).</summary>
    [DllImport("user32.dll")]
    public static extern uint GetMessagePos();

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    public static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    public static extern int SetWindowLong(IntPtr window, int index, int value);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    public static extern IntPtr SetWinEventHook(
        uint eventMin, uint eventMax, IntPtr module, WinEventCallback callback, uint process, uint thread, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnhookWinEvent(IntPtr hook);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnregisterHotKey(IntPtr window, int id);
}
