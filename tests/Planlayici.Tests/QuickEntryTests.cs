using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Tests;

/// <summary>30 Aralık 2026 Çarşamba, 13:20 sanılır.</summary>
public sealed class QuickEntryTests
{
    private static readonly DateTime Now = new(2026, 12, 30, 13, 20, 0);

    [Theory]
    [InlineData("yarın 15:00 diş hekimi", "Diş hekimi", "2026-12-31 15:00", "2026-12-31 16:00")]
    [InlineData("Diş hekimi yarın saat 15'te", "Diş hekimi", "2026-12-31 15:00", "2026-12-31 16:00")]
    [InlineData("toplantı 14:00-16:30", "Toplantı", "2026-12-30 14:00", "2026-12-30 16:30")]
    [InlineData("kahve 9:30", "Kahve", "2026-12-31 09:30", "2026-12-31 10:30")]
    [InlineData("cuma saat 18-19 spor", "Spor", "2027-01-01 18:00", "2027-01-01 19:00")]
    [InlineData("5 ocak 10:00 sınav 2 saat", "Sınav", "2027-01-05 10:00", "2027-01-05 12:00")]
    [InlineData("12.01 08:15 vapur 45 dk", "Vapur", "2027-01-12 08:15", "2027-01-12 09:00")]
    [InlineData("parti 23:00-01:00", "Parti", "2026-12-30 23:00", "2026-12-31 01:00")]
    [InlineData("haftaya salı saat 11 rapor sunumu", "Rapor sunumu", "2027-01-05 11:00", "2027-01-05 12:00")]
    [InlineData("tomorrow at 3pm dentist", "Dentist", "2026-12-31 15:00", "2026-12-31 16:00")]
    [InlineData("lunch friday 12-1pm", "Lunch", "2027-01-01 12:00", "2027-01-01 13:00")]
    [InlineData("standup on jan 5 at 9:15 for 15 min", "Standup", "2027-01-05 09:15", "2027-01-05 09:30")]
    [InlineData("friday 6pm-8pm dinner", "Dinner", "2027-01-01 18:00", "2027-01-01 20:00")]
    [InlineData("tomorrow 11-1pm workshop", "Workshop", "2026-12-31 11:00", "2026-12-31 13:00")]
    [InlineData("meeting tomorrow from 9 to 10:30", "Meeting", "2026-12-31 09:00", "2026-12-31 10:30")]
    public void Saat_varsa_etkinlik(string text, string title, string start, string end)
    {
        var entry = QuickEntry.Parse(text, Now)!;

        Assert.Equal(
            (title, start, end),
            (entry.Title, $"{entry.Start:yyyy-MM-dd HH:mm}", $"{entry.End:yyyy-MM-dd HH:mm}"));
        Assert.Null(entry.ToEvent().FindError());
    }

    [Theory]
    [InlineData("süt al", "Süt al", null)]
    [InlineData("faturayı öde bugün", "Faturayı öde", "2026-12-30")]
    [InlineData("öbür gün kargo", "Kargo", "2027-01-01")]
    [InlineData("3 gün sonra çiçek sula", "Çiçek sula", "2027-01-02")]
    [InlineData("pazartesi raporu bitir", "Raporu bitir", "2027-01-04")]
    [InlineData("pay rent in 2 days", "Pay rent", "2027-01-01")]
    public void Saat_yoksa_gorev(string text, string title, string? date)
    {
        var entry = QuickEntry.Parse(text, Now)!;

        Assert.False(entry.IsEvent);
        Assert.Equal((title, date), (entry.Title, entry.Date?.ToString("yyyy-MM-dd")));
        Assert.Null(entry.ToTask().FindError());
    }

    [Theory]
    [InlineData("her salı saat 18-19 spor", Repeat.Weekly, "2027-01-05")]
    [InlineData("her gün 08:00 yürüyüş", Repeat.Daily, "2026-12-31")]
    [InlineData("every monday 10:00 sync", Repeat.Weekly, "2027-01-04")]
    public void Tekrar(string text, Repeat repeat, string first)
    {
        var entry = QuickEntry.Parse(text, Now)!;
        Assert.Equal((repeat, first), (entry.Repeat, $"{entry.Start:yyyy-MM-dd}"));
    }

    [Theory]
    [InlineData("5-6 kişilik masa bul", "5-6 kişilik masa bul")]
    [InlineData("oda 25:80 notu", "Oda 25:80 notu")]
    [InlineData("31 şubat şakası", "31 şubat şakası")]
    [InlineData("pazarlama planı", "Pazarlama planı")]
    [InlineData("marty mcfly izle", "Marty mcfly izle")]
    public void Zamana_benzeyen_metin_baslikta_kalir(string text, string title)
    {
        var entry = QuickEntry.Parse(text, Now)!;
        Assert.Equal((title, (DateOnly?)null, false), (entry.Title, entry.Date, entry.IsEvent));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("yarın 15:00")]
    [InlineData(null)]
    public void Basliksiz_kayit_olmaz(string? text) => Assert.Null(QuickEntry.Parse(text, Now));

    [Fact]
    public void Unlem_yuksek_onceliktir()
    {
        var entry = QuickEntry.Parse("rapor yarın !", Now)!;
        Assert.Equal((TaskPriority.High, "Rapor"), (entry.ToTask().Priority, entry.Title));
        Assert.Equal("Dur!", QuickEntry.Parse("dur!", Now)!.Title);
    }

    [Fact]
    public void Yazarken_ne_kaydedilecegi_gorunur()
    {
        QuickEntry? added = null;
        var works = false;
        var model = new QuickAddViewModel(new FixedClock(new DateTimeOffset(Now, TimeSpan.Zero)), entry =>
        {
            added = entry;
            return works;
        });
        model.Open.Execute(null);
        model.Submit.Execute(null);
        Assert.Null(added);

        model.Text = "yarın 15:00 diş hekimi";
        Assert.Equal("Etkinlik · Diş hekimi", model.Preview);
        Assert.Equal("31 Aralık Perşembe, 15:00–16:00", model.Detail);
        model.Text = "süt al !";
        Assert.Equal(("Görev · Süt al", "Tarihsiz · Yüksek öncelik"), (model.Preview, model.Detail));

        model.Submit.Execute(null);
        Assert.True(model.IsOpen); // Yazılamadı; metin kaybolmaz.
        works = true;
        model.Submit.Execute(null);
        Assert.False(model.IsOpen);
    }
}
