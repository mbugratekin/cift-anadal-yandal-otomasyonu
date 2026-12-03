# Çift Anadal ve Yan Dal Öğrenci Takip Sistemi

Selçuk Üniversitesi Teknoloji Fakültesi Bilgisayar Mühendisliği Bölümü için kabul edilmiş ÇAP ve Yan Dal öğrencilerinin dönem, ders, not ve belge takibi. Koordinatör işlem yapar, bölüm başkanı izler, öğrenci kendi programındaki kayıtları görür ve yazma izni olan alanları kullanır.

## Kurulum

1. Windows'ta .NET 10 SDK, SQL Server ve PowerShell bulundurun. `global.json`, projede kullanılan SDK sürümünü belirtir.
2. `CapYandal.slnx` dosyasının bulunduğu dizinde paketleri ve EF Core aracını yükleyin. Uygulamayı Release olarak derleyin.

   ```powershell
   dotnet restore CapYandal.slnx
   dotnet tool restore
   dotnet build CapYandal.slnx -c Release --no-restore
   ```

3. Yeni bir **yerel ve sentetik** veritabanında şemayı kurun. Örnekteki veritabanı adını, kullanılmadığını kontrol ettiğiniz yerel adla değiştirin. SQL Server'da veritabanı oluşturma ve şema güncelleme izinleri gerekir. `Depolama__KokDizin` için yalnızca bu kurulumun kullanacağı yazılabilir bir dizin seçin.

   ```powershell
   $env:ASPNETCORE_ENVIRONMENT = 'Development'
   $env:ConnectionStrings__CapYandal = 'Server=lpc:localhost;Database=CapYandal_YeniYerelDeneme;Integrated Security=true;TrustServerCertificate=true'
   $env:Depolama__KokDizin = Join-Path (Get-Location) 'App_Data'
   $env:EpostaGonderimi__Etkin = 'false'
   dotnet ef database update --project CapYandal.Web --startup-project CapYandal.Web --configuration Release --no-build
   dotnet dev-certs https --trust
   dotnet run --project CapYandal.Web -c Release --no-build --no-launch-profile --urls 'https://localhost:7399'
   ```

4. Uygulamayı tarayıcıda `https://localhost:7399` adresinde açın. Şema kurulumu kullanıcı hesabı veya örnek belge oluşturmaz. Üç rolle manuel sunum için yetkili kişinin hazırladığı sentetik gösterim veritabanı ve ona ait belge deposu gerekir. Koordinatör, uygulamada sonraki öğrenci hesaplarını açar. Hesap bilgileri kaynak paketinin dışında tutulur.

## Kabul testleri

`dotnet test CapYandal.slnx -c Release` komutu çözümdeki testleri çalıştırır. Üç rolü ve gerçek SQL davranışını kapsayan kabul senaryosu için, yerel varsayılan SQL Server örneğine Windows kimliğiyle bağlanabilen ve veritabanı oluşturma, yedekleme, geri yükleme ve kaldırma izni olan bir test hesabıyla çalıştırın.

```powershell
$env:CAPYANDAL_SQL_TESTLERI = '1'
$env:ConnectionStrings__CapYandal = 'Server=lpc:localhost;Database=CapYandal_Kabul_SadeceFixture;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=2'
$env:EpostaGonderimi__Etkin = 'false'
$env:Depolama__KokDizin = Join-Path ([IO.Path]::GetTempPath()) ('CapYandal_Kabul_Depolama_' + [guid]::NewGuid().ToString('N'))
dotnet test CapYandal.slnx -c Release
```

Kabul komutlarını ayrı bir PowerShell oturumunda çalıştırın. Örnekteki bağlantı yalnız uygulamanın başlatma ayarıdır. SQL senaryosu her çalışmada kendi benzersiz geçici veritabanını açar, uygulama bağlantısını bu veritabanına yönlendirir ve test bitince onu kaldırır. Bu komuttaki dosya taraması senaryoları kontrollü test yanıtları kullanır. Gerçek tarama motoruyla yapılan ayrı yerel doğrulamanın kapsamı Tasarım Açıklaması’nda kayıtlıdır. Mimari, veri modeli ve doğrulama kapsamı [Tasarım Açıklaması](TASARIM_ACIKLAMASI.md) dosyasındadır.

## Sunum akışı

