using System.Data;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using CapYandal.Web.Data;
using CapYandal.Web.Data.Entities;
using CapYandal.Web.Models;
using CapYandal.Web.Security;
using CapYandal.Web.Services.Belgeler;
using CapYandal.Web.Services.Denetim;
using CapYandal.Web.Services.DersKaydi;
using CapYandal.Web.Services.Gano;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Xunit;

namespace CapYandal.Tests;

[CollectionDefinition("Nihai kabul yalıtılmış SQL", DisableParallelization = true)]
public sealed class NihaiKabulSqlKoleksiyonu : ICollectionFixture<NihaiKabulSqlFixture> { }

public sealed class NihaiKabulSqlFixture : IAsyncLifetime
{
    private readonly string dbName = "CapYandal_Nihai_" + Guid.NewGuid().ToString("N");
    private bool created;
    public string Baglanti { get; private set; } = "";
    public string DepoYolu { get; } = Path.Combine(Path.GetTempPath(), "CapYandal_Nihai_Depo_" + Guid.NewGuid().ToString("N"));

    private static string Cs(string db) => new SqlConnectionStringBuilder
    {
        DataSource = "lpc:localhost", InitialCatalog = db, IntegratedSecurity = true,
        Encrypt = true, TrustServerCertificate = true, Pooling = false, ConnectTimeout = 10
    }.ConnectionString;

    public async Task InitializeAsync()
    {
        if (Environment.GetEnvironmentVariable("CAPYANDAL_SQL_TESTLERI") != "1") return;
        Directory.CreateDirectory(DepoYolu);
        await using (var m = new SqlConnection(Cs("master")))
        {
            await m.OpenAsync();
            await using var cmd = m.CreateCommand();
            cmd.CommandText = $"IF DB_ID(N'{dbName}') IS NOT NULL THROW 51000,N'Hedef mevcut',1; CREATE DATABASE [{dbName}];";
            await cmd.ExecuteNonQueryAsync();
            created = true;
        }
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(Cs(dbName)).Options);
        await db.Database.MigrateAsync();
        Assert.False(db.Database.HasPendingModelChanges());
        Baglanti = Cs(dbName);
    }

    public async Task DisposeAsync()
    {
        if (created)
        {
            Baglanti = "";
            await using var m = new SqlConnection(Cs("master"));
            await m.OpenAsync();
            await using var cmd = m.CreateCommand();
            cmd.CommandText = $"IF DB_ID(N'{dbName}') IS NOT NULL BEGIN ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END";
            await cmd.ExecuteNonQueryAsync();
            created = false;
        }
        if (Directory.Exists(DepoYolu)) Directory.Delete(DepoYolu, recursive: true);
    }
}

[Collection("Nihai kabul yalıtılmış SQL")]
public sealed class NihaiKabulAkisiTests(NihaiKabulSqlFixture fixture)
{
    [Theory]
    [InlineData("Password1!", false)]
    [InlineData("Selcuk123!", false)]
    [InlineData("P@ssw0rd!", false)]
    [InlineData("Admin123!", false)]
    [InlineData("Qwerty123!", false)]
    [InlineData("Ogrenci1!", false)]
    [InlineData("910000101Ab!", false)]
    [InlineData("Ahmet99!Qx", false)]
    [InlineData("Aaaa1234!Qx", false)]
    [InlineData("Kabul#2026!Qx", true)]
    public async Task YayginParolaDogrulayici_OrtakVeKullaniciBilgisiIcerenParolalariReddeder(string parola, bool gecerli)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(o => o.UseSqlServer("Server=lpc:localhost;Database=Unused;Integrated Security=true;TrustServerCertificate=true"));
        services.AddHesapGuvenligi();
        using var sp = services.BuildServiceProvider();
        var userManager = sp.GetRequiredService<UserManager<UygulamaKullanicisi>>();
        var user = new UygulamaKullanicisi { UserName = "910000101", OgrenciNo = "910000101", Ad = "Ahmet", Soyad = "Demir" };

        var errors = new List<string>();
        foreach (var v in userManager.PasswordValidators)
        {
            var r = await v.ValidateAsync(userManager, user, parola);
            if (!r.Succeeded) errors.AddRange(r.Errors.Select(e => e.Code));
        }

