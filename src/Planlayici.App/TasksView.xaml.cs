using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Planlayici.App;

public partial class TasksView : UserControl
{
    /// <summary>Bundan dar listede bilgiler başlığın sağına sığmaz, altına iner.</summary>
    private const double WideWidth = 560;

    public static readonly DependencyProperty IsWideProperty = DependencyProperty.Register(
        nameof(IsWide), typeof(bool), typeof(TasksView), new PropertyMetadata(true));

    public TasksView()
    {
        InitializeComponent();
        Rows.SizeChanged += (_, _) => IsWide = Rows.ActualWidth >= WideWidth;
        EditorPanel.IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && !EditorPanel.IsVisible)
            {
                Dispatcher.BeginInvoke(FocusPage, DispatcherPriority.Input);
            }
        };
    }

    public bool IsWide
    {
        get => (bool)GetValue(IsWideProperty);
        set => SetValue(IsWideProperty, value);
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

    /// <summary>
    /// Boşlukla tamamlanan görev listenin altına iner; odak kaybolmasın, aynı sıraya gelen göreve geçsin.
    /// </summary>
    private void OnRowKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space || e.OriginalSource is not CheckBox { DataContext: TaskRowViewModel row })
        {
            return;
        }

        var index = Rows.Items.IndexOf(row);
        Dispatcher.BeginInvoke(
            () =>
            {
                var next = Rows.ItemContainerGenerator.ContainerFromIndex(Math.Min(index, Rows.Items.Count - 1));
                if (next is null || FindCheckBox(next)?.Focus() != true)
                {
                    FocusPage();
                }
            },
            DispatcherPriority.Input);
    }

    private static CheckBox? FindCheckBox(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child as CheckBox ?? FindCheckBox(child)) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
