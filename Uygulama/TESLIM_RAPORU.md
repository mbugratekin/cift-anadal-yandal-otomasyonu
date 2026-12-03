# ÇAP ve Yan Dal Öğrenci Takip Sistemi

**Teslim Raporu | 4 Aralık 2026**

Mehmet Buğra Tekin (233311074)

Selçuk Üniversitesi Teknoloji Fakültesi, Bilgisayar Mühendisliği

Uygulama, bölüme kabul edilmiş öğrencilerin ÇAP ve Yan Dal süreçlerini izler. ASP.NET Core MVC/Razor, Entity Framework Core ve SQL Server kullanılmıştır. Kurulum, veri modeli ve güvenlik ayrıntıları ayrı teslim belgelerindedir.

## Öğretim üyesinin dokuz maddesi

| Madde | Uygulamadaki karşılık | Doğrulama ve sınır |
| --- | --- | --- |
| **1. Kapsam ve roller** | Koordinatör kabul edilen öğrenciyi kaydeder. Öğrenci kendi kayıtlarına erişir. Bölüm başkanı salt okunur izler. Başvuru değerlendirmesi ve aday seçimi kapsam dışıdır. | Üç hesapla canlı giriş doğrulandı. Rol ve kayıt sahipliği sınırları test ortamında doğrulandı. |
| **2. Yönerge kuralları** | Koordinatör eşikleri dayanaklarıyla sürümler. Geçmiş kontroller hesaplandıkları sürümle saklanır. | Kural sürümleme ve geçmiş sonuçların korunması kabul testinde doğrulandı. İlk GANO düşüşü yorumu aşağıda açıklanır. |
| **3. Ders takibi ve protokol** | Zorunlu dersler, seçmeli yuvalar, dipnot muafiyetleri, ders denemeleri ve kalan yükümlülükler izlenir. Koordinatör katalog ve gerekçeli ders değişikliklerini yönetir. | Protokol ve ders akışları yerel kabulde doğrulandı. Makine protokolünün yeni kayıtlar için geçerliliği ve resmî Yan Dal havuzu bölümle teyit edilecek. |
| **4. Onay ve kayıtlar** | Onay sonrası düzenleme kilitlenir. Ret, düzeltme, iptal ve eski sürümler geçmişte tutulur. Bölüm başkanı işlem geçmişini görür. Geçmiş ders ve not girişi CSV önizlemesini destekler. | Onay ve kayıt akışları yerelde doğrulandı. CSV için 13 vaka geçti. İşlem geçmişi aktör, zaman ve değer değişikliklerini gösterir. |
| **5. Belge ve mesajlaşma** | Evrak sürümleri, ek belge isteği, dönem transkript koşulu ve mesaj ekleri izlenir. Dosya türü, boyut, yapı ve rol denetlenir. Yeni dosya temiz tarama sonucu gelene kadar kapalıdır. | Temiz sentetik evrak ve mesaj eki canlıda yüklendi, tarandı ve aynı SHA-256 değerleriyle indirildi. Test imzalı ek VM’de reddedildi. |
| **6. Kararlar ve formlar** | Sistem uyarı üretir. Mezuniyet, sertifika ve ilişik kesme kararını koordinatör kaydeder. FORM01, onaylı ÇAP ders listesinden oluşur. | Karar akışları yerel kabulde, FORM01 indirme canlıda doğrulandı. |
| **7. Güvenlik** | Sunucu tarafında yetki ve oturum denetimi, CSRF koruması, hesap kilidi, hız sınırı, parola ve dosya denetimleri uygulanır. | Yalıtılmış ortamda kabul ve güvenlik kontrolleri yapıldı. Son sürüme ait bağımsız kapsamlı sızma testi tamamlanmadı. |
| **8. Arayüz** | Lacivert ve sarı kurumsal tema, Türkçe etiketler ve rol odaklı ekranlar kullanılır. | Masaüstü ve dar ekranlar tarayıcıda incelendi. Fiziksel telefon provası yapılmadı. |
| **9. Dokümantasyon ve teslim** | Kurulum, tasarım, güvenlik ve canlı prova notları kaynakla birlikte sunulur. | Canlı HTTPS, üç teslim hesabı ve FORM01 doğrulandı. Canlı çalışma, barındırma planının ve yerel tarama işçisinin erişilebilirliğine bağlıdır. |

## Test ve güvenlik kanıtları

| Kontrol | Ortam | Sonuç |
| --- | --- | --- |
| Release derlemesi ve işlevsel kabul | Ağ bağlantısı kapalı Windows Server VM, geçici SQL Server, sentetik kayıtlar | 0 uyarı, 0 hata. 53 test geçti, 0 başarısız, 0 atlanan. |
| CSV ve bağımlılık denetimi | Yerel test ortamı | 13 CSV vakası geçti. Üç .NET projesinde bilinen güvenlik bildirimiyle eşleşen paket bulunmadı. |
| Yetki ve dosya yükleme (WSTG-ATHZ-02, WSTG-BUSL-08 ve WSTG-BUSL-09) | Yalıtılmış VM ve gerçek ClamAV 1.5.5 | Bekleyen dosya indirilemedi. Temiz evrak açıldı. Zararsız test imzalı sohbet eki reddedildi ve ret kaydı korundu. |
| Evrağın ve sohbet ekinin işlem zinciri | Canlı ortam, sentetik belgeler, normal kullanıcı işlemleri | İki yükleme karantinada göründü. Temiz tarama sonucu kaydedildi. Her iki dosya HTTP 200 ile ve aynı SHA-256 özetleriyle indirildi. |
| Tüm uygulamaya yönelik bağımsız kapsamlı sızma testi | Son aday | Tamamlanmadı. OWASP tablosu tamamlanan kontrolleri ve sonuçlarını gösterir. |

## Akademik uygulama ve canlı sunum koşulu

- **ÇAP devam eşiği.** Selçuk ÇAP Yönergesi m.9/1-e ile YÖK metnindeki ilk düşüş ifadeleri farklıdır. Teslimde 2,50 başlangıç alt eşiği kullanılır. Koordinatör bu ayarı yeni kural sürümünde değiştirebilir. Gerçek öğrenci uygulaması için bölüm yorumu teyit edilecektir.
- **Makine → Bilgisayar protokolü.** Haziran 2026 şablonu hazırdır. 1 ve 2 numaralı dipnotta dersin o dönemde açılması koordinatörce doğrulanır. Yeni kayıtlar için güncellik teyit edilecektir.
- **Yan Dal havuzu.** Katalogdan oluşturulan 15 ders ve 62 AKTS’lik liste sentetik sunumda kullanılır. Resmî havuzun teyidi ve imzalı kişisel protokol gerçek kayıtlar içindir.
- **Canlı çalışma.** Tarama işçisi proje sahibinin bilgisayarında çalışır. İşçi çevrimdışıysa yeni belgeler karantinada kalır ve indirme kapalıdır. Kurumsal e-posta gönderimi kapalıdır.

Ayrıntılar [Tasarım Açıklaması](TASARIM_ACIKLAMASI.md), [Yerel Güvenlik Raporu](YEREL_GUVENLIK_RAPORU.md) ve [Canlı Sunum](CANLI_SUNUM.md) belgelerindedir.
