using System.Net.Http.Json;
using System.Text.Json;
using CapYandal.Web.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace CapYandal.Tests;

public sealed class TarayiciHataYanitiTests
{
    [Theory]
    [InlineData(404, "Sayfa bulunamadı")]
    [InlineData(413, "Gönderim çok büyük")]
    [InlineData(429, "Çok fazla istek")]
    public async Task TarayiciYanitiDurumuVeBasliklariKorur(int status, string title)
    {
        await using var app = await UygulamaBaslatAsync(status);
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Accept.ParseAdd("text/html");

        using var response = await client.SendAsync(request);

        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Contains($"<h1 id=\"hata-basligi\">{title}</h1>", await response.Content.ReadAsStringAsync());
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        if (status == 429) Assert.Equal(TimeSpan.FromSeconds(60), response.Headers.RetryAfter?.Delta);
    }

    [Theory]
    [InlineData("application/json", false, "application/json", true)]
    [InlineData("text/html", true, "text/plain", false)]
    public async Task MakineIstemcisiHtmlAlmazVeKisaTurkceYanitAlir(string accept, bool ajax, string expectedMime, bool json)
    {
        await using var app = await UygulamaBaslatAsync(413);
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/");
        request.Headers.Accept.ParseAdd(accept);
        if (ajax) request.Headers.Add("X-Requested-With", "XMLHttpRequest");

        using var response = await client.SendAsync(request);

        Assert.Equal(413, (int)response.StatusCode);
        Assert.Equal(expectedMime, response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("<html", raw, StringComparison.OrdinalIgnoreCase);
        if (json)
        {
            using var doc = JsonDocument.Parse(raw);
            Assert.Contains("sınırı aşıyor", doc.RootElement.GetProperty("hata").GetString());
        }
        else
        {
            Assert.Contains("sınırı aşıyor", raw);
        }
    }

    [Fact]
    public async Task DuzMakineIstegiBasliksizIseHtmlDonmez()
    {
        await using var app = await UygulamaBaslatAsync(413);
        using var client = app.GetTestClient();
        using var response = await client.PostAsync("/", content: null);

        Assert.Equal(413, (int)response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task VarOlanJsonGövdesiTarayiciIstegindeDeKorunur()
    {
        await using var app = await UygulamaBaslatAsync(404, yaziliYanit: true);
        using var client = app.GetTestClient();
        client.DefaultRequestHeaders.Accept.ParseAdd("text/html");

        using var response = await client.GetAsync("/");

        Assert.Equal(404, (int)response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Erişim yok.", body.GetProperty("hata").GetString());
    }

    private static async Task<WebApplication> UygulamaBaslatAsync(int status, bool yaziliYanit = false)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        var app = builder.Build();
        app.UseStatusCodePages(context => TarayiciHataYaniti.YazAsync(context.HttpContext));
        app.Run(context =>
        {
            context.Response.StatusCode = status;
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            if (status == 429) context.Response.Headers.RetryAfter = "60";
            return yaziliYanit ? context.Response.WriteAsJsonAsync(new { hata = "Erişim yok." }) : Task.CompletedTask;
        });
        await app.StartAsync();
        return app;
    }
}
