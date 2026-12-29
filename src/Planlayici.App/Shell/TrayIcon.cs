using Planlayici.Core;
using System.Windows;
using System.Windows.Forms;

namespace Planlayici.App;

/// <summary>Bildirim alanındaki simge, menüsü ve bildirimler.</summary>
internal sealed class TrayIcon : IDisposable
{
    private const int LongestTip = 63;

    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu = new();
    private readonly ToolStripMenuItem _lock;
    private readonly ToolStripMenuItem _sync;
    private Action? _balloonClicked;

    public TrayIcon(string name, Action open, Action toggleLock, Action sync, Action exit)
    {
        ToolStripMenuItem Add(string text, Action action)
        {
            var item = new ToolStripMenuItem(text);
            item.Click += (_, _) => action();
            _menu.Items.Add(item);
            return item;
        }

        var first = Add(L.T("Aç"), open);
        first.Font = new System.Drawing.Font(first.Font, System.Drawing.FontStyle.Bold);
        _lock = Add(L.T("Düzenle"), toggleLock);
        _sync = Add(L.T("Eşitle"), sync);
        _menu.Items.Add(new ToolStripSeparator());
        Add(L.T("Çıkış"), exit);

        using var stream = System.Windows.Application.GetResourceStream(
            new Uri("pack://application:,,,/Planlayici.ico"))!.Stream;
        _icon = new NotifyIcon
        {
            Icon = new System.Drawing.Icon(stream, SystemInformation.SmallIconSize),
            Text = name[..Math.Min(name.Length, LongestTip)],
            ContextMenuStrip = _menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                open();
            }
        };
        _icon.BalloonTipClicked += (_, _) => _balloonClicked?.Invoke();
    }

    /// <param name="isLocked">Masaüstü paneli kapalıysa null.</param>
    public void ShowState(bool? isLocked, bool canSync)
    {
        _lock.Visible = isLocked is not null;
        _lock.Text = isLocked == false ? L.T("Kilitle") : L.T("Düzenle");
        _sync.Enabled = canSync;
        _sync.ToolTipText = canSync ? "" : L.T("Önce uygulamada Hesaplar sayfasından Google hesabını bağla.");
    }

    public void Notify(string title, string text, Action clicked)
    {
        _balloonClicked = clicked;
        _icon.ShowBalloonTip(10_000, title, text, ToolTipIcon.None);
    }

    public void Dispose()
    {
        _icon.Visible = false; // Yoksa simge, fare üstüne gelene kadar tepside kalır.
        _icon.Dispose();
        _menu.Dispose();
    }
}
