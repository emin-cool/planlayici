using Avalonia;
using Avalonia.Controls;

namespace Planlayici.Mac;

public partial class SummaryView : UserControl
{
    private const double ChartWidth = 518;
    private const double SideBySideWidth = 860;
    private const double PageMargin = 58; // Kaydırma çubuğuyla birlikte.

    public SummaryView()
    {
        InitializeComponent();
        SizeChanged += (_, _) =>
        {
            var sideBySide = Bounds.Width >= SideBySideWidth;
            Columns.Width = Math.Min(Columns.MaxWidth, Math.Max(0, Bounds.Width - PageMargin));
            ChartPart.Width = Math.Min(ChartWidth, Columns.Width);
            Columns.ColumnDefinitions[0].Width = sideBySide ? new GridLength(ChartWidth) : new GridLength(1, GridUnitType.Star);
            Columns.ColumnDefinitions[1].Width = sideBySide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            Place(ColorsPart, sideBySide, column: 1, row: 0, stackedRow: 1);
            Place(FinishedPart, sideBySide, column: 0, row: 1, stackedRow: 2);
            Place(LeftPart, sideBySide, column: 1, row: 1, stackedRow: 3);
        };
    }

    private static void Place(Control part, bool sideBySide, int column, int row, int stackedRow)
    {
        Grid.SetColumn(part, sideBySide ? column : 0);
        Grid.SetRow(part, sideBySide ? row : stackedRow);
        part.Margin = new Thickness(sideBySide && column == 1 ? 56 : 0, 0, 0, sideBySide ? 0 : 28);
    }
}
