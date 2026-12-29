using Avalonia.Controls;
using Avalonia.Input;
using Planlayici.App;

namespace Planlayici.Mac;

public partial class QuickAddView : UserControl
{
    public QuickAddView()
    {
        InitializeComponent();
        this.WhenShown(() => Entry.Focus());
        Entry.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                (DataContext as QuickAddViewModel)?.Submit.Execute(null);
            }
        };
    }
}
