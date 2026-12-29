using Avalonia.Controls;
using Avalonia.Input;
using Planlayici.App;

namespace Planlayici.Mac;

public partial class EventEditorView : UserControl
{
    public EventEditorView()
    {
        InitializeComponent();
        this.WhenShown(FocusTitle);
    }

    public void FocusTitle() => TitleBox.FocusAtEnd();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        // Tek satırlı alanda Enter kaydeder; notta satır açar.
        if (!e.Handled && (e.IsSave(this) || e is { Key: Key.Enter, Source: TextBox { AcceptsReturn: false } }))
        {
            e.Handled = true;
            ((CalendarViewModel)DataContext!).Save.Execute(null);
        }
    }
}
