using System.Windows.Controls;

namespace Planlayici.App;

public partial class PanelView : UserControl
{
    public PanelView()
    {
        InitializeComponent();
        LockButton.Click += (_, _) => ((DesktopViewModel)DataContext).ToggleLock();
        Week.EventActivated += item => Calendar.Open(item);
        Week.EventMoved += (item, start, end) => Calendar.Move(item, start, end);
        Week.RangeRequested += (start, end) => Calendar.Add(start, end);
    }

    private CalendarViewModel Calendar => ((DesktopViewModel)DataContext).Calendar;
}
