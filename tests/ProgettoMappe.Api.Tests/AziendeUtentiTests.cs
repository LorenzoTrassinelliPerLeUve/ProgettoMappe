using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ProgettoMappe.Api.Portale;
using ProgettoMappe.Api.Servizi;
using ProgettoMappe.Contracts;
using ProgettoMappe.Infrastructure.Repositories;
using ProgettoMappe.Infrastructure.Repositories.InMemory;
using Xunit;

namespace ProgettoMappe.Api.Tests;

/// <summary>
/// Task #499 (punti 1 e 3 della revisione #497): i clienti (abbonati, consulenza) vedono e cambiano solo le aziende abbinate,
/// gli interni tutte. Dati di prova: aziende 1 e 2 nel gruppo 1; utente 2 abbonato e 1 in consulenza abbinati solo alla 1,
/// 3 account non attivo, 5 interno.
/// </summary>
public class AziendeUtentiTests
{
    private sealed class CategorieFinte : ICategorieUtentiRepository
    {
        public Task<SegnaliCategoria?> GetSegnaliAsync(int idUtente, IReadOnlyCollection<int> gruppiConsulenza, CancellationToken ct = default) =>
            Task.FromResult<SegnaliCategoria?>(idUtente is >= 1 and <= 5
                ? new(idUtente, $"u{idUtente}@cantina.it", idUtente == 5, idUtente == 1, idUtente == 2, null, idUtente != 3)
                : null);

        public Task<string> GetCategoriaAsync(int idUtente, CancellationToken ct = default) => Task.FromResult(idUtente switch
        {
            1 => CategorieUtente.Consulenza,
            2 => CategorieUtente.Abbonato,
            5 => CategorieUtente.Interno,
            _ => CategorieUtente.Dormiente,
        });
    }

    /// <summary>Le aziende abbinate: la 1 agli utenti 1 e 2 (reimplementa l'interfaccia per cambiare un metodo solo).</summary>
    private sealed class LetturePortaleFinte : InMemoryLetturePortale, ILetturePortale
    {
        public new Task<IReadOnlyList<AziendaPortaleDto>> AziendeAbbinateAsync(int idUtente, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AziendaPortaleDto>>(idUtente is 1 or 2 ? [new(1, "Azienda 1")] : []);
    }

    private static WebApplicationFactory<ChiaveApiOptions> Api(bool utenteObbligatorio = false) =>
        new WebApplicationFactory<ChiaveApiOptions>().WithWebHostBuilder(b =>
        {
            b.UseSetting(ControlloAziende.ChiaveUtenteObbligatorio, utenteObbligatorio ? "true" : "false");
            b.ConfigureTestServices(s =>
            {
                s.AddSingleton<ICategorieUtentiRepository, CategorieFinte>();
                s.AddScoped<ILetturePortale, LetturePortaleFinte>();
            });
        });

    private static HttpClient Client(WebApplicationFactory<ChiaveApiOptions> api, int? utente) =>
        utente is { } id ? PortaleDifesaTests.Client(api, id) : api.CreateClient();

    private static StringContent Json(string testo) => new(testo, System.Text.Encoding.UTF8, "application/json");

    [Theory]
    [InlineData(2, new[] { 1 })]
    [InlineData(1, new[] { 1 })]
    [InlineData(3, new int[0])]
    [InlineData(5, new[] { 1, 2 })]
    [InlineData(null, new[] { 1, 2 })]
    public async Task ElencoDelleAziende_SoloQuelleDellUtente(int? utente, int[] attese)
    {
        await using var api = Api();
        var aziende = await Client(api, utente).GetFromJsonAsync<List<AziendaDto>>("api/aziende");
        Assert.Equal(attese, aziende!.Select(a => a.Id).Order());

        var riepilogo = await Client(api, utente).GetFromJsonAsync<RiepilogoAziendeDto>("api/aziende/riepilogo");
        Assert.Equal(attese, riepilogo!.Aziende.Select(a => a.Id).Order());

        var gruppi = await Client(api, utente).GetFromJsonAsync<List<GruppoDto>>("api/gruppi");
        Assert.All(gruppi!, g => Assert.All(g.AziendeIds, id => Assert.Contains(id, attese)));
    }

