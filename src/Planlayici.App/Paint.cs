using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace Planlayici.App;

/// <summary>Bağlanan ada göre temadaki rengi verir: Paint.Key="{Binding BrushKey}". Tema değişince yenilenir.</summary>
public static class Paint
{
    public static readonly DependencyProperty KeyProperty = DependencyProperty.RegisterAttached(
        "Key", typeof(string), typeof(Paint), new PropertyMetadata(null, (sender, e) =>
        {
            if (e.NewValue is not string key)
            {
                return;
            }

            var property = sender switch
            {
                Shape => Shape.FillProperty,
                Border => Border.BackgroundProperty,
                _ => FrameworkElement.TagProperty,
            };
            ((FrameworkElement)sender).SetResourceReference(property, key);
        }));

    public static string? GetKey(DependencyObject element) => (string?)element.GetValue(KeyProperty);

    public static void SetKey(DependencyObject element, string? value) => element.SetValue(KeyProperty, value);
}

/// <summary>0–1 arası payı, kabın genişliğine göre dolu ve boş sütuna çevirir.</summary>
public sealed class ShareWidth : System.Windows.Data.IValueConverter
{
    public static ShareWidth Filled { get; } = new(isRest: false);

    public static ShareWidth Rest { get; } = new(isRest: true);

    private readonly bool _isRest;

    private ShareWidth(bool isRest) => _isRest = isRest;

    public object Convert(object value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
        new GridLength(_isRest ? 1 - (double)value : (double)value, GridUnitType.Star);

    public object ConvertBack(object value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
        throw new NotSupportedException();
}
