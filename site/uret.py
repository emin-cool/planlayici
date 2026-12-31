"""site/public altındaki İngilizce ve Türkçe sayfaları tek şablondan üretir: python site/uret.py [site adresi]"""
import json, sys
from html import escape
from pathlib import Path

ROOT = Path(__file__).parent
URL = (sys.argv[1] if len(sys.argv) > 1 else "https://emin-cool.github.io/planlayici").rstrip("/")
REPO = "https://github.com/emin-cool/planlayici"
GET = REPO + "/releases/latest/download/"

EN = dict(
    lang="en", locale="en-GB", base="", other="tr/", other_name="Türkçe", other_lang="tr",
    title="Planlayıcı: your week, right on your desktop",
    desc="A free, open-source calendar and to-do app for Windows and Mac. Your records stay on your own computer.",
    skip="Skip to content", source="Source code", get="Download",
    h1="Your week, right on your desktop",
    lead="Planlayıcı keeps your calendar and to-do list on the wallpaper, under your windows. It is free, open source, and stores everything on your own computer.",
    win="Download for Windows", mac="Download for Mac",
    note="Windows 11, or macOS 14 and later. The Mac version is in beta and opens as a normal window; the desktop panel is Windows only.",
    panel="Example planner", todo="To-do", add_label="Try it", add="Add",
    placeholder="tomorrow 3pm dentist",
    js=dict(hint="Write a day, a time and a title, in English or Turkish. Leave out the time to add a task.",
            task="Task", event="Event", added="Added", example="friday 6pm-8pm dinner with Ada"),
    events=["Calculus", "Library", "Physics", "Club meeting", "Project", "Swimming", "Weekly plan"],
    tasks=["Tidy up quiz notes", "Send the sponsor email", "Check the timetable", "Return the book"],
    people_h="Five people, one kind of week",
    people_p="These are examples of how the features fit an ordinary week.",
    people=[
        ("Mon", "10:00", "A student", "The lecture repeats every Monday until exams end. Quiz notes become a task with three subtasks.", "monday 10am calculus", "ada", 1),
        ("Tue", "11:30", "A freelancer", "The invoice has a due date and gets two hours in the calendar. The task and its time stay linked.", "send the invoice", "buz", 7),
        ("Wed", "16:00", "A club organiser", "The season arrives as an .ics file. When one meeting moves, only that week changes.", "wednesday 4pm-5:30pm club meeting", "kum", 13),
        ("Thu", "14:00", "Someone sharing a screen", "One tick hides every event and task name. The shape of the week stays visible, the details don’t.", "", "buz", 4),
        ("Sat", "09:00", "A parent", "Swimming at nine, with a reminder half an hour before. The weekend trip runs across both days.", "saturday 9am swimming", "ada", 0),
    ],
    task_h="Give a task an hour, and it happens",
    task_p=["A list tells you what to do. It doesn’t tell you when. Choose a day, a time and a length, and the task appears in your calendar.",
            "The two stay linked: open the block in the calendar and the task is one click away. Every change can be undone."],
    task_alt="A task being given one hour in the calendar",
    theme_h="Pick the light you work in", theme_p="Five themes. On Windows the panel can also use your own picture, with as much blur and transparency as you like.",
    theme_legend="Theme", themes=["Forest", "Midnight blue", "Graphite", "Plum", "Light"], theme_alt="The week view in the {} theme",
    priv_h="Your plans stay with you",
    priv=[("No account", "Open it and start. There is no sign-up, no server of ours, and no tracking in the app or on this page."),
          ("One file, backed up daily", "Your records are a single file on your computer. A copy is made every day you use the app, and the last 14 are kept."),
          ("Google only if you ask", "You can sync Google Calendar and Google Tasks both ways. The app talks to Google directly. For now you need to create your own Google client file, which takes about 15 minutes."),
          ("Open to inspection", f'The <a href="{REPO}">source code</a> is public under the MIT licence.')],
    get_h="Download Planlayıcı",
    get_p="The files aren’t signed with a paid developer certificate yet, so your computer will ask before the first launch.",
    win_steps=["Run the file you downloaded.", "If you see “Windows protected your PC”, choose <b>More info</b>, then <b>Run anyway</b>.", "The panel appears on your desktop. Press <b>Ctrl + Alt + C</b> to move or resize it."],
    mac_steps=["Open the file and drag Planlayıcı to Applications.", "Open it once. macOS will say it can’t check the app.", "In System Settings, go to <b>Privacy &amp; Security</b> and choose <b>Open Anyway</b>."],
    win_req="Windows 11, 64-bit", mac_req="macOS 14 or later, beta", apple="Apple chip", intel="Intel chip",
    which="Not sure which? Open the Apple menu and choose About This Mac.",
    faq_h="Questions",
    faq=[("Is it really free?", "Yes. There is no paid version and there are no ads. You can use it, change it and share it under the MIT licence."),
         ("Does it work without internet?", "Yes. If Google is connected, changes wait on your computer and are sent when you are back online."),
         ("Can I bring my current calendar?", "Yes. Export an .ics file from Google Calendar, Outlook or Apple Calendar and import it in Settings. You can export everything the same way."),
         ("Will the panel get in the way?", "No. While it is locked, clicks go through to your desktop icons. You can still tick off tasks if you allow it."),
         ("How well is it tested?", "More than 300 automated tests run on Windows and the shared parts run again on a Mac. Google sync is tested against a simulated service, and adding, changing and deleting were also tried by hand with one real account. Repeating events have not been tried with a real account yet, so start with a spare calendar."),
         ("Is there a phone app?", "Not today. With Google sync on, your events and tasks also appear in Google’s own phone apps.")],
    foot="Planlayıcı means “planner” in Turkish.", issues="Report a problem", licence="MIT licence",
    sign="Code signing policy", sign_path="#code-signing-policy",
    policy="Privacy", policy_dir="privacy", policy_title="Planlayıcı: privacy", policy_desc="What Planlayıcı stores, where it stores it, and when it goes online.", back="Back to Planlayıcı",
    policy_lead="Planlayıcı has no account, no server and no tracking. Last updated 31 December 2026.",
    policy_body=[
        ("What is stored, and where", "Your events, tasks and settings are kept on your own computer, together with the last 14 daily backups. The developer never receives them and can’t see them."),
        ("If you connect Google", "Connecting is optional. The app then reads and changes the events in the Google calendars you choose and the tasks in the Google Tasks list you choose. It also reads the names of your calendars and lists so you can pick. This data travels directly between your computer and Google and is used only to keep the two in step. It is not sold, shared with anyone else or used for ads. Google handles its side under <a href='https://policies.google.com/privacy'>its own privacy policy</a>."),
        ("Your Google permission", "You sign in on Google’s own page, so the app never sees your password. The permission Google gives is encrypted and stored on your computer, with Windows data protection or a key in the macOS Keychain."),
        ("Stopping and deleting", 'Disconnect in Accounts to delete the permission from your computer. You can also remove it at <a href="https://myaccount.google.com/permissions">myaccount.google.com/permissions</a>. Events and tasks already synced stay in both places until you delete them.'),
        ("Checking for updates", "When you choose Check for updates, or turn on the daily check in Settings, the app asks GitHub for the latest version number. The daily check is off until you turn it on. If you choose to update on Windows, the installer is downloaded from GitHub. Nothing about you or your records is included, but GitHub sees your IP address, as any website does."),
        ("Error log", "If something unexpected goes wrong, the app writes its version, the system version and the place in the code to a file on your computer. The text of your events and tasks is not included, and the file is never sent."),
        ("This website", 'This site uses no cookies and no analytics. It is hosted on GitHub Pages, and GitHub may log visitors’ IP addresses. See <a href="https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement">GitHub’s privacy statement</a>.'),
        ("Questions", f'Ask on the <a href="{REPO}/issues">project page</a>. It is public, so leave out personal details.')],
)
TR = dict(
    lang="tr", locale="tr-TR", base="../", other="../", other_name="English", other_lang="en",
    title="Planlayıcı: haftan masaüstünde",
    desc="Windows ve Mac için ücretsiz, açık kaynaklı takvim ve görev uygulaması. Kayıtların kendi bilgisayarında kalır.",
    skip="İçeriğe geç", source="Kaynak kodu", get="İndir",
    h1="Haftan masaüstünde dursun",
    lead="Planlayıcı takvimini ve yapılacaklarını duvar kâğıdının üstünde, pencerelerinin altında tutar. Ücretsiz, açık kaynaklı ve her şeyi kendi bilgisayarında saklar.",
    win="Windows için indir", mac="Mac için indir",
    note="Windows 11 ya da macOS 14 ve üstü. Mac sürümü beta ve normal pencere olarak açılır; masaüstü paneli yalnız Windows’ta var.",
    panel="Örnek planlayıcı", todo="Yapılacaklar", add_label="Dene", add="Ekle",
    placeholder="yarın 15:00 diş hekimi",
    js=dict(hint="Gün, saat ve başlık yaz; Türkçe ya da İngilizce. Saat yazmazsan görev olur.",
            task="Görev", event="Etkinlik", added="Eklendi", example="cuma 18:00-20:00 akşam yemeği"),
    events=["Analiz", "Kütüphane", "Fizik", "Kulüp toplantısı", "Proje", "Yüzme", "Haftalık plan"],
    tasks=["Quiz notlarını düzenle", "Sponsor e-postasını gönder", "Ders programına bak", "Kitabı iade et"],
    people_h="Beş kişi, tanıdık bir hafta",
    people_p="Özelliklerin sıradan bir haftaya nasıl oturduğunu gösteren örnekler.",
    people=[
        ("Pzt", "10:00", "Öğrenci", "Ders, sınavlar bitene kadar her pazartesi tekrarlanır. Quiz notları üç alt görevli bir iş olur.", "pazartesi 10:00 analiz", "ada", 1),
        ("Sal", "11:30", "Serbest çalışan", "Faturanın son tarihi var ve takvimde iki saat alır. Görev ile ayrılan zaman bağlı kalır.", "faturayı gönder", "buz", 7),
        ("Çar", "16:00", "Kulüp yöneticisi", "Sezon .ics dosyasıyla gelir. Bir toplantı kayınca yalnız o hafta değişir.", "çarşamba 16:00-17:30 kulüp toplantısı", "kum", 13),
        ("Per", "14:00", "Ekranını paylaşan", "Tek işaretle bütün etkinlik ve görev adları gizlenir. Haftanın düzeni görünür, ayrıntısı görünmez.", "", "buz", 4),
        ("Cmt", "09:00", "Ebeveyn", "Dokuzda yüzme, yarım saat önce hatırlatma. Hafta sonu gezisi iki güne yayılır.", "cumartesi 9:00 yüzme", "ada", 0),
    ],
    task_h="Göreve bir saat ver, yapılsın",
    task_p=["Liste ne yapacağını söyler, ne zaman yapacağını söylemez. Gün, saat ve süre seç; görev takviminde yerini alsın.",
            "İkisi bağlı kalır: takvimdeki kutuyu aç, göreve tek tıkla dön. Her değişiklik geri alınabilir."],
    task_alt="Bir göreve takvimde bir saat ayrılıyor",
    theme_h="Çalıştığın ışığa uydur", theme_p="Beş tema var. Windows’ta panele kendi görselini koyabilir, bulanıklığı ve saydamlığı ayarlayabilirsin.",
    theme_legend="Tema", themes=["Orman", "Gece mavisi", "Grafit", "Erik", "Açık"], theme_alt="{} temasında hafta görünümü",
    priv_h="Planların sende kalır",
    priv=[("Hesap yok", "Aç ve başla. Kayıt olmak yok, bize ait bir sunucu yok; uygulamada ve bu sayfada izleme de yok."),
          ("Tek dosya, günlük yedek", "Kayıtların bilgisayarında tek bir dosyadır. Uygulamayı kullandığın her gün kopyası alınır, son 14 kopya saklanır."),
          ("Google yalnız istersen", "Google Takvim ve Google Tasks’ı iki yönlü eşitleyebilirsin. Uygulama Google ile doğrudan konuşur. Şimdilik kendi Google istemci dosyanı oluşturman gerekiyor; yaklaşık 15 dakika sürer."),
          ("Herkes inceleyebilir", f'<a href="{REPO}">Kaynak kodu</a> MIT lisansıyla herkese açık.')],
    get_h="Planlayıcı’yı indir",
    get_p="Dosyalar henüz ücretli bir geliştirici sertifikasıyla imzalı değil; bu yüzden bilgisayarın ilk açılışta sorar.",
    win_steps=["İndirdiğin dosyayı çalıştır.", "“Windows kişisel bilgisayarınızı korudu” yazarsa <b>Ek bilgi</b>, sonra <b>Yine de çalıştır</b>.", "Panel masaüstünde belirir. Taşımak ya da boyutlandırmak için <b>Ctrl + Alt + C</b>."],
    mac_steps=["Dosyayı aç, Planlayıcı’yı Uygulamalar’a sürükle.", "Bir kez aç. macOS uygulamayı denetleyemediğini söyler.", "Sistem Ayarları’nda <b>Gizlilik ve Güvenlik</b> sayfasına gir, <b>Yine de Aç</b>’ı seç."],
    win_req="Windows 11, 64 bit", mac_req="macOS 14 ya da üstü, beta", apple="Apple çip", intel="Intel çip",
    which="Hangisi olduğundan emin değil misin? Apple menüsünden Bu Mac Hakkında’ya bak.",
    faq_h="Sorular",
    faq=[("Gerçekten ücretsiz mi?", "Evet. Ücretli sürümü ve reklamı yok. MIT lisansıyla kullanabilir, değiştirebilir ve paylaşabilirsin."),
         ("İnternetsiz çalışır mı?", "Evet. Google bağlıysa değişiklikler bilgisayarında bekler, internet gelince gönderilir."),
         ("Şimdiki takvimimi taşıyabilir miyim?", "Evet. Google Takvim, Outlook ya da Apple Takvim’den .ics dosyası al, Ayarlar’dan içe aktar. Her şeyi aynı biçimde dışa da aktarabilirsin."),
         ("Panel ayağıma dolanır mı?", "Hayır. Kilitliyken tıklamalar masaüstü simgelerine geçer. İzin verirsen görevleri yine de işaretleyebilirsin."),
         ("Ne kadar denendi?", "Windows’ta 300’den fazla otomatik test çalışır, ortak kısımlar Mac’te yeniden denenir. Google eşitlemesi taklit bir servisle sınanır; ekleme, değiştirme ve silme bir gerçek hesapla elle de denendi. Tekrarlanan etkinlikler gerçek hesapla henüz denenmedi, bu yüzden boş bir takvimle başla."),
         ("Telefon uygulaması var mı?", "Şimdilik yok. Google eşitlemesi açıksa etkinliklerin ve görevlerin Google’ın kendi telefon uygulamalarında da görünür.")],
    foot="Türkiye’den açık kaynaklı bir takvim.", issues="Sorun bildir", licence="MIT lisansı",
    sign="Kod imzalama politikası", sign_path="/blob/main/README.tr.md#kod-imzalama-politikası-code-signing-policy",
    policy="Gizlilik", policy_dir="gizlilik", policy_title="Planlayıcı: gizlilik", policy_desc="Planlayıcı neyi, nerede saklar ve ne zaman internete bağlanır.", back="Planlayıcı’ya dön",
    policy_lead="Planlayıcı’da hesap, sunucu ve izleme yoktur. Son güncelleme: 31 Aralık 2026.",
    policy_body=[
        ("Ne, nerede saklanır", "Etkinliklerin, görevlerin ve ayarların son 14 günlük yedekle birlikte kendi bilgisayarında durur. Geliştiriciye gönderilmez, geliştirici bunları göremez."),
        ("Google’ı bağlarsan", "Bağlamak isteğe bağlıdır. Bağlarsan uygulama, seçtiğin Google takvimlerindeki etkinlikleri ve seçtiğin Google Tasks listesindeki görevleri okur ve değiştirir. Seçim yapabilmen için takvimlerinin ve listelerinin adlarını da okur. Bu veriler bilgisayarınla Google arasında doğrudan gider ve yalnız ikisini eşit tutmak için kullanılır. Satılmaz, başkasıyla paylaşılmaz, reklam için kullanılmaz. Google kendi tarafında <a href='https://policies.google.com/privacy'>kendi gizlilik politikasını</a> uygular."),
        ("Google izni", "Girişi Google’ın kendi sayfasında yaparsın, uygulama şifreni görmez. Google’ın verdiği izin bilgisayarında şifreli saklanır; Windows’un veri koruması ya da macOS Anahtar Zinciri’ndeki bir anahtar kullanılır."),
        ("Durdurmak ve silmek", 'Hesaplar sayfasında bağlantıyı kesersen izin bilgisayarından silinir. İzni <a href="https://myaccount.google.com/permissions">myaccount.google.com/permissions</a> adresinden de kaldırabilirsin. Eşitlenmiş etkinlikler ve görevler, sen silene kadar iki yerde de kalır.'),
        ("Güncelleme denetimi", "Güncellemeleri denetle dediğinde ya da Ayarlar’da günlük denetimi açtığında uygulama GitHub’a son sürüm numarasını sorar. Günlük denetim sen açana kadar kapalıdır. Windows’ta güncellemeyi seçersen kurulum dosyası GitHub’dan indirilir. Sana ya da kayıtlarına ait bir bilgi göndermez; GitHub yalnız her site gibi IP adresini görür."),
        ("Hata kaydı", "Beklenmeyen bir hata olursa uygulama kendi sürümünü, sistem sürümünü ve hatanın koddaki yerini bilgisayarındaki bir dosyaya yazar. Etkinlik ve görev metinleri yazılmaz, dosya hiçbir yere gönderilmez."),
        ("Bu site", 'Bu sitede çerez ve ziyaretçi ölçümü yoktur. Site GitHub Pages’te durur, GitHub ziyaretçilerin IP adresini kaydedebilir. Ayrıntılar <a href="https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement">GitHub’ın gizlilik bildiriminde</a>.'),
        ("Sorular", f'<a href="{REPO}/issues">Proje sayfasında</a> sorabilirsin. Orası herkese açık, kişisel bilgi yazma.')],
)
SLOTS = [(0, 600, 660, "ada"), (1, 840, 900, "buz"), (2, 600, 660, "buz"), (2, 960, 1050, "ada"), (3, 720, 780, "kum"), (5, 540, 600, "ada"), (6, 1080, 1140, "kum")]
THEMES = [("orman", "#9bdc8c"), ("gece", "#8fb6ff"), ("grafit", "#f0bd74"), ("erik", "#e2a3d0"), ("acik", "#2f7d4a")]


