using Avalonia.Controls;
using Avalonia.Input;
using Planlayici.App;

namespace Planlayici.Mac;

public partial class TaskEditorView : UserControl
{
    public TaskEditorView()
    {
        InitializeComponent();
        this.WhenShown(FocusTitle);
        PlanFields.WhenShown(() => PlanDate.Focus());
    }

    public void FocusTitle() => TitleBox.FocusAtEnd();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
        {
            return;
        }

        // Tek satırlı alanda Enter kaydeder, alt görev satırında ekler; notta satır açar.
        var tasks = (TasksViewModel)DataContext!;
        if (e.IsSave(this))
        {
            e.Handled = true;
            tasks.Save.Execute(null);
        }
        else if (e is { Key: Key.Enter, Source: TextBox { AcceptsReturn: false } box })
        {
            e.Handled = true;
            if (box == NewSubtaskBox && !string.IsNullOrWhiteSpace(box.Text))
            {
                tasks.Editor?.AddSubtask.Execute(null);
            }
            else
            {
                tasks.Save.Execute(null);
            }
        }
    }
}
