using System.Windows.Input;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Etkinlik renklerinin adları: kullanıcının verdiği ("Ders"), yoksa rengin kendisi ("Mavi").</summary>
public static class EventColors
{
    public const int LongestName = 24;

    private static IReadOnlyDictionary<string, string>? _names;

    /// <summary>Adlar değişti; açık listeler kendini yeniler.</summary>
    public static event Action? Changed;

    public static IReadOnlyList<EventColor> All { get; } = Enum.GetValues<EventColor>();

    public static string DefaultName(EventColor color) => color switch
    {
        EventColor.Ice => L.T("Mavi"),
        EventColor.Sand => L.T("Kum"),
        EventColor.Amber => L.T("Turuncu"),
        EventColor.Coral => L.T("Kırmızı"),
        EventColor.Rose => L.T("Pembe"),
        EventColor.Lilac => L.T("Mor"),
        EventColor.Stone => L.T("Gri"),
        _ => L.T("Yeşil"),
    };

    public static string? OwnName(EventColor color) => _names?.GetValueOrDefault(color.ToString());

    public static string NameOf(EventColor color) => OwnName(color) ?? DefaultName(color);

    public static void Use(IReadOnlyDictionary<string, string>? names)
    {
        if (!ReferenceEquals(_names, names))
        {
            _names = names;
            Changed?.Invoke();
        }
    }
}

/// <summary>Ayrıntı panelindeki renk düğmesi.</summary>
public sealed class ColorOption(EventColor color, Func<EventColor> selected, Action<EventColor> select) : ObservableObject
{
    public EventColor Color { get; } = color;

    public string Name => EventColors.NameOf(Color);

    /// <summary>Tema kaynaklarındaki fırçanın adı.</summary>
    public string BrushKey { get; } = $"{color}Strip";

    public bool IsSelected
    {
        get => selected() == Color;
        set
        {
            if (value)
            {
                select(Color);
            }
        }
    }

    public void Refresh() => Raise("");
}

/// <summary>Ayarlardaki renk adı satırı.</summary>
public sealed class ColorNameRow(EventColor color, Preferences preferences) : ObservableObject
{
    public string BrushKey { get; } = $"{color}Strip";

    public string DefaultName { get; } = EventColors.DefaultName(color);

    public string FieldName { get; } = L.F($"{EventColors.DefaultName(color)} rengin adı");

    public string Name
    {
        get => preferences.Current.ColorNames?.GetValueOrDefault(color.ToString()) ?? "";
        set
        {
            var name = value.Trim();
            if (name == Name)
            {
                return;
            }

            var names = new Dictionary<string, string>(preferences.Current.ColorNames ?? new Dictionary<string, string>());
            names.Remove(color.ToString());
            if (name.Length > 0)
            {
                names[color.ToString()] = name[..Math.Min(name.Length, EventColors.LongestName)];
            }

            preferences.Update(s => s with { ColorNames = names.Count == 0 ? null : names });
            Raise();
        }
    }
}

/// <summary>Kenardaki takvim listesinin bir satırı: etkinlikleri görünsün mü?</summary>
public sealed class CalendarToggle(CalendarName calendar, Preferences preferences) : ObservableObject
{
    private string Key { get; } = calendar.Id ?? "";

    public string Name { get; } = calendar.Name;

    public bool IsShown
    {
        get => preferences.Current.HiddenCalendars?.Contains(Key) != true;
        set
        {
            var hidden = (preferences.Current.HiddenCalendars ?? []).Where(c => c != Key).ToList();
            if (!value)
            {
                hidden.Add(Key);
            }

            preferences.Update(s => s with { HiddenCalendars = hidden.Count == 0 ? null : hidden });
            Raise();
        }
    }
}

/// <summary>Birden çok Google takvimi eşitleniyorsa hangilerinin görüneceği.</summary>
public sealed class CalendarListViewModel : ObservableObject
{
    private readonly CalendarStore _store;
    private readonly Preferences _preferences;
    private IReadOnlyList<CalendarName> _names = [];

    public CalendarListViewModel(CalendarStore store, Preferences preferences)
    {
        (_store, _preferences) = (store, preferences);
        Refresh();
    }

    public IReadOnlyList<CalendarToggle> Rows { get; private set; } = [];

    /// <summary>Tek takvimde seçilecek bir şey yoktur.</summary>
    public bool IsUseful => Rows.Count > 1;

    /// <summary>Takvim eklenmiş ya da kaldırılmış olabilir.</summary>
    public void Refresh()
    {
        IReadOnlyList<CalendarName> names;
        try
        {
            names = _store.Calendars;
        }
        catch (PlannerDataException)
        {
            return; // Dosya o an kullanılamıyor; sonraki değişiklikte yeniden bakılır.
        }

        if (!names.SequenceEqual(_names))
        {
            _names = names;
            Rows = names.Select(n => new CalendarToggle(n, _preferences)).ToList();
            Raise("");
        }
    }
}
