using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Tarih alanı: tıklanınca temaya uyan küçük bir ay açılır. Pazartesi başlar.</summary>
public sealed class DateField : Button
{
    public static readonly DependencyProperty DateProperty = DependencyProperty.Register(
        nameof(Date), typeof(DateOnly), typeof(DateField),
        new FrameworkPropertyMetadata(
            default(DateOnly),
            FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            (sender, _) => ((DateField)sender).ShowDate()));

    private readonly Popup _popup;
    private readonly TextBlock _month = new() { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly UniformGrid _days = new() { Columns = 7 };
    private DateOnly _shown;

    public DateField()
    {
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var next = MonthButton("\uE76C", "Sonraki ay", 1);
        var previous = MonthButton("\uE76B", "Önceki ay", -1);
        DockPanel.SetDock(next, Dock.Right);
        DockPanel.SetDock(previous, Dock.Right);
        _month.Margin = new Thickness(8, 0, 0, 0);
        header.Children.Add(next);
        header.Children.Add(previous);
        header.Children.Add(_month);
        KeyboardNavigation.SetDirectionalNavigation(_days, KeyboardNavigationMode.Contained);

        var body = new Border
        {
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Child = new StackPanel { Children = { header, _days } },
        };
        body.SetResourceReference(Border.BackgroundProperty, "RaisedBackground");
        body.SetResourceReference(Border.BorderBrushProperty, "ControlBorder");
        body.SetResourceReference(TextElement.ForegroundProperty, "TextPrimary");
        body.SetResourceReference(TextElement.FontFamilyProperty, "UiFont");
        TextElement.SetFontSize(body, 14);
        body.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
        };

        _popup = new Popup
        {
            PlacementTarget = this,
            Placement = PlacementMode.Bottom,
            VerticalOffset = 4,
            StaysOpen = false,
            AllowsTransparency = true,
            Child = body,
        };
        Unloaded += (_, _) => _popup.IsOpen = false;
    }

    public DateOnly Date
    {
        get => (DateOnly)GetValue(DateProperty);
        set => SetValue(DateProperty, value);
    }

    protected override void OnClick()
    {
        base.OnClick();
        _shown = Date;
        ShowMonth();
        _popup.IsOpen = true;
        Dispatcher.BeginInvoke(FocusDate, DispatcherPriority.Input);
    }

    private void Close()
    {
        _popup.IsOpen = false;
        Focus();
    }

    private void ShowDate()
    {
        Content = Date.ToString("d MMM yyyy ddd", WeekRange.Turkish);
        AutomationProperties.SetHelpText(this, Date.ToString("d MMMM yyyy dddd", WeekRange.Turkish));
    }

    private Button MonthButton(string icon, string name, int step)
    {
        var button = new Button { Content = icon, ToolTip = name, Margin = new Thickness(4, 0, 0, 0) };
        button.SetResourceReference(StyleProperty, "IconButton");
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) =>
        {
            _shown = new DateOnly(_shown.Year, _shown.Month, 1).AddMonths(step);
            ShowMonth();
        };
        return button;
    }

    private void ShowMonth()
    {
        _month.Text = _shown.ToString("MMMM yyyy", WeekRange.Turkish);
        _days.Children.Clear();
        var days = MonthGrid.Days(_shown);
        foreach (var day in days.Take(7))
        {
            var name = new TextBlock
            {
                Text = day.ToString("ddd", WeekRange.Turkish),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(4, 0, 4, 4),
            };
            name.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            _days.Children.Add(name);
        }

        foreach (var day in days)
        {
            var button = new Button { Content = day.Day.ToString(WeekRange.Turkish), Tag = day };
            button.SetResourceReference(StyleProperty, day == Date ? "MarkedDayButton" : "PlainButton");
            if (day != Date && day.Month != _shown.Month)
            {
                button.SetResourceReference(ForegroundProperty, "TextSecondary");
            }

            AutomationProperties.SetName(button, day.ToString("d MMMM yyyy dddd", WeekRange.Turkish));
            button.Click += (_, _) =>
            {
                Date = day;
                Close();
            };
            _days.Children.Add(button);
        }
    }

    private void FocusDate() =>
        _days.Children.OfType<Button>().FirstOrDefault(b => (DateOnly)b.Tag == Date)?.Focus();
}
