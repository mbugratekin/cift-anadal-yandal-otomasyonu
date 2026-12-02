using System.IO.Compression;
using System.Net;
using CapYandal.Web.Data;
using CapYandal.Web.Data.Entities;
using CapYandal.Web.Services.Belgeler;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CapYandal.Tests;

public sealed partial class KontenjanAkisiTests
{
    private static async Task BelgeVeProtokolKabul(WebApplicationFactory<Program> app, HttpClient coordinator,
        HttpClient student, HttpClient otherStudent, HttpClient head, Guid term, Guid program, string parola)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var lista = await db.DersSecimleri.AsNoTracking().SingleAsync(l => l.ProgramId == program && l.DonemId == term);
        var formRoute = "/DersKayitFormu/Form01?listeId=" + lista.Id;
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync(formRoute)).StatusCode);
        var approve = await coordinator.PostAsync("/Ders/Onayla", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ListeId"] = lista.Id.ToString(),
            ["ListeSurum"] = Convert.ToBase64String(lista.RowVersion),
            ["Yil"] = "2031",
            ["Yariyil"] = "1",
            ["__RequestVerificationToken"] = Token(await coordinator.GetStringAsync("/Panel/OnayTakip"))
        }));
        Assert.Equal(HttpStatusCode.Redirect, approve.StatusCode);
        Assert.Equal(DersSecimiDurumu.Onaylandi, await db.DersSecimleri.Where(l => l.Id == lista.Id).Select(l => l.Durum).SingleAsync());

        foreach (var reader in new[] { student, head, coordinator })
        {
            using var response = await reader.GetAsync(formRoute);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(Form01Belgesi.IcerikTuru, response.Content.Headers.ContentType?.MediaType);
            using var data = new MemoryStream(await response.Content.ReadAsByteArrayAsync());
            using var package = new ZipArchive(data, ZipArchiveMode.Read);
            using var text = new StreamReader(Assert.IsType<ZipArchiveEntry>(package.GetEntry("word/document.xml")).Open());
            var xml = await text.ReadToEndAsync();
            Assert.Contains("000000041", xml);
            Assert.Contains("9999001", xml);
            Assert.Contains("9999002", xml);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await otherStudent.GetAsync(formRoute)).StatusCode);
        var details = "/Panel/DersGecmisi?programId=" + program;
        Assert.Contains("Doğrulanan protokolü kaydet", WebUtility.HtmlDecode(await coordinator.GetStringAsync(details)));
        var assignment = new Dictionary<string, string>
        {
            ["programId"] = program.ToString(), ["surum"] = "eem-bilgisayar-20261104", ["dayanak"] = "Sentetik kabul belgesi"
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await coordinator.PostAsync("/ProgramProtokolu/Ata", new FormUrlEncodedContent(assignment))).StatusCode);
        assignment["__RequestVerificationToken"] = Token(await head.GetStringAsync("/Panel/AkademikKosullar"));
        Assert.False((await head.PostAsync("/ProgramProtokolu/Ata", new FormUrlEncodedContent(assignment))).IsSuccessStatusCode);
        assignment["__RequestVerificationToken"] = Token(await coordinator.GetStringAsync(details));
        Assert.Equal(HttpStatusCode.Redirect, (await coordinator.PostAsync("/ProgramProtokolu/Ata", new FormUrlEncodedContent(assignment))).StatusCode);
        var protocol = await db.ProgramProtokolleri.AsNoTracking().SingleAsync(p => p.ProgramId == program);
        Assert.NotNull(protocol.TanimJson);
        Assert.Contains("135 AKTS", WebUtility.HtmlDecode(await student.GetStringAsync(details)));

        var period = await db.Donemler.SingleAsync(d => d.Id == term);
        period.IslemDonemiMi = false;
        await db.SaveChangesAsync();
        db.Donemler.Add(new() { Id = Guid.NewGuid(), AkademikYilBaslangici = 2037, Yariyil = AkademikYariyil.Guz,
            Kod = "2037-G", Ad = "2037–2038 Güz", IslemDonemiMi = true });
        await db.SaveChangesAsync();
        Assert.False(await db.DersDenemeSurumleri.AnyAsync());
        var before = WebUtility.HtmlDecode(await coordinator.GetStringAsync("/Panel/DersNotTakibi"));
        Assert.Contains("Dönem evraklarını aç", before);
        var headView = WebUtility.HtmlDecode(await head.GetStringAsync("/Panel/DersNotTakibi"));
        Assert.DoesNotContain("Eksik dönem sonu transkriptleri", headView);

        var evrak = await student.GetStringAsync($"/Panel/Evrak?programId={program}&yil=2031&yariyil=1");
        using var upload = new MultipartFormDataContent
        {
            {new StringContent(program.ToString()), "programId"}, {new StringContent(term.ToString()), "donemId"},
            {new StringContent("2"), "tur"}, {new StringContent(Token(evrak)), "__RequestVerificationToken"},
            {new ByteArrayContent(SonKopyaBelgeTests.GecerliOrnekPdf()), "file", "sentetik.pdf"}
        };
        Assert.Equal(HttpStatusCode.OK, (await student.PostAsync("/Evrak/Yukle", upload)).StatusCode);
        Assert.Contains("İncelenen dönemlerde eksik transkript bulunmadı.",
            WebUtility.HtmlDecode(await coordinator.GetStringAsync("/Panel/DersNotTakibi")));

        await using var staging = app.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Staging");
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?> { ["BelgeTaramasi:ClamAvPort"] = null }));
        });
        using var stagingKoordinator = await Oturum(staging, "test.koordinator", parola);
        var dokumanlar = await stagingKoordinator.GetAsync("/Panel/Dokumanlar");
        Assert.Equal(HttpStatusCode.OK, dokumanlar.StatusCode);
        Assert.Equal("nosniff", Assert.Single(dokumanlar.Headers.GetValues("X-Content-Type-Options")));
        Assert.Contains("frame-ancestors", Assert.Single(dokumanlar.Headers.GetValues("Content-Security-Policy")));
        var belgeSayisi = await db.Belgeler.CountAsync();
        using var blockedUpload = new MultipartFormDataContent
        {
            {new StringContent("Protokoller"), "tur"},
            {new StringContent("Sentetik protokol"), "protokolAdi"},
            {new StringContent(Token(await dokumanlar.Content.ReadAsStringAsync())), "__RequestVerificationToken"},
            {new ByteArrayContent(SonKopyaBelgeTests.GecerliOrnekPdf()), "file", "sentetik.pdf"}
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, "/GenelBelgeYukleme/Yukle") { Content = blockedUpload };
        request.Headers.Accept.ParseAdd("application/json");
        using var uploadResponse = await stagingKoordinator.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, uploadResponse.StatusCode);
        Assert.Contains("\"kaydedildi\":false", await uploadResponse.Content.ReadAsStringAsync());
        Assert.Equal(belgeSayisi, await db.Belgeler.CountAsync());
        Assert.Equal(HttpStatusCode.OK, (await stagingKoordinator.GetAsync(formRoute)).StatusCode);
    }
}
