using System.Media;
using System.Windows;
using System.Windows.Interop;

namespace Planlayici.App;

/// <summary>Hatırlatmaların ekranın sağ altındaki penceresi. Kart yokken gizlidir.</summary>
public sealed partial class ReminderWindow : Window
{
    private readonly ReminderCards _cards;

    public ReminderWindow(ReminderCards cards)
    {
        _cards = cards;
        DataContext = cards;
        InitializeComponent();
        SizeChanged += (_, _) => Place();
        cards.Cards.CollectionChanged += (_, _) =>
        {
            if (cards.Cards.Count == 0)
            {
                Hide();
            }
            else if (!IsVisible)
            {
                Show();
                Place();
            }
        };
    }

    /// <summary>Süresi gelenleri gösterir. Tam ekran uygulama ve sunum sırasında bekletir.</summary>
    public void Tick()
    {
        if (_cards.Tick(NativeMethods.CanInterrupt()))
        {
            SystemSounds.Asterisk.Play();
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // Tıklanınca da öne geçmez; Alt+Tab listesinde görünmez.
        var handle = new WindowInteropHelper(this).Handle;
        var style = NativeMethods.GetWindowLong(handle, NativeMethods.ExtendedStyleIndex);
        _ = NativeMethods.SetWindowLong(
            handle, NativeMethods.ExtendedStyleIndex, style | NativeMethods.ToolWindowStyle | NativeMethods.NoActivateStyle);
    }

    private void Place()
    {
        var area = SystemParameters.WorkArea;
        (Left, Top) = (area.Right - ActualWidth, area.Bottom - ActualHeight);
        MaxHeight = area.Height;
    }
}
