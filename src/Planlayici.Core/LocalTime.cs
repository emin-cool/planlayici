namespace Planlayici.Core;

/// <summary>Yerel saat ile UTC anı arasındaki tek geçiş noktası; yaz saati boşluklarını da burada çözer.</summary>
public static class LocalTime
{
    public static DateTime FromUtc(DateTime utc, TimeZoneInfo zone) =>
        DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(utc, zone), DateTimeKind.Unspecified);

    /// <summary>
    /// Saatlerin ileri alındığı boşluğa düşen saat, boşluk kadar ileri kayar.
    /// Geri alınan saatte aynı saat iki kez yaşanır; ikincisi (standart saat) seçilir.
    /// </summary>
    public static DateTime ToUtc(DateTime local, TimeZoneInfo zone)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(local))
        {
            local = local.AddMinutes(30);
        }

        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }

    /// <summary>Kayıtta IANA adı tutulur ("Europe/Istanbul"); Windows adı başka sistemlerde tanınmaz.</summary>
    public static string IdOf(TimeZoneInfo zone) =>
        !zone.HasIanaId && TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out var iana) ? iana : zone.Id;

    public static TimeZoneInfo Find(string id, TimeZoneInfo fallback) =>
        TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : fallback;
}
