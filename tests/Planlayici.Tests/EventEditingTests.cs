using Planlayici.Core;

namespace Planlayici.Tests;

public class EventEditingTests
{
    private static readonly TimeZoneInfo Istanbul = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly DateOnly Monday = new(2026, 12, 28);

    private static EventDraft Draft(string start, string end, Repeat repeat = Repeat.None, string title = "Ders") => new()
    {
        Title = title,
        Start = DateTime.Parse(start),
        End = DateTime.Parse(end),
        Repeat = repeat,
    };

    private static EventAggregate New(EventDraft draft, TimeZoneInfo? zone = null) =>
        EventEditing.Create(draft, Guid.NewGuid(), zone ?? Istanbul);

    private static IReadOnlyList<CalendarEvent> Show(
        EventAggregate item, DateOnly from, int days, TimeZoneInfo? viewer = null) =>
        Occurrences.Between([item], from, from.AddDays(days), viewer ?? Istanbul);

    private static IEnumerable<string> Starts(IEnumerable<CalendarEvent> events) =>
        events.Select(e => e.Start.ToString("MM-dd HH:mm"));

    private static EventAggregate Change(
        EventAggregate current, CalendarEvent item, EventDraft draft, EditScope scope, TimeZoneInfo? zone = null) =>
        EventEditing.Change(current, item, draft, scope, zone ?? Istanbul, Guid.NewGuid());

    [Fact]
    public void Saatli_kayit_UTC_ani_ve_IANA_saat_dilimiyle_tutulur()
    {
        var timing = Assert.IsType<TimedSpan>(New(Draft("2026-12-28 10:00", "2026-12-28 11:00")).Root.Timing);

        Assert.Equal(new DateTime(2026, 12, 28, 7, 0, 0, DateTimeKind.Utc), timing.StartUtc);
        Assert.Equal("Europe/Istanbul", timing.TimeZoneId);
        Assert.Equal(
            "Europe/Istanbul", LocalTime.IdOf(TimeZoneInfo.FindSystemTimeZoneById("Turkey Standard Time")));
    }

    [Fact]
    public void Tam_gun_salt_tarihtir_ve_baska_saat_diliminde_kaymaz()
    {
        var item = New(Draft("2026-12-31", "2027-01-02") with { IsAllDay = true });

        Assert.Equal(new AllDaySpan(new(2026, 12, 31), new(2027, 1, 1)), item.Root.Timing);
        var shown = Assert.Single(Show(
            item, new(2026, 12, 31), 1, TimeZoneInfo.FindSystemTimeZoneById("Pacific/Honolulu")));
        Assert.Equal(new DateTime(2026, 12, 31), shown.Start);
        Assert.Equal(new DateTime(2027, 1, 2), shown.End);
        Assert.Empty(Show(item, new(2027, 1, 2), 1));
    }

    [Theory]
    [InlineData("2026-12-28 00:05", "2026-12-28 00:20")]
    [InlineData("2026-12-28 09:00", "2026-12-28 09:15")]
    [InlineData("2026-12-28 23:45", "2026-12-29 00:00")]
    [InlineData("2026-12-31 23:30", "2027-01-01 00:30")]
    public void Kisa_ve_gece_yarisi_kayitlari_ayni_saatte_doner(string start, string end)
    {
        var shown = Assert.Single(Show(New(Draft(start, end)), Monday, 7));

        Assert.Equal(DateTime.Parse(start), shown.Start);
        Assert.Equal(DateTime.Parse(end), shown.End);
    }

    [Fact]
    public void Haftalik_tekrar_yil_sinirini_asar_ve_son_gune_uyar()
    {
        var item = New(Draft("2026-12-30 10:00", "2026-12-30 11:00", Repeat.Weekly) with
        {
            RepeatUntil = new DateOnly(2027, 1, 13),
        });

        Assert.Equal(["12-30 10:00", "01-06 10:00", "01-13 10:00"], Starts(Show(item, Monday, 60)));
        Assert.Equal(["01-13 10:00"], Starts(Show(item, new(2027, 1, 11), 7)));
    }

    [Fact]
    public void Gunluk_gece_etkinligi_araligin_basinda_da_gorunur()
    {
        var item = New(Draft("2026-12-01 23:30", "2026-12-02 00:30", Repeat.Daily));

        Assert.Equal(["12-27 23:30", "12-28 23:30"], Starts(Show(item, Monday, 1)));
    }

