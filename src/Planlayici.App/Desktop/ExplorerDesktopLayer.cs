using System.Windows.Interop;
using System.Windows.Threading;
using static Planlayici.App.NativeMethods;

namespace Planlayici.App;

/// <summary>
/// Explorer'ın belgelenmemiş masaüstü yapısına dayanan tek yer.
/// <para>
/// Varsayımlar: kabuk penceresi "Progman" sınıfındadır, simgeleri tutan "SHELLDLL_DefView" onun ya da
/// üst düzey bir "WorkerW" penceresinin altındadır, Win+D bu pencereyi normal pencerelerin önüne alır.
/// </para>
/// <para>
/// Explorer'a yalnız okuma yapılır: ileti gönderilmez, SetParent veya sahiplik kurulmaz, kod yüklenmez.
/// Değişen tek şey kendi pencerelerimizin sırasıdır.
/// </para>
/// </summary>
internal sealed class ExplorerDesktopLayer : IDesktopLayer
{
    private readonly IntPtr _panel;
    private readonly IntPtr _overlay;
    private readonly HwndSource _marker;
    private readonly WinEventCallback _callback;
    private readonly IntPtr _hook;
    private readonly DispatcherTimer _settle;
    private bool _onDesktop;

    private ExplorerDesktopLayer(IntPtr panel, IntPtr overlay)
    {
        _panel = panel;
        _overlay = overlay;

        // Görünmez işaret hep en altta durur. Masaüstü işaretin önündeyse Win+D etkindir.
        _marker = new HwndSource(new HwndSourceParameters("PlanlayiciDesktopMarker")
        {
            WindowStyle = unchecked((int)0x80000000), // WS_POPUP, görünmez
            ExtendedWindowStyle = ToolWindowStyle | NoActivateStyle,
            Width = 0,
            Height = 0,
        });

        _settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _settle.Tick += (_, _) =>
        {
            _settle.Stop();
            Refresh();
        };

        _callback = OnForegroundChanged; // Temsilci, kanca yaşadıkça toplanmamalı.
        _hook = SetWinEventHook(
            ForegroundChangedEvent, ForegroundChangedEvent, IntPtr.Zero, _callback, 0, 0, OutOfContext);
    }

    /// <summary>Beklenen masaüstü yapısı yoksa null döner; çağıran normal pencereye geçer.</summary>
    public static ExplorerDesktopLayer? TryCreate(IntPtr panel, IntPtr overlay) =>
        FindIconHost() == IntPtr.Zero ? null : new ExplorerDesktopLayer(panel, overlay);

    public void SendToDesktop()
    {
        _onDesktop = true;
        Refresh();
    }

    public void BringForward()
    {
        _onDesktop = false;
        Place(_panel, InsertNotTopmost);
        Place(_overlay, InsertNotTopmost);
        Place(_panel, InsertAtTop);
    }

    public void Dispose()
    {
        _settle.Stop();
        UnhookWinEvent(_hook);
        _marker.Dispose();
    }

    private void OnForegroundChanged(
        IntPtr hook, uint eventType, IntPtr window, int objectId, int childId, uint thread, uint time)
    {
        Refresh();

        // Kabuk pencere sırasını olaydan sonra da değiştirebilir; bir kez daha bak.
        _settle.Stop();
        _settle.Start();
    }

    private void Refresh()
    {
        if (!_onDesktop)
        {
            return;
        }

        Place(_marker.Handle, InsertAtBottom);
        if (IsDesktopRaised())
        {
            Place(_panel, InsertTopmost);
            Place(_overlay, InsertTopmost);

            // Otomatik gizlenen görev çubuğu açıldığında panelin üstünde kalsın.
            var taskbar = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null);
            if (taskbar != IntPtr.Zero && (GetWindowLong(taskbar, ExtendedStyleIndex) & TopmostStyle) != 0)
            {
                Place(_overlay, taskbar);
                Place(_panel, _overlay);
            }
        }
        else
        {
            Place(_overlay, InsertAtBottom);
            Place(_panel, InsertAtBottom);
        }
    }

    private bool IsDesktopRaised()
    {
        var host = FindIconHost();
        for (var window = GetTopWindow(IntPtr.Zero); window != IntPtr.Zero; window = GetWindow(window, GetWindowNext))
        {
            if (window == host)
            {
                return true;
            }

            if (window == _marker.Handle)
            {
                return false;
            }
        }

        return false;
    }

    private static IntPtr FindIconHost()
    {
        var shell = GetShellWindow();
        if (HostsIcons(shell))
        {
            return shell;
        }

        // Eski Windows sürümlerinde simgeler üst düzey bir WorkerW altına taşınabilir.
        for (var worker = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "WorkerW", null);
             worker != IntPtr.Zero;
             worker = FindWindowEx(IntPtr.Zero, worker, "WorkerW", null))
        {
            if (HostsIcons(worker))
            {
                return worker;
            }
        }

        return IntPtr.Zero;
    }

    private static bool HostsIcons(IntPtr window) =>
        window != IntPtr.Zero && FindWindowEx(window, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero;

    private static void Place(IntPtr window, IntPtr insertAfter) =>
        SetWindowPos(window, insertAfter, 0, 0, 0, 0, OrderOnly);
}
