using System.IO;
using Microsoft.Data.Sqlite;
using Planlayici.Core;

namespace Planlayici.Tests;

public sealed class CalendarStoreTests : IDisposable
{
    private static readonly DateOnly Monday = new(2026, 12, 28);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"planlayici-{Guid.NewGuid():N}");
    private readonly List<SqliteConnection> _open = [];

    private string DatabasePath => Path.Combine(_folder, "planlayici.db");

    public void Dispose()
    {
        _open.ForEach(c => c.Dispose());
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void Yeni_profil_bos_baslar_ve_kayit_yeniden_acilinca_durur()
    {
        var store = OpenStore();
        Assert.Empty(Week(store));

        store.Add(Guid.NewGuid(), Draft("Gece", "2026-12-31 23:45", "2027-01-01 00:15") with
        {
            Location = "Ev",
            Note = " İlk satır\nikinci ",
        });
        store.Add(Guid.NewGuid(), Draft("Tatil", "2027-01-01", "2027-01-02") with
        {
            IsAllDay = true,
            Color = EventColor.Sand,
        });
        store.Add(Guid.NewGuid(), Draft("Kısa", "2026-12-28 09:00", "2026-12-28 09:15"));
        var before = Week(store);
        CloseAll();

        var after = Week(OpenStore());

        Assert.Equal(before, after);
        Assert.Equal(["Kısa", "Gece", "Tatil"], after.Select(e => e.Title));
        Assert.Equal(("Ev", "İlk satır\nikinci"), (after[1].Location, after[1].Note));
    }

    [Fact]
    public void Tekrar_istisnalari_yeniden_acilinca_korunur()
    {
        var store = OpenStore();
        store.Add(Guid.NewGuid(), Draft("Ders", "2026-12-28 10:00", "2026-12-28 11:00") with { Repeat = Repeat.Daily });
        var second = Week(store)[1];
        store.Change(second, EventDraft.From(second) with { Title = "Sınav" }, EditScope.Occurrence);
        store.Delete(Week(store)[2], EditScope.Occurrence);
        CloseAll();

        var titles = Week(OpenStore()).Select(e => $"{e.Start:dd} {e.Title}");

        Assert.Equal(["28 Ders", "29 Sınav", "31 Ders", "01 Ders", "02 Ders", "03 Ders"], titles);
    }

    [Fact]
    public void Ayni_kaydetme_iki_etkinlik_uretmez()
    {
        var store = OpenStore();
        var id = Guid.NewGuid();

        store.Add(id, Draft("A", "2026-12-28 10:00", "2026-12-28 11:00"));
        store.Add(id, Draft("A", "2026-12-28 10:00", "2026-12-28 11:00"));

        Assert.Single(Week(store));
    }

    [Fact]
    public void Geri_alma_ekleme_degistirme_ve_silmeyi_sirayla_geri_getirir()
    {
        var store = OpenStore();
        store.Add(Guid.NewGuid(), Draft("Ders", "2026-12-28 10:00", "2026-12-28 11:00") with { Repeat = Repeat.Daily });
        var added = Week(store);
        store.Change(added[1], EventDraft.From(added[1]) with { Title = "Sınav" }, EditScope.Occurrence);
        var changed = Week(store);
        store.Delete(changed[0], EditScope.Series);
        Assert.Empty(Week(store));

        store.Undo();
        Assert.Equal(changed, Week(store));
        store.Undo();
        Assert.Equal(added, Week(store));
        store.Undo();
        Assert.Empty(Week(store));
        Assert.False(store.CanUndo);

        CloseAll();
        Assert.Empty(Week(OpenStore()));
    }

    [Fact]
    public void Cakisma_uyarisi_bitisik_ve_tam_gunu_saymaz()
    {
        var store = OpenStore();
        store.Add(Guid.NewGuid(), Draft("Proje", "2026-12-28 12:00", "2026-12-28 13:00"));
        store.Add(Guid.NewGuid(), Draft("Tatil", "2026-12-28", "2026-12-29") with { IsAllDay = true });
        var project = Week(store).Single(e => e.Title == "Proje");

        string? Overlap(EventDraft draft, CalendarEvent? item = null) =>
            store.FindOverlap(draft, item, EditScope.Occurrence)?.Title;

        Assert.Equal("Proje", Overlap(Draft("A", "2026-12-28 12:45", "2026-12-28 14:00")));
        Assert.Null(Overlap(Draft("A", "2026-12-28 13:00", "2026-12-28 13:15")));
        Assert.Null(Overlap(Draft("A", "2026-12-28 11:45", "2026-12-28 12:00")));
        Assert.Null(Overlap(EventDraft.From(project), project));
        Assert.Equal(
            "Proje", Overlap(Draft("A", "2026-12-21 12:30", "2026-12-21 13:30") with { Repeat = Repeat.Weekly }));
    }

    [Fact]
    public void Serinin_tek_ornegi_kendi_serisiyle_cakisabilir()
    {
        var store = OpenStore();
        store.Add(Guid.NewGuid(), Draft("Ders", "2026-12-28 10:00", "2026-12-28 11:00") with { Repeat = Repeat.Daily });
        var first = Week(store)[0];
        var nextDay = EventDraft.From(first) with { Start = first.Start.AddDays(1), End = first.End.AddDays(1) };

        Assert.NotNull(store.FindOverlap(nextDay, first, EditScope.Occurrence));
        Assert.Null(store.FindOverlap(EventDraft.From(first), first, EditScope.Occurrence));
        Assert.Null(store.FindOverlap(nextDay, first, EditScope.Series));
    }

    [Fact]
    public void Baska_pencerede_silinen_etkinlik_sessizce_geri_gelmez()
    {
        var store = OpenStore();
        var other = OpenStore();
        store.Add(Guid.NewGuid(), Draft("A", "2026-12-28 10:00", "2026-12-28 11:00"));
        var item = Assert.Single(Week(store));
        other.Delete(item, EditScope.Occurrence);

        Assert.Throws<PlannerDataException>(
            () => store.Change(item, EventDraft.From(item) with { Title = "B" }, EditScope.Occurrence));
        Assert.Empty(Week(store));
    }

    [Fact]
    public void Basarisiz_gecis_eski_surumu_ve_veriyi_korur()
    {
        OpenStore().Add(Guid.NewGuid(), Draft("A", "2026-12-28 10:00", "2026-12-28 11:00"));
        CloseAll();
        var migrations = PlannerDatabase.Migrations;

        // İkinci geçişin ilk yarısı çalışır, sonu bozuktur: hepsi geri dönmeli.
        Assert.Throws<PlannerDataException>(() => PlannerDatabase.Open(
            DatabasePath,
            [.. migrations, "ALTER TABLE events ADD COLUMN extra TEXT; DELETE FROM events; BOZUK SQL"],
            out _));
        Assert.Single(Week(OpenStore()));
        CloseAll();

        using (var upgraded = PlannerDatabase.Open(
            DatabasePath, [.. migrations, "ALTER TABLE events ADD COLUMN extra TEXT"], out var previousVersion))
        {
            Assert.Equal(migrations.Count, previousVersion);
            Assert.Single(new PlannerData(upgraded).Events);
        }

        // Daha yeni şemayı bu sürüm açmaz, üzerine de yazmaz.
        Assert.Contains("daha yeni", Assert.Throws<PlannerDataException>(() => OpenStore()).Message);
    }

    [Fact]
    public void Bozuk_dosya_uzerine_yazilmaz()
    {
        Directory.CreateDirectory(_folder);
        var content = new string('x', 5000);
        File.WriteAllText(DatabasePath, content);

        Assert.Throws<PlannerDataException>(() => OpenStore());

        Assert.Equal(content, File.ReadAllText(DatabasePath));
    }

    [Fact]
    public void Demo_ile_gercek_kayitlar_ayri_dosyada()
    {
        var real = DataPaths.DatabaseFile([], isDemo: false);
        var demo = DataPaths.DatabaseFile([], isDemo: true);

        Assert.NotEqual(real, demo);
        Assert.StartsWith(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Planlayici"), real);
        Assert.Equal(DatabasePath, DataPaths.DatabaseFile(["--demo", "--veri-klasoru", _folder], isDemo: true));
    }

    [Fact]
    public void Demo_tohumu_tekrar_ve_tam_gun_icerir()
    {
        var data = new PlannerData(Open());
        var demo = PlannerProfile.CreateDemo(WeekRange.Containing(Monday));
        demo.SeedTo(data, TimeZoneInfo.Utc, previousVersion: 0);
        var store = new CalendarStore(data, new UtcClock());

        Assert.False(store.CanUndo);
        Assert.Equal(demo.Events.Count + 1, Week(store).Count);
        Assert.All(store.Between(Monday.AddDays(7), Monday.AddDays(14)), e => Assert.Equal("Fizik", e.Title));
        Assert.NotEmpty(store.Between(Monday.AddDays(7), Monday.AddDays(14)));
        Assert.Single(Week(store), e => e.IsAllDay);
    }

    private static EventDraft Draft(string title, string start, string end) => new()
    {
        Title = title,
        Start = DateTime.Parse(start),
        End = DateTime.Parse(end),
    };

    private static IReadOnlyList<CalendarEvent> Week(CalendarStore store) => store.Between(Monday, Monday.AddDays(7));

    private CalendarStore OpenStore() => new(new PlannerData(Open()), new UtcClock());

    private SqliteConnection Open()
    {
        var connection = PlannerDatabase.Open(DatabasePath, out _);
        _open.Add(connection);
        return connection;
    }

    private void CloseAll()
    {
        _open.ForEach(c => c.Dispose());
        _open.Clear();
    }

    private sealed class UtcClock : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
