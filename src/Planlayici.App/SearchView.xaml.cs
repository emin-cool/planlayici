using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Planlayici.App;

public partial class SearchView : UserControl
{
    public SearchView()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                Dispatcher.BeginInvoke(FocusBox, DispatcherPriority.Input);
            }
        };
    }

    public void FocusBox()
    {
        Box.Focus();
        Box.SelectAll();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);

        // Aşağı ok kutudan ilk sonuca iner; Enter ilk sonucu açar.
        if (!ReferenceEquals(e.OriginalSource, Box) || Results.Items.Count == 0)
        {
            return;
        }

        if (e.Key == Key.Down)
        {
            e.Handled = Results.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            ((SearchResult)Results.Items[0]!).Open.Execute(null);
        }
    }
}
