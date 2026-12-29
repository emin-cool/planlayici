using Planlayici.Core;
using System.Windows.Input;

namespace Planlayici.App;

public sealed record PromptOption(string Text, ICommand Command);

/// <summary>Uygulama içinde sorulan tek soru. Son seçenek her zaman vazgeçmektir.</summary>
public sealed record Prompt(string Title, string Detail, IReadOnlyList<PromptOption> Options);

/// <summary>Takvim ve görev sayfalarının ortak sorusu; açıkken arkadaki sayfa kullanılamaz.</summary>
public sealed class PromptHost : ObservableObject
{
    private Prompt? _current;

    public Prompt? Current
    {
        get => _current;
        private set
        {
            if (Set(ref _current, value))
            {
                Raise(nameof(IsOpen));
                Raise(nameof(IsClosed));
            }
        }
    }

    public bool IsOpen => Current is not null;

    public bool IsClosed => Current is null;

    public void Ask(string title, string detail, string cancel, params (string Text, Action Action)[] options)
    {
        ICommand Closing(Action? action) => new RelayCommand(() =>
        {
            Current = null;
            action?.Invoke();
        });

        Current = new Prompt(
            title,
            detail,
            [.. options.Select(o => new PromptOption(o.Text, Closing(o.Action))), new PromptOption(cancel, Closing(null))]);
    }

    public void AskUnsaved(Action save, Action discard) => Ask(
        L.T("Kaydedilmemiş değişiklik var"),
        L.T("Değişiklikleri kaydetmek ister misin?"),
        L.T("Düzenlemeye dön"),
        (L.T("Kaydet"), save),
        (L.T("Değişiklikleri at"), discard));

    /// <summary>Esc: vazgeçer. Açık soru yoksa false.</summary>
    public bool Dismiss()
    {
        var wasOpen = IsOpen;
        Current = null;
        return wasOpen;
    }
}
