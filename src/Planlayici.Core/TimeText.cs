namespace Planlayici.Core;

/// <summary>Elle yazılan saat: "9", "9.05", "09:05", "0905".</summary>
public static class TimeText
{
    public static bool TryParse(string? text, out TimeOnly time)
    {
        time = default;
        var parts = (text ?? "").Trim().Split(':', '.');
        var (hourText, minuteText) = parts switch
        {
            [{ Length: 3 or 4 } packed] => (packed[..^2], packed[^2..]),
            [var hourOnly] => (hourOnly, "00"),
            [var hours, { Length: 2 } minutes] => (hours, minutes),
            _ => ("", ""),
        };

        if (hourText.Length is 0 or > 2
            || !hourText.All(char.IsAsciiDigit)
            || !minuteText.All(char.IsAsciiDigit))
        {
            return false;
        }

        var (hour, minute) = (int.Parse(hourText), int.Parse(minuteText));
        if (hour > 23 || minute > 59)
        {
            return false;
        }

        time = new TimeOnly(hour, minute);
        return true;
    }

    public static string Format(TimeOnly time) => time.ToString("HH:mm", WeekRange.Turkish);
}
