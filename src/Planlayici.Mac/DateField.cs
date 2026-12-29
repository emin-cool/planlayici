using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Planlayici.Core;

namespace Planlayici.Mac;

/// <summary>Tarih alanı: tıklanınca temaya uyan küçük bir ay açılır. Pazartesi başlar.</summary>
public sealed class DateField : Button
{
    public static readonly StyledProperty<DateOnly> DateProperty =
        AvaloniaProperty.Register<DateField, DateOnly>(nameof(Date), defaultBindingMode: BindingMode.TwoWay);

    private readonly TextBlock _month = new() { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
    private readonly UniformGrid _days = new() { Columns = 7 };
    private readonly Flyout _flyout;
    private DateOnly _shown;

    public DateField()
    {
        var next = MonthButton("IconRight", L.T("Sonraki ay"), 1);
        var previous = MonthButton("IconLeft", L.T("Önceki ay"), -1);
        DockPanel.SetDock(next, Dock.Right);
        DockPanel.SetDock(previous, Dock.Right);
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8), Children = { next, previous, _month } };
        _flyout = new Flyout
        {
            Placement = PlacementMode.BottomEdgeAlignedLeft,
            Content = new StackPanel { Width = 280, Children = { header, _days } },
        };
    }

    public DateOnly Date
    {
        get => GetValue(DateProperty);
        set => SetValue(DateProperty, value);
    }

    internal Flyout Picker => _flyout;

    protected override Type StyleKeyOverride => typeof(Button);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DateProperty)
        {
            Content = Date.ToString(L.T("d MMM yyyy ddd"), L.Culture);
            AutomationProperties.SetHelpText(this, Date.ToString(L.T("d MMMM yyyy dddd"), L.Culture));
        }
    }

    protected override void OnClick()
    {
        base.OnClick();
        _shown = Date;
        ShowMonth();
        _flyout.ShowAt(this);
        Dispatcher.UIThread.Post(
            () => _days.Children.OfType<Button>().FirstOrDefault(b => Equals(b.Tag, Date))?.Focus(), DispatcherPriority.Input);
    }

    private Button MonthButton(string icon, string name, int step)
    {
        var button = new Button { Margin = new Thickness(4, 0, 0, 0) }.Class("IconButton").Use(ContentProperty, icon);
        ToolTip.SetTip(button, name);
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
        _month.Text = _shown.ToString("MMMM yyyy", L.Culture);
        _days.Children.Clear();
        var days = MonthGrid.Days(_shown);
        foreach (var day in days.Take(7))
        {
            _days.Children.Add(new TextBlock
            {
                Text = day.ToString("ddd", L.Culture),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(2, 0, 2, 4),
            }.Use(TextBlock.ForegroundProperty, "TextSecondary"));
        }

        foreach (var day in days)
        {
            var button = new Button { Content = day.Day.ToString(L.Culture), Tag = day }.Class(day == Date ? "MarkedDayButton" : "PlainButton");
            if (day != Date && day.Month != _shown.Month)
            {
                button.Use(ForegroundProperty, "TextSecondary");
            }

            AutomationProperties.SetName(button, day.ToString(L.T("d MMMM yyyy dddd"), L.Culture));
            button.Click += (_, _) =>
            {
                Date = day;
                _flyout.Hide();
                Focus();
            };
            _days.Children.Add(button);
        }
    }
}
