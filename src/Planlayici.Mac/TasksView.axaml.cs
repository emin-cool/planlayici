using Avalonia.Controls;

namespace Planlayici.Mac;

public partial class TasksView : UserControl
{
    public TasksView() => InitializeComponent();

    public void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    /// <summary>Panel açıksa başlığa, değilse sayfaya odaklanır; kısayollar çalışmaya devam eder.</summary>
    public void FocusPage()
    {
        if (EditorPanel.IsVisible)
        {
            EditorPanel.FocusTitle();
        }
        else
        {
            Focus();
        }
    }
}
