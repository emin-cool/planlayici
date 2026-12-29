using Planlayici.Core;

namespace Planlayici.Tests;

public sealed class CalendarFileTests
{
    private static readonly TimeZoneInfo Istanbul = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Disa_aktarilan_dosya_aynen_geri_okunur()
    {
        var root = EventEditing.Create(
            new EventDraft
            {
                Title = "Ders; şema, çizim \\ " + new string('ğ', 80),
                Start = new DateTime(2027, 3, 22, 10, 0, 0),
                End = new DateTime(2027, 3, 22, 11, 30, 0),
                Location = "Salon A, 2. kat",
                Note = "Birinci satır\nİkinci satır",
                Repeat = Repeat.Weekly,
                RepeatUntil = new DateOnly(2027, 5, 31),
                ReminderMinutes = 30,
            },
            Guid.NewGuid(),
            Berlin).Root;
        var changed = root with
        {
            Id = Guid.NewGuid(),
            Title = "Ders taşındı",
            Timing = new TimedSpan(
                new DateTime(2027, 4, 6, 8, 0, 0, DateTimeKind.Utc), new DateTime(2027, 4, 6, 9, 0, 0, DateTimeKind.Utc), "Europe/Berlin"),
            Repeat = Repeat.None,
            RepeatUntil = null,
            ReminderMinutes = null,
            OccurrenceDate = new DateOnly(2027, 4, 5),
        };
        var series = new EventAggregate(root) { Overrides = [changed], Skipped = [new DateOnly(2027, 4, 12)] };
        var trip = EventEditing.Create(
            new EventDraft { Title = "Gezi", Start = new DateTime(2027, 1, 2), End = new DateTime(2027, 1, 4), IsAllDay = true },
            Guid.NewGuid(),
            Berlin);

        var text = CalendarFile.Write([series, trip], Berlin, Now);
        var read = CalendarFile.Read(text, Istanbul);

        Assert.All(text.Split("\r\n"), line => Assert.True(System.Text.Encoding.UTF8.GetByteCount(line) <= 75));
        Assert.Equal(0, read.Unreadable);
        Assert.Equal(2, read.Events.Count);
        Assert.Equal(root, read.Events[0].Root);
        Assert.Equal([new DateOnly(2027, 4, 12)], read.Events[0].Skipped);
        var one = Assert.Single(read.Events[0].Overrides);
        Assert.Equal((changed.Title, changed.Timing, changed.OccurrenceDate), (one.Title, one.Timing, one.OccurrenceDate));
        Assert.Equal(trip.Root, read.Events[1].Root);
    }

    [Fact]
    public void Baska_uygulamanin_dosyasi_okunur()
    {
        const string text = """
            BEGIN:VCALENDAR
            VERSION:2.0
            BEGIN:VTIMEZONE
            TZID:W. Europe Standard Time
            BEGIN:STANDARD
            DTSTART:16010101T030000
            RRULE:FREQ=YEARLY;BYDAY=-1SU;BYMONTH=10
            END:STANDARD
            END:VTIMEZONE
            BEGIN:VEVENT
            UID:040000008200E00074C5B7101A82E008
            SUMMARY;LANGUAGE=de:Projekt
             besprechung
            DTSTART;TZID="W. Europe Standard Time":20270105T100000
            DURATION:PT1H30M
            DESCRIPTION:Zeile 1\nZeile 2
            BEGIN:VALARM
            TRIGGER:-PT15M
            ACTION:DISPLAY
            DESCRIPTION:Reminder
            END:VALARM
            END:VEVENT
            BEGIN:VEVENT
            UID:holiday
            SUMMARY:Feiertag
            DTSTART;VALUE=DATE:20270106
            END:VEVENT
            BEGIN:VEVENT
            UID:odd
            SUMMARY:Her saat
            DTSTART:20270106T100000Z
            DTEND:20270106T101000Z
            RRULE:FREQ=HOURLY
            END:VEVENT
            BEGIN:VEVENT
            SUMMARY:Bozuk
            DTSTART:yarın
            END:VEVENT
            END:VCALENDAR
            """;

        var read = CalendarFile.Read(text, Istanbul);

        Assert.Equal(2, read.Unreadable);
        Assert.Equal(["Projektbesprechung", "Feiertag"], read.Events.Select(e => e.Root.Title));
        var meeting = read.Events[0].Root;
        var time = Assert.IsType<TimedSpan>(meeting.Timing);
        Assert.Equal(new DateTime(2027, 1, 5, 9, 0, 0), time.StartUtc);
        Assert.Equal(TimeSpan.FromMinutes(90), time.EndUtc - time.StartUtc);
        Assert.Equal(("Zeile 1\nZeile 2", 15), (meeting.Note, meeting.ReminderMinutes));
        Assert.Equal(new AllDaySpan(new DateOnly(2027, 1, 6), new DateOnly(2027, 1, 6)), read.Events[1].Root.Timing);
        Assert.Equal(read.Events.Select(e => e.Root.Id), CalendarFile.Read(text, Istanbul).Events.Select(e => e.Root.Id));
    }

    [Fact]
    public void Takvim_olmayan_dosya_reddedilir() =>
        Assert.Throws<FormatException>(() => CalendarFile.Read("merhaba", Istanbul));
}
