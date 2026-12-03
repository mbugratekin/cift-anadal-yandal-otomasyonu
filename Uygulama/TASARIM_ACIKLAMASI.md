# Tasarım Açıklaması

## Kapsam ve mimari

Sistem, Dekanlık tarafından kabul edilen ÇAP ve Yan Dal öğrencilerini bölüm içinde takip eder. Koordinatör kabul kaydını açar. Başvuru değerlendirme ve öğrenci seçimi üniversitenin kendi sürecinde yürütülür. Bölüm başkanı öğrenci kayıtlarını ve işlem geçmişini izler. Öğrenci işlemleri oturumdaki öğrenci kimliğine bağlanır.

ASP.NET Core MVC denetleyicileri rol, istek ve kayıt bağlamını denetler. Razor görünümleri aynı kurumsal arayüzü kullanır. İş kuralları servislerde, kalıcı kayıtlar EF Core aracılığıyla SQL Server'dadır. ASP.NET Core Identity hesapları ve oturumları yönetir. OBİS bağlantısı kapsam dışıdır. Benzersiz öğrenci numarası ve merkezi kayıt servisleri, ileride bir veri kaynağının bağlanabileceği giriş noktalarını oluşturur.

## Veri modeli ve iş akışları

| Kayıt grubu | İşleyiş |
| --- | --- |
| Öğrenci, kabul edilmiş program ve akademik dönem | Öğrenci numarasıyla eşleştirilir. Program türü, kabul dönemi ve ilgili protokol birlikte tutulur. Koordinatör geçmiş dönem ders ve notlarını, dönem ve gerekçe bilgisiyle geriye dönük işler. |
| Protokol, katalog, ders kaydı ve not | İmzalı sürümdeki zorunlu dersler, seçmeli yuvalar ve muafiyetler programın kayıtlı yükümlülüğünü oluşturur. Dersin denemeleri yıl ve dönem bazında izlenir. Not Takibi tamamlanan ve kalan yükümlülükleri özetler. Koordinatör gerekçeli ders değişikliği yapar ve kataloğu düzenler. |
| Kural tanımı, sürüm ve kontrol sonucu | Sayısal değer ile yönerge dayanağı birlikte sürümlenir. Sonuç, hesaplandığı sürüme bağlı kalır. Ana dal GANO ve kaynağı koordinatör tarafından kaydedilir. Uyarılar onaylı verilere dayanır. |
| Onay, değişiklik geçmişi ve karar | Gönderilen ders, not ve evrak incelemeye girer. Onay öğrencinin kaydı düzenleme yetkisini kapatır. Ret, düzeltme veya iptalde eski kayıt ve gerekçe korunur. İşlem geçmişi aktör, zaman, hedef ve değer değişikliğini gösterir. Mezuniyet, sertifika ve ilişik kesme kararını koordinatör verir. |
| Belge, belge isteği ve mesaj | Dosya sürümleri ve ek belge isteğinin yanıtı arşivlenir. Öğrencinin dönem sonu not gönderiminde aynı dönemin ÇAP veya Yan Dal transkripti aranır. Uygulama içi mesaj, ek ve yeni mesaj göstergesi ilgili kişilerle sınırlıdır. |
| Form ve resmî dosyalar | Onaylı ÇAP ders listesinden öğrenciye ve döneme özel FORM01 Word çıktısı oluşturulur. Bölümün imzalı genel formları Dokümanlar ekranından indirilir. Yan Dal formları bu ekranda resmî PDF olarak sunulur. |

Geriye dönük giriş ekranı hem çok satırlı elle girişi hem de tarayıcıda çalışan UTF-8 CSV önizlemesini destekler. CSV dosyası yalnızca istemcide ayrıştırılır; veritabanına dosya yüklemez ve katalogla eşleşen geçerli satırları mevcut tablo satırlarına aktararak koordinatör incelemesine sunar. Hatalı satır varsa kısmi aktarım yapılmaz ve dolu taslak üzerine yazma için açık onay istenir. Nihai kayıt yine koordinatör gerekçesiyle mevcut `POST /GecmisDersAktarim/Kaydet` ucu üzerinden atomik olarak yapılır. Yan Dal için koordinatör öğrenciye özel imzalı protokoldeki ders listesini ve belge dayanağını kaydeder. Kasım 2026 Elektrik-Elektronik ÇAP protokolünde 4 ve 5 numaralı dipnotlar aynı seçmeli satıra bağlıdır. İkisi birden uygulandığında sistem koordinatör incelemesi ister. Makine Mühendisliği için 171 AKTS’lik Haziran 2026 protokolü ayrı şablon olarak bulunur; 1 ve 2 numaralı dipnotlardaki açılış şartı için koordinatör doğrulaması işaretlenir.

## Güvenlik önlemleri

