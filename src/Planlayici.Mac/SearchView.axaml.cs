using Avalonia.Controls;
using Avalonia.Input;
using Planlayici.App;

namespace Planlayici.Mac;

public partial class SearchView : UserControl
{
    public SearchView()
    {
        InitializeComponent();
        this.WhenShown(FocusBox);
    }

    public void FocusBox()
    {
        Box.Focus();
        Box.SelectAll();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        // Enter ilk sonucu açar; sonuçlara Sekme ile inilir.
        if (e is { Handled: false, Key: Key.Enter } && ReferenceEquals(e.Source, Box)
            && DataContext is CalendarViewModel { SearchResults: [var first, ..] })
        {
            e.Handled = true;
            first.Open.Execute(null);
        }
    }
}
