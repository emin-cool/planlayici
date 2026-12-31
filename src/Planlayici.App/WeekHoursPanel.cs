using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Saat çizgilerini çizer ve etkinlikleri saat, süre ve çakışma sütununa göre yerleştirir.</summary>
internal sealed class WeekHoursPanel : Panel
{
    public const double GutterWidth = 64;
    public const double VerticalInset = 12;

    private static readonly double[] HaloWidths = [7, 5, 3, 1.5];

    // Çizim fırçaları özellik olduğu için tema değişince ızgara kendiliğinden yeniden çizilir.
    private static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register(
        "LineBrush", typeof(Brush), typeof(WeekHoursPanel),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty LabelBrushProperty = DependencyProperty.Register(
        "LabelBrush", typeof(Brush), typeof(WeekHoursPanel),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty HaloBrushProperty = DependencyProperty.Register(
        "HaloBrush", typeof(Brush), typeof(WeekHoursPanel),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public WeekHoursPanel()
    {
        SetResourceReference(LineBrushProperty, "GridLine");
        SetResourceReference(LabelBrushProperty, "TextPrimary");
        SetResourceReference(HaloBrushProperty, GlassLook.HaloBrushKey);
    }

    public IReadOnlyList<DateOnly> Days { get; set; } = [];

    public int StartHour { get; set; }

    public int EndHour { get; set; } = 24;

    /// <summary>Boşsa saatler eldeki yüksekliğe sığdırılır.</summary>
    public double? HourHeight { get; set; }

    public double OffsetOfHour(int hour) => (hour - StartHour) * (HourHeight ?? 0);

    /// <summary>Saat sütununun solundaysa null; sağa taşan nokta son güne sayılır.</summary>
    public int? DayIndexAt(double x) => x < GutterWidth || Days.Count == 0
        ? null
        : Math.Min((int)((x - GutterWidth) / DayWidth(RenderSize.Width)), Days.Count - 1);

    /// <summary>Gece yarısından itibaren dakika; görünen aralığın dışına taşabilir.</summary>
    public double MinuteAt(double y) =>
        ((y - VerticalInset) / HourHeightFor(RenderSize.Height) + StartHour) * 60;

    public double TopOf(EventPlacement placement) => SlotOf(placement, RenderSize).Top;

    protected override Size MeasureOverride(Size available)
    {
        var height = HourHeight is { } hourHeight
            ? (EndHour - StartHour) * hourHeight + 2 * VerticalInset
            : double.IsInfinity(available.Height) ? 600 : available.Height;
        var size = new Size(double.IsInfinity(available.Width) ? 700 : available.Width, height);

        foreach (EventBlock block in InternalChildren)
        {
            block.Measure(SlotOf(block.Placement!, size).Size);
        }

        return size;
    }

    protected override Size ArrangeOverride(Size final)
    {
        foreach (EventBlock block in InternalChildren)
        {
            block.Arrange(SlotOf(block.Placement!, final));
        }

        return final;
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var line = new Pen((Brush)GetValue(LineBrushProperty), 1);
        line.Freeze();
        var labelBrush = (Brush)GetValue(LabelBrushProperty);
        var typeface = new Typeface((FontFamily)FindResource("UiFont"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var hourHeight = HourHeightFor(RenderSize.Height);

        // Tam arka plan: boş saatler de fare tekerleğini alır.
        drawing.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));

        for (var hour = StartHour; hour <= EndHour; hour += 2)
        {
            var y = Math.Round(VerticalInset + (hour - StartHour) * hourHeight) + 0.5;
            drawing.DrawLine(line, new Point(GutterWidth, y), new Point(RenderSize.Width, y));

            var label = new FormattedText(
                $"{hour % 24:00}:00", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 14, labelBrush, pixelsPerDip);
            var place = new Point(GutterWidth - 16 - label.Width, y - label.Height / 2);
            if (GetValue(HaloBrushProperty) is Brush halo)
            {
                // Izgaraya efekt verilirse etkinlikler de bulanır; hale burada kalınlaşan çizgilerle çizilir.
                var outline = label.BuildGeometry(place);
                foreach (var width in HaloWidths)
                {
                    var pen = new Pen(halo, width) { LineJoin = PenLineJoin.Round };
                    pen.Freeze();
                    drawing.DrawGeometry(null, pen, outline);
                }
            }

            drawing.DrawText(label, place);
        }

        var dayWidth = DayWidth(RenderSize.Width);
        for (var day = 0; day < Days.Count; day++)
        {
            var x = Math.Round(GutterWidth + day * dayWidth) + 0.5;
            drawing.DrawLine(line, new Point(x, 0), new Point(x, RenderSize.Height));
        }
    }

    private double HourHeightFor(double totalHeight) =>
        HourHeight ?? Math.Max(0, (totalHeight - 2 * VerticalInset) / (EndHour - StartHour));

    private double DayWidth(double totalWidth) => Math.Max(0, totalWidth - GutterWidth) / Math.Max(1, Days.Count);

    private Rect SlotOf(EventPlacement placement, Size size)
    {
        const double gap = 4;
        var hourHeight = HourHeightFor(size.Height);
        var start = Math.Max(placement.StartMinute, StartHour * 60);
        var end = Math.Min(placement.EndMinute, EndHour * 60);
        var dayWidth = DayWidth(size.Width);
        var columnWidth = Math.Max(0, dayWidth - 2 * gap) / placement.ColumnCount;
        var dayIndex = placement.Day.DayNumber - Days[0].DayNumber;

        return new Rect(
            GutterWidth + dayIndex * dayWidth + gap + placement.Column * columnWidth,
            VerticalInset + (start / 60.0 - StartHour) * hourHeight + 1,
            Math.Max(0, columnWidth - (placement.ColumnCount > 1 ? 2 : 0)),
            Math.Max(0, (end - start) / 60.0 * hourHeight - 2));
    }
}
