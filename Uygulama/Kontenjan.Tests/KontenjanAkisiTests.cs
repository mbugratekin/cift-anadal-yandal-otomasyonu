using System.Net;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using CapYandal.Web.Data;
using CapYandal.Web.Data.Entities;
using CapYandal.Web.Models;
using CapYandal.Web.Security;
using CapYandal.Web.Services.DersKaydi;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Xunit;
using Xunit.Abstractions;

namespace CapYandal.Tests;

[Collection("Yalıtılmış SQL kabul")]
public sealed partial class KontenjanAkisiTests(ITestOutputHelper output)
{
    private sealed record Kayit(Guid Program, Guid Secmeli, Guid Zorunlu, string SablonSurum);

    [YalitilmisSqlFact]
    public async Task IkiProgramSonYerIcinYaristigindaTamBirListeKaydolur()
    {
        Assert.NotEmpty(YalitilmisSqlKabul.Baglanti);
        await using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(b => {
            b.UseEnvironment("Development");
            b.UseSetting("ConnectionStrings:CapYandal", YalitilmisSqlKabul.Baglanti);
            b.UseSetting("Depolama:KokDizin", YalitilmisSqlKabul.DepoYolu);
            b.ConfigureLogging(l => l.ClearProviders());
            b.ConfigureTestServices(s => {
                s.RemoveAll<AppDbContext>();
                s.AddScoped(_ => new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
                    .UseSqlServer(YalitilmisSqlKabul.Baglanti).Options));
            });
        });
        var parola = Guid.NewGuid().ToString("N") + "aA1!";
        var donem = new Donem { Id = Guid.NewGuid(), AkademikYilBaslangici = 2031, Yariyil = AkademikYariyil.Guz,
            Ad = "2031–2032 Güz", Kod = "2031-G", IslemDonemiMi = true };
        var kayitlar = new List<Kayit>();
        using (var scope = app.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<AppDbContext>();
            var roller = sp.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
            var users = sp.GetRequiredService<UserManager<UygulamaKullanicisi>>();
            foreach (var rol in new[]{ UygulamaRolleri.Ogrenci, UygulamaRolleri.Koordinator, UygulamaRolleri.BolumBaskani })
                Assert.True((await roller.CreateAsync(new(rol){ Id=Guid.NewGuid() })).Succeeded);
            var koordinator = await Kullanici(users, "test.koordinator", UygulamaRolleri.Koordinator, parola);
            await Kullanici(users, "test.baskan", UygulamaRolleri.BolumBaskani, parola);
            db.Donemler.Add(donem);
            db.DersKayitKapilari.Add(new() { DonemId = donem.Id, AcikMi = true });
            foreach (var tur in new[]{ OgrenciProgramTuru.Cap, OgrenciProgramTuru.YanDal })
            {
                var user = await Kullanici(users, tur == OgrenciProgramTuru.Cap ? "000000041" : "000000042", UygulamaRolleri.Ogrenci, parola);
                var sablon = new DersSablonu { Id = Guid.NewGuid(), Tur = tur, Ad = "Test", HedefBolum = "Bilgisayar Mühendisliği",
                    KaynakAnaDal = tur == OgrenciProgramTuru.Cap ? "Elektrik-Elektronik Mühendisliği" : null, MufredatNo = 1,
                    OlusturanKullaniciId = koordinator.Id, OlusturulmaAni = DateTimeOffset.UtcNow };
                var program = new OgrenciProgrami { Id = Guid.NewGuid(), OgrenciId = user.Id, Tur = tur, HedefBolum = sablon.HedefBolum,
                    KaynakAnaDal = sablon.KaynakAnaDal ?? "Test bölüm", BaslangicTarihi = new DateOnly(2031,9,1), MufredatSablonId=sablon.Id };
                db.AddRange(sablon,program);
                var secmeli = DersEkle(db,sablon,DersTuru.Teknik,"9999001");
                var zorunlu = DersEkle(db,sablon,DersTuru.Zorunlu,"9999002");
                await db.SaveChangesAsync();
                kayitlar.Add(new(program.Id,secmeli,zorunlu,Convert.ToBase64String(sablon.RowVersion)));
            }
        }
        using var coord = await Oturum(app, "test.koordinator", parola);
        using var baskan = await Oturum(app, "test.baskan", parola);
        using var cap = await Oturum(app, "000000041", parola);
        using var yan = await Oturum(app, "000000042", parola);
        const string yonet = "/SecmeliKontenjan";
        var sayfa = await coord.GetStringAsync(yonet);
        Assert.Contains("9999001", sayfa);
        Assert.DoesNotContain("9999002", sayfa);
        foreach (var client in new[]{cap, yan, baskan}) Assert.False((await client.GetAsync(yonet)).IsSuccessStatusCode);
        var alanlar = new Dictionary<string,string> { ["DonemId"]=donem.Id.ToString(), ["Kod"]="9999001", ["Bicim"]="ortak", ["Ortak"]="1" };
        var adminToken=Token(sayfa);
        alanlar["__RequestVerificationToken"]=adminToken;
        Assert.Equal(HttpStatusCode.Redirect,(await coord.PostAsync(yonet+"/Kaydet",new FormUrlEncodedContent(alanlar))).StatusCode);
        using (var scope=app.Services.CreateScope())
            Assert.Equal(1,(await scope.ServiceProvider.GetRequiredService<AppDbContext>().SecmeliKontenjanlar.SingleAsync()).Ortak);
        var clients=new[]{cap,yan};
        var tokens=new string[2];
        var secimSayfalari = new string[2];
        for (int i=0;i<2;i++)
        {
            var secim=await clients[i].GetStringAsync("/Panel/DersKaydi?yil=2031&yariyil=1");
            secimSayfalari[i] = secim;
            tokens[i]=Token(secim);
            Assert.DoesNotContain("/SecmeliKontenjan",secim);
            Assert.Contains(kayitlar[i].Secmeli, (await Uygun(clients[i],kayitlar[i]))!);
        }
        async Task<HttpResponseMessage> Gonder(int i, bool secmeliDahil)
        {
            var k=kayitlar[i];
            var data=new List<KeyValuePair<string,string>> {
                new("ProgramId",k.Program.ToString()),new("DonemId",donem.Id.ToString()),new("SablonSurum",k.SablonSurum),
                new("Yil","2031"),new("Yariyil","1"),new("Dersler",k.Zorunlu.ToString()),new("__RequestVerificationToken",tokens[i]) };
            if (secmeliDahil) data.Add(new("Dersler",k.Secmeli.ToString()));
            return await clients[i].PostAsync("/Ders/Gonder",new FormUrlEncodedContent(data));
        }
        var yanitlar=await Task.WhenAll(Gonder(0,true),Gonder(1,true));
        Assert.Single(yanitlar, x=>x.StatusCode==HttpStatusCode.Redirect);
        var kaybeden=Array.FindIndex(yanitlar,x=>x.StatusCode==HttpStatusCode.Conflict);
        Assert.InRange(kaybeden,0,1);
        var cakisma = await yanitlar[kaybeden].Content.ReadAsStringAsync();
        Assert.Contains(kayitlar[kaybeden].Secmeli.ToString(), cakisma);
        using (var scope=app.Services.CreateScope())
        {
            var db=scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(1,await db.DersSecimleri.CountAsync());
            Assert.Equal(2,await db.DersSecimKalemleri.CountAsync());
            Assert.False(await db.DersSecimleri.AnyAsync(x=>x.ProgramId==kayitlar[kaybeden].Program));
            var durum=await SecmeliKontenjanOkuma.OkuAsync(db,donem.Id,null,default);
            Assert.Equal(1,Assert.Single(durum.Doluluk).Sayi);
            alanlar["Surum"]=Convert.ToBase64String((await db.SecmeliKontenjanlar.SingleAsync()).RowVersion);
        }
        var uygun=await Uygun(clients[kaybeden],kayitlar[kaybeden]);
        Assert.DoesNotContain(kayitlar[kaybeden].Secmeli,uygun!);
        Assert.Contains(kayitlar[kaybeden].Zorunlu,uygun!);
        if (Environment.GetEnvironmentVariable("CAPYANDAL_TARAYICI_ORNEGI") is { } ornekDosyasi)
        {
            var doluyken = await clients[kaybeden].GetStringAsync("/Panel/DersKaydi?yil=2031&yariyil=1");
            await File.WriteAllTextAsync(ornekDosyasi, JsonSerializer.Serialize(new {
                html = secimSayfalari[kaybeden], doluyken, cakisma, secmeli = kayitlar[kaybeden].Secmeli, zorunlu = kayitlar[kaybeden].Zorunlu
            }));
        }
        var baskanNot=WebUtility.HtmlDecode(await baskan.GetStringAsync("/Panel/DersGecmisi?programId="+kayitlar[0].Program));
        Assert.Contains("000000041",baskanNot);
        Assert.Contains("Bölüm Başkanı menüsü",baskanNot);
        Assert.False((await yan.GetAsync("/Panel/DersGecmisi?programId="+kayitlar[0].Program)).IsSuccessStatusCode);
        alanlar["Ortak"]="0";
        await coord.PostAsync(yonet+"/Kaydet",new FormUrlEncodedContent(alanlar));
        Assert.Contains("küçük olamaz",WebUtility.HtmlDecode(await coord.GetStringAsync(yonet)));
        alanlar["Bicim"]="ayri"; alanlar["Cap"]="1"; alanlar["YanDal"]="1";
        await coord.PostAsync(yonet+"/Kaydet",new FormUrlEncodedContent(alanlar));
        Assert.Contains(kayitlar[kaybeden].Secmeli,(await Uygun(clients[kaybeden],kayitlar[kaybeden]))!);
        Assert.Equal(HttpStatusCode.Redirect,(await Gonder(kaybeden,true)).StatusCode);
        await NotTakibiOlc(app, donem, kayitlar[0]);
        await BelgeVeProtokolKabul(app, coord, cap, yan, baskan, donem.Id, kayitlar[0].Program, parola);
    }

    private async Task NotTakibiOlc(WebApplicationFactory<Program> app, Donem ilkDonem, Kayit hedef)
    {
        const int ogrenciSayisi = 80;
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var reader = scope.ServiceProvider.GetRequiredService<DersListeOkumaServisi>();
        var actor = await db.Users.SingleAsync(x => x.UserName == "test.koordinator");
        var sablon = await db.DersSablonlari.SingleAsync(x => x.Tur == OgrenciProgramTuru.Cap);
        var periods = Enumerable.Range(1, 5).Select(i => new Donem {
            Id = Guid.NewGuid(), AkademikYilBaslangici = ilkDonem.AkademikYilBaslangici + i,
            Yariyil = AkademikYariyil.Guz, Ad = $"Sentetik dönem {i}", Kod = $"OLCUM-{i}"
        }).ToArray();
        db.Donemler.AddRange(periods);
        for (var i = 0; i < ogrenciSayisi; i++)
        {
            var programId = hedef.Program;
            var dersDonemleri = periods.AsEnumerable();
            if (i != 0)
            {
                var kisi = new UygulamaKullanicisi {
                    Id = Guid.NewGuid(), UserName = $"000001{i:000}", OgrenciNo = $"000001{i:000}",
                    Ad = "Sentetik", Soyad = $"Öğrenci {i}", AktifMi = true
                };
                programId = Guid.NewGuid();
                db.Add(kisi);
                db.Add(new OgrenciProgrami {
                    Id = programId, OgrenciId = kisi.Id, Tur = sablon.Tur, HedefBolum = sablon.HedefBolum,
                    KaynakAnaDal = sablon.KaynakAnaDal!, BaslangicTarihi = new DateOnly(2031, 9, 1), MufredatSablonId = sablon.Id
                });
                dersDonemleri = periods.Prepend(ilkDonem);
            }
            foreach (var donem in dersDonemleri)
            {
                var liste = new DersSecimi {
                    Id = Guid.NewGuid(), ProgramId = programId, DonemId = donem.Id,
                    SablonId = sablon.Id, GonderenKullaniciId = actor.Id, GonderimAni = DateTimeOffset.UtcNow
                };
                db.Add(liste);
                db.Add(new DersSecimKalemi {
                    Id = Guid.NewGuid(), ListeId = liste.Id, ProgramId = programId, DonemId = donem.Id,
                    SablonId = sablon.Id, DersId = hedef.Zorunlu, DersKoduKopyasi = "9999002",
                    DersAdiKopyasi = "Ders 9999002", KrediKopyasi = 3, AktsKopyasi = 4,
                    TurKopyasi = DersTuru.Zorunlu, EkleyenKullaniciId = actor.Id, EklenmeAni = DateTimeOffset.UtcNow
                });
            }
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var tumDonemler = periods.Prepend(ilkDonem).ToArray();
        async Task<(double Sure, IReadOnlyList<(DersPanelListesi Satir, int Sayim)> Sonuclar)> Oku(Guid? program)
        {
            var saat = Stopwatch.StartNew();
            var rows = new List<(DersPanelListesi, int)>();
            foreach (var donem in tumDonemler)
            {
                var panel = await reader.OkuAsync(actor.Id, false, donem.AkademikYilBaslangici, 1, default, program);
                rows.Add((panel!.Listeler.Single(x => x.ProgramId == hedef.Program), panel.Listeler.Count));
            }
            return (saat.Elapsed.TotalMilliseconds, rows);
        }
        await Oku(null);
        await Oku(hedef.Program);
        var once = new List<double>();
        var sonra = new List<double>();
        for (var i = 0; i < 5; i++)
        {
            var genis = await Oku(null);
            var dar = await Oku(hedef.Program);
            once.Add(genis.Sure);
            sonra.Add(dar.Sure);
            foreach (var (a, b) in genis.Sonuclar.Zip(dar.Sonuclar))
            {
                Assert.Equal(ogrenciSayisi + 1, a.Sayim);
                Assert.Equal(1, b.Sayim);
                Assert.Equal(a.Satir.Kalemler, b.Satir.Kalemler);
                Assert.Equal(JsonSerializer.Serialize(a.Satir.Denemeler?.OrderBy(x => x.KalemId)),
                    JsonSerializer.Serialize(b.Satir.Denemeler?.OrderBy(x => x.KalemId)));
            }
        }
        output.WriteLine($"NOT TAKİBİ ölçümü: {ogrenciSayisi + 1} öğrenci × 6 dönem; 5 turun ortanca süresi, bölüm geneli {once.Order().ElementAt(2):F1} ms, seçili öğrenci {sonra.Order().ElementAt(2):F1} ms.");
    }

    private static Task<Guid[]?> Uygun(HttpClient c, Kayit k) =>
        c.GetFromJsonAsync<Guid[]>($"/Ders/Secilebilir?programId={k.Program}&yil=2031&yariyil=1");
    private static string Token(string html) =>
        Regex.Match(html,"<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

    private static async Task<HttpClient> Oturum(WebApplicationFactory<Program> app,string ad,string parola)
    {
        var c=app.CreateClient(new(){ BaseAddress=new Uri("https://localhost"),AllowAutoRedirect=false });
        var token=Token(await c.GetStringAsync("/Hesap/Giris"));
        var yanit=await c.PostAsync("/Hesap/Giris",new FormUrlEncodedContent(new Dictionary<string,string>{
            ["KullaniciAdi"]=ad,["Parola"]=parola,["__RequestVerificationToken"]=token }));
        Assert.Equal(HttpStatusCode.Redirect,yanit.StatusCode);
        return c;
    }

    private static async Task<UygulamaKullanicisi> Kullanici(UserManager<UygulamaKullanicisi> users,string ad,string rol,string parola)
    {
        var u=new UygulamaKullanicisi { Id=Guid.NewGuid(),UserName=ad,Ad="Örnek",Soyad="Öğrenci",OgrenciNo=rol==UygulamaRolleri.Ogrenci ? ad : null,
            Email=ad+"@test.invalid",EmailConfirmed=true,KisiselEposta=ad+"@example.invalid",KisiselEpostaOnayliMi=true,AktifMi=true };
        Assert.True((await users.CreateAsync(u,parola)).Succeeded);
        Assert.True((await users.AddToRoleAsync(u,rol)).Succeeded);
        return u;
    }

    private static Guid DersEkle(AppDbContext db,DersSablonu sablon,DersTuru tur,string kod)
    {
        var d=new Ders { Id=Guid.NewGuid(),Tur=sablon.Tur,HedefBolum=sablon.HedefBolum,KaynakAnaDal=sablon.KaynakAnaDal,Kod=kod,Ad="Ders "+kod,Akts=4 };
        db.Add(d); db.Add(new SablonDersi { SablonId=sablon.Id,DersId=d.Id,Kod=kod,Ad=d.Ad,Akts=4,Kredi=3,MufredatYariyili=1,Tur=tur });
        return d.Id;
    }
}
