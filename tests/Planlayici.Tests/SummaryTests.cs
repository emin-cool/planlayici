using System.IO;
using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Tests;

/// <summary>Haftalık özet ve adlandırılan renkler. Renk adları süreç genelindedir; dil gibi sırayla denenir.</summary>
[Collection("Dil")]
public sealed class SummaryTests : IDisposable
{
    private readonly TempDatabase _database = new();
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero));
    private readonly CalendarStore _events;
    private readonly TaskStore _tasks;
    private readonly SummaryViewModel _summary;

    public SummaryTests()
    {
        var data = _database.Open(_clock);
        (_events, _tasks) = (new CalendarStore(data, _clock), new TaskStore(data));
        _summary = new SummaryViewModel(_events, _tasks, _clock);
    }

    public void Dispose()
    {
        EventColors.Use(null);
        _database.Dispose();
    }

    [Fact]
    public void Sureler_renge_ve_gune_gore_toplanir_onceki_haftayla_karsilastirilir()
    {
        Add(-7, 9, 2, EventColor.Ice);
        Add(0, 9, 3, EventColor.Ice);
        Add(1, 23, 2, EventColor.Rose); // Gece yarısını aşar.
        Add(4, 23, 3, EventColor.Rose); // Pazar gecesi; iki saati sonraki haftanındır.
        _summary.IsOpen = true;

        Assert.Equal("28 Aralık – 3 Ocak", _summary.RangeTitle);
        Assert.Equal([("Mavi", "3 sa", 1.0), ("Pembe", "3 sa", 1.0)], _summary.Colors.Select(c => (c.Name, c.LengthText, c.Share)));
        Assert.Equal(["boş", "boş", "3 sa", "1 sa", "1 sa", "boş", "1 sa"], _summary.Days.Select(d => d.LengthText));
        Assert.Equal("Takvimde toplam 6 sa; önceki haftadan 4 sa fazla.", _summary.TimeText);
        Assert.NotNull(_summary.NamesHint);

        _summary.Next.Execute(null);
        Assert.Equal("Takvimde toplam 2 sa; önceki haftadan 4 sa az.", _summary.TimeText);
        Assert.True(_summary.IsOtherWeek);
        _summary.GoToThisWeek.Execute(null);
        Assert.True(_summary.IsThisWeek);
    }

    [Fact]
    public void Biten_ve_kalan_gorevler_listelenir_ve_acilir()
    {
        var done = Guid.NewGuid();
        _tasks.Add(done, new TaskDraft { Title = "Biten" });
        _tasks.SetDone(done, true);
        _tasks.Add(Guid.NewGuid(), new TaskDraft { Title = "Geciken", DueDate = new(2026, 12, 20) });
        _tasks.Add(Guid.NewGuid(), new TaskDraft { Title = "Bu hafta", PlannedDate = new(2027, 1, 2), DueDate = new(2027, 3, 1) });
        _tasks.Add(Guid.NewGuid(), new TaskDraft { Title = "Sonra", PlannedDate = new(2027, 1, 4) });
        _tasks.Add(Guid.NewGuid(), new TaskDraft { Title = "Günsüz" });
        _summary.IsOpen = true;

        Assert.Equal("1 görev bitti.", _summary.FinishedText);
        Assert.Equal([("Geciken", true), ("Bu hafta", false)], _summary.Left.Select(t => (t.Title, t.IsLate)));
        Assert.StartsWith("Yapılacağı gün 2 Oca", _summary.Left[1].Detail);

        Guid? opened = null;
        _summary.TaskRequested += id => opened = id;
        _summary.Finished[0].Open.Execute(null);
        Assert.Equal(done, opened);

        _summary.HidesDetails = true;
        Assert.All(_summary.Left, t => Assert.Equal("Görev", t.Title));
        _summary.Previous.Execute(null);
        Assert.False(_summary.HasLeft);
        Assert.Equal("Tamamlanan görev yok.", _summary.FinishedText);
    }

    [Fact]
    public void Bos_hafta_ne_oldugunu_soyler()
    {
        _summary.IsOpen = true;
        Assert.Equal("Takvimde saatli etkinlik yok.", _summary.TimeText);
        Assert.Equal((0, 0, null), (_summary.Colors.Count, _summary.Days.Count, _summary.NamesHint));
    }

    [Fact]
    public void Renge_verilen_ad_her_yerde_gorunur_ve_kalicidir()
    {
        var path = Path.Combine(_database.Folder, "ayar.json");
        var preferences = new Preferences(new SettingsStore(path));
        Add(0, 9, 1, EventColor.Ice);
        _summary.IsOpen = true;
        var row = new ColorNameRow(EventColor.Ice, preferences) { Name = "  Ders  " };

        Assert.Equal(("Ders", "Mavi", "Mavi rengin adı"), (row.Name, row.DefaultName, row.FieldName));
        Assert.Equal("Ders", _summary.Colors[0].Name);
        Assert.Null(_summary.NamesHint);
        var calendar = new CalendarViewModel(_events, _clock, new PromptHost());
        calendar.Open(calendar.Events[0]);
        Assert.Equal((8, "Ders"), (calendar.Editor!.Colors.Count, calendar.Editor.ColorName));
        calendar.Editor.Colors.Single(c => c.Color == EventColor.Rose).IsSelected = true;
        Assert.Equal((EventColor.Rose, "Pembe"), (calendar.Editor.Color, calendar.Editor.ColorName));

        EventColors.Use(null);
        _ = new Preferences(new SettingsStore(path));
        Assert.Equal("Ders", EventColors.NameOf(EventColor.Ice));
        row.Name = "";
        Assert.Equal("Mavi", EventColors.NameOf(EventColor.Ice));
    }

    private void Add(int day, int hour, int hours, EventColor color)
    {
        var start = new DateTime(2026, 12, 30, hour, 0, 0).AddDays(day);
        _events.Add(Guid.NewGuid(), new EventDraft { Title = $"{color}", Start = start, End = start.AddHours(hours), Color = color });
    }
}
