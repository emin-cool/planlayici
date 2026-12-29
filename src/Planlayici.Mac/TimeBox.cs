using Avalonia.Controls;
using Planlayici.Core;

namespace Planlayici.Mac;

/// <summary>Saat alanı: çeyrek saatler listeden seçilir, başka dakika elle yazılır.</summary>
public sealed class TimeBox : ComboBox
{
    private static readonly IReadOnlyList<string> Quarters =
        Enumerable.Range(0, 96).Select(i => TimeText.Format(TimeOnly.MinValue.AddMinutes(15 * i))).ToArray();

    public TimeBox()
    {
        IsEditable = true;
        IsTextSearchEnabled = false; // "9" yazarken "09:00" diye tamamlamasın.
        ItemsSource = Quarters;
        DropDownOpened += (_, _) =>
        {
            if (TimeText.TryParse(Text, out var time))
            {
                // Liste gece yarısından değil, yazılı saatten açılsın.
                ScrollIntoView((int)time.ToTimeSpan().TotalMinutes / 15);
            }
        };
    }

    protected override Type StyleKeyOverride => typeof(ComboBox);
}
