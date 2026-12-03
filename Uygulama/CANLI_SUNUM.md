# Canlı Sunum

**Uygulama adresi** https://mehmetbugratekin-001-site1.ftempurl.com/

Güncel uygulama HTTPS üzerinden açılır. Koordinatör, bölüm başkanı ve öğrenci için verilen üç teslim hesabıyla giriş yapıldı ve her hesap kendi panelini açtı. Koordinatörün Onay Takip ekranından üretilen FORM01 indirildi ve Word dosyası doğrulandı. Eğitim amaçlı gösterimde sentetik kayıtlar kullanılır. Test hesabı bilgileri uygulama kaynaklarının dışında tutulur.

## Sunum sırası

1. Öğrenci panelinde ders takibini ve dönem evraklarını gösterin.
2. Koordinatör panelinde bekleyen onayları, akademik koşulları ve form çıktılarını gösterin.
3. Bölüm başkanı panelinde öğrenci kayıtlarını ve İşlem Geçmişi’ni görüntüleyin.

4 Aralık 2026 tarihinde Öğrenci Evrakları ve Sohbet ekranlarına iki temiz sentetik PDF yüklendi. İkisi de önce güvenlik taraması bekliyor olarak göründü. Tarama işçisi temiz sonuç bildirdikten sonra dosyalar HTTP 200 ile indirildi. İndirilen dosyaların SHA-256 özetleri yüklenen dosyayla eşleşti. İki temiz sonuç ve tarama zamanı SQL Server’da kayıtlıdır. FORM01 geçerli Word dosyası olarak indirildi.

Yüklenen dosyalar SmarterASP’de web kökü dışındaki özel depoda bekler. Tarama işçisi proje sahibinin bilgisayarından HTTPS üzerinden kuyruğa bağlanır ve dosyaları yerel ClamAV ile tarar. Bu bilgisayar veya işçi kapalıysa yeni dosyalar bekler ve indirme açılmaz. Kurumsal e-posta gönderimi kapalıdır.
