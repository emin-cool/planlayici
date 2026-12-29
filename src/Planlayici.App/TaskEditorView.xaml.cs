using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Planlayici.App;

public partial class TaskEditorView : UserControl
{
    public TaskEditorView()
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
        PlanFields.IsVisibleChanged += (_, _) =>
        {
            if (PlanFields.IsVisible)
            {
                Dispatcher.BeginInvoke(PlanDate.Focus, DispatcherPriority.Input);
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

        // Tek satırlı alanda Enter kaydeder, alt görev satırında ekler; notta satır açar.
        if (e is not { Handled: false, Key: Key.Enter, OriginalSource: TextBox box })
        {
            return;
        }

        e.Handled = true;
        var tasks = (TasksViewModel)DataContext;
        if (box == NewSubtaskBox && box.Text.Trim().Length > 0)
        {
            tasks.Editor?.AddSubtask.Execute(null);
        }
        else
        {
            tasks.Save.Execute(null);
        }
    }
}
