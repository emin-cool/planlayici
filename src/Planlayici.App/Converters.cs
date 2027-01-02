using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Planlayici.App;

/// <summary>RadioButton'u tek bir enum değerine bağlar.</summary>
public sealed class EqualsParameter : IValueConverter
{
    public static EqualsParameter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Equals(value, parameter);

    public object? ConvertBack(object value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? parameter : Binding.DoNothing;
}

/// <summary>Görev satırındaki bilginin simgesi.</summary>
public sealed class FactIcon : IValueConverter
{
    public static FactIcon Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        TaskFactKind.Subtasks => "\uE9D5",
        TaskFactKind.Priority => "\uE7C1",
        TaskFactKind.Repeat => "\uE8EE",
        TaskFactKind.Time => "\uE823",
        _ => "\uE787",
    };

    public object ConvertBack(object value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Değer varsa görünür; boş metin de yok sayılır.</summary>
public sealed class VisibleWhenSet : IValueConverter
{
    public static VisibleWhenSet Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is null or "" ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
