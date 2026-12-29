using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Planlayici.App;

public partial class EventEditorView : UserControl
{
    public EventEditorView()
    {
        InitializeComponent();

        // Görünür olur olmaz odak verilemez; yerleşimden sonraya bırak.
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                Dispatcher.BeginInvoke(FocusTitle, DispatcherPriority.Input);
            }
        };
    }

    public void FocusTitle()
    {
        TitleBox.Focus();
        TitleBox.CaretIndex = TitleBox.Text.Length;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        // Tek satırlı alanda Enter kaydeder; notta satır açar (TextBox olayı kendisi tüketir).
        if (e is { Handled: false, Key: Key.Enter, OriginalSource: TextBox })
        {
            e.Handled = true;
            ((CalendarViewModel)DataContext).Save.Execute(null);
        }
    }
}