        if (gecerli) Assert.Empty(errors);
        else Assert.Contains("CommonPassword", errors);
    }

    [Fact]
    public void DenetimGorunumu_EksikTeknikEtiketleriTurkceGosterir()
    {
        Assert.Equal("Program protokolü", DenetimGorunumu.VarlikAdi(nameof(ProgramProtokolu)));
        Assert.Equal("Seçmeli ders kontenjanı", DenetimGorunumu.VarlikAdi(nameof(SecmeliKontenjan)));
        Assert.Equal("Program protokolü atandı", DenetimGorunumu.IslemAdi("ProtokolAta"));
        Assert.Equal("Parola sıfırlama istendi", DenetimGorunumu.IslemAdi("ParolaSifirlamaTalebi"));

        var (degisiklikler, gerekce) = DenetimGorunumu.DegisiklikleriOku(
            "{\"DersKodu\":\"3301561\",\"Ortak\":null,\"Cap\":1,\"YanDal\":1}",
            "{\"DersKodu\":\"3301561\",\"Ortak\":3,\"Cap\":null,\"YanDal\":null,\"SurumNo\":2,\"KabulYariyili\":2,\"Gerekce\":\"Denetim testi\"}",
            nameof(SecmeliKontenjan));
        Assert.Equal("Denetim testi", gerekce);
        Assert.Contains(degisiklikler, x => x.Alan == "Sürüm" && x.Sonraki == "2");
        Assert.Contains(degisiklikler, x => x.Alan == "Ortak kontenjan" && x.Sonraki == "3");
        Assert.Contains(degisiklikler, x => x.Alan == "Kabul yarıyılı" && x.Sonraki == "Bahar");
    }

    [Fact]
    public void DenetimGorunumu_AyniSayidaKuralinDegisenEsikleriniGosterir()
    {
        const string onceki = """
            {"Kurallar":[{"KuralKimligi":"e687667f-8b14-4776-b62c-e6bc27382343","NormalEsik":2.72}],
             "SayisalKurallar":[{"Olcut":3,"MufredatId":null,"AltSinir":20,"Dayanak":"Önceki dayanak"}]}
            """;
        const string sonraki = """
            {"Kurallar":[{"KuralKimligi":"e687667f-8b14-4776-b62c-e6bc27382343","NormalEsik":2.8}],
             "SayisalKurallar":[{"Olcut":3,"MufredatId":null,"AltSinir":5,"Dayanak":"Yeni dayanak"}]}
            """;
        var (degisiklikler, _) = DenetimGorunumu.DegisiklikleriOku(onceki, sonraki, nameof(AkademikKosulSurumu));
        Assert.Contains(degisiklikler, x => x.Alan == "GANO kuralı 1 | Normal eşik" && x.Onceki == "2,72" && x.Sonraki == "2,8");
        Assert.Contains(degisiklikler, x => x.Alan == "Onaylı tamamlanan AKTS | Alt sınır" && x.Onceki == "20" && x.Sonraki == "5");
        Assert.Contains(degisiklikler, x => x.Alan == "Onaylı tamamlanan AKTS | Dayanak" && x.Onceki == "Önceki dayanak" && x.Sonraki == "Yeni dayanak");
    }

    [Fact]
    public void DenetimGorunumu_ListedeDersSayisiDegismeseDeEskiVeYeniKoduGosterir()
    {
        const string onceki = """
            {"Liste":{"Durum":3},"Kalemler":[{"DersKoduKopyasi":"3301501","IptalAni":null}]}
            """;
        const string sonraki = """
            {"Liste":{"Durum":1},"Kalemler":[{"DersKoduKopyasi":"3301501","IptalAni":"2026-12-01T12:00:00+03:00"},
                                            {"DersKoduKopyasi":"3301502","IptalAni":null}],"Gerekce":"Örnek düzeltme"}
            """;
        var (degisiklikler, gerekce) = DenetimGorunumu.DegisiklikleriOku(onceki, sonraki, nameof(DersSecimi));
        Assert.Contains(degisiklikler, x => x.Alan == "Ders kodları" && x.Onceki == "3301501" && x.Sonraki == "3301502");
        Assert.Contains(degisiklikler, x => x.Alan == "Durum" && x.Onceki == "Düzeltme istendi" && x.Sonraki == "Onay bekliyor");
        Assert.Equal("Örnek düzeltme", gerekce);
    }

    [Fact]
    public void DenetimGorunumu_MesajSayisiAyniKalsaDaOkunmaDegisikliginiGosterir()
    {
        const string before = """[{"Id":"00000000-0000-0000-0000-000000000001","OkunmaAni":null}]""";
        const string after = """[{"Id":"00000000-0000-0000-0000-000000000001","OkunmaAni":"2026-12-02T12:00:00Z"}]""";

        var change = Assert.Single(DenetimGorunumu.DegisiklikleriOku(before, after, nameof(SohbetMesaji)).Degisiklikler);
        Assert.Equal("Mesajların okunma durumu", change.Alan);
        Assert.Equal("0 okundu, 1 okunmadı", change.Onceki);
        Assert.Equal("1 okundu, 0 okunmadı", change.Sonraki);
    }

    [YalitilmisSqlFact]
    public async Task UcBaslikliNihaiKabulAkisi_YalitilmisSqlUzerindeGecer()
    {
        Assert.NotEmpty(fixture.Baglanti);
        await using var app = FabrikaOlustur();
        const string parola = "Kabul#2026!Qx";
        var cekirdek = await TemelVerileriHazirlaAsync(app, parola);

        // =========================================================================
        // 1. ÖĞRENCİ KAYDI VE ROLLER
        // =========================================================================
        using var koord = await OturumAcAsync(app, "nihai.koord", parola);
        using var baskan = await OturumAcAsync(app, "nihai.baskan", parola);

        // Koordinatör Öğrenci A'yı (ÇAP - EEM) oluşturur.
        var ogrenciEkleSayfasi = await koord.GetStringAsync("/OgrenciKayit/Ekle");
        var ekleResA = await koord.PostAsync("/OgrenciKayit/Ekle", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["OgrenciNo"] = "910000101",
            ["Ad"] = "Deniz",
            ["Soyad"] = "Kaya",
            ["KaynakAnaDal"] = "Elektrik-Elektronik Mühendisliği",
            ["Tur"] = "1",
            ["KabulAkademikYilBaslangici"] = "2026",
            ["KabulYariyili"] = "1",
            ["__RequestVerificationToken"] = Token(ogrenciEkleSayfasi)
        }));
        Assert.Equal(HttpStatusCode.Redirect, ekleResA.StatusCode);

        // Aynı numarayla ikinci kayıt reddedilir.
        var ekleSayfa2 = await koord.GetStringAsync("/OgrenciKayit/Ekle");
        var mukerrerRes = await koord.PostAsync("/OgrenciKayit/Ekle", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["OgrenciNo"] = "910000101",
            ["Ad"] = "Baska",
            ["Soyad"] = "Kisi",
            ["KaynakAnaDal"] = "Elektrik-Elektronik Mühendisliği",
            ["Tur"] = "1",
            ["KabulAkademikYilBaslangici"] = "2026",
            ["KabulYariyili"] = "1",
            ["__RequestVerificationToken"] = Token(ekleSayfa2)
        }));
        Assert.Equal(HttpStatusCode.OK, mukerrerRes.StatusCode);
        Assert.Contains("zaten kayıtlı", WebUtility.HtmlDecode(await mukerrerRes.Content.ReadAsStringAsync()));

        // Koordinatör Öğrenci B'yi (Yan Dal - Makine) oluşturur.
        var ekleSayfa3 = await koord.GetStringAsync("/OgrenciKayit/Ekle");
        var ekleResB = await koord.PostAsync("/OgrenciKayit/Ekle", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["OgrenciNo"] = "910000102",
            ["Ad"] = "Ece",
            ["Soyad"] = "Yılmaz",
            ["KaynakAnaDal"] = "Makine Mühendisliği",
            ["Tur"] = "2",
            ["KabulAkademikYilBaslangici"] = "2026",
            ["KabulYariyili"] = "1",
            ["__RequestVerificationToken"] = Token(ekleSayfa3)
        }));
        Assert.Equal(HttpStatusCode.Redirect, ekleResB.StatusCode);

        Guid progA, progB, userIdA, userIdB;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var um = scope.ServiceProvider.GetRequiredService<UserManager<UygulamaKullanicisi>>();
            var usersA = await db.Users.Where(u => u.OgrenciNo == "910000101").ToListAsync();
            var userA = Assert.Single(usersA);
            Assert.Equal("Deniz", userA.Ad);
            Assert.Equal("910000101@ogr.selcuk.edu.tr", userA.Email);
            var userB = await db.Users.SingleAsync(u => u.OgrenciNo == "910000102");
            userIdA = userA.Id; userIdB = userB.Id;
            progA = (await db.OgrenciProgramlari.SingleAsync(p => p.OgrenciId == userIdA)).Id;
            progB = (await db.OgrenciProgramlari.SingleAsync(p => p.OgrenciId == userIdB)).Id;

            foreach (var u in new[] { userA, userB })
            {
                u.EmailConfirmed = true;
                u.KisiselEposta = u.OgrenciNo + "@example.invalid";
                u.KisiselEpostaOnayliMi = true;
                await um.UpdateAsync(u);
                Assert.True((await um.AddPasswordAsync(u, parola)).Succeeded);
            }
        }

        // Öğrenciler listesinde görünür; özel takip notu öğrenciye açılmaz.
        var listeHtml = WebUtility.HtmlDecode(await koord.GetStringAsync("/Panel/Ogrenciler"));
        Assert.Contains("910000101", listeHtml);
        Assert.Contains("910000102", listeHtml);

        const string ozelNot = "Yalnız koordinatör görür: ders yükü dengelenecek.";
        var ayrintiHtmlA = await koord.GetStringAsync("/Panel/OgrenciAyrintisi/" + progA);
        var notRes = await koord.PostAsync("/ProgramTakipNotlari/Ekle", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ProgramId"] = progA.ToString(),
            ["Metin"] = ozelNot,
            ["__RequestVerificationToken"] = Token(ayrintiHtmlA)
        }));
        Assert.Equal(HttpStatusCode.OK, notRes.StatusCode);
        Assert.Contains(ozelNot, WebUtility.HtmlDecode(await koord.GetStringAsync("/Panel/OgrenciAyrintisi/" + progA)));

        using var ogrenciA = await OturumAcAsync(app, "910000101", parola);
        using var ogrenciB = await OturumAcAsync(app, "910000102", parola);
        using var anonim = app.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

        Assert.DoesNotContain(ozelNot, WebUtility.HtmlDecode(await ogrenciA.GetStringAsync("/Panel/Ogrenci")));
        Assert.DoesNotContain(ozelNot, WebUtility.HtmlDecode(await ogrenciA.GetStringAsync("/Panel/DersGecmisi")));

        // Oturumsuz erişim girişe yönlenir; Öğrenci A, B'nin kayıtlarına erişemez.
        var anonResp = await anonim.GetAsync("/Panel/Ogrenciler");
        Assert.Equal(HttpStatusCode.Redirect, anonResp.StatusCode);
        Assert.Contains("/Hesap/Giris", anonResp.Headers.Location?.OriginalString);
        await AssertYetkisizAsync(ogrenciA, await ogrenciA.GetAsync("/Panel/OgrenciAyrintisi/" + progB));
        await AssertYetkisizAsync(ogrenciA, await ogrenciA.GetAsync("/Panel/DersGecmisi?programId=" + progB));
        Assert.Equal(HttpStatusCode.NotFound, (await ogrenciA.GetAsync("/Panel/Evrak?programId=" + progB)).StatusCode);
        await AssertYetkisizAsync(ogrenciA, await ogrenciA.GetAsync("/Panel/Sohbet?ogrenciId=" + userIdB));

        // Seçmeli kontenjan güncellemesi sonrası Bölüm Başkanı okuyabilir, yazamaz ve seçmeli kontenjan değerlerini görür.
        var kontenjanSayfa = await koord.GetStringAsync("/SecmeliKontenjan");
        Assert.Equal(HttpStatusCode.Redirect, (await koord.PostAsync("/SecmeliKontenjan/Kaydet", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["DonemId"] = cekirdek.Donem1Id.ToString(),
            ["Kod"] = "3301561",
            ["Bicim"] = "ortak",
            ["Ortak"] = "5",
            ["__RequestVerificationToken"] = Token(kontenjanSayfa)
        }))).StatusCode);

        var baskanOgrenciler = WebUtility.HtmlDecode(await baskan.GetStringAsync("/Panel/Ogrenciler"));
        Assert.Contains("910000101", baskanOgrenciler);
        Assert.Equal(HttpStatusCode.OK, (await baskan.GetAsync("/Panel/OgrenciAyrintisi/" + progA)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await baskan.GetAsync("/Panel/DersGecmisi?programId=" + progA)).StatusCode);
        var baskanGecmis = WebUtility.HtmlDecode(await baskan.GetStringAsync("/IslemGecmisi"));
        Assert.Contains("Seçmeli ders kontenjanı", baskanGecmis);
        Assert.Contains("Ortak kontenjan", baskanGecmis);
        Assert.Contains("5", baskanGecmis);

        var baskanToken = Token(await baskan.GetStringAsync("/Panel/AkademikKosullar"));
        var baskanYazmaDenemeleri = new[]
        {
            await baskan.PostAsync("/OgrenciKayit/Ekle", new FormUrlEncodedContent(new Dictionary<string, string> { ["OgrenciNo"] = "910000199", ["__RequestVerificationToken"] = baskanToken })),
            await baskan.PostAsync("/ProgramTakipNotlari/Ekle", new FormUrlEncodedContent(new Dictionary<string, string> { ["ProgramId"] = progA.ToString(), ["Metin"] = "Yetkisiz", ["__RequestVerificationToken"] = baskanToken })),
            await baskan.PostAsync("/Gano/Kaydet", new FormUrlEncodedContent(new Dictionary<string, string> { ["ProgramId"] = progA.ToString(), ["Donem"] = "2026 Güz", ["AnaDalGano"] = "3.00", ["AnaDalKaynak"] = "Test", ["__RequestVerificationToken"] = baskanToken })),
            await baskan.PostAsync("/ProgramKarar/Kaydet", new FormUrlEncodedContent(new Dictionary<string, string> { ["ProgramId"] = progA.ToString(), ["Karar"] = "1", ["Gerekce"] = "Yetkisiz", ["__RequestVerificationToken"] = baskanToken })),
            await baskan.PostAsync("/SecmeliKontenjan/Kaydet", new FormUrlEncodedContent(new Dictionary<string, string> { ["DonemId"] = cekirdek.Donem1Id.ToString(), ["Kod"] = "3301561", ["Bicim"] = "ortak", ["Ortak"] = "2", ["__RequestVerificationToken"] = baskanToken }))
        };
        foreach (var r in baskanYazmaDenemeleri)
            await AssertYetkisizAsync(baskan, r);

        // =========================================================================
        // 2. DERS, ONAY, BELGE VE SOHBET
        // =========================================================================
        // Ders listesi gönder -> gerekçesiz ret 400 -> gerekçeli ret -> yeniden gönder -> onayla & kilit.
        var dersSayfaA = await ogrenciA.GetStringAsync("/Panel/DersKaydi");
        var gonderA = await ogrenciA.PostAsync("/Ders/Gonder", new FormUrlEncodedContent(new KeyValuePair<string, string>[]
        {
            new("ProgramId", progA.ToString()),
            new("DonemId", cekirdek.Donem1Id.ToString()),
            new("SablonSurum", cekirdek.CapSablonSurum),
            new("Yil", "2026"),
            new("Yariyil", "1"),
            new("Dersler", cekirdek.Ders1Id.ToString()),
            new("__RequestVerificationToken", Token(dersSayfaA))
        }));
        Assert.Equal(HttpStatusCode.Redirect, gonderA.StatusCode);

        string listeSurumA1;
        Guid listeA1;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var l = await db.DersSecimleri.AsNoTracking().SingleAsync(x => x.ProgramId == progA && x.DonemId == cekirdek.Donem1Id);
            Assert.Equal(DersSecimiDurumu.OnayBekliyor, l.Durum);
            listeA1 = l.Id; listeSurumA1 = Convert.ToBase64String(l.RowVersion);
        }

        var onaySayfa = await koord.GetStringAsync("/Panel/OnayTakip");
        var gerekcesizRet = await koord.PostAsync("/Ders/Karar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ListeId"] = listeA1.ToString(), ["ListeSurum"] = listeSurumA1, ["Karar"] = "3",
            ["Yil"] = "2026", ["Yariyil"] = "1", ["__RequestVerificationToken"] = Token(onaySayfa)
        }));
        Assert.Equal(HttpStatusCode.BadRequest, gerekcesizRet.StatusCode);

        var gerekceliRet = await koord.PostAsync("/Ders/Karar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ListeId"] = listeA1.ToString(), ["ListeSurum"] = listeSurumA1, ["Karar"] = "3",
            ["Gerekce"] = "İkinci dersi de ekleyin.", ["Yil"] = "2026", ["Yariyil"] = "1",
            ["__RequestVerificationToken"] = Token(onaySayfa)
        }));
        Assert.Equal(HttpStatusCode.Redirect, gerekceliRet.StatusCode);

        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            listeSurumA1 = Convert.ToBase64String((await db.DersSecimleri.AsNoTracking().SingleAsync(x => x.Id == listeA1)).RowVersion);
        }

        var yenidenGonderA = await ogrenciA.PostAsync("/Ders/Gonder", new FormUrlEncodedContent(new KeyValuePair<string, string>[]
        {
            new("ProgramId", progA.ToString()),
            new("DonemId", cekirdek.Donem1Id.ToString()),
            new("ListeId", listeA1.ToString()),
            new("ListeSurum", listeSurumA1),
            new("SablonSurum", cekirdek.CapSablonSurum),
            new("Yil", "2026"),
            new("Yariyil", "1"),
            new("Dersler", cekirdek.Ders1Id.ToString()),
            new("__RequestVerificationToken", Token(await ogrenciA.GetStringAsync("/Panel/DersKaydi")))
        }));
        Assert.Equal(HttpStatusCode.Redirect, yenidenGonderA.StatusCode);

        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            listeSurumA1 = Convert.ToBase64String((await db.DersSecimleri.AsNoTracking().SingleAsync(x => x.Id == listeA1)).RowVersion);
        }

        var onaylaA1 = await koord.PostAsync("/Ders/Onayla", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ListeId"] = listeA1.ToString(), ["ListeSurum"] = listeSurumA1,
            ["Yil"] = "2026", ["Yariyil"] = "1",
            ["__RequestVerificationToken"] = Token(await koord.GetStringAsync("/Panel/OnayTakip"))
        }));
        Assert.Equal(HttpStatusCode.Redirect, onaylaA1.StatusCode);

        // Kilitli listeye öğrenci tekrar yazamaz, yeniden açınca kilit korunur.
        var kilitliGonder = await ogrenciA.PostAsync("/Ders/Gonder", new FormUrlEncodedContent(new KeyValuePair<string, string>[]
        {
            new("ProgramId", progA.ToString()), new("DonemId", cekirdek.Donem1Id.ToString()),
            new("ListeId", listeA1.ToString()), new("ListeSurum", listeSurumA1),
            new("SablonSurum", cekirdek.CapSablonSurum), new("Yil", "2026"), new("Yariyil", "1"),
            new("Dersler", cekirdek.Ders1Id.ToString()),
            new("__RequestVerificationToken", Token(await ogrenciA.GetStringAsync("/Panel/DersKaydi")))
        }));
        Assert.False(kilitliGonder.IsSuccessStatusCode);

        // Öğrenci B (Yan Dal) Dönem 1 listesi gönderir ve onaylanır (transkript kapısı ve iptal testi için).
        var gonderB1 = await ogrenciB.PostAsync("/Ders/Gonder", new FormUrlEncodedContent(new KeyValuePair<string, string>[]
        {
            new("ProgramId", progB.ToString()), new("DonemId", cekirdek.Donem1Id.ToString()),
            new("SablonSurum", cekirdek.YanDalSablonSurum), new("Yil", "2026"), new("Yariyil", "1"),
            new("Dersler", cekirdek.YanDalDers1Id.ToString()),
            new("__RequestVerificationToken", Token(await ogrenciB.GetStringAsync("/Panel/DersKaydi")))
        }));
        Assert.Equal(HttpStatusCode.Redirect, gonderB1.StatusCode);
        Guid listeB1; string listeSurumB1;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var lb = await db.DersSecimleri.AsNoTracking().SingleAsync(x => x.ProgramId == progB);
            listeB1 = lb.Id; listeSurumB1 = Convert.ToBase64String(lb.RowVersion);
        }
        Assert.Equal(HttpStatusCode.Redirect, (await koord.PostAsync("/Ders/Onayla", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ListeId"] = listeB1.ToString(), ["ListeSurum"] = listeSurumB1,
            ["Yil"] = "2026", ["Yariyil"] = "1",
            ["__RequestVerificationToken"] = Token(await koord.GetStringAsync("/Panel/OnayTakip"))
        }))).StatusCode);

        // Dönem 1 aktifken Kural v1'i kaydet ve Öğrenci A için Dönem 1 sayısal kontrolünü sakla.
        var mevcutV1 = await koord.GetFromJsonAsync<AkademikKosulOkuma>("/AkademikKosul/Oku?program=1");
        Assert.Equal(AkademikKosulDurumu.Basarili, mevcutV1!.Durum);
        var kosulToken = Token(await koord.GetStringAsync("/Panel/AkademikKosullar"));
        var v2Girdi = new AkademikKosulGirdisi(OgrenciProgramTuru.Cap, mevcutV1.SurumId,
        [
            new(mevcutV1.Kurallar![0].KuralKimligi, GanoKapsami.AnaDal, GanoKontrolAmaci.Devam, GanoKontrolTuru.DusmeHakki, 2.72m, 2.50m, 1, "Selçuk 9/1-e v1"),
            new(mevcutV1.Kurallar![1].KuralKimligi, GanoKapsami.AnaDal, GanoKontrolAmaci.Tamamlama, GanoKontrolTuru.TekEsik, 2.72m, null, null, "Selçuk 8/1-c v1")
        ])
        {
            SayisalKurallar = [new(SayisalOlcut.TamamlananAkts, null, 20m, null, "Dayanak v1: en az 20 AKTS")]
        };
        Assert.Equal(HttpStatusCode.OK, (await JsonPostAsync(koord, "/AkademikKosul/Kaydet", v2Girdi, kosulToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await koord.PostAsync($"/SayisalKosul/Kontrol?programId={progA}&donemId={cekirdek.Donem1Id}",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = kosulToken }))).StatusCode);
        var mevcutV2 = await koord.GetFromJsonAsync<AkademikKosulOkuma>("/AkademikKosul/Oku?program=1");

        // İşlem dönemini 2026–2027 Bahar'a (Donem 2) ilerlet ve ders kaydını aç.
        string donem1Surum;
        using (var scope = app.Services.CreateScope())
        {
            donem1Surum = Convert.ToBase64String((await scope.ServiceProvider.GetRequiredService<AppDbContext>().Donemler.AsNoTracking().SingleAsync(x => x.Id == cekirdek.Donem1Id)).RowVersion);
        }
        Assert.Equal(HttpStatusCode.Redirect, (await koord.PostAsync("/DonemYonetimi/Ilerlet", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["id"] = cekirdek.Donem1Id.ToString(), ["surum"] = donem1Surum, ["secim"] = "sonraki",
            ["__RequestVerificationToken"] = Token(await koord.GetStringAsync("/Panel/AkademikKosullar"))
        }))).StatusCode);

        Guid donem2Id;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            donem2Id = (await db.Donemler.AsNoTracking().SingleAsync(x => x.IslemDonemiMi)).Id;
        }
        Assert.Equal(HttpStatusCode.Redirect, (await koord.PostAsync("/KayitKapisi/Kaydet", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Yil"] = "2027", ["Yariyil"] = "2", ["Niyet"] = "1", ["Baslangic"] = "", ["Bitis"] = "", ["Surum"] = "",
            ["__RequestVerificationToken"] = Token(await koord.GetStringAsync("/Panel/AkademikKosullar"))
        }))).StatusCode);

        // Öğrenci A (ÇAP) ve Öğrenci B (Yan Dal) için dönem sonu transkript kapısı (eksik / ana dal / yanlış dönem / doğru ÇAP-YDP transkripti).
        Guid kalemA1, kalemB1;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            kalemA1 = (await db.DersSecimKalemleri.AsNoTracking().SingleAsync(x => x.ListeId == listeA1)).Id;
            kalemB1 = (await db.DersSecimKalemleri.AsNoTracking().SingleAsync(x => x.ListeId == listeB1)).Id;
        }

        async Task<HttpResponseMessage> NotGonder(HttpClient c, Guid prog, Guid donem, Guid kalem, string? notMetni = "FF", int durum = 2, int onay = 1, Guid? denemeId = null, int beklenenSurum = 0, Guid? gecilen = null, string? gerekce = null)
        {
            var fields = new Dictionary<string, string>
            {
                ["ProgramId"] = prog.ToString(), ["DonemId"] = donem.ToString(), ["DersSecimKalemiId"] = kalem.ToString(),
                ["BeklenenSurum"] = beklenenSurum.ToString(CultureInfo.InvariantCulture),
                ["Durum"] = durum.ToString(CultureInfo.InvariantCulture), ["OnayDurumu"] = onay.ToString(CultureInfo.InvariantCulture),
                ["__RequestVerificationToken"] = Token(await c.GetStringAsync("/Panel/DersGecmisi?programId=" + prog))
            };
            if (notMetni is not null) fields["Not"] = notMetni;
            if (denemeId.HasValue) fields["DenemeId"] = denemeId.Value.ToString();
            if (gecilen.HasValue) fields["GecilenDonemId"] = gecilen.Value.ToString();
            if (gerekce is not null) fields["Gerekce"] = gerekce;
            return await c.PostAsync("/DersDeneme/Kaydet", new FormUrlEncodedContent(fields));
        }

        async Task<HttpResponseMessage> EvrakYukle(HttpClient c, Guid prog, Guid donem, int tur, Guid? istekId = null, Guid? seriId = null, string? gerekce = null)
        {
            var evrakHtml = await c.GetStringAsync($"/Panel/Evrak?programId={prog}&yil=2026&yariyil=1");
            using var form = new MultipartFormDataContent
            {
                { new StringContent(prog.ToString()), "programId" },
                { new StringContent(donem.ToString()), "donemId" },
                { new StringContent(tur.ToString(CultureInfo.InvariantCulture)), "tur" },
                { new StringContent(Token(evrakHtml)), "__RequestVerificationToken" },
                { new ByteArrayContent(SonKopyaBelgeTests.GecerliOrnekPdf()), "file", "belge.pdf" }
            };
            if (istekId.HasValue) form.Add(new StringContent(istekId.Value.ToString()), "istekId");
            if (seriId.HasValue) form.Add(new StringContent(seriId.Value.ToString()), "seriId");
            if (gerekce is not null) form.Add(new StringContent(gerekce), "gerekce");
            return await c.PostAsync("/Evrak/Yukle", form);
        }

        // 1) Transkriptsiz -> 400
        var eskiDonemAlani = $"name=\"DonemId\" value=\"{cekirdek.Donem1Id}\"";
        var ogrenciNotSayfasi = WebUtility.HtmlDecode(await ogrenciA.GetStringAsync("/Panel/DersGecmisi?programId=" + progA));
        var evrakYolu = $"/Panel/Evrak?programId={progA}&yil=2026&yariyil=1";
        Assert.Contains($"href=\"{evrakYolu}\"", ogrenciNotSayfasi);
        var bosEvrak = await ogrenciA.GetStringAsync(evrakYolu);
        Assert.Contains(eskiDonemAlani, bosEvrak);
        Assert.DoesNotContain($"name=\"DonemId\" value=\"{donem2Id}\"", bosEvrak);
        Assert.Contains(eskiDonemAlani, await ogrenciA.GetStringAsync("/Panel/Evrak"));
        var koordinatorNotSayfasi = WebUtility.HtmlDecode(await koord.GetStringAsync("/Panel/DersNotTakibi"));
        Assert.Contains($"href=\"{evrakYolu}\"", koordinatorNotSayfasi);
        Assert.Contains(eskiDonemAlani, await koord.GetStringAsync(evrakYolu));
        Assert.DoesNotContain("name=\"DonemId\"", await baskan.GetStringAsync(evrakYolu));
        Assert.Equal(HttpStatusCode.NotFound, (await ogrenciB.GetAsync(evrakYolu)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await NotGonder(ogrenciA, progA, cekirdek.Donem1Id, kalemA1)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await NotGonder(ogrenciB, progB, cekirdek.Donem1Id, kalemB1)).StatusCode);
        // 2) Yalnız Ana Dal transkriptiyle (tur=3) -> 400
        Assert.Equal(HttpStatusCode.OK, (await EvrakYukle(ogrenciA, progA, cekirdek.Donem1Id, 3)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await EvrakYukle(ogrenciB, progB, cekirdek.Donem1Id, 3)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await NotGonder(ogrenciA, progA, cekirdek.Donem1Id, kalemA1)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await NotGonder(ogrenciB, progB, cekirdek.Donem1Id, kalemB1)).StatusCode);
        // 3) Yanlış dönemin ÇAP/YDP transkriptiyle (donem2) -> 400
        Assert.Equal(HttpStatusCode.OK, (await EvrakYukle(ogrenciA, progA, donem2Id, 2)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await EvrakYukle(ogrenciB, progB, donem2Id, 2)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await NotGonder(ogrenciA, progA, cekirdek.Donem1Id, kalemA1)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await NotGonder(ogrenciB, progB, cekirdek.Donem1Id, kalemB1)).StatusCode);
        // 4) Doğru dönem (Donem1) ÇAP/YDP transkriptiyle -> 200 (OnayBekliyor)
        Assert.Equal(HttpStatusCode.OK, (await EvrakYukle(ogrenciA, progA, cekirdek.Donem1Id, 2)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await EvrakYukle(ogrenciB, progB, cekirdek.Donem1Id, 2)).StatusCode);
        var notA1Resp = await NotGonder(ogrenciA, progA, cekirdek.Donem1Id, kalemA1, notMetni: "FF");
        Assert.Equal(HttpStatusCode.OK, notA1Resp.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await NotGonder(ogrenciB, progB, cekirdek.Donem1Id, kalemB1, notMetni: "AA")).StatusCode);
        var denemeA1Id = (await notA1Resp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("denemeId").GetGuid();

        var notKuyrugu = "/Panel/DersGecmisi?programId=" + progA + "&bekleyen=true";
        var kuyrukHtml = WebUtility.HtmlDecode(await koord.GetStringAsync(notKuyrugu));
        Assert.Contains($"name=\"DenemeId\" value=\"{denemeA1Id}\"", kuyrukHtml);
        Assert.Contains("Onay bekliyor", kuyrukHtml);
        await AssertYetkisizAsync(baskan, await baskan.GetAsync(notKuyrugu));

        // Onay bekleyen not tamamlanan AKTS'ye katılmaz.
        using (var scope = app.Services.CreateScope())
        {
            var reader = scope.ServiceProvider.GetRequiredService<DersListeOkumaServisi>();
            var ozet = await reader.IlerlemeOkuAsync(userIdA, progA, default);
            Assert.Equal(0m, ozet!.TamamlananAkts);
        }

        // Koordinatör 1. dönem denemesini Kaldi (FF) olarak onaylar; Öğrenci A aynı dersi + 2. dersi Dönem 2'de tekrar alıp Geçti olarak onaylatır.
        Assert.Equal(HttpStatusCode.OK, (await NotGonder(koord, progA, cekirdek.Donem1Id, kalemA1, notMetni: "FF", durum: (int)DersDenemeDurumu.Kaldi,
            onay: (int)KayitOnayDurumu.Onaylandi, denemeId: denemeA1Id, beklenenSurum: 1, gerekce: "Transkriptte FF")).StatusCode);
        await DenetimiDogrula(denemeA1Id, "DersDenemesiSurumle", "Onay durumu", "Onay bekliyor", "Onaylandı", "Transkriptte FF");
        Assert.Contains("Onay bekleyen not bulunamadı.", WebUtility.HtmlDecode(await koord.GetStringAsync(notKuyrugu)));
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var notGecmisi = await db.DersDenemeSurumleri.AsNoTracking().Where(x => x.DenemeId == denemeA1Id)
                .OrderBy(x => x.SurumNo).ToArrayAsync();
            Assert.Equal(new[] { KayitOnayDurumu.OnayBekliyor, KayitOnayDurumu.Onaylandi }, notGecmisi.Select(x => x.OnayDurumu));
            Assert.All(notGecmisi, x => Assert.Equal("FF", x.Not));
        }

        var gonderA2 = await ogrenciA.PostAsync("/Ders/Gonder", new FormUrlEncodedContent(new KeyValuePair<string, string>[]
        {
            new("ProgramId", progA.ToString()), new("DonemId", donem2Id.ToString()),
            new("SablonSurum", cekirdek.CapSablonSurum), new("Yil", "2027"), new("Yariyil", "2"),
            new("Dersler", cekirdek.Ders1Id.ToString()), new("Dersler", cekirdek.Ders2Id.ToString()),
            new("__RequestVerificationToken", Token(await ogrenciA.GetStringAsync("/Panel/DersKaydi")))
        }));
        Assert.Equal(HttpStatusCode.Redirect, gonderA2.StatusCode);

        Guid listeA2, kalemA2Ders1, kalemA2Ders2; string listeSurumA2;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var l2 = await db.DersSecimleri.AsNoTracking().SingleAsync(x => x.ProgramId == progA && x.DonemId == donem2Id);
            listeA2 = l2.Id; listeSurumA2 = Convert.ToBase64String(l2.RowVersion);
            var k2 = await db.DersSecimKalemleri.AsNoTracking().Where(x => x.ListeId == listeA2).ToListAsync();
            kalemA2Ders1 = k2.Single(x => x.DersId == cekirdek.Ders1Id).Id;
            kalemA2Ders2 = k2.Single(x => x.DersId == cekirdek.Ders2Id).Id;
        }
        Assert.Equal(HttpStatusCode.Redirect, (await koord.PostAsync("/Ders/Onayla", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ListeId"] = listeA2.ToString(), ["ListeSurum"] = listeSurumA2, ["Yil"] = "2027", ["Yariyil"] = "2",
            ["__RequestVerificationToken"] = Token(await koord.GetStringAsync("/Panel/OnayTakip"))
        }))).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await NotGonder(koord, progA, donem2Id, kalemA2Ders1, notMetni: "AA",
            durum: (int)DersDenemeDurumu.Gecti, onay: (int)KayitOnayDurumu.Onaylandi, gecilen: donem2Id, gerekce: "Tekrar dersi geçti")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await NotGonder(koord, progA, donem2Id, kalemA2Ders2, notMetni: "BA",
            durum: (int)DersDenemeDurumu.Gecti, onay: (int)KayitOnayDurumu.Onaylandi, gecilen: donem2Id, gerekce: "İkinci dersi geçti")).StatusCode);

        // Öğrenci B'nin onay bekleyen ikinci dönem listesi gerekçeli iptal edilir.
        Assert.Equal(HttpStatusCode.Redirect, (await ogrenciB.PostAsync("/Ders/Gonder", new FormUrlEncodedContent(new KeyValuePair<string, string>[]
        {
            new("ProgramId", progB.ToString()), new("DonemId", donem2Id.ToString()),
            new("SablonSurum", cekirdek.YanDalSablonSurum), new("Yil", "2027"), new("Yariyil", "2"),
            new("Dersler", cekirdek.YanDalDers2Id.ToString()),
            new("__RequestVerificationToken", Token(await ogrenciB.GetStringAsync("/Panel/DersKaydi")))
        }))).StatusCode);
        Guid listeB2; string listeSurumB2;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var lb2 = await db.DersSecimleri.AsNoTracking().SingleAsync(x => x.ProgramId == progB && x.DonemId == donem2Id);
            listeB2 = lb2.Id; listeSurumB2 = Convert.ToBase64String(lb2.RowVersion);
        }
        Assert.Equal(HttpStatusCode.Redirect, (await koord.PostAsync("/Ders/Karar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ListeId"] = listeB2.ToString(), ["ListeSurum"] = listeSurumB2, ["Karar"] = "4",
            ["Gerekce"] = "Yanlış dönem kaydı iptali", ["Yil"] = "2027", ["Yariyil"] = "2",
            ["__RequestVerificationToken"] = Token(await koord.GetStringAsync("/Panel/OnayTakip"))
        }))).StatusCode);
        await DenetimiDogrula(listeB2, "DersListesiIptal", "Durum", "Onay bekliyor", "İptal edildi", "Yanlış dönem kaydı iptali");

        var gecmisHtmlA = WebUtility.HtmlDecode(await ogrenciA.GetStringAsync("/Panel/DersGecmisi?programId=" + progA));
        Assert.Contains("FF", gecmisHtmlA);
        Assert.Contains("AA", gecmisHtmlA);
        Assert.Contains("BA", gecmisHtmlA);
        using (var scope = app.Services.CreateScope())
        {
            var reader = scope.ServiceProvider.GetRequiredService<DersListeOkumaServisi>();
            var ozetA = await reader.IlerlemeOkuAsync(userIdA, progA, default);
            Assert.Equal(2, ozetA!.TamamlananSayisi);
            Assert.Equal(6m, ozetA.TamamlananKredi);
            Assert.Equal(9m, ozetA.TamamlananAkts); // Ders1 (4 AKTS) + Ders2 (5 AKTS), tekrar ayrı dönemde çift sayılmaz.
            var ozetB = await reader.IlerlemeOkuAsync(userIdB, progB, default);
            Assert.Equal(0, ozetB!.TamamlananSayisi); // İptal edilmiş liste ve onay bekleyen not toplama girmez.
        }

        // Katalogdan çıkarma eski notu ve kazanılmış kredi/AKTS'yi değiştirmez.
        var katalogGirdisi = new Dictionary<string, string>();
        Guid sablonId;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            sablonId = await db.SablonDersleri.Where(x => x.DersId == cekirdek.Ders1Id).Select(x => x.SablonId).SingleAsync();
            var sablon = await db.DersSablonlari.AsNoTracking().SingleAsync(x => x.Id == sablonId);
            katalogGirdisi["SablonId"] = sablonId.ToString();
            katalogGirdisi["Surum"] = Convert.ToBase64String(sablon.RowVersion);
            var dersler = await db.SablonDersleri.AsNoTracking().Where(x => x.SablonId == sablonId && x.EtkinMi)
                .OrderBy(x => x.Kod).ToArrayAsync();
            for (var i = 0; i < dersler.Length; i++)
            {
                var ders = dersler[i];
                var alan = $"Dersler[{i}]";
                katalogGirdisi[$"{alan}.DersId"] = ders.DersId.ToString();
                katalogGirdisi[$"{alan}.Cikar"] = ders.DersId == cekirdek.Ders1Id ? "true" : "false";
                katalogGirdisi[$"{alan}.Kod"] = ders.Kod!;
                katalogGirdisi[$"{alan}.Ad"] = ders.Ad!;
                katalogGirdisi[$"{alan}.Kredi"] = ders.Kredi!.Value.ToString(CultureInfo.InvariantCulture);
                katalogGirdisi[$"{alan}.Akts"] = ders.Akts!.Value.ToString(CultureInfo.InvariantCulture);
                katalogGirdisi[$"{alan}.MufredatYariyili"] = ders.MufredatYariyili.ToString(CultureInfo.InvariantCulture);
                katalogGirdisi[$"{alan}.Tur"] = ((int)ders.Tur).ToString(CultureInfo.InvariantCulture);
            }
        }
        katalogGirdisi["__RequestVerificationToken"] = Token(await koord.GetStringAsync("/Panel/AkademikKosullar"));
        Assert.Equal(HttpStatusCode.OK, (await koord.PostAsync("/Sablon/Kaydet", new FormUrlEncodedContent(katalogGirdisi))).StatusCode);

        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.False((await db.SablonDersleri.AsNoTracking().SingleAsync(x => x.SablonId == sablonId && x.DersId == cekirdek.Ders1Id)).EtkinMi);
            var reader = scope.ServiceProvider.GetRequiredService<DersListeOkumaServisi>();
            var ozet = await reader.IlerlemeOkuAsync(userIdA, progA, default);
            Assert.Equal(2, ozet!.TamamlananSayisi);
            Assert.Equal(6m, ozet.TamamlananKredi);
            Assert.Equal(9m, ozet.TamamlananAkts);
            var degisiklik = await db.DegisiklikGecmisi.AsNoTracking()
                .SingleAsync(x => x.VarlikAnahtari == sablonId.ToString() && x.Islem == "SablonDuzenle");
            Assert.NotNull(degisiklik.YapanKullaniciId);
            Assert.NotEqual(default, degisiklik.IslemAni);
            Assert.Contains("\"EtkinMi\":true", degisiklik.OncekiDeger);
            Assert.Contains("\"EtkinMi\":false", degisiklik.YeniDeger);
            var guncelleme = await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.DegisiklikGecmisi SET Islem = N'Sentetik' WHERE Id = {degisiklik.Id}"));
            Assert.Equal(51001, guncelleme.Number);
            var silme = await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM dbo.DegisiklikGecmisi WHERE Id = {degisiklik.Id}"));
            Assert.Equal(51001, silme.Number);
        }
        var baskanKatalogGecmisi = WebUtility.HtmlDecode(await baskan.GetStringAsync("/IslemGecmisi"));
        Assert.Contains("Müfredat dersleri güncellendi", baskanKatalogGecmisi);
        Assert.Contains("3301561 | Katalogda etkin", baskanKatalogGecmisi);
        var arsivHtml = WebUtility.HtmlDecode(await ogrenciA.GetStringAsync("/Panel/DersGecmisi?programId=" + progA));
        Assert.Contains("FF", arsivHtml);
        Assert.Contains("AA", arsivHtml);

        // Ek belge isteği -> v1 yükle -> gerekçeli ret -> v2 yükle -> onayla -> v1 indirilebilir, B'ye 404.
        var istekId = Guid.NewGuid();
        var evrakKoordHtml = await koord.GetStringAsync($"/Panel/Evrak?programId={progA}&yil=2026&yariyil=1");
        Assert.Equal(HttpStatusCode.OK, (await koord.PostAsync("/BelgeInceleme/Iste", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["IstekId"] = istekId.ToString(), ["ProgramId"] = progA.ToString(), ["DonemId"] = cekirdek.Donem1Id.ToString(),
            ["Tur"] = "4", ["Metin"] = "Kurul kararını yükleyin", ["__RequestVerificationToken"] = Token(evrakKoordHtml)
        }))).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await EvrakYukle(ogrenciA, progA, cekirdek.Donem1Id, 4, istekId: istekId)).StatusCode);
        Guid belgeV1Id, seriId; string belgeV1Surum;
        using (var scope = app.Services.CreateScope())
        {
            var b1 = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Belgeler.AsNoTracking()
                .SingleAsync(x => x.ProgramId == progA && x.EkBelgeIstegiId == istekId);
            belgeV1Id = b1.Id; seriId = b1.KisiselBelgeSerisiId!.Value; belgeV1Surum = Convert.ToBase64String(b1.RowVersion);
        }
        Assert.Equal(HttpStatusCode.OK, (await koord.PostAsync("/BelgeInceleme/Karar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ProgramId"] = progA.ToString(), ["BelgeId"] = belgeV1Id.ToString(), ["Karar"] = "3",
            ["Gerekce"] = "İmza eksik", ["Surum"] = belgeV1Surum,
            ["__RequestVerificationToken"] = Token(await koord.GetStringAsync($"/Panel/Evrak?programId={progA}&yil=2026&yariyil=1"))
        }))).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await EvrakYukle(ogrenciA, progA, cekirdek.Donem1Id, 4, istekId: istekId, seriId: seriId, gerekce: "İmzalı nüsha eklendi")).StatusCode);
        Guid belgeV2Id; string belgeV2Surum;
        using (var scope = app.Services.CreateScope())
        {
            var b2 = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Belgeler.AsNoTracking()
                .SingleAsync(x => x.KisiselBelgeSerisiId == seriId && x.KisiselSurumNo == 2);
            belgeV2Id = b2.Id; belgeV2Surum = Convert.ToBase64String(b2.RowVersion);
        }
        Assert.Equal(HttpStatusCode.OK, (await koord.PostAsync("/BelgeInceleme/Karar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ProgramId"] = progA.ToString(), ["BelgeId"] = belgeV2Id.ToString(), ["Karar"] = "2",
            ["Gerekce"] = "Uygun", ["Surum"] = belgeV2Surum,
            ["__RequestVerificationToken"] = Token(await koord.GetStringAsync($"/Panel/Evrak?programId={progA}&yil=2026&yariyil=1"))
        }))).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await ogrenciA.GetAsync($"/kisisel-belgeler/{belgeV1Id}/indir")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ogrenciA.GetAsync($"/kisisel-belgeler/{belgeV2Id}/indir")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ogrenciB.GetAsync($"/kisisel-belgeler/{belgeV1Id}/indir")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ogrenciB.GetAsync($"/kisisel-belgeler/{belgeV2Id}/indir")).StatusCode);
        await DenetimiDogrula(belgeV1Id, "BelgeKarari", "Onay durumu", "Onay bekliyor", "Reddedildi", "İmza eksik");
        await DenetimiDogrula(belgeV2Id, "BelgeKarari", "Onay durumu", "Onay bekliyor", "Onaylandı", "Uygun");

        // Ekli sohbet mesajı -> bildirim -> yanıt -> öğrenci bildirimi -> yeniden girişte kalıcılık -> B erişemez.
        var msgAId = Guid.NewGuid();
        var sohbetHtmlA = await ogrenciA.GetStringAsync("/Panel/Sohbet");
        using (var form = new MultipartFormDataContent
        {
            { new StringContent(msgAId.ToString()), "IstekId" },
            { new StringContent(userIdA.ToString()), "OgrenciId" },
            { new StringContent("Ekli dönem sorusu"), "Metin" },
            { new StringContent(Token(sohbetHtmlA)), "__RequestVerificationToken" },
            { new ByteArrayContent(SonKopyaBelgeTests.GecerliOrnekPdf()), "Ek", "soru.pdf" }
        })
        {
            Assert.Equal(HttpStatusCode.Redirect, (await ogrenciA.PostAsync("/Sohbet/Gonder", form)).StatusCode);
        }
        var koordBildirim = await koord.GetFromJsonAsync<JsonElement>("/Sohbet/Bildirimler");
        Assert.True(koordBildirim.GetProperty("toplam").GetInt32() >= 1);

        var sohbetKoordHtml = await koord.GetStringAsync("/Panel/Sohbet?ogrenciId=" + userIdA);
        Assert.Equal(HttpStatusCode.Redirect, (await koord.PostAsync("/Sohbet/Gonder", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["IstekId"] = Guid.NewGuid().ToString(), ["OgrenciId"] = userIdA.ToString(),
            ["Metin"] = "İncelendi, uygundur.", ["__RequestVerificationToken"] = Token(sohbetKoordHtml)
        }))).StatusCode);
        var ogrenciBildirim = await ogrenciA.GetFromJsonAsync<JsonElement>("/Sohbet/Bildirimler");
        Assert.True(ogrenciBildirim.GetProperty("toplam").GetInt32() >= 1);

        Guid ekId;
        using (var scope = app.Services.CreateScope())
        {
            ekId = (await scope.ServiceProvider.GetRequiredService<AppDbContext>().SohbetMesajEkleri.AsNoTracking()
                .SingleAsync(x => x.SohbetMesajiId == msgAId)).Id;
        }
        using var ogrenciAYeni = await OturumAcAsync(app, "910000101", parola);
        Assert.Contains("Ekli dönem sorusu", WebUtility.HtmlDecode(await ogrenciAYeni.GetStringAsync("/Panel/Sohbet")));
        Assert.Equal(HttpStatusCode.OK, (await ogrenciAYeni.GetAsync("/Sohbet/Ek/" + ekId)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ogrenciB.GetAsync("/Sohbet/Ek/" + ekId)).StatusCode);

        // =========================================================================
        // 3. KURAL SÜRÜMLERİ, GANO VE KARARLAR
        // =========================================================================
        // GANO kaydı (Dönem 1: 2,60 sarı uyarı; Dönem 2: 2,65 kırmızı ihlal; program kendiliğinden kapanmaz).
        Assert.Equal(HttpStatusCode.OK, (await koord.PostAsync("/Gano/Kaydet", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ProgramId"] = progA.ToString(), ["Donem"] = "2026 Güz", ["AnaDalGano"] = "2,60",
            ["AnaDalKaynak"] = "OBİS Transkript D1", ["__RequestVerificationToken"] = Token(await koord.GetStringAsync("/Panel/OgrenciAyrintisi/" + progA))
        }))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await koord.PostAsync("/Gano/Kaydet", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ProgramId"] = progA.ToString(), ["Donem"] = "2027 Bahar", ["AnaDalGano"] = "2,65",
            ["AnaDalKaynak"] = "OBİS Transkript D2", ["__RequestVerificationToken"] = Token(await koord.GetStringAsync("/Panel/OgrenciAyrintisi/" + progA))
        }))).StatusCode);

        var ogrenciPanelHtml = WebUtility.HtmlDecode(await ogrenciAYeni.GetStringAsync("/Panel/Ogrenci"));
        Assert.Contains("Düşük GANO uyarısı", ogrenciPanelHtml);
        Assert.Contains("Koşul ihlali", ogrenciPanelHtml);
        using (var scope = app.Services.CreateScope())
        {
            Assert.True((await scope.ServiceProvider.GetRequiredService<AppDbContext>().OgrenciProgramlari.AsNoTracking().SingleAsync(x => x.Id == progA)).AktifMi);
        }

        // Kuralı yeni sürüme güncelle -> Dönem 2 kontrolünü al -> Dönem 1 eski sürüm/dayanak korunur.
        var v3Girdi = new AkademikKosulGirdisi(OgrenciProgramTuru.Cap, mevcutV2!.SurumId,
        [
            new(mevcutV2.Kurallar![0].KuralKimligi, GanoKapsami.AnaDal, GanoKontrolAmaci.Devam, GanoKontrolTuru.DusmeHakki, 2.72m, 2.50m, 1, "Selçuk 9/1-e v2"),
            new(mevcutV2.Kurallar![1].KuralKimligi, GanoKapsami.AnaDal, GanoKontrolAmaci.Tamamlama, GanoKontrolTuru.TekEsik, 2.72m, null, null, "Selçuk 8/1-c v2")
        ])
        {
            SayisalKurallar = [new(SayisalOlcut.TamamlananAkts, null, 5m, null, "Dayanak v2: en az 5 AKTS")]
        };
        Assert.Equal(HttpStatusCode.OK, (await JsonPostAsync(koord, "/AkademikKosul/Kaydet", v3Girdi, Token(await koord.GetStringAsync("/Panel/AkademikKosullar")))).StatusCode);
        var baskanKuralGecmisi = WebUtility.HtmlDecode(await baskan.GetStringAsync("/IslemGecmisi"));
        Assert.Contains("Onaylı tamamlanan AKTS | Alt sınır", baskanKuralGecmisi);
        Assert.Contains("Dayanak v1: en az 20 AKTS", baskanKuralGecmisi);
        Assert.Contains("Dayanak v2: en az 5 AKTS", baskanKuralGecmisi);
        Assert.Contains("Selçuk 9/1-e v2", baskanKuralGecmisi);

        var yeniKontrolResp = await koord.PostAsync($"/SayisalKosul/Kontrol?programId={progA}&donemId={donem2Id}",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = Token(await koord.GetStringAsync("/Panel/AkademikKosullar")) }));
        Assert.Equal(HttpStatusCode.OK, yeniKontrolResp.StatusCode);

        var eskiKontrol = await koord.GetFromJsonAsync<SayisalKontrolCevabi>($"/SayisalKosul/Oku?programId={progA}&donemId={cekirdek.Donem1Id}");
        var guncelKontrol = await koord.GetFromJsonAsync<SayisalKontrolCevabi>($"/SayisalKosul/Oku?programId={progA}&donemId={donem2Id}");
        Assert.Equal(mevcutV2.SurumId, eskiKontrol!.Kontrol!.SurumId);
        Assert.Equal("Dayanak v1: en az 20 AKTS", eskiKontrol.Kontrol.Sonuclar[0].Dayanak);
        Assert.Equal("Uyari", eskiKontrol.Kontrol.Sonuclar[0].Durum);
        Assert.NotEqual(mevcutV2.SurumId, guncelKontrol!.Kontrol!.SurumId);
        Assert.Equal("Dayanak v2: en az 5 AKTS", guncelKontrol.Kontrol.Sonuclar[0].Dayanak);
        Assert.Equal("Aralikta", guncelKontrol.Kontrol.Sonuclar[0].Durum);

        // Öğrenci ve Bölüm Başkanı kural değiştiremez ve program kararı veremez.
        await AssertYetkisizAsync(ogrenciAYeni, await JsonPostAsync(ogrenciAYeni, "/AkademikKosul/Kaydet", v3Girdi, Token(await ogrenciAYeni.GetStringAsync("/Panel/Ogrenci"))));
        await AssertYetkisizAsync(baskan, await JsonPostAsync(baskan, "/AkademikKosul/Kaydet", v3Girdi, Token(await baskan.GetStringAsync("/Panel/AkademikKosullar"))));
        await AssertYetkisizAsync(ogrenciAYeni, await ogrenciAYeni.PostAsync("/ProgramKarar/Kaydet", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ProgramId"] = progA.ToString(), ["Karar"] = "1", ["Gerekce"] = "Yetkisiz",
            ["__RequestVerificationToken"] = Token(await ogrenciAYeni.GetStringAsync("/Panel/Ogrenci"))
        })));

        // 3 ayrı sentetik programda Mezuniyet, Sertifika ve Kayıt Kapatma kararları yalnız koordinatörce verilir; geçmiş korunur.
        Assert.Equal(HttpStatusCode.Redirect, (await koord.PostAsync("/OgrenciKayit/Ekle", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["OgrenciNo"] = "910000103", ["Ad"] = "Mert", ["Soyad"] = "Ak",
            ["KaynakAnaDal"] = "Elektrik-Elektronik Mühendisliği", ["Tur"] = "1",
            ["KabulAkademikYilBaslangici"] = "2026", ["KabulYariyili"] = "1",
            ["__RequestVerificationToken"] = Token(await koord.GetStringAsync("/OgrenciKayit/Ekle"))
        }))).StatusCode);

        Guid progC;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var userC = await db.Users.SingleAsync(u => u.OgrenciNo == "910000103");
            progC = (await db.OgrenciProgramlari.SingleAsync(p => p.OgrenciId == userC.Id)).Id;
        }

        async Task KararVer(Guid progId, ProgramKararTuru karar, string gerekce)
        {
            string surum;
            using (var scope = app.Services.CreateScope())
                surum = Convert.ToBase64String((await scope.ServiceProvider.GetRequiredService<AppDbContext>().OgrenciProgramlari.AsNoTracking().SingleAsync(p => p.Id == progId)).RowVersion);
            var token = Token(await koord.GetStringAsync("/Panel/OgrenciAyrintisi/" + progId));
            var r1 = await koord.PostAsync("/ProgramKarar/Kaydet", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["ProgramId"] = progId.ToString(), ["Karar"] = ((int)karar).ToString(CultureInfo.InvariantCulture),
                ["Gerekce"] = gerekce, ["Surum"] = surum, ["__RequestVerificationToken"] = token
            }));
            if (r1.StatusCode == HttpStatusCode.Conflict)
            {
                var r2 = await koord.PostAsync("/ProgramKarar/Kaydet", new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["ProgramId"] = progId.ToString(), ["Karar"] = ((int)karar).ToString(CultureInfo.InvariantCulture),
                    ["Gerekce"] = gerekce, ["Surum"] = surum, ["UyariSonrasiTekrar"] = "true", ["__RequestVerificationToken"] = token
                }));
                Assert.Equal(HttpStatusCode.OK, r2.StatusCode);
            }
            else Assert.Equal(HttpStatusCode.OK, r1.StatusCode);
        }

        await KararVer(progA, ProgramKararTuru.KayitKapatma, "İki kez GANO ihlali nedeniyle ilişik kesildi");
        await KararVer(progB, ProgramKararTuru.Sertifika, "Yan Dal sertifika kararı");
        await KararVer(progC, ProgramKararTuru.Mezuniyet, "ÇAP mezuniyet kararı");
        await DenetimiDogrula(progA, "ManuelProgramKarari", "Program kararı", "—", "Kayıt kapatma", "İki kez GANO ihlali nedeniyle ilişik kesildi");
        await DenetimiDogrula(progB, "ManuelProgramKarari", "Program kararı", "—", "Sertifika", "Yan Dal sertifika kararı");
        await DenetimiDogrula(progC, "ManuelProgramKarari", "Program kararı", "—", "Mezuniyet", "ÇAP mezuniyet kararı");

        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var pA = await db.OgrenciProgramlari.AsNoTracking().SingleAsync(x => x.Id == progA);
            var pB = await db.OgrenciProgramlari.AsNoTracking().SingleAsync(x => x.Id == progB);
            var pC = await db.OgrenciProgramlari.AsNoTracking().SingleAsync(x => x.Id == progC);
            Assert.False(pA.AktifMi); Assert.Equal(ProgramKararTuru.KayitKapatma, pA.SonKarar);
            Assert.False(pB.AktifMi); Assert.Equal(ProgramKararTuru.Sertifika, pB.SonKarar);
            Assert.False(pC.AktifMi); Assert.Equal(ProgramKararTuru.Mezuniyet, pC.SonKarar);
            Assert.True(await db.DersSecimleri.AnyAsync(x => x.ProgramId == progA));
        }
        Assert.Equal(HttpStatusCode.OK, (await baskan.GetAsync("/Panel/OgrenciAyrintisi/" + progA)).StatusCode);

        async Task DenetimiDogrula(Guid kayitId, string islem, string alan, string eski, string yeni, string gerekce)
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var denetim = await db.DegisiklikGecmisi.AsNoTracking()
                .SingleAsync(x => x.VarlikAnahtari == kayitId.ToString() && x.Islem == islem);
            Assert.NotNull(denetim.YapanKullaniciId);
            Assert.NotEqual(default, denetim.IslemAni);
            var fark = DenetimGorunumu.DegisiklikleriOku(denetim.OncekiDeger, denetim.YeniDeger, denetim.VarlikTuru);
            Assert.Contains(fark.Degisiklikler, x => x.Alan == alan && x.Onceki == eski && x.Sonraki == yeni);
            Assert.Equal(gerekce, fark.Gerekce);
            var ekran = WebUtility.HtmlDecode(await baskan.GetStringAsync("/IslemGecmisi"));
            Assert.Contains(denetim.IslemAni.ToString("O"), ekran);
            Assert.Contains(gerekce, ekran);
        }
    }

    private sealed record CekirdekVeri(Guid Donem1Id, Guid Ders1Id, Guid Ders2Id, string CapSablonSurum,
        Guid YanDalDers1Id, Guid YanDalDers2Id, string YanDalSablonSurum);

    private WebApplicationFactory<Program> FabrikaOlustur() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Development");
            b.UseSetting("Depolama:KokDizin", fixture.DepoYolu);
            b.UseSetting("EpostaGonderimi:Etkin", "false");
            b.ConfigureLogging(l => l.ClearProviders());
            b.ConfigureTestServices(s =>
            {
                s.RemoveAll<AppDbContext>();
                s.AddScoped(_ => new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(fixture.Baglanti).Options));
            });
        });

    private static async Task<CekirdekVeri> TemelVerileriHazirlaAsync(WebApplicationFactory<Program> app, string parola)
    {
        using var scope = app.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AppDbContext>();
        var roles = sp.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var users = sp.GetRequiredService<UserManager<UygulamaKullanicisi>>();
        foreach (var r in new[] { UygulamaRolleri.Ogrenci, UygulamaRolleri.Koordinator, UygulamaRolleri.BolumBaskani })
            Assert.True((await roles.CreateAsync(new(r) { Id = Guid.NewGuid() })).Succeeded);

        var koord = new UygulamaKullanicisi { Id = Guid.NewGuid(), UserName = "nihai.koord", Ad = "Kamil", Soyad = "Koord", Email = "koord@test.invalid", EmailConfirmed = true, AktifMi = true };
        Assert.True((await users.CreateAsync(koord, parola)).Succeeded);
        Assert.True((await users.AddToRoleAsync(koord, UygulamaRolleri.Koordinator)).Succeeded);

        var baskan = new UygulamaKullanicisi { Id = Guid.NewGuid(), UserName = "nihai.baskan", Ad = "Bülent", Soyad = "Başkan", Email = "baskan@test.invalid", EmailConfirmed = true, AktifMi = true };
        Assert.True((await users.CreateAsync(baskan, parola)).Succeeded);
        Assert.True((await users.AddToRoleAsync(baskan, UygulamaRolleri.BolumBaskani)).Succeeded);

        if (!await db.KaynakAnaDallar.AnyAsync(x => x.Tur == OgrenciProgramTuru.Cap && x.Ad == "Elektrik-Elektronik Mühendisliği"))
            db.KaynakAnaDallar.Add(new KaynakAnaDal { Id = Guid.NewGuid(), Tur = OgrenciProgramTuru.Cap, Ad = "Elektrik-Elektronik Mühendisliği", EtkinMi = true });
        if (!await db.KaynakAnaDallar.AnyAsync(x => x.Tur == OgrenciProgramTuru.YanDal && x.Ad == "Makine Mühendisliği"))
            db.KaynakAnaDallar.Add(new KaynakAnaDal { Id = Guid.NewGuid(), Tur = OgrenciProgramTuru.YanDal, Ad = "Makine Mühendisliği", EtkinMi = true });

        var donem1 = new Donem { Id = Guid.NewGuid(), AkademikYilBaslangici = 2026, Yariyil = AkademikYariyil.Guz, Ad = "2026–2027 Güz", Kod = "2026-1", IslemDonemiMi = true };
        db.Donemler.Add(donem1);
        db.DersKayitKapilari.Add(new DersKayitKapisi { DonemId = donem1.Id, AcikMi = true });

        var mufredat = new Mufredat { Id = Guid.NewGuid(), Ad = "2026 Müfredatı", BaslangicYili = 2026, EtkinMi = true, OlusturanKullaniciId = koord.Id, OlusturmaAni = DateTimeOffset.UtcNow };
        db.Mufredatlar.Add(mufredat);

        var capSablon = new DersSablonu
        {
            Id = Guid.NewGuid(), Tur = OgrenciProgramTuru.Cap, HedefBolum = "Bilgisayar Mühendisliği",
            KaynakAnaDal = "Elektrik-Elektronik Mühendisliği", Ad = "EEM ÇAP", MufredatId = mufredat.Id,
            MufredatNo = 1, MufredatAdi = "2026 Müfredatı", EtkinMi = true, OlusturanKullaniciId = koord.Id, OlusturulmaAni = DateTimeOffset.UtcNow
        };
        var ydSablon = new DersSablonu
        {
            Id = Guid.NewGuid(), Tur = OgrenciProgramTuru.YanDal, HedefBolum = "Bilgisayar Mühendisliği",
            KaynakAnaDal = null, Ad = "Yan Dal", MufredatId = mufredat.Id,
            MufredatNo = 1, MufredatAdi = "2026 Müfredatı", EtkinMi = true, OlusturanKullaniciId = koord.Id, OlusturulmaAni = DateTimeOffset.UtcNow
        };
        db.DersSablonlari.AddRange(capSablon, ydSablon);

        var d1 = new Ders { Id = Guid.NewGuid(), Tur = OgrenciProgramTuru.Cap, HedefBolum = "Bilgisayar Mühendisliği", KaynakAnaDal = "Elektrik-Elektronik Mühendisliği", Kod = "3301561", Ad = "Sinyal İşleme", Akts = 4m, EtkinMi = true };
        var d2 = new Ders { Id = Guid.NewGuid(), Tur = OgrenciProgramTuru.Cap, HedefBolum = "Bilgisayar Mühendisliği", KaynakAnaDal = "Elektrik-Elektronik Mühendisliği", Kod = "3301454", Ad = "Veri Tabanı Yönetim Sistemleri", Akts = 5m, EtkinMi = true };
        var yd1 = new Ders { Id = Guid.NewGuid(), Tur = OgrenciProgramTuru.YanDal, HedefBolum = "Bilgisayar Mühendisliği", KaynakAnaDal = null, Kod = "3301156", Ad = "Bilgisayar Mühendisliğine Giriş", Akts = 4m, EtkinMi = true };
        var yd2 = new Ders { Id = Guid.NewGuid(), Tur = OgrenciProgramTuru.YanDal, HedefBolum = "Bilgisayar Mühendisliği", KaynakAnaDal = null, Kod = "3301351", Ad = "Nesneye Yönelik Programlama", Akts = 4m, EtkinMi = true };
        db.Dersler.AddRange(d1, d2, yd1, yd2);

        db.SablonDersleri.AddRange(
            new SablonDersi { SablonId = capSablon.Id, DersId = d1.Id, Kod = d1.Kod, Ad = d1.Ad, Kredi = 3m, Akts = 4m, MufredatYariyili = 5, Tur = DersTuru.Teknik, EtkinMi = true },
            new SablonDersi { SablonId = capSablon.Id, DersId = d2.Id, Kod = d2.Kod, Ad = d2.Ad, Kredi = 3m, Akts = 5m, MufredatYariyili = 4, Tur = DersTuru.Zorunlu, EtkinMi = true },
            new SablonDersi { SablonId = ydSablon.Id, DersId = yd1.Id, Kod = yd1.Kod, Ad = yd1.Ad, Kredi = 3m, Akts = 4m, MufredatYariyili = 1, Tur = DersTuru.Zorunlu, EtkinMi = true },
            new SablonDersi { SablonId = ydSablon.Id, DersId = yd2.Id, Kod = yd2.Kod, Ad = yd2.Ad, Kredi = 3m, Akts = 4m, MufredatYariyili = 3, Tur = DersTuru.Zorunlu, EtkinMi = true });

        var now = DateTimeOffset.UtcNow;
        var surum = new AkademikKosulSurumu { Id = Guid.NewGuid(), ProgramTuru = OgrenciProgramTuru.Cap, SurumNo = 1, OlusturanKullaniciId = koord.Id, OlusturulmaAni = now, SayisalKurallarJson = "[]" };
        db.AkademikKosulSurumleri.Add(surum);
        await db.SaveChangesAsync();

        var kume = new KosulKumesi { Id = Guid.NewGuid(), AkademikKosulSurumuId = surum.Id, ProgramTuru = OgrenciProgramTuru.Cap, Kapsam = GanoKapsami.AnaDal, OlusturanKullaniciId = koord.Id, OlusturulmaAni = now, YururlukBaslangici = new DateOnly(2026, 9, 1) };
        db.KosulKumeleri.Add(kume);
        var kural1Id = Guid.NewGuid();
        var kural2Id = Guid.NewGuid();
        db.KosulDegerleri.AddRange(
            new KosulDegeri { Id = Guid.NewGuid(), KosulKumesiId = kume.Id, KuralKimligi = kural1Id, KuralKodu = kural1Id.ToString("N"), Amac = GanoKontrolAmaci.Devam, KontrolTuru = GanoKontrolTuru.DusmeHakki, SiraNo = 1, Aciklama = "Başlangıç", NormalEsik = 2.72m, AltEsik = 2.50m, IzinSayisi = 1, IzinTuru = KosulIzinTuru.DusukDonemSayisi, DegerlendirmeTuru = KosulDegerlendirmeTuru.Otomatik },
            new KosulDegeri { Id = Guid.NewGuid(), KosulKumesiId = kume.Id, KuralKimligi = kural2Id, KuralKodu = kural2Id.ToString("N"), Amac = GanoKontrolAmaci.Tamamlama, KontrolTuru = GanoKontrolTuru.TekEsik, SiraNo = 2, Aciklama = "Başlangıç", NormalEsik = 2.72m, DegerlendirmeTuru = KosulDegerlendirmeTuru.Otomatik });
        await db.SaveChangesAsync();
        surum.TamamlandiMi = true;
        await db.SaveChangesAsync();

        return new(donem1.Id, d1.Id, d2.Id, Convert.ToBase64String(capSablon.RowVersion),
            yd1.Id, yd2.Id, Convert.ToBase64String(ydSablon.RowVersion));
    }

    private static async Task<HttpClient> OturumAcAsync(WebApplicationFactory<Program> app, string ad, string parola)
    {
        var c = app.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var token = Token(await c.GetStringAsync("/Hesap/Giris"));
        var yanit = await c.PostAsync("/Hesap/Giris", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["KullaniciAdi"] = ad, ["Parola"] = parola, ["__RequestVerificationToken"] = token
        }));
        Assert.Equal(HttpStatusCode.Redirect, yanit.StatusCode);
        return c;
    }

    private static Task<HttpResponseMessage> JsonPostAsync(HttpClient c, string url, object body, string csrf)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        req.Headers.Add("RequestVerificationToken", csrf);
        return c.SendAsync(req);
    }

    private static string Token(string html) =>
        Regex.Match(html, "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

    private static async Task AssertYetkisizAsync(HttpClient client, HttpResponseMessage response)
    {
        if (response.StatusCode == HttpStatusCode.Forbidden) return;
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var loc = response.Headers.Location?.OriginalString ?? "";
        Assert.Contains("/Hesap/Yetkisiz", loc, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(loc)).StatusCode);
    }
}
