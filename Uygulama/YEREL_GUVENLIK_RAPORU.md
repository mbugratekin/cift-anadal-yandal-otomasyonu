# ÇAP ve Yan Dal Yerel Güvenlik Doğrulama Raporu

**Tarih** 3 Aralık 2026  
**İncelenen sürüm** `f80b6e395ed0241c05f8152d6f242a0409e82d80`  
**Kaynak paketi SHA-256** `281319d2cf8daadf877159393e2adf69e203f3fcd1dcc381cc77a5c7ec3043f9`

Bu sürüm ve paket bilgisi, aşağıda “önceki teslim adayı” olarak anılan çevrimdışı Windows Server koşusuna aittir.

## Karantina değişikliğinin aday doğrulaması

4 Aralık 2026 tarihinde ağ bağdaştırıcıları kapalı Windows Server test VM’sinde Release derlemesi 0 uyarı ve 0 hatayla tamamlandı. Sentetik kullanıcılar, geçici SQL veritabanları ve gerçek ClamAV 1.5.5 ile 53 kabul testi geçti. Önceki yerel CSV kontrolünde 13 vaka geçti ve üç projenin NuGet denetiminde bilinen güvenlik bildirimiyle eşleşen paket bulunmadı.

| Kontrol | OWASP WSTG v4.2 karşılığı | Aday kanıtı |
| --- | --- | --- |
| İzin verilen tür ve dosya yapısı | WSTG-BUSL-08 | Bozuk PDF reddi ve özel depolama testleri geçti. |
| Zararlı içerik denetimi | WSTG-BUSL-09 | Öğrenci evrakına yüklenen temiz PDF tarama sonucundan sonra aynı baytlarla indirildi. Sohbet eki olarak yüklenen zararsız test imzalı PDF reddedildi. Dosya fiziksel depodan kaldırıldı ve tarama sonucu kaydı korundu. |
| İndirme ve tarama işçisi yetkisi | WSTG-ATHZ-02 | Öğrenci ve başkan taraması bitmemiş belgeyi indiremedi. Öğrenci oturumu tarama kuyruğunu açamadı. Yanlış dosya özetiyle sonuç kaydı reddedildi. |

Belge ve sohbet eki provasında yayında kullanılan tarama işçisi, uygulamanın HTTP uçlarından dosyaları aldı ve gerçek ClamAV sonuçlarını bildirdi. Aday doğrulama klasöründeki `vm-karantina-isci-kabul-nihai.trx` ve `clamd-dogrulanan.log` bu koşunun kanıtlarıdır. Sınanan kaynak paketi özeti `39959F581EA7AB14C8494448F2EC0BEBE83957827E788DF701452C4C68EAE47A`. TRX dosyasının SHA-256 özeti `6F6C2A063F7274EFF941C0874D244CBBDACFFEA39D3CE3DC9CB8A8AF62374B7F`. Bağımsız kapsamlı sızma testi tamamlanmadı.

## Ortam ve sonuç

Son aday, dış ağ bağdaştırıcıları kapalı Windows Server sanal makinesinde sentetik kullanıcılar, geçici SQL Server veritabanı ve ayrı belge deposuyla doğrulandı. Release derlemesi 0 uyarı ve 0 hatayla tamamlandı. SQL ve HTTP kabul paketinde 49 test geçti, başarısız veya atlanan test olmadı. Paket güvenlik kontrollerinin yanında ders, not ve form akışlarını da içeriyor.

| Kontrol | Son adayda gözlenen sonuç |
| --- | --- |
| Rol ve kayıt sahipliği | Yetkisiz istekler reddedildi. Bölüm başkanı yazma işlemi yapamadı. Öğrenci, başka öğrenciye ait ders, belge ve sohbet kayıtlarına erişemedi. |
| Oturum ve parola | Çıkış yapılan oturum sunucuda geçersiz kılındı. Aynı hesabın diğer oturumu ve yeniden giriş çalıştı. Doğrulanan yaygın ve tahmin edilebilir parola örnekleri reddedildi. |
| Dosya güvenliği | Yapısal olarak bozuk PDF reddedildi. Depo yolu web kökünden ayrıldı. Gerçek ClamAV 1.5.5 ile son adayın belge deposu temiz PDF’yi kabul etti ve dosya aynı baytlarla geri okundu. Zararsız test imzası taşıyan PDF reddedildi ve depoya eklenmedi. |
| Paket denetimi | Microsoft NuGet denetimi uygulama ve test projesinin doğrudan ve dolaylı paketlerinde bilinen güvenlik bildirimiyle eşleşme raporlamadı. |
| Güvenli hata yanıtı | İstek boyutu aşıldığında ve hız sınırına ulaşıldığında beklenen HTTP durumu ile kullanıcıya uygun yanıt biçimi korundu. |
| İşlem geçmişi | Yetkili rolde program ve dönem filtreleriyle geçmiş kayıtlar açıldı. Yazma uçlarının denetim kapsamı sınıflandırıldı. |

## Önceki savunma denetimleri

Önceki adayın yerel güvenlik denetiminde 24 kontrol geçti ve bir yapılandırma uyarısı kaydedildi. Bu tur korumalı uçlarda oturumsuz erişim reddini, CSRF, hesap kilidi ve giriş hızı sınırını, güvenli çerez ve başlıkları, hassas dosya ve hata bilgilerine erişim sınırını ve SQL işlem geçmişinin değişiklikten korunmasını kapsadı. Uyarı, yayında `AllowedHosts` değerinin gerçek alan adına daraltılmasıyla ilgiliydi.

Önceki ZAP provası üç anonim sayfaya ait normal trafiğin pasif incelemesiydi. Son aday için bağımsız veya eksiksiz sızma testi sonucu bulunmuyor. Belge motoru son adayın uygulama kodu üzerinde, ayrı bir yerel test kopyasında doğrulandı.

## Kanıt dosyaları

- Son aday SQL ve HTTP kabulü `son-aday-vm.trx` ve `son-aday-vm-devam.log`
- Önceki güvenlik denetimi `antigravity-bagimsiz-degerlendirme-20261203/kanit/guvenlik-regresyon.log`
- Son adayın gerçek yerel dosya taraması `clamav-son-aday/gercek-tarama-son-aday.trx`
- Son adayın bağımlılık denetimi `nuget-guvenlik-denetimi.json`

## Canlı sunum

4 Aralık 2026 tarihinde üç teslim hesabıyla HTTPS üzerinden giriş yapıldı. Canlı Öğrenci Evrakları ve Sohbet ekranlarına temiz sentetik PDF gönderildi. İki yükleme önce tarama bekliyor olarak listelendi. Tarama işçisi çalışınca iki dosya da HTTP 200 ile indirildi ve bayt özetleri yüklenen PDF ile eşleşti. SQL Server’da her iki dosyada temiz tarama sonucu ve tarama zamanı doğrulandı. Zararsız test imzalı dosyanın reddi yalıtılmış test VM’sinde gösterildi.
