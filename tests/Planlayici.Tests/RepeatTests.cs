using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Tests;

/// <summary>Hafta içi, aylık ve yıllık tekrarlar; tekrarlayan görevler.</summary>
public sealed class RepeatTests : IDisposable
{
    private readonly TempDatabase _database = new();
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 30, 12, 10, 0, TimeSpan.Zero));

    public void Dispose() => _database.Dispose();

    [Theory]
    [InlineData(RepeatRules.Daily, "2026-12-30", "2026-12-31")]
    [InlineData(RepeatRules.Daily, "2026-12-20", "2026-12-31")] // Gecikmiş görev geçmişte birikmez.
    [InlineData(RepeatRules.Weekdays, "2027-01-01", "2027-01-04")]
    [InlineData(RepeatRules.Weekly, "2026-12-28", "2027-01-04")]
    [InlineData(RepeatRules.Weekly, "2026-12-01", "2027-01-05")]
    [InlineData(RepeatRules.Monthly, "2026-12-15", "2027-01-15")]
    [InlineData(RepeatRules.Yearly, "2026-12-30", "2027-12-30")]
    public void Siradaki_gun_hem_plandan_hem_bugunden_sonradir(string rule, string planned, string expected) => Assert.Equal(
        DateOnly.Parse(expected), RepeatRules.Next(rule, DateOnly.Parse(planned), new DateOnly(2026, 12, 30))!.Value.Day);

    [Fact]
    public void Ayin_31indeki_gorev_kisa_aydan_sonra_yine_31inde_olur()
    {
        var days = new List<DateOnly>();
        var (day, rule) = (new DateOnly(2027, 1, 31), RepeatRules.Monthly);
        for (var i = 0; i < 3; i++)
        {
            (day, rule) = RepeatRules.Next(rule, day, day)!.Value;
            days.Add(day);
        }

        Assert.Equal([new(2027, 2, 28), new(2027, 3, 31), new(2027, 4, 30)], days);
        Assert.True(RepeatRules.IsMonthly(rule));
    }

    [Fact]
    public void Hafta_ici_etkinligi_cumartesi_ve_pazar_gorunmez()
    {
        var calendar = Open();
        Create(calendar, "İşe git", new DateTime(2027, 1, 2, 8, 0, 0), RepeatRules.Weekdays); // Cumartesi

        calendar.ShowDay(new DateOnly(2027, 1, 4));
        calendar.Mode = CalendarMode.Week;
        Assert.Equal(
            [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday],
            calendar.Events.Select(e => e.Start.DayOfWeek));
        Assert.EndsWith(", hafta içi her gün", EventText.When(calendar.Events[0]));
        calendar.Previous.Execute(null);
        Assert.Empty(calendar.Events);
    }

    [Fact]
    public void Aylik_etkinlik_tasininca_seri_yeni_gune_gecer_ve_kaydi_degismeden_acilir()
    {
        var calendar = Open();
        Create(calendar, "Kira", new DateTime(2027, 1, 5, 9, 0, 0), RepeatRules.Monthly);
        calendar.ShowDay(new DateOnly(2027, 2, 5));
        var item = Assert.Single(calendar.Events);
        calendar.Open(item);
        Assert.Equal(RepeatRules.Monthly, calendar.Editor!.SelectedRepeat!.Rule);
        Assert.False(calendar.Editor.IsDirty);
        calendar.CloseEditor.Execute(null);

        var events = new CalendarStore(_database.Open(_clock), _clock);
        events.Change(item, EventDraft.From(item) with { Start = item.Start.AddDays(2), End = item.End.AddDays(2) }, EditScope.Series);
        Assert.Equal([7, 7, 7], events.Between(new(2027, 1, 1), new(2027, 4, 1)).Select(e => e.Start.Day));
    }

    [Fact]
    public void Ay_sonu_ve_29_Subat_icin_aciklama_yazar()
    {
        var calendar = Open();
        calendar.Add(new DateTime(2027, 1, 31, 9, 0, 0), new DateTime(2027, 1, 31, 10, 0, 0));
        var editor = calendar.Editor!;
        Assert.Null(editor.RepeatHint);
        editor.SelectedRepeat = editor.RepeatChoices.Single(c => c.Rule == RepeatRules.Monthly);
        Assert.Equal("Ayın 31. günü olmayan aylarda atlanır.", editor.RepeatHint);
        editor.StartDate = new DateOnly(2028, 2, 29);
        editor.SelectedRepeat = editor.RepeatChoices.Single(c => c.Rule == RepeatRules.Yearly);
        Assert.Equal("Yalnız 29 Şubat'ı olan yıllarda görünür.", editor.RepeatHint);
    }

    [Theory]
    [InlineData("hafta içi her gün 08:30 servis", "Servis", RepeatRules.Weekdays)]
    [InlineData("her ay 10:00 kira", "Kira", RepeatRules.Monthly)]
    [InlineData("her yıl 10:00 doğum günü", "Doğum günü", RepeatRules.Yearly)]
    [InlineData("every weekday 9am standup", "Standup", RepeatRules.Weekdays)]
    public void Tek_satirdan_yeni_tekrarlar_anlasilir(string text, string title, string rule)
    {
        var entry = QuickEntry.Parse(text, _clock.Now.DateTime);
        Assert.Equal((title, rule), (entry!.Title, entry.Rule));
    }

    [Fact]
    public void Tekrarlayan_gorev_bitince_siradaki_gelir_isaret_kalkinca_geri_gider()
    {
        var data = _database.Open(_clock);
        var tasks = new TaskStore(data);
        var id = Guid.NewGuid();
        tasks.Add(id, new TaskDraft
        {
            Title = "Çiçekleri sula", PlannedDate = new(2026, 12, 30), DueDate = new(2026, 12, 31), Repeat = RepeatRules.Weekly,
            Subtasks = [new(Guid.NewGuid(), "Salon", true)],
        });

        var next = tasks.SetDone(id, true)!;
        Assert.Equal(
            (new DateOnly(2027, 1, 6), new DateOnly(2027, 1, 7), RepeatRules.Weekly, false),
            (next.PlannedDate!.Value, next.DueDate!.Value, next.Repeat, Assert.Single(next.Subtasks).IsDone));
        Assert.Equal(_clock.Now, tasks.Find(id)!.CompletedAt);
        Assert.Null(tasks.Find(id)!.Repeat); // Seri sıradakiyle sürer; ikisi birden üretmez.

        tasks.SetDone(id, false);
        var task = Assert.Single(tasks.Tasks);
        Assert.Equal((id, RepeatRules.Weekly, null), (task.Id, task.Repeat, task.CompletedAt));

        tasks.SetDone(id, true);
        tasks.Undo();
        Assert.Equal((id, false), (Assert.Single(tasks.Tasks).Id, tasks.Tasks[0].IsDone));
    }

    [Fact]
    public void Gorev_panelinde_tekrar_secilir_ve_kaydedilir()
    {
        var data = _database.Open(_clock);
        var store = new TaskStore(data);
        var tasks = new TasksViewModel(store, new CalendarStore(data, _clock), _clock, new PromptHost());
        tasks.NewTask.Execute(null);
        var editor = tasks.Editor!;
        editor.Title = "Rapor";
        editor.Repeat = RepeatRules.Monthly;
        Assert.NotNull(editor.RepeatHint);
        tasks.Save.Execute(null);

        var saved = Assert.Single(store.Tasks);
        Assert.Equal(RepeatRules.Monthly, saved.Repeat);
        store.SetDone(saved.Id, true);
        Assert.Equal(new DateOnly(2027, 1, 30), store.Tasks.Single(t => !t.IsDone).PlannedDate);
    }

    private CalendarViewModel Open() => new(new CalendarStore(_database.Open(_clock), _clock), _clock, new PromptHost());

    private static void Create(CalendarViewModel calendar, string title, DateTime start, string rule)
    {
        calendar.Add(start, start.AddHours(1));
        var editor = calendar.Editor!;
        editor.Title = title;
        editor.SelectedRepeat = editor.RepeatChoices.Single(c => c.Rule == rule);
        calendar.Save.Execute(null);
        Assert.False(calendar.IsEditing);
    }
}
