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

Geriye dönük giriş ekranı birden fazla ders ve not satırını kabul eder. CSV aktarımı da değerlendirildi. Bu sürümde koordinatör, dönem ve ders eşleşmelerini kayıt öncesinde tek ekranda inceleyebildiği ve tüm satırları aynı gerekçeyle tek işlemde kaydedebildiği için çok satırlı ekran kullanılıyor. Yan Dal için koordinatör öğrenciye özel imzalı protokoldeki ders listesini ve belge dayanağını kaydeder. Kasım 2026 Elektrik-Elektronik ÇAP protokolünde 4 ve 5 numaralı dipnotlar aynı seçmeli satıra bağlıdır. İkisi birden uygulandığında sistem koordinatör incelemesi ister. Makine Mühendisliği için 171 AKTS’lik Haziran 2026 protokolü ayrı şablon olarak bulunur.

## Güvenlik önlemleri

- Oturum ve rol denetimleri sunucuda uygulanır. Öğrenciye özel kayıt ve indirmelerde sahiplik ve program kapsamı da denetlenir. Yetki reddi kullanıcıya erişim yanıtı verir.
- Durum değiştiren MVC istekleri sahte istek önleme belirteciyle korunur. HTTPS, güvenli oturum çerezleri, hesap kilidi ve istek sınırları kullanılır.
- Dosya adı, türü, boyutu ve içerik geçerliliği denetlenir. Yetkili indirme uygulama üzerinden yapılır. Staging ve Production'da ClamAV'dan temiz yanıt alınamayan yükleme kabul edilmez.
- Canlı hata yanıtlarında kullanıcıya genel açıklama verilir. Ayrıntılar sunucu günlüklerinde tutulur. Gizli yapılandırma, gerçek kişi verisi ve oturum anahtarları teslim kaynak paketinden ayrı tutulur.

## Doğrulama

Güncel kopyanın yalıtılmış SQL kabul paketinde 31 .NET senaryosu başarılı oldu. Testlerde sentetik hesaplar ve geçici veritabanları kullanıldı. Testler bölüm başkanının yazma yetkisini, öğrenci kayıt kapsamını, kural sürümlerini, transkript kontrolünü, onaylı formu, mesajlaşmayı ve program kararlarını kapsadı. Akademik kural güncellemesinde önceki ve yeni eşiklerle dayanaklar bölüm başkanı ekranında doğrulandı. Ders listesi değişikliklerinin önceki ve yeni ders kodları odaklı testte karşılaştırıldı. Katalogdan çıkarılan dersin arşivdeki notu ve kazanılmış AKTS’si korundu. Bölüm başkanı katalog değişikliğini alan bazında gördü. Geçici SQL veritabanında denetim satırının güncellenmesi ve silinmesi tetikleyici tarafından reddedildi. Daha önceki geniş regresyonda 577 .NET ve üç JavaScript kontrolü başarılıydı. Güncel kaynakta yeniden çalıştırılan 20 odaklı kontrol de geçti. Bu kontroller geçmiş dönem aktarımını, denetim kaydı korumasını, katalog geçmişini, hesap kilidini ve süresi dolan oturumun reddini kapsadı. Üretim yapılandırmasıyla açılan yalıtılmış testte sentetik iç hata Türkçe 500 ekranına yönlendi. Yanıt işlem kimliğini gösterdi, istisna sınıfı ve iç hata metni yanıt gövdesinde bulunmadı.

Ayrı yerel dosya denetiminde ClamAV 1.5.5 ve güncellenmiş resmî imzalar kullanıldı. Uygulama deposu temiz PDF’yi sakladı ve aynı baytlarla geri verdi. Zararsız yerel test imzasıyla eşleşen PDF tarama katmanında reddedildi ve geçici kopyası temizlendi. Tarayıcı ayarı bulunmadığında Staging ortamının yüklemeyi reddetmesi HTTP kabul testinde doğrulandı. Bunlar yerel savunma doğrulamalarıdır. Gerçek barındırma ortamında tarama ve bağımsız sızma testi henüz doğrulanmadı.