- Oturum ve rol denetimleri sunucuda uygulanır. Oturum biletleri sunucuda `ITicketStore` (`BellekOturumDeposu`) üzerinden tekil anahtarla saklanır; normal çıkışta yalnız çıkış yapılan oturum sunucu tarafından geçersiz kılınır ve aynı hesabın diğer cihazlardaki etkin oturumları etkilenmez (parola değişimi gibi güvenlik damgası değişikliklerinde tüm oturumlar sonlanır). Öğrenciye özel kayıt ve indirmelerde sahiplik ve program kapsamı da denetlenir. Yetki reddi kullanıcıya erişim yanıtı verir.
- Durum değiştiren MVC istekleri sahte istek önleme belirteciyle korunur. HTTPS, güvenli oturum çerezleri, hesap kilidi ve istek sınırları kullanılır.
- Dosya adı, türü, boyutu ve yapısı denetlenir. Yönetilen sunucuda ClamAV yükleme sırasında tarar. Paylaşımlı IIS için hazırlanan yöntemde dosya web kökü dışındaki özel depoda bekler. Yetkili tarama işçisi dosyayı HTTPS üzerinden alır ve özeti doğrulayarak kendi makinesindeki ClamAV ile tarar. Yüklenen dosya ancak olumlu tarama sonucu kaydedildikten sonra indirilir ve transkript koşulunda kullanılabilir. İşçi kapanırsa bekleyen dosyalar kapalı kalır.
- Canlı hata yanıtlarında kullanıcıya genel açıklama verilir. Ayrıntılar sunucu günlüklerinde tutulur. Gizli yapılandırma, gerçek kişi verisi ve oturum anahtarları teslim kaynak paketinden ayrı tutulur.

## Doğrulama

3 Aralık 2026 teslim adayında sentetik veri, geçici SQL Server veritabanı ve ayrı dosya deposuyla çalışan 49 kabul testi geçti. Tarayıcıda üç ayrı oturumla öğrenci dönem evrakını açtı, koordinatör bekleyen notu onayladı ve bölüm başkanı kayıtları salt okunur izleyip İşlem Geçmişi’ni görüntüledi. SQL/HTTP kabulü ayrıca kural sürümü ve geçmiş sonucun korunması, onay gecikmesi ve kilidi, transkript şartı, mesaj ve ek erişimi, program kararları ve FORM01 üretimini kapsadı.

### Güvenlik testi özeti

| Kontrol | Uygulanan önlem ve gözlenen sonuç |
| --- | --- |
| Yetki ve oturum | Sunucu rolü ve kayıt sahipliği denetleniyor. Sentetik öğrenci başka öğrencinin notuna ve sohbetine erişemedi. Bölüm başkanının yazma ve bekleyen not kuyruğuna erişim istekleri reddedildi. Çıkış yapılan oturum sunucuda kapandı ve aynı hesabın diğer oturumu çalışmayı sürdürdü. |
| CSRF ve hesap koruması | Durum değiştiren istekler sahte istek önleme belirteciyle korunuyor. Önceki adayın yerel güvenlik koşusunda belirteç doğrulaması, hesap kilidi ve giriş hızı sınırı geçti. Son adayın kabulünde ortak ve kullanıcı bilgisi içeren parola örnekleri reddedildi. |
| Dosya güvenliği | 3 Aralık yerel ClamAV provasında belge deposu temiz PDF'yi kaydedip aynı baytlarla geri verdi. Zararsız test imzası içeren PDF saklanmadı. Bu prova belge deposunda yapıldı. Gerçek motorla evrak ve sohbet HTTP akışlarının doğrulama durumu Yerel Güvenlik Raporu'ndadır. |
| Hassas veri ve hata yanıtı | Önceki adayın yerel güvenlik koşusunda hassas yapılandırma dosyaları erişime kapalı kaldı ve üretim hata yanıtlarında iç hata ayrıntıları görünmedi. Son adayın kabulünde büyük istek ve hız sınırı için kısa Türkçe yanıtlar doğrulandı. |

Önceki adayın yerel güvenlik denetiminde 24 kontrol geçti ve üretim alan adına ilişkin bir yapılandırma uyarısı kaldı. Test ortamı, sürüm ve OWASP karşılıkları `YEREL_GUVENLIK_RAPORU.md` dosyasında açıklanır. Canlı sitede yapılan normal kullanıcı provasının sonucu `CANLI_SUNUM.md` dosyasındadır.

## İlk GANO düşüşü için proje kabulü

Selçuk ÇAP Yönergesi 9/1-e, 2,50'nin altına bir defa düşülebileceği şeklinde okunabiliyor. YÖK düzenlemesinin 17/4 maddesi ilk düşüş için 100'lük ölçekte 65 sınırı veriyor. Proje kabulünde ilk düşük dönemde alt sınır 2,50 olarak korunur. 2,50–2,71 aralığında bir kez düşük dönem hakkı uygulanır. 2,50’nin altında sistem ihlal uyarısı üretir ve ilişik kesme kararını koordinatöre bırakır. Bu kabul Selçuk metninin resmen teyit edilmiş yorumu değildir.
