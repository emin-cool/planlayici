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

    private static readonly DependencyProperty QuietLabelBrushProperty = DependencyProperty.Register(
        "QuietLabelBrush", typeof(Brush), typeof(WeekHoursPanel),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty NowBrushProperty = DependencyProperty.Register(
        "NowBrush", typeof(Brush), typeof(WeekHoursPanel),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly NowLine _now = new();

    public WeekHoursPanel()
    {
        SetResourceReference(LineBrushProperty, "GridLine");
        SetResourceReference(LabelBrushProperty, "TextPrimary");
        SetResourceReference(HaloBrushProperty, GlassLook.HaloBrushKey);
        SetResourceReference(QuietLabelBrushProperty, "TextSecondary");
        SetResourceReference(NowBrushProperty, "Accent");
    }

    public IReadOnlyList<DateOnly> Days { get; set; } = [];

    public int StartHour { get; set; }

    public int EndHour { get; set; } = 24;

    /// <summary>
    /// Masaüstü panelinin sade ızgarası: iki saatte bir etiket, şu anki saatte yalnız çizgi. Pencerede her saatin
    /// etiketi vardır, şu anki saat kenarda yazar ve çizgisi geçen günlerde soluk sürer.
    /// </summary>
    public bool IsPlain { get; set; }

    /// <summary>Boşsa saatler eldeki yüksekliğe sığdırılır.</summary>
    public double? HourHeight { get; set; }

    /// <summary>Şu an; gün görünmüyorsa çizgi yoktur.</summary>
    public DateTime? Now
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                ShowNow();
            }
        }
    }

    public IEnumerable<EventBlock> Blocks => InternalChildren.OfType<EventBlock>();

    /// <summary>Etkinlikleri yeniler; şu anki saatin çizgisi en üstte kalır.</summary>
    public void Replace(IEnumerable<EventBlock> blocks)
    {
        InternalChildren.Clear();
        foreach (var block in blocks)
        {
            InternalChildren.Add(block);
        }

        InternalChildren.Add(_now);
        ShowNow();
        InvalidateMeasure();
        InvalidateVisual();
    }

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

        foreach (var block in Blocks)
        {
            var slot = SlotOf(block.Placement!, size).Size;
            block.Fit(slot.Width, slot.Height);
            block.Measure(slot);
        }

        _now.Measure(size);

        return size;
    }

    protected override Size ArrangeOverride(Size final)
    {
        foreach (var block in Blocks)
        {
            block.Arrange(SlotOf(block.Placement!, final));
        }

        if (Now is { } now && InternalChildren.Contains(_now))
        {
            const double height = NowLine.DotSize + 2;
            var dayWidth = DayWidth(final.Width);
            var y = NowOffset(now, final.Height);
            _now.DayLeft = GutterWidth + (DayIndexOf(now) * dayWidth);
            _now.Arrange(_now.Label is not null
                ? new Rect(0, Math.Round(y - (NowLine.LabelHeight / 2)), GutterWidth + ((DayIndexOf(now) + 1) * dayWidth), NowLine.LabelHeight)
                : new Rect(
                    Math.Max(0, GutterWidth + (DayIndexOf(now) * dayWidth) - (NowLine.DotSize / 2)),
                    Math.Round(y - (height / 2)),
                    dayWidth + (NowLine.DotSize / 2),
                    height));
        }

        return final;
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var line = new Pen((Brush)GetValue(LineBrushProperty), 1);
        line.Freeze();
        var labelBrush = (Brush)GetValue(IsPlain ? LabelBrushProperty : QuietLabelBrushProperty);
        var typeface = new Typeface((FontFamily)FindResource("UiFont"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var hourHeight = HourHeightFor(RenderSize.Height);

        // Tam arka plan: boş saatler de fare tekerleğini alır.
        drawing.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));

        double? nowOffset = !IsPlain && _now.Visibility == Visibility.Visible && Now is { } shown ? NowOffset(shown, RenderSize.Height) : null;
        for (var hour = StartHour; hour <= EndHour; hour += IsPlain ? 2 : 1)
        {
            var y = Math.Round(VerticalInset + (hour - StartHour) * hourHeight) + 0.5;
            drawing.DrawLine(line, new Point(GutterWidth, y), new Point(RenderSize.Width, y));
            if (nowOffset is { } at && Math.Abs(y - at) < NowLine.LabelHeight)
            {
                continue; // Yerinde şu anki saat yazar.
            }

            var label = new FormattedText(
                $"{hour % 24:00}:00", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, IsPlain ? 14 : 13, labelBrush, pixelsPerDip);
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

        // Geçen günlerde etkinliklerin altından geçen soluk çizgi, saati kenardan bugüne bağlar.
        if (nowOffset is { } now && DayIndexOf(Now!.Value) is > 0 and var past)
        {
            drawing.PushOpacity(0.35);
            drawing.DrawRectangle((Brush)GetValue(NowBrushProperty), null, new Rect(GutterWidth, Math.Round(now) - 1, past * dayWidth, 2));
            drawing.Pop();
        }
    }

    private double NowOffset(DateTime now, double totalHeight) =>
        VerticalInset + ((now.TimeOfDay.TotalHours - StartHour) * HourHeightFor(totalHeight));

    private int DayIndexOf(DateTime moment) => DateOnly.FromDateTime(moment).DayNumber - (Days.Count == 0 ? 0 : Days[0].DayNumber);

    private void ShowNow()
    {
        var isShown = Now is { } now && DayIndexOf(now) is var day && day >= 0 && day < Days.Count
            && now.TimeOfDay.TotalHours >= StartHour && now.TimeOfDay.TotalHours <= EndHour;
        _now.Visibility = isShown ? Visibility.Visible : Visibility.Collapsed;
        _now.Label = IsPlain ? null : Now?.ToString("HH:mm", CultureInfo.InvariantCulture);
        InvalidateArrange();
        InvalidateVisual();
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
