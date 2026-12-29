using System.Windows.Markup;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>XAML metni: Text="{local:Tr 'Takvim'}".</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TrExtension(string text) : MarkupExtension
{
    [ConstructorArgument("text")]
    public string Text { get; } = text;

    public override object ProvideValue(IServiceProvider serviceProvider) => L.T(Text);
}

/// <summary>Kaynaklarda dile bağlı biçimler (IME, yazım denetimi).</summary>
[MarkupExtensionReturnType(typeof(XmlLanguage))]
public sealed class TrLanguageExtension : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => XmlLanguage.GetLanguage(L.Culture.Name);
}
