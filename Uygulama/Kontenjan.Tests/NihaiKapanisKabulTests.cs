using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using CapYandal.Tarama;
using CapYandal.Web.Data;
using CapYandal.Web.Data.Entities;
using CapYandal.Web.Models;
using CapYandal.Web.Security;
using CapYandal.Web.Services.Belgeler;
using CapYandal.Web.Services.DersKaydi;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CapYandal.Tests;

[CollectionDefinition("Nihai kapanış yalıtılmış SQL", DisableParallelization = true)]
public sealed class NihaiKapanisSqlKoleksiyonu : ICollectionFixture<NihaiKapanisSqlFixture> { }

public sealed class NihaiKapanisSqlFixture : IAsyncLifetime
{
    private readonly string dbName = "CapYandal_Kapanis_" + Guid.NewGuid().ToString("N");
    private bool created;
    public string Baglanti { get; private set; } = "";
    public string DepoYolu { get; } = Path.Combine(Path.GetTempPath(), "CapYandal_Kapanis_Depo_" + Guid.NewGuid().ToString("N"));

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

[Collection("Nihai kapanış yalıtılmış SQL")]
public sealed class NihaiKapanisKabulTests(NihaiKapanisSqlFixture fixture)
{
    [YalitilmisSqlFact]
    public async Task EvrakVeSohbetEkiTaranmadanIndirilmezSonucAnahtarVeOzeteBaglidir()
    {
        var anahtar = RandomNumberGenerator.GetBytes(32);
        var anahtarOzeti = Convert.ToHexString(SHA256.HashData(anahtar));
        await using var temel = FabrikaOlustur();
        await using var uygulama = temel.WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:CapYandal", fixture.Baglanti);
            b.UseSetting("BelgeTaramasi:IsciAnahtariSha256", anahtarOzeti);
        });
        const string parola = "Kabul#2026!Qx";
        var veri = await TemelVerileriHazirlaAsync(uygulama, parola);
        using var ogrenci = await OturumAcAsync(uygulama, "920000101", parola);
        using var baskan = await OturumAcAsync(uygulama, "kapanis.baskan", parola);
        using var isci = uygulama.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        isci.DefaultRequestHeaders.Add("X-Tarama-Anahtari", Convert.ToHexString(anahtar));

        var dosya = SonKopyaBelgeTests.GecerliOrnekPdf();
        var gercekTaramaPortu = Environment.GetEnvironmentVariable("CAPYANDAL_CLAM_KONTROL_PORT");
        var isaretliDosya = gercekTaramaPortu is null ? dosya :
            SonKopyaBelgeTests.GecerliOrnekPdf("CAPYANDAL_SENTETIK_TARAMA_KABUL_20261201");
        var evrak = await EvrakYukleVeIdOkuAsync(uygulama, ogrenci, veri.ProgAId, veri.Donem2Id,
            veri.Donem2Yil, veri.Donem2Yariyil, 5);
        var mesaj = Guid.NewGuid();
        using var chatForm = new MultipartFormDataContent
        {
            { new StringContent(mesaj.ToString()), "IstekId" },
            { new StringContent(veri.UserAId.ToString()), "OgrenciId" },
            { new StringContent("Tarama kuyruğu kabul provası"), "Metin" },
            { new StringContent(Token(await ogrenci.GetStringAsync("/Panel/Sohbet"))), "__RequestVerificationToken" },
            { new ByteArrayContent(isaretliDosya), "Ek", "sentetik-sohbet.pdf" }
        };
        Assert.Equal(HttpStatusCode.Redirect, (await ogrenci.PostAsync("/Sohbet/Gonder", chatForm)).StatusCode);
        using var scope = uygulama.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var belge = await db.Belgeler.AsNoTracking().SingleAsync(x => x.Id == evrak);
        var ek = await db.SohbetMesajEkleri.AsNoTracking().SingleAsync(x => x.SohbetMesajiId == mesaj);
        var evrakIndir = $"/kisisel-belgeler/{belge.Id:D}/indir";
        var ekIndir = $"/Sohbet/Ek/{ek.Id:D}";
        Assert.Equal(HttpStatusCode.NotFound, (await ogrenci.GetAsync(evrakIndir)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await baskan.GetAsync(evrakIndir)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ogrenci.GetAsync(ekIndir)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ogrenci.GetAsync("/api/ic-tarama/bekleyen")).StatusCode);
        Assert.Contains("Güvenlik taraması bekleniyor", System.Net.WebUtility.HtmlDecode(await ogrenci.GetStringAsync("/Panel/Sohbet")));

