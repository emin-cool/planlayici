using System.Windows.Input;
using System.Windows.Interop;

namespace Planlayici.App;

/// <summary>Her yerden çalışan tuş birleşimi; ayarlarda "Ctrl+Alt+C" biçiminde saklanır.</summary>
public readonly record struct KeyCombination(ModifierKeys Modifiers, Key Key)
{
    private static readonly (ModifierKeys Modifier, string Name)[] Names =
    [
        (ModifierKeys.Control, "Ctrl"),
        (ModifierKeys.Alt, "Alt"),
        (ModifierKeys.Shift, "Shift"),
        (ModifierKeys.Windows, "Win"),
    ];

    /// <summary>
    /// Harf, rakam ya da F tuşu ile Ctrl, Alt ve Win'den en az biri gerekir. Yalnız Shift, yazı yazmayı bozar.
    /// </summary>
    public bool IsUsable =>
        (Modifiers & ~ModifierKeys.Shift) != ModifierKeys.None
        && Key is (>= Key.A and <= Key.Z) or (>= Key.D0 and <= Key.D9) or (>= Key.F1 and <= Key.F11);

    public static KeyCombination? TryParse(string? text)
    {
        var parts = (text ?? "").Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return null;
        }

        var modifiers = ModifierKeys.None;
        foreach (var part in parts[..^1])
        {
            var match = Names.FirstOrDefault(n => n.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
            if (match.Name is null)
            {
                return null;
            }

            modifiers |= match.Modifier;
        }

        var name = parts[^1] is [>= '0' and <= '9'] ? "D" + parts[^1] : parts[^1];
        return Enum.TryParse<Key>(name, ignoreCase: true, out var key) && new KeyCombination(modifiers, key) is { IsUsable: true } found
            ? found
            : null;
    }

    public override string ToString()
    {
        var modifiers = Modifiers;
        var key = Key is >= Key.D0 and <= Key.D9 ? ((int)(Key - Key.D0)).ToString() : Key.ToString();
        return string.Join('+', Names.Where(n => modifiers.HasFlag(n.Modifier)).Select(n => n.Name).Append(key));
    }
}

/// <summary>Belgelenmiş RegisterHotKey kullanır; klavyeyi dinleyen kanca kurmaz.</summary>
internal sealed class GlobalHotkey : IDisposable
{
    private readonly HwndSource _source;
    private readonly Action _pressed;
    private int _id;

    public GlobalHotkey(HwndSource source, Action pressed)
    {
        _source = source;
        _pressed = pressed;
        source.AddHook(OnMessage);
    }

    public KeyCombination? Current { get; private set; }

    /// <summary>Yeni birleşim başka bir uygulamadaysa false döner ve eskisi çalışmaya devam eder.</summary>
    public bool TryUse(KeyCombination next)
    {
        if (next == Current)
        {
            return true;
        }

        // Yeni kimlikle önce yenisi alınır; böylece çakışmada kısayolsuz kalınmaz.
        var id = _id + 1;
        if (!NativeMethods.RegisterHotKey(
                _source.Handle,
                id,
                (uint)next.Modifiers | NativeMethods.NoRepeatModifier,
                (uint)KeyInterop.VirtualKeyFromKey(next.Key)))
        {
            return false;
        }

        Release();
        (_id, Current) = (id, next);
        return true;
    }

    public void Dispose()
    {
        Release();
        _source.RemoveHook(OnMessage);
    }

    private void Release()
    {
        if (Current is not null)
        {
            NativeMethods.UnregisterHotKey(_source.Handle, _id);
            Current = null;
        }
    }

    private IntPtr OnMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == NativeMethods.HotkeyMessage && wParam == _id)
        {
            handled = true;
            _pressed();
        }

        return IntPtr.Zero;
    }
}
