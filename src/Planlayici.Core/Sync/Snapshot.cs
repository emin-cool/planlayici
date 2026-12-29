using System.Text.Json;

namespace Planlayici.Core;

/// <summary>
/// Bir kaydın eşitlenen alanları, iki tarafta da aynı yazılan metinler olarak. Yerel hal, Google'daki hal ve
/// son eşitlenen hal bu biçimde karşılaştırılır. Olmayan alan boştur.
/// </summary>
internal sealed class Snapshot
{
    /// <summary>Yalnız Google tarafını ilgilendiren alanlar; yerel halle karşılaştırılmaz.</summary>
    private const char RemoteOnly = '_';

    private readonly SortedDictionary<string, string> _values = new(StringComparer.Ordinal);

    public IReadOnlyCollection<string> Keys => _values.Keys;

    public string? this[string key]
    {
        get => _values.GetValueOrDefault(key);
        set
        {
            if (value is null)
            {
                _values.Remove(key);
            }
            else
            {
                _values[key] = value;
            }
        }
    }

    public static Snapshot? Parse(string? json)
    {
        if (json is null)
        {
            return null;
        }

        var result = new Snapshot();
        foreach (var (key, value) in JsonSerializer.Deserialize<Dictionary<string, string>>(json)!)
        {
            result[key] = value;
        }

        return result;
    }

    public override string ToString() => JsonSerializer.Serialize(_values);

    public Snapshot Where(Func<string, bool> keep)
    {
        var result = new Snapshot();
        foreach (var (key, value) in _values.Where(v => keep(v.Key)))
        {
            result[key] = value;
        }

        return result;
    }

    public void Take(Snapshot other)
    {
        foreach (var (key, value) in other._values)
        {
            this[key] = value;
        }
    }

    public bool SameAs(Snapshot other) => ChangesFrom(other).Count == 0;

    /// <summary>İki halde farklı olan alanlar.</summary>
    public List<string> ChangesFrom(Snapshot other) => _values.Keys.Union(other._values.Keys)
        .Where(k => k[0] != RemoteOnly && this[k] != other[k]).ToList();

    /// <summary>
    /// Üç yönlü birleştirme: yalnız bir tarafın değiştirdiği alan o taraftan alınır. İkisi de değiştirdiyse
    /// sonraki değişiklik kazanır, kaybeden <paramref name="lost"/> içinde bildirilir.
    /// </summary>
    public static Snapshot Merge(
        Snapshot last, Snapshot local, Snapshot remote, bool localIsNewer, out List<(string Key, bool LostLocal)> lost)
    {
        var merged = new Snapshot();
        lost = [];
        foreach (var key in local._values.Keys.Union(remote._values.Keys))
        {
            var (before, mine, theirs) = (last[key], local[key], remote[key]);
            if (key[0] == RemoteOnly || mine == before || mine == theirs)
            {
                merged[key] = theirs;
            }
            else if (theirs == before)
            {
                merged[key] = mine;
            }
            else
            {
                merged[key] = localIsNewer ? mine : theirs;
                lost.Add((key, !localIsNewer));
            }
        }

        return merged;
    }
}
