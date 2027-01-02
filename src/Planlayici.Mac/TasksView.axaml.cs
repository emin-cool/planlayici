using Avalonia.Controls;

namespace Planlayici.Mac;

public partial class TasksView : UserControl
{
    /// <summary>Bundan dar listede bilgiler başlığın sağına sığmaz, altına iner.</summary>
    private const double WideWidth = 560;

    public TasksView()
    {
        InitializeComponent();
        Rows.SizeChanged += (_, _) => Rows.Classes.Set("narrow", Rows.Bounds.Width < WideWidth);
    }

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
