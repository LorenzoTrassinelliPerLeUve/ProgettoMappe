using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace ProgettoMappe.Api.Tests;

/// <summary>
/// Quello che serve ai contenitori (task #210): l'indirizzo di salute dei due programmi e le chiavi
/// del Web su una cartella (volume), così un nuovo avvio non butta fuori chi è entrato.
/// </summary>
public class ContenitoreTests
{
    [Fact]
    public async Task Salute_del_web_risponde_senza_login()
    {
        await using var web = new WebApplicationFactory<ProgettoMappe.Web.Accesso.AccessoOptions>()
            .WithWebHostBuilder(b => b.UseSetting("Accesso:Abilitato", "true"));
        var client = web.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var risposta = await client.GetAsync("/salute");

        Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
        Assert.Equal("ok", await risposta.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/_framework/blazor.web.js", "Development", HttpStatusCode.OK)]
    [InlineData("/_framework/blazor.server.js", "Development", HttpStatusCode.OK)]
    [InlineData("/css/app.css", "Production", HttpStatusCode.OK)]
    // Task #462 (12/12): in produzione /_framework/blazor.web.js non aveva una rotta e rimandava al login
    // (ReturnUrl=/_framework/blazor.web.js). Un file del framework senza rotta deve dire 404, non rimandare al login.
    [InlineData("/_framework/manca.js", "Production", HttpStatusCode.NotFound)]
    [InlineData("/_content/qualcosa/x.js", "Production", HttpStatusCode.NotFound)]
    public async Task File_statici_e_script_di_Blazor_senza_login(string percorso, string ambiente, HttpStatusCode atteso)
    {
        await using var web = new WebApplicationFactory<ProgettoMappe.Web.Accesso.AccessoOptions>()
            .WithWebHostBuilder(b => b.UseEnvironment(ambiente).UseSetting("Accesso:Abilitato", "true"));
        var client = web.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var risposta = await client.GetAsync(percorso);

        Assert.Equal(atteso, risposta.StatusCode);
    }

    [Fact]
    public async Task Salute_dei_dati_dice_che_l_api_non_risponde()
    {
        await using var web = new WebApplicationFactory<ProgettoMappe.Web.Accesso.AccessoOptions>()
            .WithWebHostBuilder(b => b.UseSetting("Accesso:Abilitato", "true").UseSetting("Api:BaseUrl", "http://127.0.0.1:1/"));
        var client = web.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var risposta = await client.GetAsync("/salute/dati");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, risposta.StatusCode);
        Assert.StartsWith("api non raggiungibile", await risposta.Content.ReadAsStringAsync());
    }

    [Fact]
    public void Salute_dei_dati_riconosce_la_chiave_rifiutata()
    {
        var testo = ProgettoMappe.Web.Services.SaluteDati.Descrivi(
            new HttpRequestException("403", null, HttpStatusCode.Forbidden));
        Assert.Contains("chiave rifiutata", testo);
        Assert.Contains("500", ProgettoMappe.Web.Services.SaluteDati.Descrivi(
            new HttpRequestException("500", null, HttpStatusCode.InternalServerError)));
    }

    [Fact]
    public async Task Salute_dell_api_risponde_senza_chiave()
    {
        await using var api = new WebApplicationFactory<ProgettoMappe.Api.Servizi.ChiaveApiOptions>()
            .WithWebHostBuilder(b => b.UseSetting("ChiaveApi:Valore", "segreta-di-prova"));
        var client = api.CreateClient();

        var salute = await client.GetAsync("/salute");
        var dati = await client.GetAsync("/api/aziende");

        Assert.Equal(HttpStatusCode.OK, salute.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, dati.StatusCode);
    }

    [Fact]
    public async Task Chiavi_del_web_nella_cartella_indicata()
    {
        var cartella = Path.Combine(Path.GetTempPath(), "mappe-chiavi-" + Guid.NewGuid().ToString("N"));
        try
        {
            await using var web = new WebApplicationFactory<ProgettoMappe.Web.Accesso.AccessoOptions>()
                .WithWebHostBuilder(b => b.UseSetting("DataProtection:Cartella", cartella)
                    .UseSetting("Accesso:AccessoUnico:Abilitato", "false")); // la pagina di login di Mappe, col modulo
            var client = web.CreateClient();

            // La pagina di login ha il modulo con l'antiforgery: la prima chiave nasce qui.
            var risposta = await client.GetAsync("/accesso");

            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            Assert.NotEmpty(Directory.GetFiles(cartella, "key-*.xml"));
        }
        finally
        {
            if (Directory.Exists(cartella))
                Directory.Delete(cartella, true);
        }
    }
}