    [Theory]
    [InlineData("api/aziende/2/vigneti")]
    [InlineData("api/aziende/2/indici-bigot")]
    [InlineData("api/aziende/2/vigneti/esporta?formato=geojson")]
    [InlineData("api/aziende/2/filari")]
    [InlineData("api/aziende/2/report-settimanale/rilievi?da=2026-01-01&a=2026-02-01")]
    [InlineData("api/bilancio-idrico/aziende/2/stato")]
    [InlineData("api/reportistica/rs/aziende/2/edizioni/2026-45")]
    [InlineData("api/report-analisi-suolo/aziende/2")]
    [InlineData("api/indice-bigot/obiettivi?anno=2026&azienda=2")]
    public async Task Lettura_DiUnAziendaNonSua_NonTrovata(string indirizzo)
    {
        await using var api = Api();

        foreach (var cliente in new[] { 1, 2, 3 })
        {
            var risposta = await Client(api, cliente).GetAsync(indirizzo);
            Assert.Equal(HttpStatusCode.NotFound, risposta.StatusCode);
            Assert.Equal(AziendeUtenti.MessaggioNonTua, await risposta.Content.ReadAsStringAsync());
        }

        // L'interno e la richiesta senza utente passano il controllo (poi decide il controller).
        foreach (var utente in new int?[] { 5, null })
        {
            var risposta = await Client(api, utente).GetAsync(indirizzo);
            Assert.NotEqual(AziendeUtenti.MessaggioNonTua, await risposta.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task Lettura_DellaSuaAzienda_Passa()
    {
        await using var api = Api();
        var risposta = await Client(api, 2).GetAsync("api/aziende/1/vigneti");
        Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
    }

    [Fact]
    public async Task Scritture_DiUnAbbonatoSuUnAziendaNonSua_Rifiutate()
    {
        await using var api = Api();
        var abbonato = Client(api, 2);
        var corpo = Json("""{"autore":"u2","dati":{}}""");

        var rifiutate = new[]
        {
            await abbonato.PutAsync("api/bilancio-idrico/aziende/2/configurazione/stile", corpo),
            await abbonato.PutAsync("api/reportistica/rs/aziende/2/edizioni/2026-45/stato", Json("""{"stato":"Pubblicato","autore":"u2"}""")),
            await abbonato.PostAsync("api/aziende/2/vigneti/10/filari/genera", Json("{}")),
            await abbonato.PutAsync("api/aziende/2/vigneti/10/filari", Json("{}")),
        };
        Assert.All(rifiutate, r => Assert.Equal(HttpStatusCode.NotFound, r.StatusCode));

        // Obiettivi: l'azienda sta nel corpo, la controlla il controller.
        var obiettivo = await abbonato.PutAsJsonAsync("api/indice-bigot/obiettivi",
            new SalvaObiettivoBigotDto(2, 0, 2026, "SFE", 2, 2.7, 3.5, "u2"));
        Assert.Equal(HttpStatusCode.NotFound, obiettivo.StatusCode);

        // La sua azienda: il controllo per azienda non lo ferma.
        var sua = await abbonato.PutAsync("api/bilancio-idrico/aziende/1/configurazione/stile", corpo);
        Assert.NotEqual(AziendeUtenti.MessaggioNonTua, await sua.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("POST", "api/statistiche/ricarica")]
    [InlineData("POST", "api/indici-bigot/ricarica")]
    [InlineData("POST", "api/fenologia/previsioni/ricalcola")]
    [InlineData("POST", "api/bilancio-idrico/ricalcolo")]
    [InlineData("GET", "api/report-settimanale-laore/luoghi")]
    public async Task RotteDiTutteLeAziende_SoloInterni(string metodo, string indirizzo)
    {
        await using var api = Api();

        var abbonato = await Client(api, 2).SendAsync(new HttpRequestMessage(new HttpMethod(metodo), indirizzo));
        Assert.Equal(HttpStatusCode.Forbidden, abbonato.StatusCode);
        Assert.Equal(ControlloAziende.MessaggioSoloInterni, await abbonato.Content.ReadAsStringAsync());

        var interno = await Client(api, 5).SendAsync(new HttpRequestMessage(new HttpMethod(metodo), indirizzo));
        Assert.NotEqual(ControlloAziende.MessaggioSoloInterni, await interno.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ModelloDelBilancio_ComuneATutti_SoloInterni()
    {
        await using var api = Api();
        var risposta = await Client(api, 2).PutAsync("api/bilancio-idrico/aziende/1/configurazione/modello",
            Json("""{"autore":"u2","dati":{}}"""));
        Assert.Equal(HttpStatusCode.Forbidden, risposta.StatusCode);
        Assert.Equal(ControlloAziende.MessaggioSoloInterni, await risposta.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ScritturaSenzaUtente_ConUtenteObbligatorio_Rifiutata()
    {
        await using var api = Api(utenteObbligatorio: true);
        var risposta = await Client(api, null).PutAsync("api/bilancio-idrico/aziende/1/configurazione/stile",
            Json("""{"autore":"x","dati":{}}"""));
        Assert.Equal(HttpStatusCode.Unauthorized, risposta.StatusCode);
        Assert.Equal(ControlloAziende.MessaggioSenzaUtente, await risposta.Content.ReadAsStringAsync());

        // Le letture senza utente restano come prima.
        Assert.Equal(HttpStatusCode.OK, (await Client(api, null).GetAsync("api/aziende")).StatusCode);
    }

    [Theory]
    [InlineData("/api/aziende/12/vigneti", "", 12)]
    [InlineData("/api/aziende/12", "", 12)]
    [InlineData("/api/aziende/riepilogo", "", null)]
    [InlineData("/api/bilancio-idrico/aziende/7/stato", "", 7)]
    [InlineData("/api/reportistica/rfs/aziende/9/edizioni/2025", "", 9)]
    [InlineData("/api/report-analisi-suolo/aziende/3", "", 3)]
    [InlineData("/api/indice-bigot/obiettivi", "?anno=2026&azienda=4", 4)]
    [InlineData("/api/avvisi", "", null)]
    public void Azienda_DallaRottaODalParametro(string percorso, string query, int? attesa)
    {
        var contesto = new DefaultHttpContext();
        contesto.Request.Path = percorso;
        contesto.Request.QueryString = new QueryString(query);
        Assert.Equal(attesa, ControlloAziende.Azienda(contesto.Request));
    }

    private sealed class Eco : HttpMessageHandler
    {
        public HttpRequestMessage? Ricevuta { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage richiesta, CancellationToken ct)
        {
            Ricevuta = richiesta;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    private static async Task<string?> UtenteInviatoAsync(int? utenteEntrato, string? giaNellaRichiesta)
    {
        var contesto = new DefaultHttpContext();
        if (utenteEntrato is { } id)
        {
            contesto.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                [new System.Security.Claims.Claim(ProgettoMappe.Web.Portale.UtentePortale.ClaimIdUtente, id.ToString())], "prova"));
        }

        var eco = new Eco();
        var gestore = new ProgettoMappe.Web.Esperienze.UtenteVersoApi(new ProgettoMappe.Web.Esperienze.ServiziDelCircuito(),
            new HttpContextAccessor { HttpContext = contesto }) { InnerHandler = eco };
        using var client = new HttpClient(gestore);
        var richiesta = new HttpRequestMessage(HttpMethod.Get, "http://api/api/aziende");
        if (giaNellaRichiesta is not null)
        {
            richiesta.Headers.Add(ProgettoMappe.Web.Esperienze.RichiestaConUtente.Intestazione, giaNellaRichiesta);
        }

        await client.SendAsync(richiesta);
        return eco.Ricevuta!.Headers.TryGetValues(ProgettoMappe.Web.Esperienze.RichiestaConUtente.Intestazione, out var valori)
            ? string.Join(",", valori)
            : null;
    }

    [Fact]
    public async Task Web_OgniChiamataAllApi_PortaLUtenteEntrato()
    {
        Assert.Equal("42", await UtenteInviatoAsync(42, null));
        Assert.Equal("7", await UtenteInviatoAsync(42, "7")); // il Portale la mette già: resta quella
        Assert.Null(await UtenteInviatoAsync(null, null)); // accesso spento: come prima
    }

    [Theory]
    [InlineData("/api/portale/utente", false)]
    [InlineData("/api/accesso/token", false)]
    [InlineData("/api/app/prove-irroratrice", false)]
    [InlineData("/api/aziende", true)]
    public void SoloLeRotteDiMappe(string percorso, bool attesa) =>
        Assert.Equal(attesa, ControlloAziende.DiMappe(percorso));
}
