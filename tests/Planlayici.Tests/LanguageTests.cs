using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Planlayici.App;
using Planlayici.Core;

namespace Planlayici.Tests;

/// <summary>Dil bütün süreçte ortaktır; İngilizceye geçen testler diğerleriyle aynı anda çalışmaz.</summary>
[CollectionDefinition("Dil", DisableParallelization = true)]
public sealed class LanguageCollection;

[Collection("Dil")]
public sealed partial class LanguageTests : IDisposable
{
    public void Dispose() => L.Use(L.Turkish);

    [Fact]
    public void EveryInterfaceTextHasAnEnglishTranslation()
    {
        var used = SourceKeys().ToHashSet();

        Assert.True(used.Count > 300);
        Assert.Empty(used.Where(k => !EnglishTexts.All.ContainsKey(k)));
        Assert.Empty(EnglishTexts.All.Keys.Where(k => !used.Contains(k)));
    }

    [Fact]
    public void TranslationsUseTheSamePlaceholders() => Assert.All(EnglishTexts.All, pair => Assert.All(
        pair.Key.Contains("*.") ? [pair.Value] : pair.Value.Split('|'),
        text => Assert.Equal(Holes(pair.Key), Holes(text))));

    [Fact]
    public void EnglishTextsHaveNoTurkishLeft() => Assert.All(
        EnglishTexts.All.Values,
        text => Assert.DoesNotMatch("[ğüşıöçĞÜŞİÖÇ]", text.Replace("Planlayıcı", "")));

    [Fact]
    public void EnglishChangesSentencesDatesAndPlurals()
    {
        L.Use(L.English);
        var item = new CalendarEvent(
            Guid.NewGuid(), "Lab", new DateTime(2026, 12, 29, 14, 0, 0), new DateTime(2026, 12, 29, 16, 0, 0), EventColor.Sage)
        {
            Repeat = Repeat.Weekly,
        };

        Assert.Equal("Tuesday 29 December, 14:00–16:00, every week", EventText.When(item));
        Assert.Equal("1 item", L.F($"{1} kayıt"));
        Assert.Equal("3 items", L.F($"{3} kayıt"));
        Assert.Equal("Every 2 months: last day", RecurrenceRule.TryParse("RRULE:FREQ=MONTHLY;INTERVAL=2;BYMONTHDAY=-1")!.Describe());
    }

    [Theory]
    [InlineData("en", "tr-TR", "tr-TR", "en")]
    [InlineData("tr", "en-US", "en-US", "tr")]
    [InlineData(null, "tr-TR", "tr-TR", "tr")]
    [InlineData(null, "en-US", "tr-TR", "tr")]
    [InlineData(null, "de-DE", "de-DE", "en")]
    [InlineData("xx", "en-US", "en-US", "en")]
    public void LanguageFollowsTheChoiceThenTheSystem(string? saved, string ui, string region, string expected) => Assert.Equal(
        expected, L.Choose(saved, CultureInfo.GetCultureInfo(ui), CultureInfo.GetCultureInfo(region)));

    private static string Holes(string text) =>
        string.Join(' ', Regex.Matches(text, @"\{(\d+)[^}]*\}").Select(m => m.Groups[1].Value).Distinct().Order());

    private static IEnumerable<string> SourceKeys([CallerFilePath] string here = "")
    {
        var source = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "src"));
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            {
                continue;
            }

            switch (Path.GetExtension(file))
            {
                case ".xaml" or ".axaml":
                    foreach (Match m in XamlText().Matches(File.ReadAllText(file)))
                    {
                        yield return m.Groups[1].Value.Replace("\\'", "'").Replace("&amp;", "&");
                    }

                    break;
                case ".cs":
                    var code = File.ReadAllText(file);
                    foreach (Match m in CodeText().Matches(code))
                    {
                        yield return Key(code, m.Index + m.Length, m.Value.EndsWith("$\""));
                    }

                    break;
            }
        }
    }

    /// <summary>Kaynaktaki dizgenin çalışırken aranan anahtarı: her değer sırasıyla {0}, {1}… olur.</summary>
    private static string Key(string code, int at, bool hasValues)
    {
        var key = new StringBuilder();
        for (var (i, hole) = (at, 0); code[i] != '"'; i++)
        {
            if (code[i] == '\\')
            {
                key.Append(code[++i] == 'n' ? '\n' : code[i]);
            }
            else if (hasValues && code[i] == '{')
            {
                var depth = 1;
                while (depth > 0)
                {
                    depth += code[++i] switch { '{' => 1, '}' => -1, _ => 0 };
                }

                key.Append('{').Append(hole++).Append('}');
            }
            else
            {
                key.Append(code[i]);
            }
        }

        return key.ToString();
    }

    [GeneratedRegex(@"\{local:Tr '((?:[^'\\]|\\.)*)'\}")]
    private static partial Regex XamlText();

    [GeneratedRegex("""L\.(?:T\("|F\(\$")""")]
    private static partial Regex CodeText();
}