    [Fact]
    public void Tekrar_yaz_saatinde_yerel_saatini_korur()
    {
        var item = New(Draft("2027-03-22 09:00", "2027-03-22 09:15", Repeat.Weekly), Berlin);

        var shown = Show(item, new(2027, 3, 22), 8, Berlin);

        Assert.Equal(["03-22 09:00", "03-29 09:00"], Starts(shown));
        Assert.All(shown, e => Assert.Equal(TimeSpan.FromMinutes(15), e.End - e.Start));
        Assert.Equal(["03-22 11:00", "03-29 10:00"], Starts(Show(item, new(2027, 3, 22), 8)));
    }

    [Fact]
    public void Yaz_saati_boslugu_ve_geri_alinan_saat_kaydi_bozmaz()
    {
        var gap = Assert.Single(
            Show(New(Draft("2027-03-28 02:15", "2027-03-28 03:00"), Berlin), new(2027, 3, 28), 1, Berlin));
        Assert.True(gap.End > gap.Start);

        var timing = new TimedSpan(
            new DateTime(2027, 10, 31, 0, 45, 0, DateTimeKind.Utc),
            new DateTime(2027, 10, 31, 1, 15, 0, DateTimeKind.Utc),
            "Europe/Berlin");
        var item = new EventAggregate(new EventRecord { Id = Guid.NewGuid(), Title = "Gece", Timing = timing });
        var overlap = Assert.Single(Show(item, new(2027, 10, 31), 1, Berlin));
        Assert.Equal(TimeSpan.FromMinutes(30), overlap.End - overlap.Start);
    }

    [Fact]
    public void Tek_ornek_degisince_seri_ayni_kalir()
    {
        var item = New(Draft("2026-12-28 10:00", "2026-12-28 11:00", Repeat.Daily));
        var second = Show(item, Monday, 3)[1];

        var changed = Change(
            item,
            second,
            EventDraft.From(second) with
            {
                Title = "Sınav",
                Start = second.Start.AddHours(4),
                End = second.End.AddHours(4),
            },
            EditScope.Occurrence);

        var shown = Show(changed, Monday, 3);
        Assert.Equal(["12-28 10:00", "12-29 14:00", "12-30 10:00"], Starts(shown));
        Assert.Equal(["Ders", "Sınav", "Ders"], shown.Select(e => e.Title));
        Assert.Equal([false, true, false], shown.Select(e => e.IsException));
        Assert.Equal(item.Root, changed.Root);

        // Değiştirilmiş örnek yeniden düzenlenince ikinci bir istisna oluşmaz.
        var again = Change(changed, shown[1], EventDraft.From(shown[1]) with { Title = "Quiz" }, EditScope.Occurrence);
        Assert.Equal("Quiz", Assert.Single(again.Overrides).Title);
    }

    [Fact]
    public void Seri_tasininca_istisnalar_ve_atlananlar_birlikte_kayar()
    {
        var item = New(Draft("2026-12-28 10:00", "2026-12-28 11:00", Repeat.Weekly) with
        {
            RepeatUntil = new DateOnly(2027, 1, 18),
        });
        var weeks = Show(item, Monday, 28);
        item = Change(item, weeks[1], EventDraft.From(weeks[1]) with { Title = "Sınav" }, EditScope.Occurrence);
        item = EventEditing.Delete(item, weeks[2], EditScope.Occurrence)!;

        // Dördüncü haftadaki örnekten: pazartesi 10.00 → salı 12.00
        var last = weeks[3];
        var moved = Change(
            item,
            last,
            EventDraft.From(last) with
            {
                Start = last.Start.AddDays(1).AddHours(2),
                End = last.End.AddDays(1).AddHours(2),
            },
            EditScope.Series);

        var shown = Show(moved, Monday, 35);
        Assert.Equal(["12-29 12:00", "01-04 10:00", "01-19 12:00"], Starts(shown));
        Assert.Equal("Sınav", shown[1].Title);
    }

    [Fact]
    public void Seri_basligi_degisince_saat_ve_istisna_korunur()
    {
        var item = New(Draft("2026-12-28 10:00", "2026-12-28 11:00", Repeat.Daily));
        var days = Show(item, Monday, 3);
        item = Change(item, days[1], EventDraft.From(days[1]) with { Title = "Sınav" }, EditScope.Occurrence);

        var renamed = Change(item, days[2], EventDraft.From(days[2]) with { Title = "Fizik" }, EditScope.Series, Berlin);

        Assert.Equal(["Fizik", "Sınav", "Fizik"], Show(renamed, Monday, 3).Select(e => e.Title));
        Assert.Equal(item.Root.Timing, renamed.Root.Timing);
    }

