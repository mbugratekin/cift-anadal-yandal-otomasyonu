# ÇAP ve Yan Dal Öğrenci Takip Sistemi

Mehmet Buğra Tekin  
233311074

Bu uygulama, Bilgisayar Mühendisliği bölümüne kabul edilmiş ÇAP ve Yan Dal öğrencilerinin ders, not, evrak ve onay süreçlerini izler. Koordinatör kabul edilen öğrenciyi kaydeder ve akademik işlemleri yönetir. Öğrenci kendi kayıtlarına erişir. Bölüm başkanı öğrenci durumunu ve işlem geçmişini görüntüler.

## Dosyalar

- Kurulum ve çalıştırma adımları `README.md` dosyasında.
- Mimari, veri modeli ve uygulama akışları `TASARIM_ACIKLAMASI.md` dosyasında.
- Yerel test ortamı, uygulanan güvenlik kontrolleri ve sonuçlar `YEREL_GUVENLIK_RAPORU.md` dosyasında.
- Sunum akışı ve bölümden teyit bekleyen akademik başlıklar `SUNUM_NOTU_VE_AKADEMIK_TEYITLER.md` dosyasında.

## Doğrulama

Ağ bağlantısı kapalı Windows Server sanal makinesinde Release derlemesi 0 uyarı ve 0 hatayla tamamlandı. Sentetik verilerle 53 kabul testi ve ayrı yerel CSV koşusunda 13 vaka geçti. Tarama işçisiyle yapılan HTTP kabulünde temiz PDF aynı baytlarla indirildi ve zararsız test imzası içeren sohbet eki gerçek ClamAV tarafından reddedildi.

Sunumda Yan Dal için lisans kataloğundaki derslerden oluşturulan 62 AKTS’lik örnek havuz kullanılır. Derslerin eklenmesi ve çıkarılması koordinatör ekranında gösterilir. Örnek liste `YAN_DAL_ORNEK_DERS_LISTESI.md` dosyasında yer alır.

Canlı uygulama üç teslim hesabıyla HTTPS üzerinden doğrulandı. Temiz sentetik evrak ile sohbet eki taramayı bekledi, ClamAV ile tarandı ve aynı SHA-256 özetiyle indirildi. FORM01 geçerli Word dosyası olarak indi. Dosya taramasının çalışma koşulları [Canlı Sunum](CANLI_SUNUM.md) dosyasında yer alır. Kurumsal e-posta gönderimi kapalıdır.
