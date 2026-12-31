using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Etkinliğin yazıyla anlatımı: ipucu, ekran okuyucu, bildirim ve uyarılar.</summary>
public static class EventText
{
    public static string Describe(CalendarEvent item) =>
        $"{item.Title}, {When(item)}{(item.Location is null ? "" : $", {item.Location}")}";

    /// <summary>29 Aralık Salı, 14:00–16:00, her hafta.</summary>
    public static string When(CalendarEvent item)
    {
        static string Day(DateTime date) => date.ToString(L.T("d MMMM dddd"), L.Culture);

        var last = item.End.AddDays(-1);
        var when = item switch
        {
            { IsAllDay: true } when last.Date > item.Start.Date => L.F($"{Day(item.Start)} – {Day(last)}, tam gün"),
            { IsAllDay: true } => L.F($"{Day(item.Start)}, tam gün"),
            _ => $"{Day(item.Start)}, {Hours(item)}",
        };
        var repeat = item.Repeat switch
        {
            Repeat.Daily => L.T(", her gün"),
            Repeat.Weekly => L.T(", her hafta"),
            Repeat.Custom when item.Rule == RepeatRules.Weekdays => L.T(", hafta içi her gün"),
            Repeat.Custom when item.Rule == RepeatRules.Monthly => L.T(", her ay"),
            Repeat.Custom when item.Rule == RepeatRules.Yearly => L.T(", her yıl"),
            Repeat.Custom => RecurrenceRule.TryParse(item.Rule) is { } rule ? L.F($", tekrar: {rule.Describe()}") : L.T(", tekrarlanır"),
            _ => "",
        };
        return $"{when}{repeat}";
    }

    /// <summary>Uyarı cümlesi için: “Proje” (28 Ara 12:00–13:00).</summary>
    public static string DescribeShort(CalendarEvent item) =>
        $"“{item.Title}” ({item.Start.ToString("d MMM", L.Culture)} {Hours(item)})";

    /// <summary>"7 sa 30 dk", "45 dk"</summary>
    public static string Length(TimeSpan length)
    {
        var (hours, minutes) = ((int)length.TotalHours, length.Minutes);
        return (hours, minutes) switch
        {
            (0, _) => L.F($"{minutes} dk"),
            (_, 0) => L.F($"{hours} sa"),
            _ => L.F($"{hours} sa {minutes} dk"),
        };
    }

    public static string Hours(CalendarEvent item) =>
        string.Create(L.Culture, $"{item.Start:HH:mm}–{item.End:HH:mm}");
}
