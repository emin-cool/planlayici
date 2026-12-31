using Avalonia;
using Avalonia.Controls;

namespace Planlayici.Mac;

public partial class SummaryView : UserControl
{
    private const double SideBySideWidth = 720;

    public SummaryView()
    {
        InitializeComponent();
        SizeChanged += (_, _) =>
        {
            var sideBySide = Bounds.Width >= SideBySideWidth;
            Columns.Width = Math.Min(Columns.MaxWidth, Math.Max(0, Bounds.Width - 58));
            Columns.ColumnDefinitions[1].Width = sideBySide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            Grid.SetColumn(TasksPart, sideBySide ? 1 : 0);
            Grid.SetRow(TasksPart, sideBySide ? 0 : 1);
            TasksPart.Margin = sideBySide ? new Thickness(56, 0, 0, 0) : new Thickness(0, 28, 0, 0);
        };
    }
}
