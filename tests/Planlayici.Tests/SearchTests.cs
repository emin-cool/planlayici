using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Tests;

/// <summary>Etkinlik arama, Delete ile silme ve şu anki saat.</summary>
public sealed class SearchTests : IDisposable
{
    private readonly TempDatabase _database = new();
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 30, 12, 10, 40, TimeSpan.Zero));
    private readonly PromptHost _prompts = new();
    private readonly CalendarStore _events;
    private readonly CalendarViewModel _calendar;

    public SearchTests()
    {
        _events = new CalendarStore(_database.Open(_clock), _clock);
        _calendar = new CalendarViewModel(_events, _clock, _prompts);
    }

    public void Dispose() => _database.Dispose();

    [Fact]
    public void Baslik_yer_ve_notta_harf_buyuklugune_bakmadan_bulur()
    {
        Add("İNGİLİZCE sınavı", 40);
        Add("Dişçi", 3, location: "Kızılay");
        Add("Toplantı", -20, note: "bütçe konuşulacak");
        _calendar.OpenSearch.Execute(null);
        Assert.StartsWith("Başlık, yer ya da", _calendar.SearchHint);

        Assert.Equal(["İNGİLİZCE sınavı"], Found("ingilizce"));
        Assert.Equal(["Dişçi"], Found("kızılay"));
        Assert.Equal(["Toplantı"], Found("bütçe"));
        Assert.True(_calendar.SearchResults[0].IsPast);
        Assert.Empty(Found("yok böyle"));
        Assert.Equal("“yok böyle” ile eşleşen etkinlik yok.", _calendar.SearchHint);
    }

    [Fact]
    public void Tekrarlayan_etkinlik_bir_kez_ve_siradaki_gunuyle_gelir()
    {
        Add("Spor", -14, repeat: Repeat.Weekly);
        _calendar.OpenSearch.Execute(null);

        Assert.Single(Found("spor"));
        Assert.StartsWith("6 Ocak", _calendar.SearchResults[0].When);
    }

    [Fact]
    public void Sonuc_acilinca_gunune_gider_Esc_once_ayrintiyi_sonra_aramayi_kapatir()
    {
        Add("Sınav", 40);
        _calendar.OpenSearch.Execute(null);
        Found("sınav");
        _calendar.SearchResults[0].Open.Execute(null);

        Assert.Equal(("Sınav", false), (_calendar.Selected!.Title, _calendar.ShowsSearch));
        Assert.Contains(new DateOnly(2027, 2, 8), _calendar.Days);
        Assert.True(_calendar.HandleEscape());
        Assert.True(_calendar.ShowsSearch);
        Assert.Equal("sınav", _calendar.SearchText);
        Assert.True(_calendar.HandleEscape());
        Assert.False(_calendar.IsSearching);
    }

    [Fact]
    public void Gizli_takvimin_etkinligi_ne_gorunur_ne_bulunur()
    {
        Add("Bizim", 0);
        Add("Okul", 0, calendar: "ders");
        Assert.Equal(2, _calendar.Events.Count);

        _calendar.HiddenCalendars = ["ders"];
        _calendar.OpenSearch.Execute(null);
        Assert.Equal(["Bizim"], _calendar.Events.Select(e => e.Title));
        Assert.Empty(Found("okul"));
        _calendar.HiddenCalendars = [""];
        Assert.Equal(["Okul"], _calendar.Events.Select(e => e.Title));
    }

    [Fact]
    public void Delete_tusu_siler_geri_al_dondurur_seride_sorar()
    {
        Add("Kahve", 0);
        _calendar.Remove(_calendar.Events[0]);
        Assert.Empty(_calendar.Events);
        _calendar.Undo.Execute(null);
        Assert.Single(_calendar.Events);

        Add("Ders", 1, repeat: Repeat.Daily);
        _calendar.Remove(_calendar.Events.First(e => e.Title == "Ders"));
        Assert.False(_prompts.IsClosed);
        _prompts.Dismiss();
        Assert.Contains(_calendar.Events, e => e.Title == "Ders");
    }

    [Fact]
    public void Simdi_cizgisi_dakika_degisince_ilerler()
    {
        Assert.Equal(new DateTime(2026, 12, 30, 12, 10, 0), _calendar.Now);
        var changes = 0;
        _calendar.PropertyChanged += (_, e) => changes += e.PropertyName == nameof(_calendar.Now) ? 1 : 0;
        _clock.Now = _clock.Now.AddSeconds(10);
        _calendar.RefreshToday();
        _clock.Now = _clock.Now.AddSeconds(20);
        _calendar.RefreshToday();

        Assert.Equal((1, new DateTime(2026, 12, 30, 12, 11, 0)), (changes, _calendar.Now));
    }

    private List<string> Found(string text)
    {
        _calendar.SearchText = text;
        return _calendar.SearchResults.Select(r => r.Title).ToList();
    }

    private void Add(string title, int days, string? location = null, string? note = null, Repeat repeat = Repeat.None, string? calendar = null)
    {
        var start = new DateTime(2026, 12, 30, 10, 0, 0).AddDays(days);
        _events.Add(Guid.NewGuid(), new EventDraft
        {
            Title = title, Start = start, End = start.AddHours(1), Location = location, Note = note, Repeat = repeat, Calendar = calendar,
        });
    }
}
