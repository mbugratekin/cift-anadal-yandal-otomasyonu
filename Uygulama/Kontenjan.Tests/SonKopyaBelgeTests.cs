using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Xml.Linq;
using CapYandal.Web.Data.Entities;
using CapYandal.Web.Services.Belgeler;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CapYandal.Tests;

public sealed class SonKopyaBelgeTests
{
    [Theory]
    [InlineData("Production", false)]
    [InlineData("Production", true)]
    [InlineData("Staging", false)]
    public async Task TaramaYoksaYuklemeKapanirIsciVarsaDosyaKarantinayaGirer(string ortam, bool isciVar)
    {
        var klasor = Directory.CreateTempSubdirectory("CapYandal_SunumBelge_");
        try
        {
            using var uygulama = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(ortam);
                builder.UseSetting("ConnectionStrings:CapYandal",
                    "Server=localhost,1;Database=CapYandal_SunumBelgeTest;Integrated Security=true");
                builder.UseSetting("Depolama:KokDizin", klasor.FullName);
                if (isciVar)
                    builder.UseSetting("BelgeTaramasi:IsciAnahtariSha256", new string('A', 64));
                builder.UseSetting("EpostaGonderimi:Etkin", "false");
            });
            var depo = uygulama.Services.GetRequiredService<BelgeDeposu>();
            var pdf = GecerliOrnekPdf();
            using var kaynak = new MemoryStream(pdf);
            var dosya = new FormFile(kaynak, 0, pdf.Length, "file", "sunum.pdf");
            if (!isciVar)
            {
                await Assert.ThrowsAsync<IOException>(() => depo.KaydetAsync(dosya));
                return;
            }

