using System.Windows.Controls;
using System.Windows.Threading;

namespace Planlayici.App;

public partial class QuickAddView : UserControl
{
    public QuickAddView()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                Dispatcher.BeginInvoke(() => Entry.Focus(), DispatcherPriority.Input);
            }
        };
    }
}