    [Fact]
    public void Tekrar_kaldirilinca_duzenlenen_gunde_tek_etkinlik_kalir()
    {
        var item = New(Draft("2026-12-28 10:00", "2026-12-28 11:00", Repeat.Daily));
        var third = Show(item, Monday, 3)[2];

        var single = Change(item, third, EventDraft.From(third) with { Repeat = Repeat.None }, EditScope.Series);

        Assert.Equal(["12-30 10:00"], Starts(Show(single, Monday, 14)));
    }

    [Fact]
    public void Silme_tek_ornek_ile_seriyi_ayirir()
    {
        var item = New(Draft("2026-12-28 10:00", "2026-12-28 11:00", Repeat.Daily));
        var days = Show(item, Monday, 3);

        var withoutSecond = EventEditing.Delete(item, days[1], EditScope.Occurrence)!;
        Assert.Equal(["12-28 10:00", "12-30 10:00"], Starts(Show(withoutSecond, Monday, 3)));

        // Değiştirilmiş örnek silinince serinin özgün örneği geri gelmez.
        var changed = Change(item, days[1], EventDraft.From(days[1]) with { Title = "Sınav" }, EditScope.Occurrence);
        var exception = Show(changed, Monday, 3)[1];
        var deleted = EventEditing.Delete(changed, exception, EditScope.Occurrence)!;
        Assert.Equal(["12-28 10:00", "12-30 10:00"], Starts(Show(deleted, Monday, 3)));

        Assert.Null(EventEditing.Delete(item, days[1], EditScope.Series));
    }

    [Fact]
    public void Surukleme_ceyrek_saate_oturur_ve_sureyi_korur()
    {
        var item = new CalendarEvent(
            Guid.NewGuid(), "A", new DateTime(2026, 12, 28, 9, 5, 0), new DateTime(2026, 12, 28, 9, 50, 0), EventColor.Ice);

        Assert.Equal(
            (new DateTime(2026, 12, 30, 9, 5, 0), new DateTime(2026, 12, 30, 9, 50, 0)), EventDrag.Move(item, 2, 4));
        Assert.Equal(
            (new DateTime(2026, 12, 28, 9, 20, 0), new DateTime(2026, 12, 28, 10, 5, 0)), EventDrag.Move(item, 0, 12));
        Assert.Equal(new DateTime(2026, 12, 28, 23, 45, 0), EventDrag.Move(item, 0, 5000).Start);
        Assert.Equal(new DateTime(2026, 12, 28), EventDrag.Move(item, 0, -5000).Start);
    }

    [Fact]
    public void Yeniden_boyutlandirma_15_dakikanin_altina_inmez()
    {
        var item = new CalendarEvent(
            Guid.NewGuid(), "A", new DateTime(2026, 12, 28, 23, 0, 0), new DateTime(2026, 12, 28, 23, 45, 0), EventColor.Ice);

        Assert.Equal(new DateTime(2026, 12, 29, 0, 15, 0), EventDrag.ResizeEnd(item, 30).End);
        Assert.Equal(new DateTime(2026, 12, 28, 23, 15, 0), EventDrag.ResizeEnd(item, -600).End);
        Assert.Equal(new DateTime(2026, 12, 28, 23, 30, 0), EventDrag.ResizeStart(item, 600).Start);
        Assert.Equal(
            (new DateTime(2026, 12, 28, 9, 0, 0), new DateTime(2026, 12, 28, 10, 15, 0)),
            EventDrag.Range(Monday, 611, 545));
    }

    [Theory]
    [InlineData("9", 9, 0)]
    [InlineData("9.05", 9, 5)]
    [InlineData(" 23:45 ", 23, 45)]
    [InlineData("0905", 9, 5)]
    public void Saat_yazimi_kabul_edilir(string text, int hour, int minute)
    {
        Assert.True(TimeText.TryParse(text, out var time));
        Assert.Equal(new TimeOnly(hour, minute), time);
    }

    [Theory]
    [InlineData("")]
    [InlineData("24:00")]
    [InlineData("9:5")]
    [InlineData("10:60")]
    [InlineData("on")]
    [InlineData("1:00:00")]
    public void Gecersiz_saat_reddedilir(string text) => Assert.False(TimeText.TryParse(text, out _));
}