            var kayit = await depo.KaydetAsync(dosya);
            Assert.StartsWith("q", kayit.Anahtar);
            Assert.Equal(pdf, await File.ReadAllBytesAsync(
                Path.Combine(klasor.FullName, "GenelBelgeler", "Karantina", kayit.Anahtar)));
            using var client = uygulama.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/ic-tarama/bekleyen")).StatusCode);
        }
        finally
        {
            klasor.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("wwwroot")]
    [InlineData("wwwroot/Belgeler")]
    [InlineData(".")]
    public void OzelDepoIleWebKokuOrtusemez(string goreliDepo)
    {
        var testKoku = Path.Combine(Path.GetTempPath(), "CapYandal_OpDepo_" + Guid.NewGuid().ToString("N"));
        var web = Path.Combine(testKoku, "wwwroot");
        var depo = Path.GetFullPath(Path.Combine(testKoku, goreliDepo));

        Assert.Throws<ArgumentException>(() => new BelgeDeposu(depo, web));
        Assert.False(Directory.Exists(testKoku));
    }

    [Theory]
    [InlineData("stream: OK\0", true)]
    [InlineData("stream: harmless-test-marker FOUND\0", false)]
    [InlineData("stream: scanner unavailable ERROR\0", false)]
    [InlineData("stream: OK", false)]
    public async Task YalnizTamVeTemizYanittanSonraDosyaYayimlanir(string yanit, bool yayimlanir)
    {
        var bytes = GecerliOrnekPdf(); // Zararsız, yalnız bu aktarım sınamasına ait geçerli PDF.
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var ack = SahteTarayici(listener, bytes, yanit, limit.Token);
        var clamd = new YerelClamAvTaramasi(((IPEndPoint)listener.LocalEndpoint).Port,
            NullLogger<YerelClamAvTaramasi>.Instance);
        var folder = Path.Combine(Path.GetTempPath(), "cap-guvenlik-" + Guid.NewGuid().ToString("N"));
        var vault = Path.Combine(folder, "vault");
        try
        {
            var store = new BelgeDeposu(vault, Path.Combine(folder, "wwwroot"), new(clamd, taramaZorunlu: true));
            using var source = new MemoryStream(bytes);
            var file = new FormFile(source, 0, bytes.Length, "file", "ornek.pdf");
            if (yayimlanir)
            {
                var stored = await store.KaydetAsync(file, limit.Token);
                Assert.Single(Directory.GetFiles(vault));
                store.Kaldir(stored.Anahtar);
            }
            else
            {
                var failure = await Record.ExceptionAsync(() => store.KaydetAsync(file, limit.Token));
                Assert.True(failure is InvalidDataException or IOException, failure?.GetType().Name);
            }
            await ack;
            Assert.Empty(Directory.GetFiles(vault));
        }
        finally
        {
            listener.Stop();
            if (Directory.Exists(vault) && !Directory.EnumerateFileSystemEntries(vault).Any()) Directory.Delete(vault);
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        }
    }

    [Fact]
    public async Task CanliIcinTarayiciYokkenDepoyaDosyaGirmez()
    {
        var folder = Path.Combine(Path.GetTempPath(), "cap-guvenlik-" + Guid.NewGuid().ToString("N"));
        var vault = Path.Combine(folder, "vault");
        var store = new BelgeDeposu(vault, Path.Combine(folder, "wwwroot"), new(taramaZorunlu: true));
        try
        {
            var bytes = GecerliOrnekPdf();
            using var source = new MemoryStream(bytes);
            await Assert.ThrowsAsync<IOException>(() => store.KaydetAsync(new FormFile(source, 0, bytes.Length, "file", "ornek.pdf")));
            Assert.Empty(Directory.GetFiles(vault));
        }
        finally
        {
            if (Directory.Exists(vault) && !Directory.EnumerateFileSystemEntries(vault).Any()) Directory.Delete(vault);
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        }
    }

    [Fact]
    public void Form01TumDersleriIkiSayfadaVeDogruYariyillaYazar()
    {
        var courses = Enumerable.Range(1, 15).Select(i => new Form01Dersi($"TEST{i:00}", $"Örnek ders {i}", 4.5m)).ToArray();
        var bytes = Form01Belgesi.Olustur("000000041", "Örnek Öğrenci", "Makine Mühendisliği", "Bilgisayar Mühendisliği",
            2031, AkademikYariyil.Bahar, courses);
        if (Environment.GetEnvironmentVariable("CAPYANDAL_FORM01_KABUL_DOSYASI") is { } ornek)
            File.WriteAllBytes(ornek, bytes);
        using var source = new MemoryStream(bytes);
        using var zip = new ZipArchive(source, ZipArchiveMode.Read);
        using var part = Assert.IsType<ZipArchiveEntry>(zip.GetEntry("word/document.xml")).Open();
        var doc = XDocument.Load(part);
        XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        XNamespace w14 = "http://schemas.microsoft.com/office/word/2010/wordml";
        var tables = doc.Root!.Element(w + "body")!.Elements(w + "tbl").ToArray();
        Assert.Equal(2, tables.Length);
        foreach (var table in tables)
        {
            Assert.Contains("000000041", table.Value);
            Assert.Contains("2031–2032", table.Value);
            Assert.Contains("4,5", table.Value);
            Assert.Equal(new[] { "0", "1" }, table.Descendants(w14 + "checked").Select(x => x.Attribute(w14 + "val")!.Value));
        }
        foreach (var course in courses)
            Assert.Single(doc.Descendants(w + "t"), t => t.Value == course.Kod);
        Assert.Equal(4, doc.Descendants(w + "sdtPr").Select(p => p.Element(w + "id")!.Attribute(w + "val")!.Value).Distinct().Count());
    }

    [Fact]
    public async Task GecerliPdfKabulEdilirVeYapisalBozukPdfReddedilir()
    {
        var valid = GecerliOrnekPdf();
        using var okStream = new MemoryStream(valid);
        var okResult = await BelgeDosyaOkuyucu.OkuAsync(new FormFile(okStream, 0, valid.Length, "file", "gecerli.pdf"));
        Assert.True(okResult.Basarili);
        Assert.Equal("application/pdf", okResult.GuvenliMime);

        byte[][] bozuklar =
        [
            "%PDF-1.7\n%%EOF"u8.ToArray(),
            "%PDF-1.7\nbozuk-icerik\n%%EOF"u8.ToArray(),
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\nxref\n0 2\n0000000000 65535 f \ntrailer\n<< /Size 2 /Root 1 0 R >>\nstartxref\n999999\n%%EOF\n"u8.ToArray(),
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog >>\nendobj\nxref\n0 2\n0000000000 65535 f \ntrailer\n<< /Size 2 >>\nstartxref\n46\n%%EOF\n"u8.ToArray(),
            valid[..(valid.Length - 12)],
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Count 0 >>\nendobj\nxref\n0 3\n0000000000 65535 f \n0000000009 00000 n \n0000000058 00000 n \ntrailer\n<< /Size 3 /Root 1 0 R /Encrypt 4 0 R >>\nstartxref\n103\n%%EOF\n"u8.ToArray()
        ];

        foreach (var bozuk in bozuklar)
        {
            using var badStream = new MemoryStream(bozuk);
            var res = await BelgeDosyaOkuyucu.OkuAsync(new FormFile(badStream, 0, bozuk.Length, "file", "bozuk.pdf"));
            Assert.False(res.Basarili);
            Assert.Equal("PDF biçimi doğrulanamadı.", res.Hata);
        }
    }

    internal static byte[] GecerliOrnekPdf(string? kontrolIsareti = null)
    {
        var sb = new StringBuilder();
        sb.Append("%PDF-1.4\n");
        if (kontrolIsareti is not null) sb.Append('%').Append(kontrolIsareti).Append('\n');
        var offsets = new List<int>();
        void Obj(int id, string body)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(sb.ToString()));
            sb.Append($"{id} 0 obj\n{body}\nendobj\n");
        }
        Obj(1, "<< /Type /Catalog /Pages 2 0 R >>");
        Obj(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Obj(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] >>");
        var xrefStart = Encoding.ASCII.GetByteCount(sb.ToString());
        sb.Append("xref\n");
        sb.Append($"0 {offsets.Count + 1}\n");
        sb.Append("0000000000 65535 f \n");
        foreach (var off in offsets)
            sb.Append($"{off:D10} 00000 n \n");
        sb.Append($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\n");
        sb.Append($"startxref\n{xrefStart}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    private static async Task SahteTarayici(TcpListener listener, byte[] expected, string answer, CancellationToken ct)
    {
        using var client = await listener.AcceptTcpClientAsync(ct);
        using var stream = client.GetStream();
        var command = new byte[10];
        await stream.ReadExactlyAsync(command, ct);
        Assert.Equal("zINSTREAM\0", Encoding.ASCII.GetString(command));
        var prefix = new byte[4];
        using var data = new MemoryStream();
        while (true)
        {
            await stream.ReadExactlyAsync(prefix, ct);
            var length = BinaryPrimitives.ReadInt32BigEndian(prefix);
            if (length == 0) break;
            Assert.InRange(length, 1, expected.Length);
            var chunk = new byte[length];
            await stream.ReadExactlyAsync(chunk, ct);
            data.Write(chunk);
        }
        Assert.Equal(expected, data.ToArray());
        await stream.WriteAsync(Encoding.ASCII.GetBytes(answer), ct);
    }
}