Chrome’da üç rolün 1440 × 900 ve 390 × 844 boyutlarındaki 16 ekran görüntüsünde sayfa düzeyinde yatay taşma ölçülmedi. Akademik Koşullar’daki müfredat düğmesi hücresine sığıyor. İşlem Geçmişi’nin mobil tablosuna klavyeyle odaklanılabildiği ve üçüncü sütuna yatay kaydırmayla ulaşılabildiği doğrulandı. FORM01, 15 sentetik dersle Word'de iki sayfa olarak incelendi. Son yerel Dokümanlar arşivinde Kasım 2026 EEM nüshası güncel sürüm, Haziran EEM nüshası önceki sürümdür. Haziran Makine protokolü ve imzalı Yan Dal formları da yüklenmiştir. Dört dosyanın uygulamadan indirilen kopyası kaynak PDF ile SHA-256 üzerinden birebir doğrulanmıştır.

## İlk GANO düşüşü için proje kabulü

Selçuk ÇAP Yönergesi 9/1-e, 2,50'nin altına bir defa düşülebileceği şeklinde okunabiliyor. YÖK düzenlemesinin 17/4 maddesi ilk düşüş için 100'lük ölçekte 65 sınırı veriyor. Proje kabulünde ilk düşük dönemde alt sınır 2,50 olarak korunur. 2,50–2,71 aralığında bir kez düşük dönem hakkı uygulanır. 2,50’nin altında sistem ihlal uyarısı üretir ve ilişik kesme kararını koordinatöre bırakır. Bu kabul Selçuk metninin resmen teyit edilmiş yorumu değildir.

## Aralık 2026 güvenlik ve kabul kayıtları

Teslim adayının ağ bağlantıları kapalı Windows Server sanal makinesindeki Release derlemesinde 0 hata ve 0 uyarı alındı. Geçici SQL veritabanlarıyla çalışan kabul paketinde 36 test geçti, başarısız veya atlanan test olmadı. Önceki odaklı testte beş yanlış giriş sonrası hesap kilidi ve zaman aşımından sonra oturum çerezinin reddi doğrulandı. Bu iki kontrol OWASP WSTG-ATHN-03 ve WSTG-SESS-07 başlıklarına karşılık gelir.

Ayrı HTTPS provasına sanal makineye özgü bir sertifika yükleme ayarı eklenmiş test kopyası kullanıldı. ZAP 2.17.1 güvenli modda üç anonim GET isteğinin trafiğini pasif olarak inceledi. Ana sayfa 302, giriş sayfası 200, erişim engeli sayfası 403 döndürdü. İki düşük riskli HSTS bildirimi ile oturum yönetimi ve önbellek politikasına ilişkin iki bilgilendirme kaydedildi. Bu kapsam yalnız test edilen anonim yanıtları içerir. Canlı alan adında HTTPS, HSTS, çerezler ve kimlikli sayfaların önbellek politikası ayrıca doğrulanmalıdır.

Teslim provasında koordinatörün bir kural sürümü kaydetmesi, önceki kontrolün dayanağının korunması, öğrencinin kendi ders ve belgesini takip etmesi ve bölüm başkanının işlem geçmişindeki değişikliği görüntülemesi gösterilir. Yayın alanında üç teslim hesabı, dosya tarama servisi ve form indirme doğrulanınca prova kaydına tarih ve sonuç eklenir.

WSTG-CONF-07 kapsamında test hesabıyla aynı sanal makinede ikinci bir başlık kontrolü yapıldı. Test alan adı caplab.test yalnız bu istek için 127.0.0.1 adresine çözümlendi. HTTPS üzerinden giriş sayfası 200 döndürdü. Yanıtta Strict-Transport-Security değeri max-age=2592000, Cache-Control değeri no-store,no-cache, Pragma değeri no-cache ve X-Content-Type-Options değeri nosniff idi. Böylece yerel test alan adında HSTS ve giriş sayfasında önbellek engeli doğrulandı. İstek test sertifikasının güven zincirini denetlemeden yapıldı. Oturum bildirimi tek başına bir güvenlik açığı göstermiyor.
