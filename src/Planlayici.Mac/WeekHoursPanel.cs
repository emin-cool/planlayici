using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Planlayici.Core;

namespace Planlayici.Mac;

/// <summary>Etkinlikleri saat, süre ve çakışma sütununa göre yerleştirir; altında saat çizgileri durur.</summary>
internal sealed class WeekHoursPanel : Panel
{
    public const double GutterWidth = 64;
    public const double VerticalInset = 12;
    private const double Gap = 4;

    private readonly Lines _lines;
    private readonly NowLine _now;

    public WeekHoursPanel()
    {
        Background = Brushes.Transparent; // Boş saatler de fareyi alır.
        _lines = new Lines(this) { IsHitTestVisible = false }
            .Use(Lines.LineProperty, "GridLine")
            .Use(Lines.LabelProperty, "TextPrimary");
        _now = new NowLine(this) { IsHitTestVisible = false }
            .Use(NowLine.LineProperty, "Accent")
            .Use(NowLine.RimProperty, "AppBackground");
        Children.AddRange([_lines, _now]);
    }

    /// <summary>Şu an; gün görünmüyorsa çizgi yoktur.</summary>
    public DateTime? Now
    {
        get;
        set
        {
            field = value;
            _now.InvalidateVisual();
        }
    }

    public IReadOnlyList<DateOnly> Days { get; set; } = [];

    public double HourHeight { get; set; } = 60;

    public IEnumerable<EventBlock> Blocks => Children.OfType<EventBlock>();

    private double DayWidth => Math.Max(0, Bounds.Width - GutterWidth) / Math.Max(1, Days.Count);

    public void Replace(IEnumerable<EventBlock> blocks)
    {
        // Çizgiler en altta, şu anki saat en üstte kalır.
        Children.RemoveRange(1, Children.Count - 2);
        Children.InsertRange(1, blocks);
        InvalidateMeasure();
        _lines.InvalidateVisual();
        _now.InvalidateVisual();
    }

    public double OffsetOfHour(int hour) => hour * HourHeight;

    /// <summary>Saat sütununun solundaysa null; sağa taşan nokta son güne sayılır.</summary>
    public int? DayIndexAt(double x) => x < GutterWidth || Days.Count == 0
        ? null
        : Math.Min((int)((x - GutterWidth) / DayWidth), Days.Count - 1);

    /// <summary>Gece yarısından itibaren dakika; günün dışına taşabilir.</summary>
    public double MinuteAt(double y) => (y - VerticalInset) / HourHeight * 60;

    protected override Size MeasureOverride(Size available)
    {
        var size = new Size(double.IsInfinity(available.Width) ? 700 : available.Width, 24 * HourHeight + 2 * VerticalInset);
        foreach (var child in Children)
        {
            if (child is EventBlock block)
            {
                var slot = SlotOf(block.Placement!, size.Width).Size;
                block.Fit(slot.Width);
                block.Measure(slot);
            }
            else
            {
                child.Measure(size);
            }
        }

        return size;
    }

    protected override Size ArrangeOverride(Size final)
    {
        foreach (var child in Children)
        {
            child.Arrange(child is EventBlock block ? SlotOf(block.Placement!, final.Width) : new Rect(final));
        }

        return final;
    }

    private Rect SlotOf(EventPlacement placement, double width)
    {
        var dayWidth = Math.Max(0, width - GutterWidth) / Math.Max(1, Days.Count);
        var columnWidth = Math.Max(0, dayWidth - 2 * Gap) / placement.ColumnCount;
        return new Rect(
            GutterWidth + (placement.Day.DayNumber - Days[0].DayNumber) * dayWidth + Gap + placement.Column * columnWidth,
            VerticalInset + placement.StartMinute / 60.0 * HourHeight + 1,
            Math.Max(0, columnWidth - (placement.ColumnCount > 1 ? 2 : 0)),
            Math.Max(0, (placement.EndMinute - placement.StartMinute) / 60.0 * HourHeight - 2));
    }

    /// <summary>Bugünün sütununda solda bir nokta, etkinliklerin üstünden geçen ince çizgi.</summary>
    internal sealed class NowLine(WeekHoursPanel owner) : Control
    {
        public static readonly StyledProperty<IBrush?> LineProperty = AvaloniaProperty.Register<NowLine, IBrush?>("Line");
        public static readonly StyledProperty<IBrush?> RimProperty = AvaloniaProperty.Register<NowLine, IBrush?>("Rim");

        static NowLine() => AffectsRender<NowLine>(LineProperty, RimProperty);

        public override void Render(DrawingContext drawing)
        {
            const double radius = 4.5;
            if (owner.Now is not { } now || owner.Days.Count == 0
                || DateOnly.FromDateTime(now).DayNumber - owner.Days[0].DayNumber is not (>= 0 and var day) || day >= owner.Days.Count)
            {
                return;
            }

            var (line, rim) = (GetValue(LineProperty), GetValue(RimProperty));
            var x = GutterWidth + (day * owner.DayWidth);
            var y = Math.Round(VerticalInset + (now.TimeOfDay.TotalHours * owner.HourHeight));

            // Aynı renkteki bir etkinliğin üstünde de ayrılsın diye çevresinde zemin renginde pay vardır.
            drawing.FillRectangle(rim!, new Rect(x, y - 2, owner.DayWidth, 4));
            drawing.DrawEllipse(rim, null, new Point(x, y), radius + 1, radius + 1);
            drawing.FillRectangle(line!, new Rect(x, y - 1, owner.DayWidth, 2));
            drawing.DrawEllipse(line, null, new Point(x, y), radius, radius);
        }
    }

    /// <summary>Panel'in kendi çizimi kapalıdır; çizgileri en alttaki bu öğe çizer.</summary>
    private sealed class Lines(WeekHoursPanel owner) : Control
    {
        public static readonly StyledProperty<IBrush?> LineProperty = AvaloniaProperty.Register<Lines, IBrush?>("Line");
        public static readonly StyledProperty<IBrush?> LabelProperty = AvaloniaProperty.Register<Lines, IBrush?>("Label");

        static Lines() => AffectsRender<Lines>(LineProperty, LabelProperty);

        public override void Render(DrawingContext drawing)
        {
            var pen = new Pen(GetValue(LineProperty));
            var typeface = new Typeface(Avalonia.Controls.Documents.TextElement.GetFontFamily(this));
            for (var hour = 0; hour <= 24; hour += 2)
            {
                var y = Math.Round(VerticalInset + hour * owner.HourHeight) + 0.5;
                drawing.DrawLine(pen, new Point(GutterWidth, y), new Point(Bounds.Width, y));
                var label = new FormattedText(
                    $"{hour % 24:00}:00", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 14, GetValue(LabelProperty));
                drawing.DrawText(label, new Point(GutterWidth - 16 - label.Width, y - label.Height / 2));
            }

            for (var day = 0; day < owner.Days.Count; day++)
            {
                var x = Math.Round(GutterWidth + day * owner.DayWidth) + 0.5;
                drawing.DrawLine(pen, new Point(x, 0), new Point(x, Bounds.Height));
            }
        }
    }
}
