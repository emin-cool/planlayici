using System.Windows.Controls;

namespace Planlayici.App;

/// <summary>Etkinliğe basınca yanında açılan kart; yerini pencere belirler.</summary>
public partial class EventCardView : UserControl
{
    public EventCardView() => InitializeComponent();

    /// <summary>Enter'a yeniden basınca düzenleme açılsın.</summary>
    public void FocusEdit() => EditButton.Focus();
}
