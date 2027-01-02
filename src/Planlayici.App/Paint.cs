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

/// <summary>0–1 arası payı grafikteki yüksekliğe çevirir; üst üste duran parçaların arasında iki birim boşluk kalır.</summary>
public sealed class ShareHeight : System.Windows.Data.IValueConverter
{
    private const double ChartHeight = 270;

    public static ShareHeight Instance { get; } = new();

    public object Convert(object value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
        Math.Max(2, ((double)value * ChartHeight) - 2);

    public object ConvertBack(object value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
        throw new NotSupportedException();
}
