# Google Takvim ve Google Tasks nasıl bağlanır
Bir kez yapılır, yaklaşık 10–15 dakika sürer. Google hesabına giriş ve onaylar yalnız sende; dosyayı ya da kodları sohbete yapıştırma.

## 1. Google tarafı (tarayıcıda)
1. https://console.cloud.google.com/projectcreate adresinde bir proje aç. Adı "Planlayici" olabilir.
2. Üstte bu proje seçiliyken iki hizmeti aç, ikisinde de **Enable / Etkinleştir** düğmesine bas:
   - https://console.cloud.google.com/apis/library/calendar-json.googleapis.com
   - https://console.cloud.google.com/apis/library/tasks.googleapis.com
3. https://console.cloud.google.com/auth/overview sayfasında **Get started** ile uygulama adını ve e-posta adresini yaz, kitle olarak **External** seç.
4. https://console.cloud.google.com/auth/audience sayfasında **Test users** bölümüne kendi Gmail adresini ekle.
5. https://console.cloud.google.com/auth/clients sayfasında **Create client**, tür olarak **Desktop app** seç, oluştur ve **Download JSON** ile dosyayı indir. Pencere kapanınca gizli anahtar yeniden indirilemeyebilir; dosyayı hemen indir.

## 2. Deneme takvimi ve listesi
İlk denemeyi gerçek takviminde yapma. Google Takvim'de "Deneme" adında bir takvim, Google Tasks'ta "Deneme" adında bir liste aç.

## 3. Uygulama tarafı
1. Planlayıcı'yı normal profille aç (demo profilinde bağlantı kapalıdır). Sol altta **Hesaplar**.
2. **İstemci dosyasını seç** ile indirdiğin JSON'u göster. İçeriği şifrelenip saklanır; indirdiğin dosyayı sonra silebilirsin.
3. **Google Takvim** satırında **Bağlan**. Tarayıcı açılır, hesabını seç. "Google hasn't verified this app" uyarısı kendi projen olduğu için çıkar: **Continue / Devam**. İzin kutularının **hepsini** işaretle.
4. Uygulamaya dön, "Deneme" takvimini seç, **Bunu eşitle**.
5. Aynısını **Google Tasks** için yap.

"Bu bilgisayardaki eski kayıtları da gönder" kutusu kapalıyken yalnız bundan sonra eklediklerin Google'a gider.

## 4. Kısa deneme
- Uygulamada bir etkinlik ve bir görev ekle; birkaç saniye sonra Google'da görünmeli.
- Google'da birini değiştir, uygulamada **Şimdi eşitle**; değişiklik gelmeli.
- Bir görevi tamamla, birini sil; iki tarafta da aynı olmalı.
- Her şey yolundaysa **Başkasını seç** ile asıl takvimini ve listeni seç.

## Bilmen gerekenler
- Google, "Testing" durumundaki uygulamalarda izni **7 günde bir** sona erdirir; uygulama "Yeniden giriş yap" der. İstemezsen Audience sayfasında **Publish app** seçilebilir; o zaman da doğrulanmamış uygulama uyarısı sürer.
- Değişiklikler birkaç saniye içinde, Google'daki değişiklikler en geç 5 dakikada bir alınır.
- İnternet yokken yazdıkların bekler, bağlantı gelince gönderilir.
- Aynı alan iki yerde birden değişirse sonraki değişiklik kazanır; diğeri "Eşitleme notları"nda yazar.
- Google Tasks saat tutmaz: yalnız planlanan günü taşır. Öncelik ve görev sırası yalnız bu bilgisayardadır. Görevin saatli bloğu Google Takvim'e ayrı etkinlik olarak gider.
- Desteklenmeyen Google tekrar kuralları takvimde gösterilmez, nedeni notlarda yazar.
- Bağlantıyı kesmek kayıtları silmez. İzni Google tarafında da görmek için: https://myaccount.google.com/permissions