def page(t):
    b, img = t["base"], lambda name: f'{t["base"]}img/{t["lang"]}-{name}.webp'
    js = dict(t["js"], locale=t["locale"], events=[[d, f, to, name, c] for (d, f, to, c), name in zip(SLOTS, t["events"])],
              tasks=[[name, i == 3] for i, name in enumerate(t["tasks"])])
    people = "".join(
        f'<li><p class="gun">{d}</p><article class="{c}" style="--kay:{k}"><p class="saat">{h}</p><h3>{n}</h3><p>{x}</p>{f"<q>{q}</q>" if q else ""}</article></li>'
        for d, h, n, x, q, c, k in t["people"])
    themes = "".join(
        f'<label style="--r:{color}"><input class="gizli" type="radio" name="tema" data-img="{img(key)}" data-alt="{escape(t["theme_alt"].format(name))}"{" checked" if i == 0 else ""}><i></i>{name}</label>'
        for i, ((key, color), name) in enumerate(zip(THEMES, t["themes"])))
    steps = lambda items: "<ol>" + "".join(f"<li>{x}</li>" for x in items) + "</ol>"
    path = "/tr/" if t["lang"] == "tr" else "/"
    app = dict([("@context", "https://schema.org"), ("@type", "SoftwareApplication")], name="Planlayıcı", description=t["desc"], url=URL + path,
               applicationCategory="ProductivityApplication", operatingSystem="Windows 11, macOS 14", offers={"@type": "Offer", "price": "0", "priceCurrency": "USD"},
               license="https://opensource.org/license/mit", codeRepository=REPO)
    return f"""<!doctype html>
<html lang="{t['lang']}">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>{t['title']}</title>
<meta name="description" content="{t['desc']}">
<meta name="theme-color" content="#f9c89b">
<link rel="canonical" href="{URL}{path}">
<link rel="alternate" hreflang="en" href="{URL}/">
<link rel="alternate" hreflang="tr" href="{URL}/tr/">
<link rel="alternate" hreflang="x-default" href="{URL}/">
<meta property="og:type" content="website">
<meta property="og:title" content="{t['title']}">
<meta property="og:description" content="{t['desc']}">
<meta property="og:url" content="{URL}{path}">
<meta property="og:image" content="{URL}/img/paylas-{t['lang']}.png">
<meta property="og:image:width" content="1200">
<meta property="og:image:height" content="630">
<meta name="twitter:card" content="summary_large_image">
<link rel="icon" type="image/png" href="{b}img/simge.png">
<link rel="apple-touch-icon" href="{b}img/simge.png">
<link rel="preload" as="font" type="font/woff2" href="{b}font/mona-latin.woff2" crossorigin>
<link rel="stylesheet" href="{b}stil.css">
<script type="application/ld+json">{json.dumps(app, ensure_ascii=False)}</script>
</head>
<body>
<a class="atla" href="#icerik">{t['skip']}</a>
<header class="masaustu">
  <img class="manzara" src="{b}img/gol.webp" srcset="{b}img/gol-kucuk.webp 900w, {b}img/gol.webp 1672w" sizes="100vw" width="1672" height="941" alt="" fetchpriority="high">
  <nav class="sar ust">
    <a class="ad" href="./"><img src="{b}img/simge.png" width="34" height="34" alt="">Planlayıcı</a>
    <a class="kaynak" href="{REPO}">{t['source']}</a>
    <a href="#indir">{t['get']}</a>
    <a href="{t['other']}" lang="{t['other_lang']}" hreflang="{t['other_lang']}">{t['other_name']}</a>
  </nav>
  <div class="sar baslik">
    <h1>{t['h1']}</h1>
    <div>
      <p class="giris">{t['lead']}</p>
      <div class="indir">
        <a class="dugme dolu" href="{GET}Planlayici-Windows.exe">{t['win']}</a>
        <a class="dugme" href="#mac">{t['mac']}</a>
      </div>
      <p class="kucuk">{t['note']}</p>
    </div>
  </div>
  <div class="sar"><div class="panel" role="group" aria-label="{t['panel']}">
    <div class="hafta"><p></p><div class="gunler"></div><div class="saatler"></div></div>
    <div class="isler"><p>{t['todo']}</p><div class="liste"></div></div>
    <form class="ekle"><label for="satir">{t['add_label']}</label><input id="satir" autocomplete="off" maxlength="80" placeholder="{t['placeholder']}"><button>{t['add']}</button><output for="satir"></output></form>
  </div></div>
</header>
<main id="icerik">
<section class="insanlar"><div class="sar">
  <h2>{t['people_h']}</h2>
  <p class="giris">{t['people_p']}</p>
  <ul class="takvim">{people}</ul>
</div></section>
<section><div class="sar iki">
  <div><h2>{t['task_h']}</h2>{''.join(f'<p>{x}</p>' for x in t['task_p'])}</div>
  <img class="ekran" src="{img('zaman')}" width="1400" height="700" loading="lazy" alt="{t['task_alt']}">
</div></section>
<section class="temalar"><div class="sar">
  <h2>{t['theme_h']}</h2>
  <p class="giris">{t['theme_p']}</p>
  <fieldset><legend class="gizli">{t['theme_legend']}</legend>{themes}</fieldset>
  <img class="ekran" id="tema" src="{img('orman')}" width="1600" height="1000" loading="lazy" alt="{escape(t['theme_alt'].format(t['themes'][0]))}">
</div></section>
<section class="gizlilik"><div class="sar iki">
  <h2>{t['priv_h']}</h2>
  <dl>{''.join(f'<div><dt>{a}</dt><dd>{c}</dd></div>' for a, c in t['priv'])}</dl>
</div></section>
<section class="al" id="indir"><div class="sar">
  <h2>{t['get_h']}</h2>
  <p class="giris">{t['get_p']}</p>
  <div class="sistemler">
    <div><h3>Windows</h3><p>{t['win_req']}</p><div class="indir"><a class="dugme dolu" href="{GET}Planlayici-Windows.exe">{t['win']}</a></div>{steps(t['win_steps'])}</div>
    <div id="mac"><h3>Mac</h3><p>{t['mac_req']}</p><div class="indir"><a class="dugme dolu" href="{GET}Planlayici-Mac-Apple-Silicon.dmg">{t['apple']}</a><a class="dugme dolu" href="{GET}Planlayici-Mac-Intel.dmg">{t['intel']}</a></div><p class="kucuk">{t['which']}</p>{steps(t['mac_steps'])}</div>
  </div>
</div></section>
<section class="sorular"><div class="sar iki">
  <h2>{t['faq_h']}</h2>
  <div>{''.join(f'<details><summary>{q}</summary><p>{a}</p></details>' for q, a in t['faq'])}</div>
</div></section>
</main>
<footer><div class="sar">
  <p>{t['foot']}</p>
  <a href="{REPO}">{t['source']}</a>
  <a href="{t['policy_dir']}/">{t['policy']}</a>
  <a href="{REPO}{t['sign_path']}">{t['sign']}</a>
  <a href="{REPO}/issues">{t['issues']}</a>
  <a href="{REPO}/blob/main/LICENSE">{t['licence']}</a>
</div></footer>
<script type="application/json" id="metin">{json.dumps(js, ensure_ascii=False)}</script>
<script src="{b}sayfa.js"></script>
</body>
</html>
"""


