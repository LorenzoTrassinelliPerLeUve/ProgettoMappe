using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using ProgettoMappe.Api.AccessoUnico;
using ProgettoMappe.Infrastructure.Repositories;
using ProgettoMappe.Web.Accesso;
using ProgettoMappe.Web.ApiBoss;
using Xunit;

namespace ProgettoMappe.Api.Tests;

/// <summary>Task #479: il client di servizio del boss (client_credentials, agisce come una persona) e le sue regole di sola lettura.</summary>
public sealed class ApiBossTests : IDisposable
{
    private const int Proprietario = 10058;
    private const string Email = "proprietario@esempio.it";

    private readonly string _cartella = Path.Combine(Path.GetTempPath(), "mappe-boss-" + Guid.NewGuid().ToString("N"));

    public ApiBossTests() => Directory.CreateDirectory(_cartella);

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(_cartella, true);
    }

    private sealed class Finto : IUtentiRepository, IPermessiRepository, IAccessoUnicoRepository
    {
        public bool Attivo { get; set; } = true;

        public Task<IReadOnlyList<CredenzialiUtente>> GetCredenzialiAsync(string loginName, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<CredenzialiUtente>>([]);

        public Task<PermessiUtente?> GetPermessiAsync(int idUtente, CancellationToken ct = default) =>
            Task.FromResult<PermessiUtente?>(new PermessiUtente(idUtente, true, true, true, false, false, null, new HashSet<string> { "RILIEVI" }));

        public Task<AnagraficaUtente?> GetAnagraficaAsync(int idUtente, CancellationToken ct = default) =>
            Task.FromResult<AnagraficaUtente?>(Attivo && idUtente == Proprietario ? new AnagraficaUtente(idUtente, Email, "Lorenzo", "T", true) : null);

        public Task<IReadOnlyList<AziendaUtente>> GetAziendeAsync(int idUtente, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AziendaUtente>>([]);

        public Task<IReadOnlyList<AbilitazionePersonale>> GetAbilitazioniPersonaliAsync(int idUtente, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AbilitazionePersonale>>([]);

        public Task<AbilitazionePersonale?> GetAbilitazionePersonaleAsync(int id, CancellationToken ct = default) =>
            Task.FromResult<AbilitazionePersonale?>(null);

        public Task<IReadOnlySet<string>> GetCodiciAbilitazioneAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlySet<string>>(new HashSet<string>());

        public Task<bool> EsisteLoginAsync(string loginName, CancellationToken ct = default) => Task.FromResult(false);

        public Task<bool> AbbinatoAsync(int idUtente, int idEnte, CancellationToken ct = default) => Task.FromResult(false);
    }

    private WebApplicationFactory<AccessoUnicoOptions> Avvia(Finto finto, bool abilitata = true) =>
        new WebApplicationFactory<AccessoUnicoOptions>().WithWebHostBuilder(b =>
        {
            b.UseSetting("AccessoUnico:Database", Path.Combine(_cartella, "accesso.db"));
            b.UseSetting("AccessoUnico:FileSegreti", Path.Combine(_cartella, "segreti.json"));
            b.UseSetting("AccessoUnico:ChiavePrivata", Path.Combine(_cartella, "chiave.pem"));
            b.UseSetting("AccessoUnico:App:boss:Nome", "Boss");
            b.UseSetting("AccessoUnico:App:boss:AgisceCome", Proprietario.ToString());
            b.UseSetting("AccessoUnico:App:boss:Abilitata", abilitata ? "true" : "false");
            b.ConfigureTestServices(s =>
            {
                s.AddSingleton<IUtentiRepository>(finto);
                s.AddSingleton<IPermessiRepository>(finto);
                s.AddSingleton<IAccessoUnicoRepository>(finto);
            });
        });

    private string Segreto() =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(_cartella, "segreti.json")))!["boss"];

    private static Task<HttpResponseMessage> ChiediTokenAsync(HttpClient client, string segreto) =>
        client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials", ["client_id"] = "boss", ["client_secret"] = segreto, ["scope"] = OidcPerleuve.ScopoLettura,
        }));

    [Fact]
    public async Task Client_credentials_da_un_token_come_il_proprietario_che_il_Web_puo_verificare()
    {
        var finto = new Finto();
        await using var api = Avvia(finto);
        var client = api.CreateClient();

        var risposta = await ChiediTokenAsync(client, Segreto());
        var testo = await risposta.Content.ReadAsStringAsync();
        Assert.True(risposta.IsSuccessStatusCode, testo);
        var token = JsonDocument.Parse(testo).RootElement.GetProperty("access_token").GetString()!;
        var jwt = new JsonWebToken(token);
        Assert.Equal(Proprietario.ToString(), jwt.Subject);
        Assert.Equal("boss", jwt.GetClaim(OidcPerleuve.ClaimVia).Value);
        Assert.Equal(OidcPerleuve.ScopoLettura, jwt.GetClaim("scope").Value);
        Assert.False(jwt.TryGetClaim("aziende", out _));

        using var verifica = new HttpRequestMessage(HttpMethod.Get, "/api/accesso/servizio");
        verifica.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var chi = await client.SendAsync(verifica);
        Assert.Equal(HttpStatusCode.OK, chi.StatusCode);
        var dati = JsonDocument.Parse(await chi.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(Proprietario, dati.GetProperty("idUtente").GetInt32());
        Assert.Equal("boss", dati.GetProperty("app").GetString());

        // La persona non è più attiva in 4Grapes: il token non vale più.
        finto.Attivo = false;
        using var dopo = new HttpRequestMessage(HttpMethod.Get, "/api/accesso/servizio");
        dopo.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(dopo)).StatusCode);
    }

    [Fact]
    public async Task Segreto_sbagliato_o_token_mancante_non_entrano()
    {
        await using var api = Avvia(new Finto());
        var client = api.CreateClient();
        Assert.False((await ChiediTokenAsync(client, "sbagliato")).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/accesso/servizio")).StatusCode);
    }

    [Fact]
    public async Task Client_revocato_non_ottiene_token()
    {
        await using (var prima = Avvia(new Finto()))
            Assert.True((await ChiediTokenAsync(prima.CreateClient(), Segreto())).IsSuccessStatusCode);

        await using var dopo = Avvia(new Finto(), abilitata: false);
        Assert.False((await ChiediTokenAsync(dopo.CreateClient(), Segreto())).IsSuccessStatusCode);
    }

    [Fact]
    public void Segreto_di_un_app_nuova_nel_primo_file_scrivibile_se_il_primo_si_puo_solo_leggere()
    {
        // L'anteprima: prima la copia di produzione (solo lettura), poi la cartella dati del progetto.
        var solaLettura = Path.Combine(_cartella, "produzione");
        var scrivibile = Path.Combine(_cartella, "progetto");
        Directory.CreateDirectory(solaLettura);
        Directory.CreateDirectory(scrivibile);
        var primo = Path.Combine(solaLettura, "accesso-app.json");
        File.WriteAllText(primo, """{"mappe":"segreto-di-mappe"}""");
        File.SetUnixFileMode(primo, UnixFileMode.UserRead);
        File.SetUnixFileMode(solaLettura, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            var opzioni = new AccessoUnicoOptions { FileSegreti = $"{primo};{Path.Combine(scrivibile, "accesso-app.json")}" };
            opzioni.App["mappe"] = new AppEsternaOptions();
            opzioni.App["boss"] = new AppEsternaOptions { AgisceCome = Proprietario };
            var segreti = new SegretiApp(Microsoft.Extensions.Options.Options.Create(opzioni),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<SegretiApp>.Instance);

            Assert.Equal("segreto-di-mappe", segreti.Di("mappe"));
            var boss = segreti.Di("boss");
            Assert.Equal(64, boss?.Length);
            Assert.Equal("""{"mappe":"segreto-di-mappe"}""", File.ReadAllText(primo));
            var secondo = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(scrivibile, "accesso-app.json")))!;
            Assert.Equal(boss, secondo["boss"]);
            Assert.False(secondo.ContainsKey("mappe"));

            // Al riavvio il segreto resta lo stesso.
            Assert.Equal(boss, new SegretiApp(Microsoft.Extensions.Options.Options.Create(opzioni),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<SegretiApp>.Instance).Di("boss"));
        }
        finally
        {
            File.SetUnixFileMode(solaLettura, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.SetUnixFileMode(primo, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    [Fact]
    public void Il_client_di_servizio_ha_solo_client_credentials_e_lo_scopo_di_lettura()
    {
        var descrittore = RegistrazioneApp.Descrittore("boss", new AppEsternaOptions { AgisceCome = Proprietario }, "segreto")!;
        Assert.Equal(3, descrittore.Permissions.Count);
        Assert.Contains(OpenIddict.Abstractions.OpenIddictConstants.Permissions.GrantTypes.ClientCredentials, descrittore.Permissions);
        Assert.DoesNotContain(OpenIddict.Abstractions.OpenIddictConstants.Permissions.Endpoints.Authorization, descrittore.Permissions);
        Assert.Null(RegistrazioneApp.Descrittore("boss", new AppEsternaOptions { AgisceCome = Proprietario }, null));
        Assert.Null(RegistrazioneApp.Descrittore("boss", new AppEsternaOptions { AgisceCome = Proprietario, Abilitata = false }, "segreto"));
    }

    [Fact]
    public async Task L_Api_rifiuta_le_scritture_che_arrivano_per_conto_del_boss()
    {
        await using var api = Avvia(new Finto());
        var client = api.CreateClient();
        using var scrittura = new HttpRequestMessage(HttpMethod.Post, "/api/portale/concimazioni/unita") { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
        scrittura.Headers.Add("X-Mappe-Via", "boss");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(scrittura)).StatusCode);
    }

    /// <summary>L'Api finta per il Web: «buono» è un token del boss, il resto no.</summary>
    private sealed class VerificaFinta : HttpMessageHandler
    {
        public List<string?> Via { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage richiesta, CancellationToken ct)
        {
            Via.Add(richiesta.Headers.TryGetValues("X-Mappe-Via", out var v) ? v.Single() : null);
            return Task.FromResult(richiesta.Headers.Authorization?.Parameter == "buono"
                ? new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($$"""{"idUtente":{{Proprietario}},"email":"{{Email}}","nome":"Lorenzo T","app":"boss"}""",
                        Encoding.UTF8, "application/json"),
                }
                : new HttpResponseMessage(HttpStatusCode.Unauthorized));
        }
    }

    private static HttpClient Web(VerificaFinta api) =>
        new WebApplicationFactory<AccessoOptions>().WithWebHostBuilder(b => b
            .UseSetting("Accesso:Abilitato", "true")
            .UseSetting("Accesso:AccessoUnico:Abilitato", "false")
            .ConfigureTestServices(s => s.AddHttpClient("accesso-servizio").ConfigurePrimaryHttpMessageHandler(() => api)))
            .CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });

    private static HttpRequestMessage Richiesta(HttpMethod metodo, string percorso, string? token)
    {
        var r = new HttpRequestMessage(metodo, percorso);
        if (token is not null)
            r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return r;
    }

    [Fact]
    public async Task Il_Web_accetta_il_token_del_boss_solo_sulle_sue_rotte_e_solo_in_lettura()
    {
        var api = new VerificaFinta();
        var web = Web(api);

        var io = await web.SendAsync(Richiesta(HttpMethod.Get, "/api-boss/io", "buono"));
        Assert.Equal(HttpStatusCode.OK, io.StatusCode);
        var dati = JsonDocument.Parse(await io.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(Proprietario, dati.GetProperty("idUtente").GetInt32());
        Assert.Equal("boss", dati.GetProperty("via").GetString());

        Assert.Equal(HttpStatusCode.Unauthorized, (await web.SendAsync(Richiesta(HttpMethod.Get, "/api-boss/io", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await web.SendAsync(Richiesta(HttpMethod.Get, "/api-boss/io", "falso"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await web.SendAsync(Richiesta(HttpMethod.Post, "/api-boss/io", "buono"))).StatusCode);
        // Le pagine restano del login di sempre: il token del boss non apre il portale.
        var pagina = await web.SendAsync(Richiesta(HttpMethod.Get, "/portale", "buono"));
        Assert.Equal(HttpStatusCode.Redirect, pagina.StatusCode);
        Assert.Equal("/accesso", pagina.Headers.Location!.AbsolutePath);
        // Un token verificato resta in memoria un minuto: una chiamata sola all'Api per «buono».
        await web.SendAsync(Richiesta(HttpMethod.Get, "/api-boss/io", "buono"));
        Assert.Equal(2, api.Via.Count);
    }

    [Fact]
    public async Task Senza_il_token_del_boss_le_rotte_api_boss_sono_chiuse_anche_col_login_spento()
    {
        var web = new WebApplicationFactory<AccessoOptions>().WithWebHostBuilder(b => b.UseSetting("Accesso:Abilitato", "false"))
            .CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
        Assert.Equal(HttpStatusCode.Unauthorized, (await web.GetAsync("/api-boss/aziende")).StatusCode);
    }

    [Theory]
    [InlineData("GET", "/api-boss/aziende", true)]
    [InlineData("GET", "/report-fine-stagione/powerpoint", true)]
    [InlineData("GET", "/report-fine-stagione-2/425/2026/Report.html", true)]
    [InlineData("GET", "/portale/rilievi/excel", true)]
    [InlineData("POST", "/api-boss/aziende", false)]
    [InlineData("GET", "/portale", false)]
    [InlineData("GET", "/_blazor", false)]
    [InlineData("GET", "/report-settimanale/prepara", false)]
    public void Il_Web_lascia_al_boss_solo_le_letture_previste(string metodo, string percorso, bool ammessa) =>
        Assert.Equal(ammessa, AccessoServizio.Ammessa(metodo, new PathString(percorso)));

    [Fact]
    public void Fine_stagione_in_JSON_testo_senza_HTML_e_slide_in_ordine_di_catalogo()
    {
        Assert.Equal("Annata 2026: piogge 120 mm e caldo", RotteBoss.Testo("<section><h2>Annata 2026:</h2>\n<p>piogge&nbsp;120 mm <b>e</b> caldo</p><script>x()</script></section>"));
        var slide = new Dictionary<int, ProgettoMappe.Web.ReportFineStagione2.SlidePronta>
        {
            [81] = new(81, "<p>Fonti</p>", new Dictionary<string, object>(), null),
            [1] = new(1, "<h1>Copertina</h1>", new Dictionary<string, object> { ["g1"] = new[] { 1, 2 } }, "4Grapes"),
        };
        var dati = new ProgettoMappe.Web.ReportFineStagione.DatiFineStagione("Cantina Uno", 2026, null, null, null);
        var json = JsonDocument.Parse(JsonSerializer.Serialize(RotteBoss.DatiFineStagione(dati, slide))).RootElement;
        Assert.Equal(2026, json.GetProperty("annata").GetInt32());
        var numeri = json.GetProperty("slide").EnumerateArray().Select(s => s.GetProperty("numero").GetInt32()).ToList();
        Assert.Equal([1, 81], numeri);
        Assert.Equal("Copertina", json.GetProperty("slide")[0].GetProperty("testo").GetString());
        Assert.Equal(2, json.GetProperty("slide")[0].GetProperty("dati").GetProperty("g1").GetArrayLength());
    }

    [Theory]
    [InlineData("indicatori", true)]
    [InlineData("rilievi/esporta", true)]
    [InlineData("asportazioni", true)]
    [InlineData("concimazioni/resoconto", true)]
    [InlineData("dashboard-nutrizione", true)]
    [InlineData("vigneti/esporta", true)]
    [InlineData("utenti", false)]
    [InlineData("utenti/5", false)]
    [InlineData("abilitazioni", false)]
    [InlineData("notifiche", false)]
    [InlineData("account", false)]
    [InlineData("bollettini/archivio", false)]
    public void Portale_solo_le_sezioni_di_lettura(string percorso, bool ammesso) =>
        Assert.Equal(ammesso, RotteBoss.PortaleAmmesso(percorso));
}
