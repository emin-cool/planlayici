using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Tests;

public sealed class CalendarViewModelTests : IDisposable
{
    private readonly TempDatabase _database = new();
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 30, 12, 10, 0, TimeSpan.Zero));
    private readonly PromptHost _prompts = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public void Gun_hafta_ay_gezintisi_yil_sinirini_asar_ve_bugune_doner()
    {
        var calendar = Open();
        Assert.Equal(("28 Ara – 3 Oca", "2026 / 2027"), (calendar.RangeTitle, calendar.YearTitle));

        calendar.Next.Execute(null);
        Assert.Equal(new DateOnly(2027, 1, 4), calendar.Days[0]);

        calendar.GoToToday.Execute(null);
        calendar.Mode = CalendarMode.Month;
        Assert.Equal(("Aralık", "2026"), (calendar.RangeTitle, calendar.YearTitle));
        calendar.Next.Execute(null);
        Assert.Equal(("Ocak", "2027"), (calendar.RangeTitle, calendar.YearTitle));

        calendar.ShowDay(new DateOnly(2026, 12, 31));
        calendar.Next.Execute(null);
        Assert.Equal(new DateOnly(2027, 1, 1), Assert.Single(calendar.Days));
        Assert.Equal(CalendarMode.Day, calendar.Mode);
        Assert.Equal("Bu gün kayıt yok", calendar.Message);
    }

    [Fact]
    public void Gun_degisince_bugun_yenilenir_ama_bakilan_hafta_kalir()
    {
        _clock.Now = new DateTimeOffset(2027, 1, 3, 23, 59, 0, TimeSpan.Zero);
        var calendar = Open();

        _clock.Now = _clock.Now.AddMinutes(2);
        calendar.RefreshToday();

        Assert.Equal(new DateOnly(2027, 1, 4), calendar.Today);
        Assert.Equal(new DateOnly(2026, 12, 28), calendar.Days[0]);
    }

    [Fact]
    public void Yeni_etkinlik_siradaki_yarim_saate_onerilir_ve_kaydedilir()
    {
        var calendar = Open();
        calendar.NewEvent.Execute(null);
        Assert.Equal(("12:30", "13:30"), (calendar.Editor!.StartTime, calendar.Editor.EndTime));

        calendar.Save.Execute(null);
        Assert.Equal("Başlık yaz.", calendar.Editor!.Error);

        calendar.Editor.Title = "Kahve";
        calendar.Save.Execute(null);
        Assert.False(calendar.IsEditing);
        Assert.Equal("Kahve", Assert.Single(calendar.Events).Title);
        Assert.True(calendar.CanUndo);

        calendar.Undo.Execute(null);
        Assert.Empty(calendar.Events);
    }

    [Fact]
    public void Baslangic_degisince_sure_korunur_ve_gecersiz_saat_kaydedilmez()
    {
        var calendar = Open();
        calendar.Add(new DateTime(2026, 12, 30, 22, 30, 0), new DateTime(2026, 12, 30, 23, 30, 0));
        var editor = calendar.Editor!;

        // Elle yazarken geçilen ara değerler sonucu bozmaz.
        editor.StartTime = "2";
        editor.StartTime = "23";
        editor.StartTime = "23:3";
        editor.StartTime = "23:30";
        Assert.Equal((new DateOnly(2026, 12, 31), "00:30"), (editor.EndDate, editor.EndTime));

        editor.StartDate = new DateOnly(2026, 12, 31);
        Assert.Equal(new DateOnly(2027, 1, 1), editor.EndDate);

        editor.Title = "Gece";
        editor.EndTime = "25:00";
        calendar.Save.Execute(null);
        Assert.Contains("09:30", editor.Error);
        Assert.Empty(calendar.Events);
    }

    [Fact]
    public void Tam_gune_cevirme_gece_yarisinda_biten_kaydi_uzatmaz()
    {
        var calendar = Open();
        calendar.Add(new DateTime(2026, 12, 30, 23, 0, 0), new DateTime(2026, 12, 31));
        calendar.Editor!.Title = "Tatil";
        calendar.Editor.IsAllDay = true;
        calendar.Save.Execute(null);

        var saved = Assert.Single(calendar.Events);
        Assert.True(saved.IsAllDay);
        Assert.Equal(new DateTime(2026, 12, 31), saved.End);
    }

    [Fact]
    public void Kaydedilmemis_degisiklik_sorulur_ve_vazgecilebilir()
    {
        var calendar = OpenWith(Repeat.None);
        calendar.Open(calendar.Events[0]);
        Assert.True(calendar.HandleEscape());
        Assert.False(calendar.IsEditing);

        calendar.Open(calendar.Events[0]);
        calendar.Editor!.Title = "Başka";
        Assert.True(calendar.HandleEscape());
        Assert.True(_prompts.IsOpen);

        // Esc soruyu kapatır, düzenleme ve yazılan metin kalır.
        Assert.True(_prompts.Dismiss());
        Assert.Equal("Başka", calendar.Editor!.Title);

        calendar.HandleEscape();
        Choose("Değişiklikleri at");
        Assert.False(calendar.IsEditing);
        Assert.Equal("Ders", calendar.Events[0].Title);
        Assert.False(calendar.HandleEscape());
    }

    [Fact]
    public void Kapatirken_kaydet_secilirse_sonraki_adim_kayittan_sonra_calisir()
    {
        var calendar = OpenWith(Repeat.Daily);
        calendar.Open(calendar.Events[1]);
        calendar.Editor!.Title = "Sınav";
        var closed = false;
        calendar.LeaveEditor(() => closed = true);

        Choose("Kaydet");
        Assert.False(closed);
        Choose("Yalnız bu etkinlik");

        Assert.True(closed);
        Assert.Equal(["Ders", "Sınav", "Ders", "Ders", "Ders"], calendar.Events.Select(e => e.Title));
    }

    [Fact]
    public void Seri_surukleme_once_sorar_vazgecince_hicbir_sey_degismez()
    {
        var calendar = OpenWith(Repeat.Daily);
        var before = calendar.Events;
        var second = before[1];

        calendar.Move(second, second.Start.AddHours(2), second.End.AddHours(2));
        Choose("Vazgeç");
        Assert.Equal(before, calendar.Events);

        calendar.Move(second, second.Start.AddHours(2), second.End.AddHours(2));
        Choose("Yalnız bu etkinlik");
        Assert.Equal([10, 12, 10, 10, 10], calendar.Events.Select(e => e.Start.Hour));

        calendar.Move(calendar.Events[0], second.Start.Date.AddDays(-1).AddHours(8), second.Start.Date.AddDays(-1).AddHours(9));
        Choose("Tüm seri");
        Assert.Equal([8, 12, 8, 8, 8], calendar.Events.Select(e => e.Start.Hour));

        calendar.Undo.Execute(null);
        calendar.Undo.Execute(null);
        Assert.Equal(before, calendar.Events);
    }

    [Fact]
    public void Tekrar_ayari_degisince_yalniz_seri_onerilir()
    {
        var calendar = OpenWith(Repeat.Daily);
        calendar.Open(calendar.Events[2]);
        calendar.Editor!.HasRepeatEnd = true;
        calendar.Editor.RepeatEnd = new DateOnly(2027, 1, 1);
        calendar.Save.Execute(null);

        Assert.DoesNotContain(_prompts.Current!.Options, o => o.Text == "Yalnız bu etkinlik");
        Choose("Seriyi değiştir");
        Assert.Equal(3, calendar.Events.Count);
    }

    [Fact]
    public void Cakisma_uyarir_ama_kaydetmeyi_engellemez()
    {
        var calendar = OpenWith(Repeat.None);
        calendar.Add(new DateTime(2026, 12, 30, 11, 0, 0), new DateTime(2026, 12, 30, 12, 0, 0));
        Assert.Null(calendar.Editor!.OverlapText);

        calendar.Editor.StartTime = "10:45";
        Assert.Contains("“Ders”", calendar.Editor.OverlapText);

        calendar.Editor.Title = "Toplantı";
        calendar.Save.Execute(null);
        Assert.Equal(2, calendar.Events.Count);
        Assert.Contains("çakışıyor", calendar.Message);
    }

    [Fact]
    public void Silme_seride_sorar_ve_geri_alinir()
    {
        var calendar = OpenWith(Repeat.Weekly);
        calendar.Open(calendar.Events[0]);
        calendar.Delete.Execute(null);
        Choose("Tüm seri");
        Assert.Empty(calendar.Events);

        calendar.Undo.Execute(null);
        Assert.Equal(Repeat.Weekly, Assert.Single(calendar.Events).Repeat);
    }

    [Fact]
    public void Baska_pencerede_silinen_kayitta_yazilanlar_kaybolmaz()
    {
        var calendar = OpenWith(Repeat.None);
        calendar.Open(calendar.Events[0]);
        calendar.Editor!.Title = "Uzun not";
        _database.Open().Write(ChangeSet.For(calendar.Selected!.RootId, (EventAggregate?)null));

        calendar.Save.Execute(null);

        Assert.Equal("Uzun not", calendar.Editor!.Title);
        Assert.Contains("artık yok", calendar.Editor.Error);
    }

    [Fact]
    public void Ay_tam_haftalardan_olusur()
    {
        var days = MonthGrid.Days(new DateOnly(2027, 1, 15));

        Assert.Equal((new DateOnly(2026, 12, 28), new DateOnly(2027, 1, 31)), (days[0], days[^1]));
        Assert.Equal(28, MonthGrid.Days(new DateOnly(2027, 2, 1)).Count);
    }

    [Fact]
    public void Tam_gun_seritleri_gorunen_gunlere_kirpilir_ve_ust_uste_binmez()
    {
        CalendarEvent AllDay(string title, string first, string end) =>
            new(Guid.NewGuid(), title, DateTime.Parse(first), DateTime.Parse(end), EventColor.Sage) { IsAllDay = true };

        var placements = AllDayLayout.Arrange(
            [
                AllDay("Uzun", "2026-12-20", "2026-12-31"),
                AllDay("Yılbaşı", "2026-12-31", "2027-01-02"),
                AllDay("Çakışan", "2026-12-30", "2026-12-31"),
                AllDay("Sonra", "2027-01-04", "2027-01-05"),
            ],
            WeekRange.Containing(new DateOnly(2026, 12, 28)).Days);

        Assert.Equal(
            [("Uzun", 0, 3, 0), ("Çakışan", 2, 1, 1), ("Yılbaşı", 3, 2, 0)],
            placements.Select(p => (p.Event.Title, p.Column, p.ColumnCount, p.Lane)));
    }

    [Theory]
    [InlineData("00:05", "00:45")]
    [InlineData("07:00", "08:00")]
    [InlineData("09:00", "09:15")]
    [InlineData("09:15", "09:30")]
    [InlineData("22:00", "23:00")]
    [InlineData("23:45", "00:00")]
    public void Gunun_her_saatindeki_kayit_acilir_ve_saatini_korur(string start, string end)
    {
        var calendar = Open();
        calendar.NewEvent.Execute(null);
        calendar.Editor!.Title = "Kayıt";
        calendar.Editor.StartTime = start;
        calendar.Editor.EndTime = end;
        if (end == "00:00")
        {
            calendar.Editor.EndDate = calendar.Editor.StartDate.AddDays(1);
        }

        calendar.Save.Execute(null);
        calendar.CloseEditor.Execute(null);

        var item = Assert.Single(Open().Events);
        calendar.Open(item);
        Assert.Equal((start, end), (calendar.Editor!.StartTime, calendar.Editor.EndTime));
    }

    [Fact]
    public void Kopyalanan_etkinlik_ayrintisiyla_yapistirilir_ve_geri_alinir()
    {
        var calendar = Open();
        calendar.Paste(new DateTime(2026, 12, 31, 9, 0, 0));
        Assert.Empty(calendar.Events);

        var draft = new EventDraft
        {
            Title = "Kimya",
            Start = new DateTime(2026, 12, 30, 13, 30, 0),
            End = new DateTime(2026, 12, 30, 15, 15, 0),
            Color = EventColor.Sand,
            Location = "B-204",
            Note = "Defter",
            ReminderMinutes = 5,
        };
        calendar.AddNow(draft);
        calendar.Copy(Assert.Single(calendar.Events));
        Assert.Equal("“Kimya” kopyalandı. Yapıştırmak için boş bir yere sağ tıkla.", calendar.Message);

        calendar.Paste(new DateTime(2027, 1, 1, 10, 0, 0));
        Assert.Equal("“Kimya” yapıştırıldı.", calendar.Message);
        var copy = Assert.Single(calendar.Events, e => e.Start.Day == 1);
        Assert.Equal(
            draft with { Start = new DateTime(2027, 1, 1, 10, 0, 0), End = new DateTime(2027, 1, 1, 11, 45, 0) }, EventDraft.From(copy));

        calendar.PasteOn(new DateOnly(2027, 1, 2));
        Assert.Equal(new DateTime(2027, 1, 2, 13, 30, 0), calendar.Events[^1].Start);

        calendar.Undo.Execute(null);
        calendar.Undo.Execute(null);
        Assert.Equal(draft, EventDraft.From(Assert.Single(calendar.Events)));
    }

    [Fact]
    public void Renk_ayrinti_acilmadan_degisir_ve_seride_kapsam_sorulur()
    {
        var calendar = OpenWith(Repeat.Daily);
        calendar.Recolor(calendar.Events[0], EventColor.Sage);
        Assert.False(_prompts.IsOpen); // Zaten o renkte.

        calendar.Recolor(calendar.Events[1], EventColor.Sand);
        Choose("Yalnız bu etkinlik");
        Assert.Equal((EventColor.Sage, EventColor.Sand, "“Ders” yeni renginde."), (calendar.Events[0].Color, calendar.Events[1].Color, calendar.Message));
        Assert.False(calendar.IsEditing);

        calendar.Undo.Execute(null);
        calendar.Recolor(calendar.Events[0], EventColor.Ice);
        Choose("Tüm seri");
        Assert.All(calendar.Events, e => Assert.Equal(EventColor.Ice, e.Color));
    }

    [Fact]
    public void Seriden_yalniz_tiklanan_gun_kopyalanir()
    {
        var calendar = OpenWith(Repeat.Weekly);
        calendar.Copy(Assert.Single(calendar.Events));
        calendar.Paste(new DateTime(2026, 12, 31, 10, 0, 0));

        Assert.Equal([Repeat.Weekly, Repeat.None], calendar.Events.Select(e => e.Repeat));
        calendar.Next.Execute(null);
        Assert.Single(calendar.Events);
    }

    [Fact]
    public void Tam_gun_kaydi_saate_yapistirilsa_da_tam_gun_kalir()
    {
        var calendar = Open();
        var day = new DateTime(2026, 12, 29);
        calendar.AddNow(new EventDraft { Title = "Gezi", Start = day, End = day.AddDays(2), IsAllDay = true });
        calendar.Copy(Assert.Single(calendar.Events));
        calendar.Paste(new DateTime(2027, 1, 1, 15, 30, 0));

        var copy = calendar.Events.Single(e => e.Start != day);
        Assert.Equal((true, new DateTime(2027, 1, 1), new DateTime(2027, 1, 3)), (copy.IsAllDay, copy.Start, copy.End));
    }

    [Fact]
    public void Etkinlige_basinca_kart_ikinci_basista_duzenleme_acilir()
    {
        var calendar = Open();
        calendar.AddNow(new EventDraft
        {
            Title = "Aile yemeği",
            Start = new DateTime(2027, 1, 1, 18, 0, 0),
            End = new DateTime(2027, 1, 1, 21, 0, 0),
            Color = EventColor.Rose,
            Location = "Annemler",
            ReminderMinutes = 45,
        });
        calendar.HidesDetails = true; // Basılan etkinliğin ayrıntısı gizlilikte de görünür.

        calendar.ShowCard(calendar.Events[0]);
        var card = calendar.Card!;
        Assert.Equal(
            ("Aile yemeği", "1 Ocak Cuma, 18:00–21:00", "Annemler", "45 dakika önce", "RoseStrip"),
            (card.Title, card.When, card.Place, card.Reminder, card.BrushKey));
        Assert.False(calendar.IsEditing);
        Assert.True(calendar.Events[0].IsSameAs(calendar.Selected));

        calendar.ShowCard(calendar.Events[0]);
        Assert.Equal((false, "Aile yemeği"), (calendar.HasCard, calendar.Editor!.Title));
        Assert.True(calendar.HandleEscape());

        calendar.ShowCard(calendar.Events[0]);
        Assert.True(calendar.HandleEscape());
        Assert.Equal((false, null), (calendar.HasCard, calendar.Selected));
        Assert.False(calendar.HandleEscape());
    }

    [Fact]
    public void Kart_kopyalar_siler_ve_etkinlik_gidince_kapanir()
    {
        var calendar = OpenWith(Repeat.Daily);
        calendar.ShowCard(calendar.Events[0]);
        Assert.Equal(("30 Aralık Çarşamba, 10:00–11:00, her gün", null), (calendar.Card!.When, calendar.Card.Reminder));
        calendar.CopyCard.Execute(null);
        Assert.Equal((false, true), (calendar.HasCard, calendar.CanPaste));

        calendar.ShowCard(calendar.Events[1]);
        calendar.Next.Execute(null);
        Assert.False(calendar.HasCard);
        calendar.Previous.Execute(null);

        calendar.ShowCard(calendar.Events[1]);
        calendar.DeleteCard.Execute(null);
        Choose("Yalnız bu etkinlik");
        Assert.Equal((4, false), (calendar.Events.Count, calendar.HasCard));

        calendar.ShowCard(calendar.Events[1]);
        calendar.EditCard.Execute(null);
        Assert.Equal((true, false), (calendar.IsEditing, calendar.HasCard));
    }

    [Fact]
    public void Kucuk_ay_bakilan_haftayi_gosterir_ve_basilan_gune_gider()
    {
        var calendar = Open();
        DateOnly? opened = null;
        var month = new MiniMonthViewModel(calendar, day => calendar.GoTo((opened = day).Value));
        var days = month.Weeks.SelectMany(w => w.Days).ToList();
        Assert.Equal(("Aralık 2026", "Pt", 42), (month.Title, MiniMonthViewModel.DayNames[0], days.Count));
        Assert.Equal(["30", "1"], days.Take(2).Select(d => d.Text));
        Assert.Equal([false, true], days.Take(2).Select(d => d.IsInMonth));
        Assert.Equal("30 Aralık 2026 Çarşamba, bugün", days.Single(d => d.IsToday).Name);
        Assert.Equal([4], month.Weeks.Index().Where(w => w.Item.IsShown).Select(w => w.Index));

        // Okla bakılan ay, dakika ilerledi diye geri dönmez; takvim de yerinde kalır.
        month.Next.Execute(null);
        calendar.RefreshToday();
        Assert.Equal(("Ocak 2027", new DateOnly(2026, 12, 30)), (month.Title, calendar.Date));
        Assert.Equal("1", days[4].Text);

        days[10].Open.Execute(null);
        Assert.Equal((new DateOnly(2027, 1, 7), new DateOnly(2027, 1, 4)), (opened, calendar.Days[0]));
        Assert.Equal([1], month.Weeks.Index().Where(w => w.Item.IsShown).Select(w => w.Index));

        calendar.Mode = CalendarMode.Day;
        Assert.DoesNotContain(month.Weeks, w => w.IsShown);
        Assert.Equal("7", days.Single(d => d.IsShown).Text);
        calendar.GoToToday.Execute(null);
        Assert.Equal("Aralık 2026", month.Title);
    }

    [Theory]
    [InlineData(100, 50, 220, 228, 50)] // Sağında.
    [InlineData(700, 50, 820, 432, 50)] // Solunda.
    [InlineData(64, 50, 990, 722, 50)] // Gün görünümü: etkinliğin sağ ucunda.
    [InlineData(100, 580, 220, 228, 400)] // Altta taşmaz.
    [InlineData(100, -90, 220, 228, 0)]
    public void Kart_etkinligin_yaninda_ve_alanin_icinde_durur(double left, double top, double right, double x, double y) =>
        Assert.Equal((x, y), CardPlace.Beside(left, top, right, 1000, 600, 260, 200));

    private void Choose(string option) =>
        _prompts.Current!.Options.Single(o => o.Text == option).Command.Execute(null);

    private CalendarViewModel Open() => new(new CalendarStore(_database.Open(), _clock), _clock, _prompts);

    /// <summary>30 Aralık 10.00–11.00 "Ders"; günlük tekrarda haftada beş örnek görünür.</summary>
    private CalendarViewModel OpenWith(Repeat repeat)
    {
        var id = Guid.NewGuid();
        var draft = new EventDraft
        {
            Title = "Ders",
            Start = new DateTime(2026, 12, 30, 10, 0, 0),
            End = new DateTime(2026, 12, 30, 11, 0, 0),
            Repeat = repeat,
        };
        _database.Open().Write(ChangeSet.For(id, EventEditing.Create(draft, id, TimeZoneInfo.Utc)));
        return Open();
    }
}
