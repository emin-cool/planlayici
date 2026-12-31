# Planlayıcı

Haftan ve yapılacakların yan yana, kendi bilgisayarında. Windows ve Mac için ücretsiz ve açık kaynaklı; Türkçe ve İngilizce.

[Web sitesi](https://emin-cool.github.io/planlayici/tr/) · [English](README.md)

![Takvim ve görev listesi Windows masaüstünde](docs/goruntuler/masaustu-tr.png)

## İndir

| | Dosya | Gereken |
|---|---|---|
| Windows | [Planlayici-Windows.exe](https://github.com/emin-cool/planlayici/releases/latest/download/Planlayici-Windows.exe) | Windows 11, 64 bit |
| Apple çipli Mac | [Planlayici-Mac-Apple-Silicon.dmg](https://github.com/emin-cool/planlayici/releases/latest/download/Planlayici-Mac-Apple-Silicon.dmg) | macOS 14 ya da üstü |
| Intel çipli Mac | [Planlayici-Mac-Intel.dmg](https://github.com/emin-cool/planlayici/releases/latest/download/Planlayici-Mac-Intel.dmg) | macOS 14 ya da üstü |

Dosyalar ücretli bir geliştirici sertifikasıyla imzalı değil; bilgisayarın ilk açılışta sorar:

- **Windows:** SmartScreen penceresinde **Ek bilgi**, sonra **Yine de çalıştır**.
- **Mac:** Uygulamayı Uygulamalar klasörüne sürükle ve bir kez aç. Sonra **Sistem Ayarları → Gizlilik ve Güvenlik** sayfasında **Yine de Aç**.

İndirdiğin dosyayı [sürüm sayfasındaki](https://github.com/emin-cool/planlayici/releases/latest) `SHA256SUMS.txt` ile karşılaştırabilir ya da kendin derleyebilirsin.

Mac sürümü yeni ve beta. Masaüstü paneli yalnız Windows'ta var; geri kalan her şey ikisinde de aynı.

## Ne yapar

- **Masaüstünde durur (Windows).** Hafta ve bugünün işleri duvar kâğıdının üstünde, pencerelerinin altında. Kilitliyken tıklamalar içinden geçer; düzenlemek için Ctrl+Alt+C.
- **Tek satırla ekler.** `yarın 15:00 diş hekimi` ya da `cuma 18:00-20:00 akşam yemeği` yaz. Kaydetmeden önce ne ekleneceğini gösterir.
- **Göreve zaman ayırır.** Görev takvimde bir saat alır, ikisi bağlı kalır. Görevler tekrarlayabilir.
- **Gün, hafta, ay.** Sürükleyerek taşı, kenarından uzat, ara, tekrarla, hatırlatma al. Sekiz renge ad ver, haftanın nereye gittiğini haftalık özette gör.
- **İstersen Google Takvim ve Google Tasks.** İki yönlü ve isteğe bağlı; takvimlerinden istediğin kadarını açarsın. Şimdilik [kendi Google istemci dosyan](docs/GOOGLE-BAGLAMA.md) gerekir.
- **Kayıtların sende.** Bilgisayarında tek dosya, 14 gün saklanan günlük yedek, `.ics` içe ve dışa aktarma.
- Beş tema, adları gizleyen mod ve her değişiklik için geri alma.

![Alt görevli, öncelikli ve son tarihli görevler](docs/goruntuler/gorevler-tr.png)

## Gizlilik

Hesap, sunucu ve izleme yok. Uygulama yalnız sen istediğinde internete çıkar:

- Google'ı bağlarsan bilgisayarından doğrudan Google ile konuşur. İzinler Windows DPAPI ya da macOS Anahtar Zinciri'ndeki bir anahtarla şifrelenir.
- **Güncellemeleri denetle** dersen ya da günlük denetimi açarsan GitHub'dan son sürüm numarasını okur. Windows'ta güncellemeyi seçersen kurulum dosyasını oradan indirir.

Beklenmeyen hatalar bilgisayarındaki bir kayıt dosyasına yazılır, hiçbir yere gönderilmez.

Ayrıntılar [gizlilik sayfasında](https://emin-cool.github.io/planlayici/tr/gizlilik/).

## Kod imzalama politikası (Code signing policy)

Sürümler henüz imzalı değil. [SignPath.io](https://about.signpath.io/)'nun ücretsiz kod imzalama hizmetini ve [SignPath Foundation](https://signpath.org/) sertifikasını kullanmayı planlıyoruz.

- **Geliştiren, inceleyen ve onaylayan:** [emin-cool](https://github.com/emin-cool)
- **Derleme:** Her sürümü GitHub Actions, sürüm etiketinden [release.yml](.github/workflows/release.yml) ile üretir. Başkalarından gelen değişiklikler incelenmeden birleştirilmez, her sürüm imzadan önce elle onaylanır.
- **Gizlilik:** Uygulama, kullanan ya da kuran kişi istemedikçe başka sistemlere bilgi göndermez.
- **Kaldırma:** Windows Ayarlar → Uygulamalar → Yüklü uygulamalar → Planlayıcı. Mac'te uygulamayı Çöp Sepeti'ne taşı. Kayıtların sen silene kadar kalır.

## Kaynaktan derle

[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) gerekir.

```
dotnet run --project src/Planlayici.App -- --demo     # Windows
dotnet run --project src/Planlayici.Mac -- --demo     # Mac
dotnet test                                           # Windows
dotnet test tests/Planlayici.Mac.Tests                # Mac
```

`--demo` ayrı bir dosyada örnek hafta açar, kendi kayıtlarına dokunmaz.

Katkı için [CONTRIBUTING.md](CONTRIBUTING.md). Lisans: [MIT](LICENSE).