def policy(t, o):
    b = "../" + t["base"]
    address = lambda x: f'{URL}{"/tr" if x["lang"] == "tr" else ""}/{x["policy_dir"]}/'
    return f"""<!doctype html>
<html lang="{t['lang']}">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>{t['policy_title']}</title>
<meta name="description" content="{t['policy_desc']}">
<meta name="theme-color" content="#f9c89b">
<link rel="canonical" href="{address(t)}">
<link rel="alternate" hreflang="{t['lang']}" href="{address(t)}">
<link rel="alternate" hreflang="{o['lang']}" href="{address(o)}">
<link rel="icon" type="image/png" href="{b}img/simge.png">
<link rel="stylesheet" href="{b}stil.css">
</head>
<body>
<a class="atla" href="#icerik">{t['skip']}</a>
<header class="masaustu ilke"><nav class="sar ust">
  <a class="ad" href="../"><img src="{b}img/simge.png" width="34" height="34" alt="">Planlayıcı</a>
  <a href="{b}{'tr/' if o['lang'] == 'tr' else ''}{o['policy_dir']}/" lang="{o['lang']}" hreflang="{o['lang']}">{o['lang'] == 'tr' and 'Türkçe' or 'English'}</a>
</nav></header>
<main id="icerik"><section class="gizlilik"><div class="sar iki ustten">
  <div><h1>{t['policy']}</h1><p class="giris">{t['policy_lead']}</p></div>
  <dl>{''.join(f'<div><dt>{a}</dt><dd>{c}</dd></div>' for a, c in t['policy_body'])}</dl>
</div></section></main>
<footer><div class="sar"><p>{t['foot']}</p><a href="../">{t['back']}</a><a href="{REPO}">{t['source']}</a></div></footer>
</body>
</html>
"""


for t, o in ((EN, TR), (TR, EN)):
    out = ROOT / "public" / ("tr" if t["lang"] == "tr" else "") / t["policy_dir"] / "index.html"
    out.parent.mkdir(exist_ok=True)
    out.write_text(policy(t, o), encoding="utf-8", newline="\n")
for t in (EN, TR):
    out = ROOT / "public" / ("tr" if t["lang"] == "tr" else "") / "index.html"
    out.write_text(page(t), encoding="utf-8", newline="\n")
(ROOT / "public/robots.txt").write_text(f"User-agent: *\nAllow: /\nSitemap: {URL}/sitemap.xml\n", encoding="utf-8")
(ROOT / "public/sitemap.xml").write_text(
    '<?xml version="1.0" encoding="UTF-8"?>\n<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">'
    + "".join(f"<url><loc>{URL}{p}</loc></url>" for p in ("/", "/tr/", "/privacy/", "/tr/gizlilik/")) + "</urlset>\n", encoding="utf-8")
