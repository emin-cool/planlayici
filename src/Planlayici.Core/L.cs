using System.Globalization;

namespace Planlayici.Core;

/// <summary>
/// Arayüz dili. Kaynak metin Türkçedir ve çevirinin anahtarıdır; çevirisi olmayan metin Türkçe kalır.
/// </summary>
public static class L
{
    public const string Turkish = "tr";
    public const string English = "en";

    /// <summary>Tarih ve sayı biçimi; Windows bölge ayarından bağımsızdır.</summary>
    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("tr-TR");

    public static bool IsEnglish { get; private set; }

    /// <summary>Uygulama açılırken bir kez çağrılır; açık pencereler dil değiştirmez.</summary>
    public static void Use(string language)
    {
        IsEnglish = language == English;
        Culture = CultureInfo.GetCultureInfo(IsEnglish ? "en-GB" : "tr-TR");
    }

    /// <summary>Kayıtlı seçim, yoksa sistem dili ya da bölgesi Türkçeyse Türkçe, değilse İngilizce.</summary>
    public static string Choose(string? saved, CultureInfo interfaceCulture, CultureInfo region) =>
        saved is Turkish or English ? saved
        : interfaceCulture.TwoLetterISOLanguageName == Turkish || region.TwoLetterISOLanguageName == Turkish ? Turkish
        : English;

    public static string T(string turkish) =>
        IsEnglish && EnglishTexts.All.TryGetValue(turkish, out var english) ? english : turkish;

    /// <summary>
    /// İçinde değer olan metin. Çevirideki "tekil|çoğul" ayrımı ilk sayıya göre seçilir.
    /// </summary>
    public static string F(FormattableString turkish)
    {
        var arguments = turkish.GetArguments();
        var format = T(turkish.Format);
        if (IsEnglish && format.Split('|') is [var one, var many])
        {
            format = arguments.FirstOrDefault(a => a is int) is 1 ? one : many;
        }

        return string.Format(Culture, format, arguments);
    }
}