        var indirilenEvrak = await isci.GetByteArrayAsync($"/api/ic-tarama/dosya/{belge.DepolamaAnahtari}");
        var indirilenEk = await isci.GetByteArrayAsync($"/api/ic-tarama/dosya/{ek.DepolamaAnahtari}");
        Assert.Equal(dosya, indirilenEvrak);
        Assert.Equal(isaretliDosya, indirilenEk);
        const string sonucYolu = "/api/ic-tarama/sonuc";
        using var yanlisOzet = await isci.PostAsJsonAsync(sonucYolu, new
        { Anahtar = belge.DepolamaAnahtari, Sha256 = new string('0', 64), TemizMi = true });
        Assert.Equal(HttpStatusCode.Conflict, yanlisOzet.StatusCode);
        if (gercekTaramaPortu is not null)
        {
            var tarayici = new YerelClamAvTaramasi(int.Parse(gercekTaramaPortu), NullLogger<YerelClamAvTaramasi>.Instance);
            using var gunluk = new StringWriter(CultureInfo.InvariantCulture);
            using var taramaIscisi = new TaramaIscisi(isci, tarayici, gunluk);
            await taramaIscisi.KuyruguIsleAsync(CancellationToken.None);
            Assert.Empty(gunluk.ToString());
        }
        else
        {
            Assert.Equal(HttpStatusCode.NoContent, (await isci.PostAsJsonAsync(sonucYolu, new
            { Anahtar = belge.DepolamaAnahtari, belge.Sha256, TemizMi = true })).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await isci.PostAsJsonAsync(sonucYolu, new
            { Anahtar = ek.DepolamaAnahtari, ek.Sha256, TemizMi = false })).StatusCode);
        }
        Assert.Equal(dosya, await ogrenci.GetByteArrayAsync(evrakIndir));
        Assert.Equal(HttpStatusCode.NotFound, (await ogrenci.GetAsync(ekIndir)).StatusCode);
        Assert.False(File.Exists(Path.Combine(fixture.DepoYolu, "GenelBelgeler", "Karantina", ek.DepolamaAnahtari)));
        Assert.Equal(BelgeTaramaDurumu.Reddedildi, await db.BelgeTaramaKayitlari
            .Where(t => t.Anahtar == ek.DepolamaAnahtari).Select(t => t.Durum).SingleAsync());
    }

    [YalitilmisSqlFact]
    public async Task EkranYamasi_RolVeBosDurumVeTekBaslikKurallariniDogrular()
    {
        Assert.NotEmpty(fixture.Baglanti);
        await using var app = FabrikaOlustur();
        const string parola = "Kabul#2026!Qx";
        var veri = await TemelVerileriHazirlaAsync(app, parola);

        using var koord = await OturumAcAsync(app, "kapanis.koord", parola);
        using var baskan = await OturumAcAsync(app, "kapanis.baskan", parola);
        using var ogrenciA = await OturumAcAsync(app, "920000101", parola);
        using var anonim = app.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

        // 1. Bölüm Başkanı Not Takibi ayrıntısından listeye geri döner; öğrenci görmez.
        var baskanNotHtml = WebUtility.HtmlDecode(await baskan.GetStringAsync("/Panel/DersGecmisi?programId=" + veri.ProgAId));
        Assert.Contains("Öğrenci listesine geri dön", baskanNotHtml);
        Assert.Contains("/Panel/DersNotTakibi", baskanNotHtml);
        var ogrenciNotHtml = WebUtility.HtmlDecode(await ogrenciA.GetStringAsync("/Panel/DersGecmisi"));
        Assert.DoesNotContain("Öğrenci listesine geri dön", ogrenciNotHtml);
        Assert.DoesNotContain("/Panel/DersNotTakibi", ogrenciNotHtml);
        Assert.Contains("<caption class=\"visually-hidden\">Tamamlanan ve kalan ders toplamları</caption>", ogrenciNotHtml);
        Assert.DoesNotContain("Onaylı kişisel ders listelerinin toplamı", ogrenciNotHtml);
        Assert.True(ogrenciNotHtml.IndexOf("course-history-totals", StringComparison.Ordinal) <
            ogrenciNotHtml.IndexOf("course-grade-history", StringComparison.Ordinal));

        // 2. Aktif program varken kontenjan bağlantısı .panel-content içindedir ve yalnız koordinatöre gösterilir.
        var koordOnayHtml = WebUtility.HtmlDecode(await koord.GetStringAsync("/Panel/OnayTakip"));
        Assert.Contains("course-quota-link", koordOnayHtml);
        Assert.True(koordOnayHtml.IndexOf("<section class=\"panel-content", StringComparison.Ordinal) <
                    koordOnayHtml.IndexOf("course-quota-link", StringComparison.Ordinal));
        var baskanOnayHtml = WebUtility.HtmlDecode(await baskan.GetStringAsync("/Panel/OnayTakip"));
        Assert.DoesNotContain("SecmeliKontenjan", baskanOnayHtml);
        Assert.DoesNotContain("course-quota-link", baskanOnayHtml);

        // 3. Kimlikli ve anonim görünümlerde DOM'da tam 1 adet <h1> ve geçerli aria-labelledby bulunur.
        TekBaslikDogrula(baskanNotHtml, "panel-sayfa-basligi");
        TekBaslikDogrula(ogrenciNotHtml, "panel-sayfa-basligi");
        TekBaslikDogrula(koordOnayHtml, "panel-sayfa-basligi");
        TekBaslikDogrula(baskanOnayHtml, "panel-sayfa-basligi");
        foreach (var adres in new[] { "/Panel/Ogrenci", "/Panel/Sohbet", "/Panel/Dokumanlar" })
            TekBaslikDogrula(await ogrenciA.GetStringAsync(adres), "panel-sayfa-basligi");
        foreach (var adres in new[] { "/Panel/Ogrenciler", "/Panel/OgrenciAyrintisi/" + veri.ProgAId, "/IslemGecmisi" })
            TekBaslikDogrula(await baskan.GetStringAsync(adres), "panel-sayfa-basligi");
        foreach (var adres in new[] { "/Panel/AkademikKosullar", "/SecmeliKontenjan", "/PersonelHesap" })
            TekBaslikDogrula(await koord.GetStringAsync(adres), "panel-sayfa-basligi");

        var ogrenciYetkisizResp = await ogrenciA.GetAsync("/Hesap/Yetkisiz");
        Assert.Equal(HttpStatusCode.Forbidden, ogrenciYetkisizResp.StatusCode);
        var ogrenciYetkisiz = WebUtility.HtmlDecode(await ogrenciYetkisizResp.Content.ReadAsStringAsync());
        TekBaslikDogrula(ogrenciYetkisiz, "panel-sayfa-basligi");
        var anonYetkisiz = WebUtility.HtmlDecode(await (await anonim.GetAsync("/Hesap/Yetkisiz")).Content.ReadAsStringAsync());
        TekBaslikDogrula(anonYetkisiz, "yetki-basligi");

        var koordHata = WebUtility.HtmlDecode(await koord.GetStringAsync("/Home/Error"));
        TekBaslikDogrula(koordHata, "panel-sayfa-basligi");
        var anonHata = WebUtility.HtmlDecode(await anonim.GetStringAsync("/Home/Error"));
        TekBaslikDogrula(anonHata, "hata-basligi");

        var ogrenciParola = WebUtility.HtmlDecode(await ogrenciA.GetStringAsync("/Hesap/ParolaDegistir"));
        TekBaslikDogrula(ogrenciParola, "panel-sayfa-basligi");

        // Kurulum/parola değişikliği bekleyen personel hesabında da tek <h1> ve aria-labelledby bulunur.
        using (var scope = app.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<UygulamaKullanicisi>>();
            var bekleyen = new UygulamaKullanicisi
            {
                Id = Guid.NewGuid(), UserName = "bekleyen.personel", Ad = "Bekleyen", Soyad = "Kurul",
                Email = "bekleyen.personel@test.invalid", EmailConfirmed = true, AktifMi = true,
                ParolaDegisikligiZorunlu = true, GeciciParolaBitisAni = DateTimeOffset.UtcNow.AddHours(2)
            };
            Assert.True((await users.CreateAsync(bekleyen, parola)).Succeeded);
            Assert.True((await users.AddToRoleAsync(bekleyen, UygulamaRolleri.Koordinator)).Succeeded);
        }
        using var bekleyenClient = await OturumAcAsync(app, "bekleyen.personel", parola);
        var bekleyenParolaHtml = WebUtility.HtmlDecode(await bekleyenClient.GetStringAsync("/Hesap/ParolaDegistir"));
        TekBaslikDogrula(bekleyenParolaHtml, "panel-sayfa-basligi");

        // 4. Tüm programlar pasif yapıldığında Onay Takip boş durum gösterir; arama ve tablo basılmaz.
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            foreach (var prog in await db.OgrenciProgramlari.ToListAsync()) prog.AktifMi = false;
            await db.SaveChangesAsync();
        }
        try
        {
            var pasifOnayHtml = WebUtility.HtmlDecode(await koord.GetStringAsync("/Panel/OnayTakip"));
            Assert.Contains("ders listesi bulunmuyor.", pasifOnayHtml);
            Assert.DoesNotContain("approval-student-search", pasifOnayHtml);
            Assert.DoesNotContain("approval-roster", pasifOnayHtml);
            Assert.Contains("course-quota-link", pasifOnayHtml);
        }
        finally
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            foreach (var prog in await db.OgrenciProgramlari.ToListAsync()) prog.AktifMi = true;
            await db.SaveChangesAsync();
        }
    }

    [YalitilmisSqlFact]
    public async Task GercekHat_413_404_429_TarayiciJsonVeAjaxSozlesmeleriniKorur()
    {
        Assert.NotEmpty(fixture.Baglanti);
        await using var app = FabrikaOlustur();
        const string parola = "Kabul#2026!Qx";
        var veri = await TemelVerileriHazirlaAsync(app, parola);

        using var ogrenciA = await OturumAcAsync(app, "920000101", parola);
        using var ogrenciB = await OturumAcAsync(app, "920000102", parola);

        // /DersTalebi/Gonder [RequestSizeLimit(8192)] sınırına sahip sıradan form ucu: ~9 KB sentetik form POST'u.
        var sohbetHtml = await ogrenciA.GetStringAsync("/Panel/Sohbet");
        var csrf = Token(sohbetHtml);
        var buyukForm = new Dictionary<string, string>
        {
            ["IstekId"] = Guid.NewGuid().ToString(),
            ["DersKodu"] = "3301999",
            ["DersAdi"] = new string('A', 9200),
            ["Aciklama"] = "Sentetik 413 boyutu",
            ["__RequestVerificationToken"] = csrf
        };

        // Tarayıcı navigasyonu -> 413 Türkçe HTML
        using (var req = new HttpRequestMessage(HttpMethod.Post, "/DersTalebi/Gonder") { Content = new FormUrlEncodedContent(buyukForm) })
        {
            req.Headers.Accept.ParseAdd("text/html");
            req.Headers.Add("Sec-Fetch-Mode", "navigate");
            using var resp = await ogrenciA.SendAsync(req);
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, resp.StatusCode);
            Assert.Equal("text/html", resp.Content.Headers.ContentType?.MediaType);
            Assert.True(resp.Headers.CacheControl?.NoStore);
            Assert.Equal("nosniff", Assert.Single(resp.Headers.GetValues("X-Content-Type-Options")));
            var body = WebUtility.HtmlDecode(await resp.Content.ReadAsStringAsync());
            Assert.Contains("Gönderim çok büyük", body);
        }

        // JSON istemcisi -> 413 kısa Türkçe JSON { hata }
        using (var req = new HttpRequestMessage(HttpMethod.Post, "/DersTalebi/Gonder") { Content = new FormUrlEncodedContent(buyukForm) })
        {
            req.Headers.Accept.ParseAdd("application/json");
            using var resp = await ogrenciA.SendAsync(req);
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, resp.StatusCode);
            Assert.Equal("application/json", resp.Content.Headers.ContentType?.MediaType);
            Assert.Equal("nosniff", Assert.Single(resp.Headers.GetValues("X-Content-Type-Options")));
            var raw = await resp.Content.ReadAsStringAsync();
            Assert.DoesNotContain("<html", raw, StringComparison.OrdinalIgnoreCase);
            using var doc = JsonDocument.Parse(raw);
            Assert.Contains("sınırı aşıyor", doc.RootElement.GetProperty("hata").GetString());
        }

        // AJAX istemcisi (X-Requested-With) -> 413 kısa Türkçe düz metin (mevcut .text() sözleşmesi)
        using (var req = new HttpRequestMessage(HttpMethod.Post, "/DersTalebi/Gonder") { Content = new FormUrlEncodedContent(buyukForm) })
        {
            req.Headers.Accept.ParseAdd("text/html");
            req.Headers.Add("X-Requested-With", "XMLHttpRequest");
            using var resp = await ogrenciA.SendAsync(req);
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, resp.StatusCode);
            Assert.Equal("text/plain", resp.Content.Headers.ContentType?.MediaType);
            Assert.Equal("nosniff", Assert.Single(resp.Headers.GetValues("X-Content-Type-Options")));
            var raw = await resp.Content.ReadAsStringAsync();
            Assert.DoesNotContain("<html", raw, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("sınırı aşıyor", raw);
        }

        // 404 sahiplik koruması: B öğrencisi A öğrencisinin belgesine 404 alır (tarayıcı isteğinde Türkçe 404).
        Guid belgeId;
        using (var koord = await OturumAcAsync(app, "kapanis.koord", parola))
        {
            belgeId = await EvrakYukleVeIdOkuAsync(app, koord, veri.ProgAId, veri.Donem2Id, veri.Donem2Yil, veri.Donem2Yariyil, 1);
        }
        using (var req = new HttpRequestMessage(HttpMethod.Get, $"/kisisel-belgeler/{belgeId}/indir"))
        {
            req.Headers.Accept.ParseAdd("text/html");
            using var bResp = await ogrenciB.SendAsync(req);
            Assert.Equal(HttpStatusCode.NotFound, bResp.StatusCode);
            Assert.Contains("Sayfa bulunamadı", WebUtility.HtmlDecode(await bResp.Content.ReadAsStringAsync()));
        }

        // 429 hız sınırı: aynı istemciden hızlı isteklerde Retry-After: 60 ve yazılmış gövde / HTML ayrımı korunur.
        using var rateClient = app.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var loginPage = await rateClient.GetStringAsync("/Hesap/Giris");
        var loginToken = Token(loginPage);
        HttpResponseMessage? hit429Ajax = null;
        for (var i = 0; i < 15; i++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "/Hesap/Giris")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["KullaniciAdi"] = "olmayan.test",
                    ["Parola"] = "YanlisParola1!",
                    ["__RequestVerificationToken"] = loginToken
                })
            };
            req.Headers.Accept.ParseAdd("text/html");
            req.Headers.Add("X-Requested-With", "XMLHttpRequest");
            var r = await rateClient.SendAsync(req);
            if (r.StatusCode == HttpStatusCode.TooManyRequests)
            {
                hit429Ajax = r;
                break;
            }
            r.Dispose();
        }
        Assert.NotNull(hit429Ajax);
        using (hit429Ajax!)
        {
            Assert.Equal(TimeSpan.FromSeconds(60), hit429Ajax.Headers.RetryAfter?.Delta);
            Assert.Contains("Çok fazla giriş denemesi", await hit429Ajax.Content.ReadAsStringAsync());
        }

        using var browser429Req = new HttpRequestMessage(HttpMethod.Post, "/Hesap/Giris")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["KullaniciAdi"] = "olmayan.test",
                ["Parola"] = "YanlisParola1!",
                ["__RequestVerificationToken"] = loginToken
            })
        };
        browser429Req.Headers.Accept.ParseAdd("text/html");
        browser429Req.Headers.Add("Sec-Fetch-Mode", "navigate");
        using var browser429Resp = await rateClient.SendAsync(browser429Req);
        Assert.Equal(HttpStatusCode.TooManyRequests, browser429Resp.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(60), browser429Resp.Headers.RetryAfter?.Delta);
        Assert.Equal("text/html", browser429Resp.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Çok fazla istek", WebUtility.HtmlDecode(await browser429Resp.Content.ReadAsStringAsync()));
    }

    [YalitilmisSqlFact]
    public async Task KritikYazmaUclari_RolDenetimVeBelgeSahipligiKanitlariniSaglar()
    {
        Assert.NotEmpty(fixture.Baglanti);
        await using var app = FabrikaOlustur();
        const string parola = "Kabul#2026!Qx";
        var veri = await TemelVerileriHazirlaAsync(app, parola);

        using var koord = await OturumAcAsync(app, "kapanis.koord", parola);
        using var baskan = await OturumAcAsync(app, "kapanis.baskan", parola);
        using var ogrenciA = await OturumAcAsync(app, "920000101", parola);
        using var ogrenciB = await OturumAcAsync(app, "920000102", parola);

        // --- A. GEÇMİŞ DERS AKTARIMI (GecmisDersAktarimController) ---
        var koordNotToken = Token(await koord.GetStringAsync("/Panel/DersGecmisi?programId=" + veri.ProgAId));
        var baskanToken = Token(await baskan.GetStringAsync("/Panel/AkademikKosullar"));
        var ogrenciToken = Token(await ogrenciA.GetStringAsync("/Panel/Ogrenci"));

        // Bölüm Başkanı ve Öğrenci reddedilir; DB değişmez.
        Assert.Equal(HttpStatusCode.Redirect, (await baskan.PostAsync("/GecmisDersAktarim/Hazirla",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["programId"] = veri.ProgAId.ToString(), ["__RequestVerificationToken"] = baskanToken }))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await ogrenciA.PostAsync("/GecmisDersAktarim/Hazirla",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["programId"] = veri.ProgAId.ToString(), ["__RequestVerificationToken"] = ogrenciToken }))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await baskan.GetAsync("/GecmisDersAktarim/Secenekler?programId=" + veri.ProgAId)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await ogrenciA.GetAsync("/GecmisDersAktarim/Secenekler?programId=" + veri.ProgAId)).StatusCode);

        // Koordinatör dönem hazırlar ve seçenekleri alır.
        Assert.Equal(HttpStatusCode.OK, (await koord.PostAsync("/GecmisDersAktarim/Hazirla",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["programId"] = veri.ProgAId.ToString(), ["__RequestVerificationToken"] = koordNotToken }))).StatusCode);
        var secenekler = await koord.GetFromJsonAsync<GecmisAktarimSecenekleri>("/GecmisDersAktarim/Secenekler?programId=" + veri.ProgAId);
        Assert.NotNull(secenekler);
        var gecmisDonem = secenekler!.Donemler.Single(x => x.Id == veri.Donem1Id);

        // Hatalı satır içeren çoklu aktarım tümüyle geri alınır (kısmi satır yazılmaz).
        var hataliAktarim = await koord.PostAsync("/GecmisDersAktarim/Kaydet", new FormUrlEncodedContent(new KeyValuePair<string, string>[]
        {
            new("ProgramId", veri.ProgAId.ToString()),
            new("DonemId", gecmisDonem.Id.ToString()),
            new("ProgramSurum", secenekler.ProgramSurum),
            new("DonemSurum", gecmisDonem.Surum),
            new("SablonSurum", secenekler.SablonSurum),
            new("Gerekce", "Hatalı test aktarımı"),
            new("Satirlar[0].DersId", veri.Ders1Id.ToString()),
            new("Satirlar[0].SayisalNot", "90"),
            new("Satirlar[0].Not", "AA"),
            new("Satirlar[0].Durum", ((int)DersDenemeDurumu.Gecti).ToString(CultureInfo.InvariantCulture)),
            new("Satirlar[0].GecilenDonemId", gecmisDonem.Id.ToString()),
            new("Satirlar[1].DersId", veri.Ders2Id.ToString()),
            new("Satirlar[1].Not", "M"),
            new("Satirlar[1].Durum", ((int)DersDenemeDurumu.Alindi).ToString(CultureInfo.InvariantCulture)), // M ile Alındı tutarsız -> ret
            new("__RequestVerificationToken", koordNotToken)
        }));
        Assert.Equal(HttpStatusCode.BadRequest, hataliAktarim.StatusCode);
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.False(await db.DersSecimleri.AnyAsync(x => x.ProgramId == veri.ProgAId));
            Assert.False(await db.DersDenemeleri.AnyAsync(x => x.ProgramId == veri.ProgAId));
        }

        // Geçerli çoklu aktarım (Geçti + Kaldı + Muaf) tek işlemde kaydedilir ve İşlem Geçmişi'nde görünür.
        var gecerliAktarim = await koord.PostAsync("/GecmisDersAktarim/Kaydet", new FormUrlEncodedContent(new KeyValuePair<string, string>[]
        {
            new("ProgramId", veri.ProgAId.ToString()),
            new("DonemId", gecmisDonem.Id.ToString()),
            new("ProgramSurum", secenekler.ProgramSurum),
            new("DonemSurum", gecmisDonem.Surum),
            new("SablonSurum", secenekler.SablonSurum),
            new("Gerekce", "Resmî geçmiş transkript aktarımı"),
            new("Satirlar[0].DersId", veri.Ders1Id.ToString()),
            new("Satirlar[0].SayisalNot", "92"),
            new("Satirlar[0].Not", "AA"),
            new("Satirlar[0].Durum", ((int)DersDenemeDurumu.Gecti).ToString(CultureInfo.InvariantCulture)),
            new("Satirlar[0].GecilenDonemId", gecmisDonem.Id.ToString()),
            new("Satirlar[1].DersId", veri.Ders2Id.ToString()),
            new("Satirlar[1].SayisalNot", "30"),
            new("Satirlar[1].Not", "FF"),
            new("Satirlar[1].Durum", ((int)DersDenemeDurumu.Kaldi).ToString(CultureInfo.InvariantCulture)),
            new("Satirlar[2].DersId", veri.Ders3Id.ToString()),
            new("Satirlar[2].Not", "M"),
            new("Satirlar[2].Durum", ((int)DersDenemeDurumu.Muaf).ToString(CultureInfo.InvariantCulture)),
            new("__RequestVerificationToken", koordNotToken)
        }));
        Assert.Equal(HttpStatusCode.OK, gecerliAktarim.StatusCode);

        // --- B. DERS TALEBİ (DersTalebiController) ---
        var sohbetA = await ogrenciA.GetStringAsync("/Panel/Sohbet");
        Assert.Equal(HttpStatusCode.Redirect, (await koord.PostAsync("/DersTalebi/Gonder", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["IstekId"] = Guid.NewGuid().ToString(), ["DersKodu"] = "3301999", ["DersAdi"] = "Yetkisiz",
            ["__RequestVerificationToken"] = koordNotToken
        }))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await baskan.PostAsync("/DersTalebi/Gonder", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["IstekId"] = Guid.NewGuid().ToString(), ["DersKodu"] = "3301999", ["DersAdi"] = "Yetkisiz",
            ["__RequestVerificationToken"] = baskanToken
        }))).StatusCode);

        var talepId = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.OK, (await ogrenciA.PostAsync("/DersTalebi/Gonder", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["IstekId"] = talepId.ToString(),
            ["DersKodu"] = "3301777",
            ["DersAdi"] = "Dağıtık Sistemler",
            ["Aciklama"] = "Katalogda bulunamadı",
            ["__RequestVerificationToken"] = Token(sohbetA)
        }))).StatusCode);
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var msg = await db.SohbetMesajlari.AsNoTracking().SingleAsync(x => x.Id == talepId);
            Assert.Contains("3301777", msg.Metin);
        }

        // --- C. PERSONEL HESABI (PersonelHesapController) ---
        Assert.Equal(HttpStatusCode.Redirect, (await baskan.GetAsync("/PersonelHesap")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await ogrenciA.GetAsync("/PersonelHesap")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await baskan.PostAsync("/PersonelHesap/Hazirla", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Ad"] = "Deneme", ["Soyad"] = "Başkan", ["KullaniciAdi"] = "yetkisiz.p",
            ["KurumsalEposta"] = "yetkisiz@selcuk.edu.tr", ["Rol"] = UygulamaRolleri.Koordinator,
            ["__RequestVerificationToken"] = baskanToken
        }))).StatusCode);

        var personelSayfa = await koord.GetStringAsync("/PersonelHesap");
        var personelRes = await koord.PostAsync("/PersonelHesap/Hazirla", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Ad"] = "Ayşe", ["Soyad"] = "Kaya", ["KullaniciAdi"] = "ayse.kaya",
            ["KurumsalEposta"] = "ayse.kaya@selcuk.edu.tr", ["Rol"] = UygulamaRolleri.BolumBaskani,
            ["__RequestVerificationToken"] = Token(personelSayfa)
        }));
        Assert.Equal(HttpStatusCode.OK, personelRes.StatusCode);

        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var um = scope.ServiceProvider.GetRequiredService<UserManager<UygulamaKullanicisi>>();
            var hazir = await db.Users.SingleAsync(x => x.UserName == "ayse.kaya");
            Assert.False(hazir.AktifMi);
            Assert.Empty(await um.GetRolesAsync(hazir));
        }

        // --- D. TEMSİLİ BELGE TÜRLERİ, RET SONRASI DURUM KORUNUMU VE SOHBET EKİ SAHİPLİĞİ ---
        // Tüm temsili belge türleri yüklenebilir; Bölüm Başkanı yükleme/karar/sohbet gönderimi yapamaz.
        var baskanEvrakToken = Token(await baskan.GetStringAsync($"/Panel/Evrak?programId={veri.ProgAId}&yil={veri.Donem2Yil}&yariyil={veri.Donem2Yariyil}"));
        using (var baskanUpload = new MultipartFormDataContent
        {
            { new StringContent(veri.ProgAId.ToString()), "programId" },
            { new StringContent(veri.Donem2Id.ToString()), "donemId" },
            { new StringContent("1"), "tur" },
            { new StringContent(baskanEvrakToken), "__RequestVerificationToken" },
            { new ByteArrayContent(SonKopyaBelgeTests.GecerliOrnekPdf()), "file", "baskan-yetkisiz.pdf" }
        })
        {
            Assert.Equal(HttpStatusCode.Redirect, (await baskan.PostAsync("/Evrak/Yukle", baskanUpload)).StatusCode);
        }

        var formBelgeId = await EvrakYukleVeIdOkuAsync(app, ogrenciA, veri.ProgAId, veri.Donem2Id, veri.Donem2Yil, veri.Donem2Yariyil, 1); // İmzalı form
        var trBelgeId = await EvrakYukleVeIdOkuAsync(app, ogrenciA, veri.ProgAId, veri.Donem2Id, veri.Donem2Yil, veri.Donem2Yariyil, 2);   // ÇAP/YDP transkript
        var anaTrBelgeId = await EvrakYukleVeIdOkuAsync(app, ogrenciA, veri.ProgAId, veri.Donem2Id, veri.Donem2Yil, veri.Donem2Yariyil, 3); // Ana dal transkript
        var ykBelgeId = await EvrakYukleVeIdOkuAsync(app, koord, veri.ProgAId, veri.Donem2Id, veri.Donem2Yil, veri.Donem2Yariyil, 4);    // Yönetim kurulu yazısı
        var digerBelgeId = await EvrakYukleVeIdOkuAsync(app, ogrenciA, veri.ProgAId, veri.Donem2Id, veri.Donem2Yil, veri.Donem2Yariyil, 5); // Diğer

        // Gerekçesiz ret 400 -> durum OnayBekliyor kalır; gerekçeli ret -> Reddedildi olur ve kaybolmaz.
        string ykSurum;
        using (var scope = app.Services.CreateScope())
            ykSurum = Convert.ToBase64String((await scope.ServiceProvider.GetRequiredService<AppDbContext>().Belgeler.AsNoTracking().SingleAsync(x => x.Id == ykBelgeId)).RowVersion);
        var incelemeToken = Token(await koord.GetStringAsync($"/Panel/Evrak?programId={veri.ProgAId}&yil={veri.Donem2Yil}&yariyil={veri.Donem2Yariyil}"));
        Assert.Equal(HttpStatusCode.BadRequest, (await koord.PostAsync("/BelgeInceleme/Karar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ProgramId"] = veri.ProgAId.ToString(), ["BelgeId"] = ykBelgeId.ToString(), ["Karar"] = "3",
            ["Gerekce"] = "", ["Surum"] = ykSurum, ["__RequestVerificationToken"] = incelemeToken
        }))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await koord.PostAsync("/BelgeInceleme/Karar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ProgramId"] = veri.ProgAId.ToString(), ["BelgeId"] = ykBelgeId.ToString(), ["Karar"] = "3",
            ["Gerekce"] = "Mühür eksik", ["Surum"] = ykSurum, ["__RequestVerificationToken"] = incelemeToken
        }))).StatusCode);
        using (var scope = app.Services.CreateScope())
            Assert.Equal(BelgeOnayDurumu.Reddedildi, (await scope.ServiceProvider.GetRequiredService<AppDbContext>().Belgeler.AsNoTracking().SingleAsync(x => x.Id == ykBelgeId)).OnayDurumu);

        // Sahiplik sınırları: Student A, Koordinatör ve Bölüm Başkanı kişisel belgeyi indirebilir; Student B 404 alır.
        foreach (var id in new[] { formBelgeId, trBelgeId, anaTrBelgeId, ykBelgeId, digerBelgeId })
        {
            Assert.Equal(HttpStatusCode.OK, (await ogrenciA.GetAsync($"/kisisel-belgeler/{id}/indir")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await koord.GetAsync($"/kisisel-belgeler/{id}/indir")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await baskan.GetAsync($"/kisisel-belgeler/{id}/indir")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await ogrenciB.GetAsync($"/kisisel-belgeler/{id}/indir")).StatusCode);
        }

        // Sohbet eki: Öğrenci A ve Koordinatör indirebilir; Öğrenci B (404) ve Bölüm Başkanı (yetkisiz yönlendirme) alamaz.
        var msgId = Guid.NewGuid();
        using (var chatForm = new MultipartFormDataContent
        {
            { new StringContent(msgId.ToString()), "IstekId" },
            { new StringContent(veri.UserAId.ToString()), "OgrenciId" },
            { new StringContent("Sahiplik testi eki"), "Metin" },
            { new StringContent(Token(await ogrenciA.GetStringAsync("/Panel/Sohbet"))), "__RequestVerificationToken" },
            { new ByteArrayContent(SonKopyaBelgeTests.GecerliOrnekPdf()), "Ek", "sohbet-eki.pdf" }
        })
        {
            Assert.Equal(HttpStatusCode.Redirect, (await ogrenciA.PostAsync("/Sohbet/Gonder", chatForm)).StatusCode);
        }
        Guid ekId;
        using (var scope = app.Services.CreateScope())
            ekId = (await scope.ServiceProvider.GetRequiredService<AppDbContext>().SohbetMesajEkleri.AsNoTracking().SingleAsync(x => x.SohbetMesajiId == msgId)).Id;
        Assert.Equal(HttpStatusCode.OK, (await ogrenciA.GetAsync("/Sohbet/Ek/" + ekId)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await koord.GetAsync("/Sohbet/Ek/" + ekId)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ogrenciB.GetAsync("/Sohbet/Ek/" + ekId)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await baskan.GetAsync("/Sohbet/Ek/" + ekId)).StatusCode);

        // --- E. BÖLÜM BAŞKANI İŞLEM GEÇMİŞİNDE DOĞRULAMA ---
        var gecmisHtml = WebUtility.HtmlDecode(await baskan.GetStringAsync("/IslemGecmisi"));
        Assert.Contains("Resmî geçmiş transkript aktarımı", gecmisHtml);
        Assert.Contains("920000101", gecmisHtml);
        Assert.Contains("ayse.kaya", gecmisHtml);
        Assert.Contains("Mühür eksik", gecmisHtml);
        Assert.Contains("Sohbet", gecmisHtml);
        var ogrenciGecmisi = WebUtility.HtmlDecode(await baskan.GetStringAsync("/IslemGecmisi?ogrenci=920000101"));
        Assert.Contains("Resmî geçmiş transkript aktarımı", ogrenciGecmisi);
        Assert.DoesNotContain("920000102", ogrenciGecmisi);
        var eskiTarih = WebUtility.HtmlDecode(await baskan.GetStringAsync("/IslemGecmisi?ogrenci=920000101&bitis=2001-01-01"));
        Assert.Contains("Bu filtrelerle eşleşen işlem kaydı yok.", eskiTarih);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await baskan.GetAsync("/IslemGecmisi?baslangic=2026-12-02&bitis=2026-12-01")).StatusCode);
    }

    [YalitilmisSqlFact]
    public async Task Cikis_YalnizIlgiliOturumuIptalEderDigerOturumVeYenidenGirisCalisir()
    {
        Assert.NotEmpty(fixture.Baglanti);
        await using var app = FabrikaOlustur();
        const string parola = "Kabul#2026!Qx";
        await TemelVerileriHazirlaAsync(app, parola);

        using var hamIstemci = app.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = false });

        async Task<(string AntiCookie, string AuthCookie)> HamGirisAsync()
        {
            using var g = await hamIstemci.GetAsync("/Hesap/Giris");
            var anti = g.Headers.GetValues("Set-Cookie").First().Split(';')[0];
            var html = await g.Content.ReadAsStringAsync();
            using var req = new HttpRequestMessage(HttpMethod.Post, "/Hesap/Giris")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["KullaniciAdi"] = "920000101", ["Parola"] = parola, ["__RequestVerificationToken"] = Token(html)
                })
            };
            req.Headers.Add("Cookie", anti);
            using var resp = await hamIstemci.SendAsync(req);
            Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
            var auth = resp.Headers.GetValues("Set-Cookie").First(x => x.Contains("__Host-CapYandal")).Split(';')[0];
            return (anti, auth);
        }

        // Aynı hesabın iki ayrı oturumu açılır; ikisi de etkin olmalıdır.
        var (antiA, cookieA) = await HamGirisAsync();
        var (antiB, cookieB) = await HamGirisAsync();
        Assert.NotEqual(cookieA, cookieB);

        using var panelAReq = new HttpRequestMessage(HttpMethod.Get, "/Panel/Ogrenci");
        panelAReq.Headers.Add("Cookie", $"{antiA}; {cookieA}");
        using var panelAResp = await hamIstemci.SendAsync(panelAReq);
        Assert.Equal(HttpStatusCode.OK, panelAResp.StatusCode);
        var cikisTokenA = Token(await panelAResp.Content.ReadAsStringAsync());

        // Yalnız A oturumundan çıkış yapılır.
        using var cikisReq = new HttpRequestMessage(HttpMethod.Post, "/Hesap/Cikis")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = cikisTokenA })
        };
        cikisReq.Headers.Add("Cookie", $"{antiA}; {cookieA}");
        using var cikisResp = await hamIstemci.SendAsync(cikisReq);
        Assert.Equal(HttpStatusCode.Redirect, cikisResp.StatusCode);

        // Çıkış yapılan A çerezi sunucu tarafında artık reddedilmelidir.
        using var replayAReq = new HttpRequestMessage(HttpMethod.Get, "/Panel/Ogrenci");
        replayAReq.Headers.Add("Cookie", cookieA);
        using var replayAResp = await hamIstemci.SendAsync(replayAReq);
        Assert.Equal(HttpStatusCode.Redirect, replayAResp.StatusCode);
        Assert.Contains("/Hesap/Giris", replayAResp.Headers.Location?.ToString());

        // Diğer cihaz/tarayıcıdaki B oturumu çalışmaya devam etmelidir.
        using var panelBReq = new HttpRequestMessage(HttpMethod.Get, "/Panel/Ogrenci");
        panelBReq.Headers.Add("Cookie", $"{antiB}; {cookieB}");
        using var panelBResp = await hamIstemci.SendAsync(panelBReq);
        Assert.Equal(HttpStatusCode.OK, panelBResp.StatusCode);

        // Çıkış sonrası aynı hesapla yeniden giriş yapılabilmelidir.
        var (antiC, cookieC) = await HamGirisAsync();
        using var panelCReq = new HttpRequestMessage(HttpMethod.Get, "/Panel/Ogrenci");
        panelCReq.Headers.Add("Cookie", $"{antiC}; {cookieC}");
        using var panelCResp = await hamIstemci.SendAsync(panelCReq);
        Assert.Equal(HttpStatusCode.OK, panelCResp.StatusCode);
    }

    [YalitilmisSqlFact]
    public async Task IslemGecmisi_FiltreliIkinciSayfaSayfaAtlamaVeTemizlemeCalisir()
    {
        Assert.NotEmpty(fixture.Baglanti);
        await using var app = FabrikaOlustur();
        const string parola = "Kabul#2026!Qx";
        var veri = await TemelVerileriHazirlaAsync(app, parola);

        var istanbul = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
        var hedefTarih = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, istanbul).DateTime.AddDays(1));
        var gun = hedefTarih.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var toplamA = DenetimSayfaModeli.SayfaBoyutu + 3;
        Guid progBId;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            progBId = await db.OgrenciProgramlari.Where(p => p.Id != veri.ProgAId).Select(p => p.Id).FirstAsync();
            var bazZaman = new DateTimeOffset(hedefTarih.ToDateTime(new TimeOnly(10, 0)), istanbul.GetUtcOffset(hedefTarih.ToDateTime(new TimeOnly(10, 0))));
            for (var i = 0; i < toplamA; i++)
            {
                db.DegisiklikGecmisi.Add(new DegisiklikGecmisi
                {
                    Id = Guid.NewGuid(),
                    VarlikTuru = nameof(ProgramTakipNotu),
                    VarlikAnahtari = Guid.NewGuid().ToString(),
                    Islem = "TakipNotuEkle",
                    YapanKullaniciId = veri.UserAId,
                    IslemAni = bazZaman.AddMinutes(i),
                    YeniDeger = JsonSerializer.Serialize(new { ProgramId = veri.ProgAId, Gerekce = $"FiltreKayitA-{i:00}" })
                });
            }
            for (var j = 0; j < 2; j++)
            {
                db.DegisiklikGecmisi.Add(new DegisiklikGecmisi
                {
                    Id = Guid.NewGuid(),
                    VarlikTuru = nameof(ProgramTakipNotu),
                    VarlikAnahtari = Guid.NewGuid().ToString(),
                    Islem = "TakipNotuEkle",
                    YapanKullaniciId = veri.UserAId,
                    IslemAni = bazZaman.AddMinutes(toplamA + j),
                    YeniDeger = JsonSerializer.Serialize(new { ProgramId = progBId, Gerekce = $"FiltreKayitB-{j:00}" })
                });
            }
            // Kullanıcı düzeyinde olay (ProgramId yok): program bazlı öğrenci filtresinde kapsam dışında kalır.
            db.DegisiklikGecmisi.Add(new DegisiklikGecmisi
            {
                Id = Guid.NewGuid(),
                VarlikTuru = "Oturum",
                VarlikAnahtari = veri.UserAId.ToString(),
                Islem = "OturumAc",
                YapanKullaniciId = veri.UserAId,
                IslemAni = bazZaman.AddMinutes(toplamA + 5),
                YeniDeger = JsonSerializer.Serialize(new { OturumAcik = true, Gerekce = "KullaniciDuzeyiOturum-920000101" })
            });
            await db.SaveChangesAsync();
        }

        using var baskan = await OturumAcAsync(app, "kapanis.baskan", parola);
        using var ogrenciA = await OturumAcAsync(app, "920000101", parola);

        // 1. Filtreli 1. sayfa: toplam SayfaBoyutu+3 kayıt, B öğrencisi ve kullanıcı düzeyi oturum yok, sayfa=1 linki parametreleri korur.
        var sayfa1 = WebUtility.HtmlDecode(await baskan.GetStringAsync($"/IslemGecmisi?ogrenci=920000101&baslangic={gun}&bitis={gun}"));
        Assert.Contains($"{toplamA} kayıt bulundu.", sayfa1);
        Assert.Contains($"FiltreKayitA-{toplamA - 1:00}", sayfa1);
        Assert.DoesNotContain("FiltreKayitA-00", sayfa1);
        Assert.DoesNotContain("FiltreKayitB-00", sayfa1);
        Assert.DoesNotContain("KullaniciDuzeyiOturum-920000101", sayfa1);
        Assert.Matches("sayfa=1[^>]*ogrenci=920000101|ogrenci=920000101[^>]*sayfa=1", sayfa1);
        Assert.Contains($"name=\"baslangic\" value=\"{gun}\"", sayfa1);
        Assert.Contains($"name=\"bitis\" value=\"{gun}\"", sayfa1);

        // 2. Filtreli 2. sayfa (sayfa=1): kalan 3 kayıt görünür, önceki sayfa linki (sayfa=0) filtreyi korur.
        var sayfa2 = WebUtility.HtmlDecode(await baskan.GetStringAsync($"/IslemGecmisi?sayfa=1&ogrenci=920000101&baslangic={gun}&bitis={gun}"));
        Assert.Contains("FiltreKayitA-02", sayfa2);
        Assert.Contains("FiltreKayitA-01", sayfa2);
        Assert.Contains("FiltreKayitA-00", sayfa2);
        Assert.DoesNotContain("FiltreKayitB-00", sayfa2);
        Assert.Contains("sayfa=0", sayfa2);

        // 3. Sayfa numarasıyla atlama (sayfaNo=2): 2. sayfa açılır; geçersiz sayfa 400 döner.
        var atlama = WebUtility.HtmlDecode(await baskan.GetStringAsync($"/IslemGecmisi?sayfaNo=2&ogrenci=920000101&baslangic={gun}&bitis={gun}"));
        Assert.Contains("FiltreKayitA-00", atlama);
        Assert.Contains("value=\"2\"", atlama);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await baskan.GetAsync($"/IslemGecmisi?sayfaNo=99&ogrenci=920000101&baslangic={gun}&bitis={gun}")).StatusCode);

        // 4. Filtreyi temizleme: B öğrencisi ve kullanıcı düzeyi oturum kaydı genel listede görünür.
        var temiz = WebUtility.HtmlDecode(await baskan.GetStringAsync("/IslemGecmisi"));
        Assert.DoesNotContain("Filtreleri temizle", temiz);
        Assert.Contains("FiltreKayitB-01", temiz);
        Assert.Contains("KullaniciDuzeyiOturum-920000101", temiz);

        // 5. Yetki sınırı: öğrenci /IslemGecmisi erişimi engellenir.
        var ogrenciDeneme = await ogrenciA.GetAsync("/IslemGecmisi?ogrenci=920000101");
        Assert.True(ogrenciDeneme.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.Forbidden);
    }

    private sealed record KapanisVerisi(Guid UserAId, Guid ProgAId, Guid Donem1Id, Guid Donem2Id, int Donem2Yil, int Donem2Yariyil, Guid Ders1Id, Guid Ders2Id, Guid Ders3Id);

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

    private static async Task<KapanisVerisi> TemelVerileriHazirlaAsync(WebApplicationFactory<Program> app, string parola)
    {
        using var scope = app.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AppDbContext>();
        var roles = sp.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var users = sp.GetRequiredService<UserManager<UygulamaKullanicisi>>();

        // Önceki testten kalma kayıt varsa temiz bir başlangıç kur.
        if (await db.Users.SingleOrDefaultAsync(u => u.OgrenciNo == "920000101") is { } existingA &&
            await db.OgrenciProgramlari.SingleOrDefaultAsync(p => p.OgrenciId == existingA.Id) is { } existingProgA)
        {
            var existingD2 = await db.Donemler.SingleAsync(d => d.IslemDonemiMi);
            var existingD1 = await db.Donemler.Where(d => !d.IslemDonemiMi && (d.AkademikYilBaslangici * 2 + (int)d.Yariyil) < (existingD2.AkademikYilBaslangici * 2 + (int)existingD2.Yariyil))
                .OrderByDescending(d => d.AkademikYilBaslangici).ThenByDescending(d => d.Yariyil).FirstAsync();
            var existingCourses = await db.SablonDersleri.AsNoTracking().Where(s => s.SablonId == existingProgA.MufredatSablonId && s.EtkinMi).OrderBy(s => s.Kod).ToArrayAsync();
            return new(existingA.Id, existingProgA.Id, existingD1.Id, existingD2.Id,
                existingD2.AkademikYilBaslangici + (existingD2.Yariyil == AkademikYariyil.Bahar ? 1 : 0),
                (int)existingD2.Yariyil, existingCourses[0].DersId, existingCourses[1].DersId, existingCourses[2].DersId);
        }

        foreach (var r in new[] { UygulamaRolleri.Ogrenci, UygulamaRolleri.Koordinator, UygulamaRolleri.BolumBaskani })
            if (!await roles.RoleExistsAsync(r))
                Assert.True((await roles.CreateAsync(new(r) { Id = Guid.NewGuid() })).Succeeded);

        var koord = new UygulamaKullanicisi { Id = Guid.NewGuid(), UserName = "kapanis.koord", Ad = "Kamil", Soyad = "Koord", Email = "kapanis.koord@test.invalid", EmailConfirmed = true, AktifMi = true };
        Assert.True((await users.CreateAsync(koord, parola)).Succeeded);
        Assert.True((await users.AddToRoleAsync(koord, UygulamaRolleri.Koordinator)).Succeeded);

        var baskan = new UygulamaKullanicisi { Id = Guid.NewGuid(), UserName = "kapanis.baskan", Ad = "Bülent", Soyad = "Başkan", Email = "kapanis.baskan@test.invalid", EmailConfirmed = true, AktifMi = true };
        Assert.True((await users.CreateAsync(baskan, parola)).Succeeded);
        Assert.True((await users.AddToRoleAsync(baskan, UygulamaRolleri.BolumBaskani)).Succeeded);

        if (!await db.KaynakAnaDallar.AnyAsync(x => x.Tur == OgrenciProgramTuru.Cap && x.Ad == "Elektrik-Elektronik Mühendisliği"))
            db.KaynakAnaDallar.Add(new KaynakAnaDal { Id = Guid.NewGuid(), Tur = OgrenciProgramTuru.Cap, Ad = "Elektrik-Elektronik Mühendisliği", EtkinMi = true });
        var donem2 = await db.Donemler.SingleOrDefaultAsync(d => d.IslemDonemiMi);
        if (donem2 is null)
        {
            donem2 = new Donem { Id = Guid.NewGuid(), AkademikYilBaslangici = 2026, Yariyil = AkademikYariyil.Bahar, Ad = "2026–2027 Bahar", Kod = "2026-2", IslemDonemiMi = true };
            db.Donemler.Add(donem2);
        }
        var donem1 = await db.Donemler.Where(d => !d.IslemDonemiMi && (d.AkademikYilBaslangici * 2 + (int)d.Yariyil) < (donem2.AkademikYilBaslangici * 2 + (int)donem2.Yariyil))
            .OrderByDescending(d => d.AkademikYilBaslangici).ThenByDescending(d => d.Yariyil).FirstOrDefaultAsync();
        if (donem1 is null)
        {
            var prevYil = donem2.Yariyil == AkademikYariyil.Bahar ? donem2.AkademikYilBaslangici : donem2.AkademikYilBaslangici - 1;
            var prevYy = donem2.Yariyil == AkademikYariyil.Bahar ? AkademikYariyil.Guz : AkademikYariyil.Bahar;
            donem1 = new Donem { Id = Guid.NewGuid(), AkademikYilBaslangici = prevYil, Yariyil = prevYy, Ad = $"{prevYil}–{prevYil + 1} {(prevYy == AkademikYariyil.Guz ? "Güz" : "Bahar")}", Kod = $"{prevYil}-{(int)prevYy}", IslemDonemiMi = false };
            db.Donemler.Add(donem1);
        }
        if (!await db.DersKayitKapilari.AnyAsync(k => k.DonemId == donem2.Id))
            db.DersKayitKapilari.Add(new DersKayitKapisi { DonemId = donem2.Id, AcikMi = true });

        var mufredat = new Mufredat { Id = Guid.NewGuid(), Ad = "Kapanis_Mufredat", BaslangicYili = donem1.AkademikYilBaslangici, EtkinMi = true, OlusturanKullaniciId = koord.Id, OlusturmaAni = DateTimeOffset.UtcNow };
        db.Mufredatlar.Add(mufredat);

        var maxNo = await db.DersSablonlari.Where(s => s.Tur == OgrenciProgramTuru.Cap && s.HedefBolum == "Bilgisayar Mühendisliği" && s.KaynakAnaDal == "Elektrik-Elektronik Mühendisliği")
            .Select(s => (int?)s.MufredatNo).MaxAsync() ?? 0;
        var sablon = new DersSablonu
        {
            Id = Guid.NewGuid(), Tur = OgrenciProgramTuru.Cap, HedefBolum = "Bilgisayar Mühendisliği",
            KaynakAnaDal = "Elektrik-Elektronik Mühendisliği", Ad = "EEM ÇAP Kapanış", MufredatId = mufredat.Id,
            MufredatNo = maxNo + 1, MufredatAdi = "Kapanis_" + Guid.NewGuid().ToString("N")[..6], EtkinMi = true, OlusturanKullaniciId = koord.Id, OlusturulmaAni = DateTimeOffset.UtcNow
        };
        db.DersSablonlari.Add(sablon);

        async Task<Ders> DersGetirVeyaEkleAsync(string kod, string ad)
        {
            var mevcut = await db.Dersler.FirstOrDefaultAsync(x => x.Tur == OgrenciProgramTuru.Cap && x.HedefBolum == "Bilgisayar Mühendisliği" && x.KaynakAnaDal == "Elektrik-Elektronik Mühendisliği" && x.Kod == kod);
            if (mevcut is not null) return mevcut;
            var yeni = new Ders { Id = Guid.NewGuid(), Tur = OgrenciProgramTuru.Cap, HedefBolum = "Bilgisayar Mühendisliği", KaynakAnaDal = "Elektrik-Elektronik Mühendisliği", Kod = kod, Ad = ad, Akts = 4m, EtkinMi = true };
            db.Dersler.Add(yeni);
            return yeni;
        }
        var d1 = await DersGetirVeyaEkleAsync("3301156", "Bilgisayar Mühendisliğine Giriş");
        var d2 = await DersGetirVeyaEkleAsync("3301256", "Programlama Dili-1");
        var d3 = await DersGetirVeyaEkleAsync("3301351", "Nesneye Yönelik Programlama");
        db.SablonDersleri.AddRange(
            new SablonDersi { SablonId = sablon.Id, DersId = d1.Id, Kod = d1.Kod, Ad = d1.Ad, Kredi = 3m, Akts = 4m, MufredatYariyili = 1, Tur = DersTuru.Zorunlu, EtkinMi = true },
            new SablonDersi { SablonId = sablon.Id, DersId = d2.Id, Kod = d2.Kod, Ad = d2.Ad, Kredi = 3m, Akts = 4m, MufredatYariyili = 2, Tur = DersTuru.Zorunlu, EtkinMi = true },
            new SablonDersi { SablonId = sablon.Id, DersId = d3.Id, Kod = d3.Kod, Ad = d3.Ad, Kredi = 3m, Akts = 4m, MufredatYariyili = 3, Tur = DersTuru.Zorunlu, EtkinMi = true });
        await db.SaveChangesAsync();

        var userA = new UygulamaKullanicisi { Id = Guid.NewGuid(), UserName = "920000101", OgrenciNo = "920000101", Ad = "Defne", Soyad = "Kaya", Email = "920000101@ogr.selcuk.edu.tr", EmailConfirmed = true, AktifMi = true, KisiselEposta = "920000101@example.invalid", KisiselEpostaOnayliMi = true };
        var userB = new UygulamaKullanicisi { Id = Guid.NewGuid(), UserName = "920000102", OgrenciNo = "920000102", Ad = "Can", Soyad = "Demir", Email = "920000102@ogr.selcuk.edu.tr", EmailConfirmed = true, AktifMi = true, KisiselEposta = "920000102@example.invalid", KisiselEpostaOnayliMi = true };
        Assert.True((await users.CreateAsync(userA, parola)).Succeeded);
        Assert.True((await users.AddToRoleAsync(userA, UygulamaRolleri.Ogrenci)).Succeeded);
        Assert.True((await users.CreateAsync(userB, parola)).Succeeded);
        Assert.True((await users.AddToRoleAsync(userB, UygulamaRolleri.Ogrenci)).Succeeded);

        var progA = new OgrenciProgrami { Id = Guid.NewGuid(), OgrenciId = userA.Id, Tur = OgrenciProgramTuru.Cap, MufredatSablonId = sablon.Id, HedefBolum = "Bilgisayar Mühendisliği", KaynakAnaDal = "Elektrik-Elektronik Mühendisliği", BaslangicTarihi = new DateOnly(donem1.AkademikYilBaslangici, 9, 1), KabulAkademikYilBaslangici = donem1.AkademikYilBaslangici, KabulYariyili = donem1.Yariyil, AktifMi = true, DegisiklikAni = DateTimeOffset.UtcNow };
        var progB = new OgrenciProgrami { Id = Guid.NewGuid(), OgrenciId = userB.Id, Tur = OgrenciProgramTuru.Cap, MufredatSablonId = sablon.Id, HedefBolum = "Bilgisayar Mühendisliği", KaynakAnaDal = "Elektrik-Elektronik Mühendisliği", BaslangicTarihi = new DateOnly(donem1.AkademikYilBaslangici, 9, 1), KabulAkademikYilBaslangici = donem1.AkademikYilBaslangici, KabulYariyili = donem1.Yariyil, AktifMi = true, DegisiklikAni = DateTimeOffset.UtcNow };
        db.OgrenciProgramlari.AddRange(progA, progB);
        await db.SaveChangesAsync();

        return new(userA.Id, progA.Id, donem1.Id, donem2.Id,
            donem2.AkademikYilBaslangici + (donem2.Yariyil == AkademikYariyil.Bahar ? 1 : 0),
            (int)donem2.Yariyil, d1.Id, d2.Id, d3.Id);
    }

    private static async Task<Guid> EvrakYukleVeIdOkuAsync(WebApplicationFactory<Program> app, HttpClient client, Guid programId, Guid donemId, int yil, int yariyil, int tur)
    {
        var evrakHtml = await client.GetStringAsync($"/Panel/Evrak?programId={programId}&yil={yil}&yariyil={yariyil}");
        using var form = new MultipartFormDataContent
        {
            { new StringContent(programId.ToString()), "programId" },
            { new StringContent(donemId.ToString()), "donemId" },
            { new StringContent(tur.ToString(CultureInfo.InvariantCulture)), "tur" },
            { new StringContent(Token(evrakHtml)), "__RequestVerificationToken" },
            { new ByteArrayContent(SonKopyaBelgeTests.GecerliOrnekPdf()), "file", $"temsili-tur-{tur}.pdf" }
        };
        using var resp = await client.PostAsync("/Evrak/Yukle", form);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var doc = await db.Belgeler.AsNoTracking()
            .Where(x => x.ProgramId == programId && x.ArsivDonemId == donemId && x.KisiselTur == (KisiselBelgeTuru)tur)
            .OrderByDescending(x => x.YuklemeAni)
            .FirstAsync();
        return doc.Id;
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

    private static string Token(string html) =>
        Regex.Match(html, "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

    private static void TekBaslikDogrula(string html, string expectedLabelId)
    {
        var h1Matches = Regex.Matches(html, @"<h1\b[^>]*>", RegexOptions.IgnoreCase);
        Assert.Single(h1Matches);
        Assert.Contains($"id=\"{expectedLabelId}\"", h1Matches[0].Value, StringComparison.Ordinal);
        Assert.Contains($"aria-labelledby=\"{expectedLabelId}\"", html, StringComparison.Ordinal);
    }
}
