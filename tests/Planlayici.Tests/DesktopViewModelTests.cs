using System.IO;
using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Tests;

/// <summary>Masaüstü paneli ile uygulama penceresi aynı veriyi kullanır; ikisi de burada açılır.</summary>
public sealed class DesktopViewModelTests : IDisposable
{
    private readonly TempDatabase _database = new();
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 30, 12, 10, 0, TimeSpan.Zero));
    private readonly CalendarStore _events;
    private readonly TaskStore _tasks;
    private readonly DesktopViewModel _panel;
    private readonly CalendarViewModel _windowCalendar;
    private readonly TasksViewModel _windowTasks;

    public DesktopViewModelTests()
    {
        var data = _database.Open(_clock);
        _events = new CalendarStore(data, _clock);
        _tasks = new TaskStore(data);
        var (panelPrompts, windowPrompts) = (new PromptHost(), new PromptHost());
        _panel = new DesktopViewModel(
            new CalendarViewModel(_events, _clock, panelPrompts),
            new TasksViewModel(_tasks, _events, _clock, panelPrompts),
            panelPrompts,
            new ThemePicker(new SettingsStore(Path.Combine(_database.Folder, "ayarlar.json"))),
            new AppearanceSettings { Background = PanelBackground.Windows });
        _windowCalendar = new CalendarViewModel(_events, _clock, windowPrompts);
        _windowTasks = new TasksViewModel(_tasks, _events, _clock, windowPrompts);
    }

    private static DateTime Noon => new(2026, 12, 30, 12, 0, 0);

    public void Dispose() => _database.Dispose();

    [Fact]
    public void Kilitli_acilir_kisayol_acar_ve_kapatir()
    {
        Assert.True(_panel.IsLocked);
        _panel.ToggleLock();
        Assert.True(_panel.IsEditing);
        _panel.ToggleLock();
        Assert.True(_panel.IsLocked);
    }

    [Fact]
    public void Esc_kilitliyken_etkisiz_acikken_kilitler()
    {
        _panel.HandleEscape();
        Assert.True(_panel.IsLocked);

        _panel.ToggleLock();
        _panel.HandleEscape();
        Assert.True(_panel.IsLocked);
    }

    [Fact]
    public void Boyut_duzenleme_yalniz_kilit_acikken_ve_Esc_once_onu_kapatir()
    {
        _panel.ToggleResize.Execute(null);
        Assert.False(_panel.IsResizing);

        _panel.ToggleLock();
        _panel.ToggleResize.Execute(null);
        Assert.True(_panel.IsResizing);

        _panel.HandleEscape();
        Assert.False(_panel.IsResizing);
        Assert.True(_panel.IsEditing);

        _panel.ToggleResize.Execute(null);
        _panel.ToggleLock();
        Assert.True(_panel.IsLocked);
        Assert.False(_panel.IsResizing);
    }

    [Fact]
    public void Esc_once_duzenleyiciyi_sonra_kilidi_kapatir()
    {
        _panel.ToggleLock();
        _panel.Calendar.Add(Noon, Noon.AddHours(1));

        _panel.HandleEscape();
        Assert.False(_panel.Calendar.IsEditing);
        Assert.True(_panel.IsEditing);

        _panel.HandleEscape();
        Assert.True(_panel.IsLocked);
    }

    [Fact]
    public void Kaydedilmemis_etkinlik_varken_kilitleme_sorar_ve_vazgecilebilir()
    {
        _panel.ToggleLock();
        _panel.Calendar.Add(Noon, Noon.AddHours(1));
        _panel.Calendar.Editor!.Title = "Prova";

        _panel.ToggleLock();
        Assert.True(_panel.IsEditing);
        Choose("Düzenlemeye dön");
        Assert.Equal("Prova", _panel.Calendar.Editor!.Title);

        _panel.ToggleLock();
        Choose("Kaydet");
        Assert.True(_panel.IsLocked);
        Assert.Equal("Prova", Assert.Single(_windowCalendar.Events).Title);
    }

    [Fact]
    public void Kilitleme_iki_duzenleyicideki_kaydedilmemis_degisikligi_de_sorar()
    {
        _panel.ToggleLock();
        _panel.Tasks.NewTask.Execute(null);
        _panel.Tasks.Editor!.Title = "Rapor";
        _panel.Calendar.Add(Noon, Noon.AddHours(1));
        _panel.Calendar.Editor!.Title = "Prova";
        Assert.True(_panel.Tasks.IsEditing);

        _panel.ToggleLock();
        Choose("Değişiklikleri at");
        Assert.True(_panel.IsEditing);
        Choose("Kaydet");

        Assert.True(_panel.IsLocked);
        Assert.Empty(_windowCalendar.Events);
        Assert.Equal("Rapor", Assert.Single(_windowTasks.Rows).Title);
    }

    [Fact]
    public void Bir_duzenleyici_acilinca_digeri_kapanir()
    {
        _panel.ToggleLock();
        _panel.Tasks.NewTask.Execute(null);
        _panel.Calendar.Add(Noon, Noon.AddHours(1));
        Assert.False(_panel.Tasks.IsEditing);

        _panel.Tasks.NewTask.Execute(null);
        Assert.False(_panel.Calendar.IsEditing);
    }

    [Fact]
    public void Iki_gorunum_birbirinin_degisikligini_aninda_gosterir()
    {
        _tasks.Add(Guid.NewGuid(), new TaskDraft { Title = "Kitabı iade et" });
        var inPanel = Assert.Single(_panel.Tasks.Rows);

        inPanel.IsDone = true;
        Assert.True(Assert.Single(_windowTasks.Rows).IsDone);
        _windowTasks.Rows[0].IsDone = false;
        Assert.False(inPanel.IsDone);

        _windowCalendar.Add(Noon, Noon.AddHours(1));
        _windowCalendar.Editor!.Title = "Kahve";
        _windowCalendar.Save.Execute(null);
        var item = Assert.Single(_panel.Calendar.Events);
        _panel.Calendar.Move(item, Noon.AddHours(2), Noon.AddHours(3));
        Assert.Equal(Noon.AddHours(2), Assert.Single(_windowCalendar.Events).Start);

        _windowCalendar.Undo.Execute(null);
        Assert.Equal(Noon, Assert.Single(_panel.Calendar.Events).Start);
    }

    [Fact]
    public void Kilitlenince_bugunun_haftasina_doner()
    {
        _panel.ToggleLock();
        _panel.Calendar.Next.Execute(null);
        _panel.ToggleLock();

        Assert.Equal(new DateOnly(2026, 12, 28), _panel.Calendar.Days[0]);
    }

    [Fact]
    public void Kilitliyken_tik_ayari_yalniz_kilitli_durumu_etkiler()
    {
        Assert.True(_panel.CanTick);
        _panel.Settings = _panel.Settings with { TicksWhenLocked = false };
        Assert.False(_panel.CanTick);
        _panel.ToggleLock();
        Assert.True(_panel.CanTick);
    }

    [Fact]
    public void Gizlilik_metinleri_maskeler_ama_acilan_kayit_gercek_metniyle_duzenlenir()
    {
        _events.Add(Guid.NewGuid(), new EventDraft { Title = "Doktor", Start = Noon, End = Noon.AddHours(1), Location = "Klinik" });
        _tasks.Add(Guid.NewGuid(), new TaskDraft { Title = "Tahlil sonucu" });

        _panel.Settings = _panel.Settings with { HidesDetails = true };
        var shown = Assert.Single(_panel.Calendar.Events);
        Assert.Equal(("Etkinlik", null, Noon), (shown.Title, shown.Location, shown.Start));
        Assert.Equal("Görev", Assert.Single(_panel.Tasks.Rows).Title);

        _panel.ToggleLock();
        _panel.Calendar.Open(shown);
        Assert.Equal("Doktor", _panel.Calendar.Editor!.Title);
        _panel.Calendar.Editor.Title = "Diş hekimi";
        _panel.Calendar.Save.Execute(null);
        Assert.DoesNotContain("Diş", _panel.Calendar.Message);
        Assert.Equal(("Diş hekimi", "Klinik"), (_windowCalendar.Events[0].Title, _windowCalendar.Events[0].Location));

        _panel.Tasks.Rows[0].IsDone = true;
        Assert.DoesNotContain("Tahlil", _panel.Tasks.Message);
        _panel.Settings = _panel.Settings with { HidesDetails = false };
        Assert.Equal("Diş hekimi", _panel.Calendar.Events[0].Title);
        Assert.Equal("Tahlil sonucu", _panel.Tasks.Rows[0].Title);
    }

    [Fact]
    public void Gecmis_gunler_ayari_yalniz_bu_haftayi_kisaltir()
    {
        _events.Add(Guid.NewGuid(), Draft("Dünkü", Noon.AddDays(-1)));
        _events.Add(Guid.NewGuid(), Draft("Bugünkü", Noon));
        Assert.Equal((7, "28 Ara – 3 Oca"), (_panel.Calendar.Days.Count, _panel.Calendar.RangeTitle));

        _panel.Settings = _panel.Settings with { HidesPastDays = true };
        Assert.Equal((5, new DateOnly(2026, 12, 30)), (_panel.Calendar.Days.Count, _panel.Calendar.Days[0]));
        Assert.Equal(("30 Ara – 3 Oca", "2026 / 2027"), (_panel.Calendar.RangeTitle, _panel.Calendar.YearTitle));
        Assert.Equal("Bugünkü", Assert.Single(_panel.Calendar.Events).Title);
        Assert.Equal(7, _windowCalendar.Days.Count); // Uygulama penceresi değişmez.

        _panel.Calendar.Previous.Execute(null);
        Assert.Equal(7, _panel.Calendar.Days.Count);
        _panel.Calendar.Next.Execute(null);
        Assert.Equal(5, _panel.Calendar.Days.Count);
        _panel.Calendar.Next.Execute(null);
        Assert.Equal((7, "4 – 10 Oca"), (_panel.Calendar.Days.Count, _panel.Calendar.RangeTitle));

        _panel.Settings = _panel.Settings with { HidesPastDays = false };
        _panel.Calendar.GoToToday.Execute(null);
        Assert.Equal((7, 2), (_panel.Calendar.Days.Count, _panel.Calendar.Events.Count));
    }

    [Fact]
    public void Gece_yarisi_dun_de_gizlenir_ve_pazar_tek_gun_kalir()
    {
        _panel.Settings = _panel.Settings with { HidesPastDays = true };
        _panel.ToggleLock();

        _clock.Now = _clock.Now.AddDays(1);
        _panel.Calendar.RefreshToday();
        Assert.Equal((4, new DateOnly(2026, 12, 31)), (_panel.Calendar.Days.Count, _panel.Calendar.Days[0]));

        _clock.Now = _clock.Now.AddDays(3);
        _panel.Calendar.RefreshToday();
        Assert.Equal(new DateOnly(2027, 1, 3), Assert.Single(_panel.Calendar.Days));
        Assert.Equal(("3 Oca", "2027"), (_panel.Calendar.RangeTitle, _panel.Calendar.YearTitle));

        _clock.Now = _clock.Now.AddDays(1);
        _panel.Calendar.GoToToday.Execute(null);
        Assert.Equal((7, new DateOnly(2027, 1, 4)), (_panel.Calendar.Days.Count, _panel.Calendar.Days[0]));
    }

    [Fact]
    public void Gizli_gundeki_etkinlige_gidilince_butun_hafta_gorunur()
    {
        _events.Add(Guid.NewGuid(), Draft("Dünkü", Noon.AddDays(-1)));
        _panel.Settings = _panel.Settings with { HidesPastDays = true };
        _panel.ToggleLock();

        _panel.Calendar.Reveal(Assert.Single(_windowCalendar.Events));
        Assert.Equal(7, _panel.Calendar.Days.Count);
        Assert.Equal("Dünkü", _panel.Calendar.Editor!.Title);

        _panel.ToggleLock();
        Assert.Equal(5, _panel.Calendar.Days.Count);
    }

    [Fact]
    public void Pencerede_kopyalanan_panelde_yapistirilir_ve_metin_maskelenmez()
    {
        _events.Add(Guid.NewGuid(), Draft("Doktor", Noon));
        _panel.Settings = _panel.Settings with { HidesDetails = true };
        Assert.False(_panel.Calendar.CanPaste);

        _panel.ToggleLock();
        _panel.Calendar.Copy(Assert.Single(_panel.Calendar.Events));
        Assert.DoesNotContain("Doktor", _panel.Calendar.Message);
        Assert.True(_windowCalendar.CanPaste);

        _windowCalendar.Paste(Noon.AddDays(1));
        Assert.Equal(["Doktor", "Doktor"], _windowCalendar.Events.Select(e => e.Title));
        Assert.Equal(2, _panel.Calendar.Events.Count);
    }

    [Theory]
    [InlineData(125, 1.25)]
    [InlineData(0, 0.8)] // Elle bozulmuş dosya yazıyı yok etmez.
    [InlineData(900, 1.5)]
    public void Yazi_boyutu_panele_sinirlar_icinde_uygulanir(double saved, double scale)
    {
        var store = new SettingsStore(Path.Combine(_database.Folder, "boyut.json"));
        store.Update(s => s with { TextSize = saved });
        _panel.Settings = store.Load();
        Assert.Equal(scale, _panel.TextScale.Value.M11);
    }

    private static EventDraft Draft(string title, DateTime start) => new() { Title = title, Start = start, End = start.AddHours(1) };

    private void Choose(string option) =>
        _panel.Prompts.Current!.Options.Single(o => o.Text == option).Command.Execute(null);
}