1. Koordinatör olarak sentetik bir öğrenci kaydı ile kabul dönemi, geçmiş dönem ders aktarımı (UTF-8 CSV önizlemeli toplu giriş) ve protokolünü gösterin.
2. Öğrenci olarak kendi ders ve belge kaydını onaya gönderin. Koordinatör olarak inceleyip onaylayın ve öğrencide düzenlemenin kilitlendiğini gösterin.
3. Bölüm başkanı olarak aynı öğrencinin durumunu ve işlem geçmişini görüntüleyin; geriye dönüş bağlantısı ve boş onay durumu davranışlarını doğrulayın.
4. Ayrı gösterim verisinde dayanak maddesiyle bir akademik koşul sürümü kaydedin. Yeni kontrolün uyarısını ve eski kontrolün bağlı kaldığı sürümü gösterin. Güvenlik kontrollerini, 404/413/429 yanıt davranışını ve doğrulama kapsamını [Tasarım Açıklaması](TASARIM_ACIKLAMASI.md) ve [Sunum Notu ve Akademik Teyitler](SUNUM_NOTU_VE_AKADEMIK_TEYITLER.md) üzerinden anlatın.

## Yayın hazırlığı

Kurumsal e-posta bu teslimde devre dışıdır. Sunum için önceden hazırlanmış üç test hesabını kullanın. E-posta daveti, parola sıfırlama ve e-posta doğrulaması, kurumsal bağlantı sağlandığında ayrıca açılabilir.

- Yayın ortamına HTTPS, ayrı SQL bağlantısı ve web kökünden ayrı, kalıcı bir `Depolama__KokDizin` verin. Uygulama başlangıçta belge ve oturum anahtarı dizinlerinin web köküyle örtüşmediğini ve sembolik bağlantı veya bağlantı noktası kullanmadığını denetler. Canlı yayın alan adı kesinleştiğinde `appsettings.json` içindeki `AllowedHosts` varsayılanı (`*`) yerine kesinleşen üretim alan adını IIS / ortam yapılandırmasında (`AllowedHosts`) tanımlayın (alan adı kesinleşene dek canlı yayın öncesi açık madde olarak tutulur). Depo izinlerini uygulamanın hizmet hesabıyla sınırlandırın. Veritabanı ve bu dizin birlikte yedeklenir. Şema güncellemesi uygulama açılışında kendiliğinden çalışmaz.
- Dosya taraması için sunucu üzerinde yerel ClamAV servisi ve `BelgeTaramasi__ClamAvPort` ayarı gerekir. Staging ve Production, temiz tarama sonucu alamazsa yeni dosyayı kaydetmez. Kullanılacak ortamda belge yükleme ve indirme akışını yayın öncesi doğrulayın.
- Paylaşımlı IIS ortamında ClamAV ayrı bir güvenilir makinede çalıştırılabilir. Bu durumda uygulamaya `BelgeTaramasi__IsciAnahtariSha256` olarak 32 baytlık makine anahtarının SHA-256 özeti verilir. İşçi `CAPYANDAL_TARAMA_SITE` (HTTPS site kökü), `CAPYANDAL_TARAMA_ANAHTARI` (32 bayt, 64 karakter hex) ve `CAPYANDAL_TARAMA_PORTU` (yerel ClamAV portu) ile başlatılır. Anahtar kaynak koduna yazılmaz. İki tarama yöntemi bir arada yapılandırılamaz. İşçi kapalıysa yeni dosyalar özel depoda bekler ve indirmeye açılmaz.
- Teslim e-postasındaki üç hesabın girişini, IIS/reverse proxy katmanının üreteceği 413 dahil hata yanıtlarını ve doğru rol ekranına ulaştığını doğrulayın. Kaynak paketi ve erişim bilgileri yetkili alıcıyla proje teslim kanalından paylaşılır. Canlı adres, sunum adımları ve gösterim kapsamı [Canlı Sunum](CANLI_SUNUM.md) dosyasındadır.

## Yalıtılmış ortamda son doğrulama

Güncel aday sürüm için yerel Release derlemesi, .NET/SQL kabul testleri, CSV önizleme birim testleri ve gerçek tarayıcı kontrollerinin çıktıları teslim klasöründeki `.trx` ve `.log` dosyalarında tutulur. Resmî teyit bekleyen akademik başlıklar [Sunum Notu ve Akademik Teyitler](SUNUM_NOTU_VE_AKADEMIK_TEYITLER.md) dosyasında, önceki çalışma tarihçesi ve kapsam sınırları [Tasarım Açıklaması](TASARIM_ACIKLAMASI.md) içinde özetlenmiştir.
