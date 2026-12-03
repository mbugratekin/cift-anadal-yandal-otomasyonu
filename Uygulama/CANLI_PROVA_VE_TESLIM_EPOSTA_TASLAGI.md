# Canlı Barındırma Provası Kontrol Listesi ve Teslim E-posta Taslağı

> [!IMPORTANT]
> Bu belgedeki canlı barındırma kontrolleri yerel yalıtılmış ortamda yürütülen testlerin yerine geçmez; canlı sunucu erişimi sağlandığında yayın sorumlusu tarafından yürütülür. Aşağıdaki e-posta metni **gönderilmemiş taslaktır**. Parolalar, bağlantı dizeleri veya kişisel bilgiler bu dosyaya yazılmaz.

## 1. Canlı Barındırma Provası Kontrol Listesi (Yayın Öncesi)

| Sıra | Kontrol Alanı | Doğrulanacak Adım | Beklenen Sonuç / Kapanış Ölçütü |
| --- | --- | --- | --- |
| 1 | **IIS ve Uygulama Durumu** | Barındırma panelinde uygulamanın çalıştırılması, `ASPNETCORE_ENVIRONMENT=Production`, ayrı SQL bağlantısı ve web kökü dışında kalıcı `Depolama__KokDizin` tanımlanması. | Açılışta symlink/web kökü uyuşmazlığı hatası yok; `dotnet ef database update` sonrası ana sayfa HTTP 200/302 veriyor. |
| 2 | **HTTPS, Güven Zinciri, Host Sınırı ve Başlıklar** | Canlı alan adı kesinleşince IIS/ortam ayarında `AllowedHosts=<canli-alan-adi>` bağlanması ve tarayıcı/başlık kontrolüyle bağlantının denenmesi (`Strict-Transport-Security`, `X-Content-Type-Options`, `Cache-Control`, güvenli çerez bayrakları). | Tarayıcıda güvenilir TLS sertifika zinciri uyarısız; geçersiz `Host` başlıkları reddedilir (`AllowedHosts` daraltılmış); kimlikli/giriş sayfalarında `Cache-Control: no-store` ve `HttpOnly; Secure; SameSite` çerezler doğrulanır. |
| 3 | **Canlı dosya taraması** | Sunucuda ClamAV ayarını doğrula. Temiz, sentetik PDF ile normal yükleme ve indirme akışını tamamla. | Dosya kaydedilir ve indirilen dosyanın SHA-256 özeti yüklenen kaynakla eşleşir. |
| 4 | **IIS hata yanıtı yapılandırması** | IIS istek boyutu sınırını ve hata sayfası ayarını yayın ortamında incele. | IIS’in boyut sınırı ve ayrıntısız hata yanıtı yapılandırması belgelenir. Uygulamanın Türkçe 413 yanıtı yalıtılmış kabulde doğrulanır. |
| 5 | **Üç canlı rol ve akış provası** | Hazır Öğrenci, Koordinatör ve Bölüm Başkanı sunum hesaplarıyla giriş ve çıkış yap. | Her hesap doğru rol panelini açar ve rolüne uygun iş akışını tamamlar. |
| 6 | **FORM01 Word ve Resmî Dokümanlar** | Onaylı ÇAP ders listesinden FORM01 `.docx` indirme ve Microsoft Word / LibreOffice ile açma; Dokümanlar sekmesindeki resmî PDF'leri indirme. | FORM01 tablo düzeni, sayfa kırılımı ve Türkçe karakterler bozulmaz; indirilen PDF'lerin SHA-256 özeti kaynakla eşleşir. |
| 7 | **Kural sürümü ve İşlem Geçmişi** | Dayanaklı yeni akademik koşul sürümü ekle ve İşlem Geçmişi’ni incele. | Önceki kontroller eski sürüm kimliğini korur. İşlem Geçmişi önceki ve sonraki değerleri gösterir. |

---

## 2. Teslim e-postası taslağı

**Konu** ÇAP ve Yan Dal Öğrenci Takip Sistemi final teslimi

Merhaba Hocam,

Selçuk Üniversitesi Teknoloji Fakültesi Bilgisayar Mühendisliği Bölümü için geliştirdiğim ÇAP ve Yan Dal Öğrenci Takip Sistemi’nin final teslimini paylaşıyorum.

Sistem, kabul edilmiş öğrencilerin dönemlik ders, not, belge ve onay süreçlerini izler. Koordinatör kuralları ve kayıtları yönetir. Öğrenci kendi bilgileriyle işlem yapar. Bölüm başkanı kayıtları ve işlem geçmişini görüntüler. Kurulum, mimari, veri modeli ve kendi test ortamımda uyguladığım güvenlik kontrolleri teslim belgelerinde yer alıyor.

Kasım 2026 EEM protokolünü esas aldım. ÇAP’ta ilk 2,50 düşüşünün yorumu, uygulanacak diğer bölüm protokolleri ve onaylı Yan Dal ders havuzu için görüşünüzü rica ederim. Kurumsal e-posta gönderimi bu teslim sürümünde kapalı. Değerlendirme için üç role ait hazır test hesapları kullanılacak.

İyi çalışmalar dilerim.

Mehmet Buğra Tekin  
233311074

## Gönderimden önce

Yayındaki adresi ve güncel kaynak bağlantısını e-postaya ekleyin. Üç test hesabını yayın adresinde deneyin ve giriş bilgilerini hocanın erişebileceği teslim kanalından paylaşın.