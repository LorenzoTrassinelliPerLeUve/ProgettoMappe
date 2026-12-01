using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using ProgettoMappe.Api.AccessoUnico;
using ProgettoMappe.Contracts;
using ProgettoMappe.Infrastructure.Repositories;
using ProgettoMappe.Web.Accesso;
using Xunit;

namespace ProgettoMappe.Api.Tests;

/// <summary>
/// Task #403: single sign-on. Mappe Web client OIDC dell'accesso unico (giro completo con l'Api vera in memoria),
/// rientro senza password in un'altra app, uscita unica (canale server verso Mappe), regole della sessione, registro
/// degli accessi e «I tuoi servizi».
/// </summary>
public sealed class SingleSignOnTests : IDisposable
{
    private const string Email = "mario.rossi@esempio.it";
    private const string Password = "vendemmia-2026";
    private const string Sito = "https://localhost";
    private const string RitornoApp = "https://4sprayers.esempio/callback";

    private readonly string _cartella = Path.Combine(Path.GetTempPath(), "mappe-sso-" + Guid.NewGuid().ToString("N"));

    public SingleSignOnTests() => Directory.CreateDirectory(_cartella);

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(_cartella, true);
    }

    /// <summary><paramref name="aziende"/> = quante aziende ha l'utente (task #432: il proprietario ne ha 2.332).</summary>
    private sealed class Finto(int aziende = 1) : IUtentiRepository, IPermessiRepository, IAccessoUnicoRepository, ICategorieUtentiRepository
    {
        public Task<IReadOnlyList<CredenzialiUtente>> GetCredenzialiAsync(string loginName, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<CredenzialiUtente>>(string.Equals(loginName.Trim(), Email, StringComparison.OrdinalIgnoreCase)
                ? [new CredenzialiUtente(4242, "Mario", "Rossi", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Password))))]
                : []);

        public Task<PermessiUtente?> GetPermessiAsync(int idUtente, CancellationToken ct = default) =>
            Task.FromResult<PermessiUtente?>(new PermessiUtente(idUtente, true, false, true, false, false, null, new HashSet<string> { "4SPRAYERS" }));

        public Task<AnagraficaUtente?> GetAnagraficaAsync(int idUtente, CancellationToken ct = default) =>
            Task.FromResult<AnagraficaUtente?>(new AnagraficaUtente(idUtente, Email, "Mario", "Rossi", true));

        public Task<IReadOnlyList<AziendaUtente>> GetAziendeAsync(int idUtente, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AziendaUtente>>(aziende == 1 ? [new AziendaUtente(425, "Cantina Uno", true, "Titolare")]
                : [.. Enumerable.Range(1, aziende).Select(i => new AziendaUtente(1000 + i, $"Società agricola numero {i} srl", true, "Titolare"))]);

        public Task<IReadOnlyList<AbilitazionePersonale>> GetAbilitazioniPersonaliAsync(int idUtente, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AbilitazionePersonale>>(aziende == 1 ? []
                : [.. Enumerable.Range(1, aziende).Select(i => new AbilitazionePersonale(i, idUtente, "4SPRAYERS", 1000 + i, true, null, null))]);

        public Task<AbilitazionePersonale?> GetAbilitazionePersonaleAsync(int id, CancellationToken ct = default) =>
            Task.FromResult<AbilitazionePersonale?>(null);

        public Task<IReadOnlySet<string>> GetCodiciAbilitazioneAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlySet<string>>(new HashSet<string>());

        public Task<bool> EsisteLoginAsync(string loginName, CancellationToken ct = default) => Task.FromResult(false);

        public Task<bool> AbbinatoAsync(int idUtente, int idEnte, CancellationToken ct = default) => Task.FromResult(false);

        public Task<SegnaliCategoria?> GetSegnaliAsync(int idUtente, IReadOnlyCollection<int> gruppiConsulenza, CancellationToken ct = default) =>
            Task.FromResult<SegnaliCategoria?>(null);

        public Task<string> GetCategoriaAsync(int idUtente, CancellationToken ct = default) => Task.FromResult(CategorieUtente.Consulenza);
    }

    /// <summary>Gestore HTTP da collegare dopo (Api e Web si chiamano a vicenda).</summary>
    private sealed class Rinvio : HttpMessageHandler
    {
        public HttpMessageHandler? Verso { get; set; }
        public List<string> Percorsi { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage richiesta, CancellationToken ct)
        {
            Percorsi.Add(richiesta.RequestUri!.AbsolutePath);
            return new HttpMessageInvoker(Verso!, false).SendAsync(richiesta, ct);
        }
    }

    private WebApplicationFactory<AccessoUnicoOptions> Api(Rinvio versoWeb, int aziende = 1) =>
        new WebApplicationFactory<AccessoUnicoOptions>().WithWebHostBuilder(b =>
        {
            b.UseSetting("AccessoUnico:Database", Path.Combine(_cartella, "accesso.db"));
            b.UseSetting("AccessoUnico:FileSegreti", Path.Combine(_cartella, "segreti.json"));
            b.UseSetting("AccessoUnico:ChiavePrivata", Path.Combine(_cartella, "chiave.pem"));
            b.UseSetting("AccessoUnico:App:mappe:Nome", "Mappe");
            b.UseSetting("AccessoUnico:App:mappe:RedirectUri:0", Sito + "/accesso/ritorno");
            b.UseSetting("AccessoUnico:App:mappe:PostLogoutRedirectUri:0", Sito + "/accesso/uscito");
            b.UseSetting("AccessoUnico:App:mappe:FrontChannelLogoutUri", "/accesso/uscita-frontale");
            b.UseSetting("AccessoUnico:App:mappe:BackChannelLogoutUri", "/accesso/uscita-retro");
            b.UseSetting("AccessoUnico:App:4sprayers:Nome", "4Sprayers");
            b.UseSetting("AccessoUnico:App:4sprayers:Indirizzo", "https://4sprayers.esempio/");
            b.UseSetting("AccessoUnico:App:4sprayers:Abilitazione", "4SPRAYERS");
            b.UseSetting("AccessoUnico:App:4sprayers:Tipo", "browser");
            b.UseSetting("AccessoUnico:App:4sprayers:RedirectUri:0", RitornoApp);
            b.UseSetting("AccessoUnico:App:turni:Nome", "Turni");
            b.UseSetting("AccessoUnico:App:turni:Indirizzo", "https://turni.esempio/");
            b.UseSetting("AccessoUnico:App:turni:Categorie:0", "interno");
            b.UseSetting("AccessoUnico:App:cantina:Nome", "Cantina");
            b.UseSetting("AccessoUnico:App:cantina:Indirizzo", "https://cantina.esempio/");
            b.UseSetting("AccessoUnico:App:cantina:Categorie:0", "consulenza");
            var finto = new Finto(aziende);
            b.ConfigureTestServices(s =>
            {
                s.AddSingleton<IUtentiRepository>(finto);
                s.AddSingleton<IPermessiRepository>(finto);
                s.AddSingleton<IAccessoUnicoRepository>(finto);
                s.AddSingleton<ICategorieUtentiRepository>(finto);
                s.AddHttpClient(UscitaUnica.ClientHttp).ConfigurePrimaryHttpMessageHandler(() => versoWeb);
            });
        });

    private WebApplicationFactory<AccessoOptions> Web(Rinvio versoApi) =>
        new WebApplicationFactory<AccessoOptions>().WithWebHostBuilder(b =>
        {
            b.UseSetting("Accesso:Abilitato", "true");
            b.UseSetting("Accesso:PaginaIniziale", "/mappa");
            b.UseSetting("Accesso:AccessoUnico:Abilitato", "true");
            b.UseSetting("Accesso:AccessoUnico:FileSegreti", Path.Combine(_cartella, "nessuno.json") + ";" + Path.Combine(_cartella, "segreti.json"));
            b.UseSetting("Api:BaseUrl", Sito);
            b.UseSetting("DataProtection:Cartella", Path.Combine(_cartella, "chiavi-web"));
            b.ConfigureTestServices(s => s.AddSingleton(new GestoreApi(versoApi)));
        });

    /// <summary>Un browser: /connect e /perleuve vanno all'Api (come fa il proxy del Web), il resto al Web; redirect seguiti a mano.</summary>
    private sealed class Browser(HttpClient api, HttpClient web)
    {
        public List<string> Visitati { get; } = [];

        public async Task<HttpResponseMessage> VaiAsync(string indirizzo, int passi = 10)
        {
            HttpResponseMessage risposta = null!;
            for (var i = 0; i < passi; i++)
            {
                var u = new Uri(new Uri(Sito), indirizzo);
                Visitati.Add(u.PathAndQuery);
                var client = u.AbsolutePath.StartsWith("/connect/") || u.AbsolutePath.StartsWith("/perleuve/") ? api : web;
                risposta = await client.GetAsync(u.PathAndQuery);
                if (risposta.StatusCode is not (HttpStatusCode.Redirect or HttpStatusCode.Found) || risposta.Headers.Location is null)
                    return risposta;
                if (risposta.Headers.Location.IsAbsoluteUri && risposta.Headers.Location.Authority != new Uri(Sito).Authority)
                    return risposta; // fuori dal sito (un'altra app)
                indirizzo = risposta.Headers.Location.OriginalString;
            }
            return risposta;
        }

        public Task<HttpResponseMessage> EntraAsync(string ritorno) => api.PostAsync("/perleuve/accesso", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["email"] = Email, ["password"] = Password, ["ritorno"] = ritorno }));
    }

    [Fact]
    public async Task Giro_completo_Mappe_entra_con_l_accesso_unico_un_altra_app_senza_password_e_Esci_chiude_tutto()
    {
        var versoWeb = new Rinvio();
        var versoApi = new Rinvio();
        await using var api = Api(versoWeb);
        await using var web = Web(versoApi);
        var opzioni = new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri(Sito) };
        var clientApi = api.CreateClient(opzioni);
        var clientWeb = web.CreateClient(opzioni);
        versoApi.Verso = api.Server.CreateHandler();
        versoWeb.Verso = web.Server.CreateHandler();
        var browser = new Browser(clientApi, clientWeb);

        // 1. Una pagina di Mappe senza sessione → /accesso (rimando) → accesso unico → pagina di accesso Perleuve.
        var pagina = await browser.VaiAsync("/portale/vigneti/excel");
        Assert.Equal(HttpStatusCode.OK, pagina.StatusCode);
        Assert.Contains(browser.Visitati, v => v.StartsWith("/accesso/entra"));
        var authorize = browser.Visitati.Single(v => v.StartsWith("/connect/authorize"));
        Assert.Contains("client_id=mappe", authorize);
        Assert.Contains("code_challenge_method=S256", authorize);
        Assert.StartsWith("/perleuve/accesso?ritorno=", browser.Visitati[^1]);
        var html = await pagina.Content.ReadAsStringAsync();
        Assert.Contains("Mappe", html); // «Stai entrando in: Mappe»

        // 2. Password una volta sola → codice → Mappe scambia il codice (dall'Api, con PKCE e segreto) → cookie di Mappe.
        var login = await browser.EntraAsync(Uri.UnescapeDataString(browser.Visitati[^1]["/perleuve/accesso?ritorno=".Length..]));
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        browser.Visitati.Clear();
        var dentro = await browser.VaiAsync(login.Headers.Location!.OriginalString, passi: 3);
        Assert.True(browser.Visitati.Any(v => v.StartsWith("/accesso/ritorno?code=")),
            $"{(int)dentro.StatusCode} {dentro.Headers.Location} {await dentro.Content.ReadAsStringAsync()}");
        Assert.Equal("/portale/vigneti/excel", browser.Visitati[^1]); // tornato alla pagina chiesta, ora da utente entrato
        Assert.NotEqual(HttpStatusCode.Redirect, dentro.StatusCode);
        Assert.Contains(versoApi.Percorsi, p => p == "/connect/token");
        Assert.NotEqual("/accesso", (await clientWeb.GetAsync("/portale/vigneti/excel")).Headers.Location?.AbsolutePath);

        // 3. Un'altra app (4Sprayers, client «browser» come le app di Jan): entra senza pagina di accesso.
        browser.Visitati.Clear();
        var sfida = Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes("verificatore-di-prova-abbastanza-lungo-1234567890")));
        var altra = await browser.VaiAsync("/connect/authorize?client_id=4sprayers&response_type=code&scope=openid&state=s"
            + "&redirect_uri=" + Uri.EscapeDataString(RitornoApp) + "&code_challenge=" + sfida + "&code_challenge_method=S256");
        Assert.StartsWith(RitornoApp + "?code=", altra.Headers.Location!.AbsoluteUri);
        Assert.DoesNotContain(browser.Visitati, v => v.StartsWith("/perleuve/accesso"));

        // 4. «I tuoi servizi»: Mappe e le app abilitate della sua categoria (consulenza: Cantina sì, Turni solo interni no).
        var servizi = await (await clientApi.GetAsync("/perleuve/servizi")).Content.ReadAsStringAsync();
        Assert.Contains("I tuoi servizi", servizi);
        Assert.Contains("4Sprayers", servizi);
        Assert.True(servizi.Contains("Cantina"), servizi[servizi.IndexOf("<main", StringComparison.Ordinal)..]);
        Assert.DoesNotContain("Turni", servizi);

        // 5. Esci da Mappe = uscita unica: Mappe → /connect/logout (id_token_hint) → pagina «Sei uscito» con il riquadro
        //    del canale browser; il canale server ha avvisato Mappe, che non accetta più il suo cookie.
        var antiforgery = await EsciAsync(clientWeb);
        Assert.StartsWith(Sito + "/connect/logout", antiforgery.Headers.Location!.AbsoluteUri);
        Assert.Contains("id_token_hint=", antiforgery.Headers.Location.Query);
        var uscita = await clientApi.GetAsync(antiforgery.Headers.Location.PathAndQuery);
        var testoUscita = await uscita.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, uscita.StatusCode);
        Assert.Contains("Sei uscito da tutte le app", testoUscita);
        Assert.Contains("/accesso/uscita-frontale?iss=", testoUscita);
        Assert.Contains("/accesso/uscito", testoUscita); // poi si torna a Mappe, che rimanda all'accesso
        Assert.Contains(versoWeb.Percorsi, p => p == "/accesso/uscita-retro");
        Assert.Equal("/accesso", (await clientWeb.GetAsync("/portale/vigneti/excel")).Headers.Location?.AbsolutePath);

        // 6. Dopo l'uscita la sessione dell'accesso unico non c'è più: un'app torna alla pagina di accesso.
        browser.Visitati.Clear();
        await browser.VaiAsync("/connect/authorize?client_id=4sprayers&response_type=code&scope=openid&state=s"
            + "&redirect_uri=" + Uri.EscapeDataString(RitornoApp) + "&code_challenge=" + sfida + "&code_challenge_method=S256");
        Assert.StartsWith("/perleuve/accesso", browser.Visitati[^1]);

        // 7. Registro degli accessi.
        var registro = await api.Services.GetRequiredService<RegistroAccessi>().UltimiAsync();
        var eventi = registro.Select(r => r.Evento + ":" + r.App).ToList();
        Assert.Contains("accesso:", eventi);
        Assert.Contains("app:mappe", eventi);
        Assert.Contains("app:4sprayers", eventi);
        Assert.Contains(registro, r => r.Evento == "uscita" && r.IdUtente == 4242 && r.Dettaglio!.Contains("1"));
        Assert.DoesNotContain(registro, r => r.Dettaglio?.Contains(Password) == true);
    }

    [Fact]
    public async Task Task432_utente_con_2500_aziende_cookie_sotto_8_KB_dopo_il_login_su_Mappe_e_sull_accesso_unico()
    {
        var versoWeb = new Rinvio();
        var versoApi = new Rinvio();
        await using var api = Api(versoWeb, aziende: 2500);
        await using var web = Web(versoApi);
        // Un barattolo solo, come il browser: Mappe e l'accesso unico qui stanno sullo stesso sito.
        var barattolo = new CookieContainer();
        var clientApi = api.CreateDefaultClient(new Uri(Sito), new Microsoft.AspNetCore.Mvc.Testing.Handlers.CookieContainerHandler(barattolo));
        var clientWeb = web.CreateDefaultClient(new Uri(Sito), new Microsoft.AspNetCore.Mvc.Testing.Handlers.CookieContainerHandler(barattolo));
        versoApi.Verso = api.Server.CreateHandler();
        versoWeb.Verso = web.Server.CreateHandler();
        var browser = new Browser(clientApi, clientWeb);

        await browser.VaiAsync("/mappa");
        var login = await browser.EntraAsync(Uri.UnescapeDataString(browser.Visitati[^1]["/perleuve/accesso?ritorno=".Length..]));
        browser.Visitati.Clear();
        var dentro = await browser.VaiAsync(login.Headers.Location!.OriginalString, passi: 3);
        Assert.True(browser.Visitati[^1] == "/mappa", string.Join("\n", browser.Visitati.Select(v => v.Length > 120 ? v[..120] + $"… ({v.Length})" : v)));

        // Il codice nell'indirizzo del ritorno non porta le aziende (Kestrel accetta righe fino a 8 KB).
        Assert.All(browser.Visitati, v => Assert.True(v.Length < 4096, $"indirizzo di {v.Length} caratteri: {v[..Math.Min(80, v.Length)]}"));
        foreach (var pagina in new[] { "/mappa", "/accesso/ritorno", "/connect/authorize", "/perleuve/servizi" })
        {
            var intestazione = barattolo.GetCookieHeader(new Uri(Sito + pagina));
            Assert.True(intestazione.Length < 8 * 1024, $"Cookie su {pagina}: {intestazione.Length} caratteri");
        }

        // L'uscita usa ancora l'id_token come hint, e la pagina resta aperta con il cookie piccolo.
        Assert.NotEqual("/accesso", (await clientWeb.GetAsync("/mappa")).Headers.Location?.AbsolutePath);
        var esci = await EsciAsync(clientWeb);
        Assert.Contains("id_token_hint=", esci.Headers.Location!.Query);
        Assert.True(esci.Headers.Location.OriginalString.Length < 4096, $"logout di {esci.Headers.Location.OriginalString.Length} caratteri");
    }

    [Fact]
    public async Task Task432_Entra_dall_host_dell_accesso_unico_rimanda_a_Mappe_senza_redirect_non_registrato()
    {
        await using var web = Web(new Rinvio()).WithWebHostBuilder(b =>
            b.UseSetting("Accesso:AccessoUnico:RimandaSito:accesso.esempio", "https://mappe.esempio"));
        var opzioni = new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://accesso.esempio") };
        var risposta = await web.CreateClient(opzioni).GetAsync("/accesso/entra?returnUrl=%2Fmappa");
        Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
        Assert.Equal("https://mappe.esempio/accesso/entra?returnUrl=%2Fmappa", risposta.Headers.Location!.OriginalString);
        Assert.Empty(risposta.Headers.TryGetValues("Set-Cookie", out var c) ? c : []);
    }

    /// <summary>«Esci» di Mappe: il modulo con il token antiforgery della pagina (qui: preso da una pagina del Web).</summary>
    private static async Task<HttpResponseMessage> EsciAsync(HttpClient web)
    {
        // Il token antiforgery lo dà qualsiasi pagina con un modulo; senza, Mappe non fa uscire (risponde col rimando a «/»).
        const string modello = "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"";
        var token = System.Text.RegularExpressions.Regex.Match(await (await web.GetAsync("/guida")).Content.ReadAsStringAsync(), modello);
        if (!token.Success)
            token = System.Text.RegularExpressions.Regex.Match(await (await web.GetAsync("/avvisi")).Content.ReadAsStringAsync(), modello);
        Assert.True(token.Success, "token antiforgery non trovato");
        return await web.PostAsync("/accesso/esci", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token.Groups[1].Value),
        }));
    }

    /// <summary>Un browser con i cookie (percorsi e scadenze veri) che segue i rimandi dentro Mappe, fino all'accesso unico.</summary>
    private static async Task<HttpResponseMessage> NelWebAsync(HttpClient web, string indirizzo, string modo)
    {
        for (var i = 0; ; i++)
        {
            using var richiesta = new HttpRequestMessage(HttpMethod.Get, indirizzo);
            richiesta.Headers.TryAddWithoutValidation("Sec-Fetch-Mode", modo);
            var risposta = await web.SendAsync(richiesta);
            var dove = risposta.Headers.Location;
            if (i == 10 || risposta.StatusCode != HttpStatusCode.Redirect || dove is null
                || (dove.IsAbsoluteUri ? dove.AbsolutePath : dove.OriginalString).StartsWith("/connect/"))
                return risposta;
            indirizzo = dove.OriginalString;
        }
    }

    private static int CookieTemporanei(CookieContainer barattolo) =>
        barattolo.GetCookies(new Uri(Sito + ProgettoMappe.Web.Accesso.AccessoUnicoClient.PercorsoRitorno)).Count(c =>
            ProgettoMappe.Web.Accesso.CookieTemporanei.Temporaneo(c.Name));

    [Fact]
    public async Task Task431_a_sessione_scaduta_le_richieste_in_background_rispondono_401_senza_cookie_del_login()
    {
        var versoApi = new Rinvio();
        await using var api = Api(new Rinvio());
        await using var web = Web(versoApi);
        versoApi.Verso = api.Server.CreateHandler();
        var barattolo = new CookieContainer();
        var client = web.CreateDefaultClient(new Uri(Sito), new Microsoft.AspNetCore.Mvc.Testing.Handlers.CookieContainerHandler(barattolo));

        // La riconnessione di Blazor ritenta da sola: prima ogni tentativo passava da /accesso/entra e lasciava due cookie.
        for (var i = 0; i < 30; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await NelWebAsync(client, "/_blazor/negotiate?negotiateVersion=1", "cors")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await NelWebAsync(client, "/accesso/entra", "cors")).StatusCode);
        Assert.Equal(0, CookieTemporanei(barattolo));

        // Una navigazione invece parte verso l'accesso unico, come prima.
        var pagina = await NelWebAsync(client, "/mappa", "navigate");
        Assert.StartsWith("/connect/authorize", pagina.Headers.Location!.AbsolutePath);
        Assert.Equal(2, CookieTemporanei(barattolo));
    }

    [Fact]
    public async Task Task431_login_ripetuti_senza_ritorno_non_accumulano_cookie()
    {
        var versoApi = new Rinvio();
        await using var api = Api(new Rinvio());
        await using var web = Web(versoApi);
        versoApi.Verso = api.Server.CreateHandler();
        var barattolo = new CookieContainer();
        var client = web.CreateDefaultClient(new Uri(Sito), new Microsoft.AspNetCore.Mvc.Testing.Handlers.CookieContainerHandler(barattolo));

        // 60 partenze verso l'accesso unico senza mai tornare: prima 120 cookie (~25 KB), poi il 431.
        for (var i = 0; i < 60; i++)
        {
            var risposta = await NelWebAsync(client, "/accesso/entra?returnUrl=%2Fmappa", "navigate");
            Assert.StartsWith("/connect/authorize", risposta.Headers.Location!.AbsolutePath);
            Assert.InRange(CookieTemporanei(barattolo), 2, ProgettoMappe.Web.Accesso.CookieTemporanei.MassimoNormale + 2);
        }
        // I cookie stanno su /accesso: le altre pagine non li ricevono.
        Assert.DoesNotContain(barattolo.GetCookies(new Uri(Sito + "/mappa")),
            c => ProgettoMappe.Web.Accesso.CookieTemporanei.Temporaneo(c.Name));
    }

    [Theory]
    [InlineData("/accesso/ritorno?code=abc&state=xyz", "/accesso/entra")]
    [InlineData("/mappa?azienda=425", "/mappa?azienda=425")]
    public async Task Task431_troppi_cookie_temporanei_pagina_che_li_cancella_e_riprova(string indirizzo, string riprova)
    {
        await using var web = Web(new Rinvio());
        var client = web.Server.CreateClient();
        using var richiesta = new HttpRequestMessage(HttpMethod.Get, indirizzo);
        var vecchi = Enumerable.Range(0, 40).Select(i =>
            (i % 2 == 0 ? ".AspNetCore.Correlation." : ".AspNetCore.OpenIdConnect.Nonce.") + new string('x', 150) + i + "=N").ToList();
        richiesta.Headers.TryAddWithoutValidation("Cookie", string.Join("; ", vecchi.Append("altro=1")));

        var risposta = await client.SendAsync(richiesta);
        var testo = await risposta.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
        Assert.Contains($"url={WebUtility.HtmlEncode(riprova)}\"", testo);
        var cancellati = risposta.Headers.GetValues("Set-Cookie").ToList();
        Assert.All(vecchi, v => Assert.Contains(cancellati, c => c.StartsWith(v[..v.IndexOf('=')] + "=;") && c.Contains("path=/accesso;")));
        Assert.All(vecchi, v => Assert.Contains(cancellati, c => c.StartsWith(v[..v.IndexOf('=')] + "=;") && c.Contains("path=/accesso/ritorno;")));
        Assert.DoesNotContain(cancellati, c => c.StartsWith("altro="));
    }

    [Fact]
    public async Task Task431_Kestrel_accetta_64_KB_di_intestazioni_nell_Api_e_1_MB_nel_Web()
    {
        await using var api = Api(new Rinvio());
        await using var web = Web(new Rinvio());
        static Microsoft.AspNetCore.Server.Kestrel.Core.KestrelServerLimits Limiti(IServiceProvider s) => s.GetRequiredService<
            Microsoft.Extensions.Options.IOptions<Microsoft.AspNetCore.Server.Kestrel.Core.KestrelServerOptions>>().Value.Limits;
        Assert.Equal(64 * 1024, Limiti(api.Services).MaxRequestHeadersTotalSize);
        Assert.Equal(1024 * 1024, Limiti(web.Services).MaxRequestHeadersTotalSize);
        Assert.Equal(1024 * 1024, Limiti(web.Services).Http2.MaxRequestHeaderFieldSize);
    }

    /// <summary>I cookie di prima della #432: il cookie di Mappe a pezzi con l'id_token di 2.332 aziende, ~300 KB.</summary>
    private static List<string> CookieEnormi() =>
        [.. Enumerable.Range(1, 75).Select(i => $"{SessioneScaduta.NomeCookieAccesso}C{i}={new string('a', 4000)}"),
            SessioneScaduta.NomeCookieAccesso + "=chunks-75", "perleuve.accesso=xyz"];

    [Theory]
    [InlineData("/mappa?azienda=425", "/mappa?azienda=425&pulizia-cookie=1")]
    [InlineData("/accesso/ritorno?code=abc&state=xyz", "/accesso/entra?pulizia-cookie=1")]
    public async Task Task435_cookie_enormi_pagina_che_li_cancella_tutti_e_riprova(string indirizzo, string riprova)
    {
        await using var web = Web(new Rinvio());
        var client = web.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri(Sito) });
        using var richiesta = new HttpRequestMessage(HttpMethod.Get, indirizzo);
        var cookie = CookieEnormi();
        richiesta.Headers.TryAddWithoutValidation("Cookie", string.Join("; ", cookie));
        Assert.True(richiesta.Headers.GetValues("Cookie").Sum(v => v.Length) > 300_000);

        var risposta = await client.SendAsync(richiesta);
        var testo = await risposta.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
        Assert.Contains($"url={WebUtility.HtmlEncode(riprova)}\"", testo);
        Assert.Equal("\"cookies\"", risposta.Headers.GetValues("Clear-Site-Data").Single());
        var cancellati = risposta.Headers.GetValues("Set-Cookie").ToList();
        foreach (var nome in cookie.Select(c => c[..c.IndexOf('=')]))
            foreach (var percorso in new[] { "/", "/accesso", "/accesso/ritorno" })
                Assert.Contains(cancellati, c => c.StartsWith(nome + "=;") && c.Contains($"path={percorso};"));
    }

    [Fact]
    public async Task Task435_cookie_enormi_ancora_dopo_la_pulizia_niente_giro_infinito()
    {
        await using var web = Web(new Rinvio());
        var client = web.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri(Sito) });
        using var richiesta = new HttpRequestMessage(HttpMethod.Get, "/mappa?pulizia-cookie=1");
        richiesta.Headers.TryAddWithoutValidation("Cookie", string.Join("; ", CookieEnormi()));

        var testo = await (await client.SendAsync(richiesta)).Content.ReadAsStringAsync();

        Assert.DoesNotContain("http-equiv=\"refresh\"", testo);
        Assert.Contains("Cancella i cookie", testo);
        Assert.Contains("href=\"/mappa?pulizia-cookie=1\"", testo);
    }

    [Fact]
    public async Task Task435_cookie_normali_nessuna_pulizia()
    {
        await using var web = Web(new Rinvio());
        var client = web.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri(Sito) });
        using var richiesta = new HttpRequestMessage(HttpMethod.Get, "/mappa");
        richiesta.Headers.TryAddWithoutValidation("Cookie", $"{SessioneScaduta.NomeCookieAccesso}={new string('a', 7000)}; altro=1");

        var risposta = await client.SendAsync(richiesta);

        Assert.False(risposta.Headers.Contains("Clear-Site-Data"));
        Assert.DoesNotContain("Un momento", await risposta.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Task435_con_Kestrel_vero_un_cookie_da_300_KB_arriva_alla_pagina_di_pulizia_non_al_431()
    {
        await using var web = Web(new Rinvio());
        web.UseKestrel(0);
        web.StartServer();
        var indirizzo = web.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>().Features
            .Get<Microsoft.AspNetCore.Hosting.Server.Features.IServerAddressesFeature>()!.Addresses.First();
        using var client = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false })
            { BaseAddress = new Uri(indirizzo) };
        using var richiesta = new HttpRequestMessage(HttpMethod.Get, "/mappa");
        richiesta.Headers.TryAddWithoutValidation("Cookie", string.Join("; ", CookieEnormi()));

        var risposta = await client.SendAsync(richiesta);

        Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
        Assert.True(risposta.Headers.Contains("Clear-Site-Data"));
        Assert.Contains("Un momento", await risposta.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task In_http_diretto_sulla_macchina_la_pagina_risponde_200_come_prima_per_i_controlli()
    {
        await using var web = Web(new Rinvio());
        var client = web.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://127.0.0.1") });
        var risposta = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
        Assert.Equal("/accesso", risposta.RequestMessage!.RequestUri!.AbsolutePath);
    }

    /// <summary>Api con l'accesso unico spento (contenitore senza /dati, task #430): risponde 404 a tutto.</summary>
    private sealed class Spenta : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage richiesta, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("<html>404</html>") });
    }

    [Fact]
    public async Task Accesso_unico_spento_Entra_risponde_503_con_un_messaggio_senza_eccezioni()
    {
        await using var web = Web(new Rinvio { Verso = new Spenta() });
        var client = web.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri(Sito) });
        for (var i = 0; i < 2; i++)
        {
            var risposta = await client.GetAsync("/accesso/entra?returnUrl=%2Fmappa");
            Assert.Equal(HttpStatusCode.ServiceUnavailable, risposta.StatusCode);
            Assert.Contains("non risponde", await risposta.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public void Sessione_dell_accesso_unico_massimo_10_ore_e_token_brevi()
    {
        var opzioni = new AccessoUnicoOptions();
        var inizio = new DateTimeOffset(2026, 11, 27, 8, 0, 0, TimeSpan.Zero);
        ClaimsPrincipal Principal(bool conSid = true) => new(new ClaimsIdentity(
            conSid ? [new Claim("sid", "abc"), SessioneAccesso.ClaimDiInizio(inizio)] : [SessioneAccesso.ClaimDiInizio(inizio)], "prova"));

        Assert.True(SessioneAccesso.Valida(Principal(), inizio.AddHours(9).AddMinutes(59), opzioni));
        Assert.False(SessioneAccesso.Valida(Principal(), inizio.AddHours(10), opzioni));
        Assert.False(SessioneAccesso.Valida(Principal(conSid: false), inizio.AddMinutes(1), opzioni));
        Assert.False(SessioneAccesso.Valida(new ClaimsPrincipal(new ClaimsIdentity()), inizio, opzioni));

        Assert.Equal(TimeSpan.FromMinutes(60), opzioni.Inattivita());
        Assert.Equal(TimeSpan.FromHours(10), opzioni.SessioneMassima());
        Assert.Equal(TimeSpan.FromMinutes(60), new AccessoUnicoOptions { DurataMinuti = 480 }.DurataOidc());
        Assert.Equal(TimeSpan.FromMinutes(30), new AccessoUnicoOptions { DurataMinuti = 30 }.DurataOidc());
        Assert.Equal(TimeSpan.FromMinutes(5), AccessoUnicoOptions.DurataCodice);
        Assert.Equal(TimeSpan.FromHours(10), new AccessoUnicoOptions { SessioneOreMassime = 99 }.SessioneMassima());
    }

    [Fact]
    public void Domini_nuovi_mappe_4grapes_usa_accesso_4grapes_e_l_anteprima_resta_sul_suo_sito()
    {
        var opzioni = new AccessoUnicoClientOptions
        {
            AutoritaPerSito = new(StringComparer.OrdinalIgnoreCase)
            {
                ["mappe.4grapes.it"] = "https://accesso.4grapes.it",
                ["mappe.37-27-212-47.sslip.io"] = "https://accesso.4grapes.it/",
            },
        };
        string Per(string host)
        {
            var contesto = new Microsoft.AspNetCore.Http.DefaultHttpContext();
            contesto.Request.Scheme = "https";
            contesto.Request.Host = new Microsoft.AspNetCore.Http.HostString(host);
            return ConfigurazioniPerSito.Autorita(opzioni, contesto.Request);
        }

        Assert.Equal("https://accesso.4grapes.it", Per("mappe.4grapes.it"));
        Assert.Equal("https://accesso.4grapes.it", Per("MAPPE.37-27-212-47.sslip.io"));
        Assert.Equal("https://prova-mappe.37-27-212-47.sslip.io", Per("prova-mappe.37-27-212-47.sslip.io"));
        Assert.Equal("https://accesso.4grapes.it", Per("accesso.4grapes.it"));

        // Il riquadro di Mappe in «I tuoi servizi»: il Mappe dello stesso dominio della pagina.
        var mappe = new AppEsternaOptions
        {
            RedirectUri = ["https://mappe.37-27-212-47.sslip.io/accesso/ritorno", "https://prova-mappe.37-27-212-47.sslip.io/accesso/ritorno",
                "https://mappe.4grapes.it/accesso/ritorno"],
        };
        Assert.Equal("https://mappe.4grapes.it/", Controllers.OidcController.IndirizzoMappe(mappe, "accesso.4grapes.it"));
        Assert.Equal("/", Controllers.OidcController.IndirizzoMappe(mappe, "prova-mappe.37-27-212-47.sslip.io"));
        Assert.Equal("/", Controllers.OidcController.IndirizzoMappe(mappe, "localhost"));
        Assert.Equal("/", Controllers.OidcController.IndirizzoMappe(null, "accesso.4grapes.it"));
    }

    [Fact]
    public void Le_app_di_Jan_hanno_gli_indirizzi_nuovi_e_restano_quelli_sslip()
    {
        var configurazione = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "ProgettoMappe.Api", "appsettings.json"))
            .Build();
        var opzioni = configurazione.GetSection(AccessoUnicoOptions.Sezione).Get<AccessoUnicoOptions>()!;
        Assert.Contains("https://app.4grapes.it/accesso/ritorno", opzioni.App["suite"].RedirectUri);
        Assert.Contains("https://suite.77-42-19-27.sslip.io/accesso/ritorno", opzioni.App["suite"].RedirectUri);
        Assert.Contains("https://management.4grapes.it/accesso/uscita", opzioni.App["gestionale"].PostLogoutRedirectUri);
        Assert.Equal("https://management.4grapes.it/", opzioni.App["gestionale"].Indirizzo);
        Assert.Equal("https://app.4grapes.it/", opzioni.App["suite"].Indirizzo);
        Assert.All(new[] { "suite", "gestionale", "potatura", "4sprayers" }, a => Assert.False(string.IsNullOrEmpty(opzioni.App[a].Abilitazione)));
        Assert.Contains("https://mappe.4grapes.it/accesso/ritorno", opzioni.App["mappe"].RedirectUri);
    }

    [Fact]
    public void Secondo_fattore_predisposto_ma_spento()
    {
        Assert.False(new SecondoFattoreOptions().Richiesto("interno"));
        Assert.True(new SecondoFattoreOptions { Attivo = true }.Richiesto("interno"));
        Assert.False(new SecondoFattoreOptions { Attivo = true }.Richiesto("consulenza"));
    }

    [Fact]
    public void Indirizzi_d_uscita_relativi_valgono_sul_sito_dell_accesso()
    {
        Assert.Equal("https://prova-mappe.esempio/accesso/uscita-retro",
            UscitaUnica.Indirizzo("/accesso/uscita-retro", "https://prova-mappe.esempio/")!.AbsoluteUri);
        Assert.Equal("https://app.esempio/esci", UscitaUnica.Indirizzo("https://app.esempio/esci", "https://accesso.esempio/")!.AbsoluteUri);
        Assert.Null(UscitaUnica.Indirizzo("//altro.esempio/x", "https://accesso.esempio/"));
        Assert.Null(UscitaUnica.Indirizzo("javascript:alert(1)", "https://accesso.esempio/"));
        Assert.Null(UscitaUnica.Indirizzo("", "https://accesso.esempio/"));
    }

    [Fact]
    public async Task Un_logout_token_falso_non_chiude_niente()
    {
        using var rsa = RSA.Create(2048);
        var configurazione = new Microsoft.IdentityModel.Protocols.OpenIdConnect.OpenIdConnectConfiguration { Issuer = Sito + "/" };
        configurazione.SigningKeys.Add(new RsaSecurityKey(rsa.ExportParameters(false)));
        using var altra = RSA.Create(2048);
        var chiaviGiuste = new ChiaviFirma(rsa);
        var chiaviFalse = new ChiaviFirma(altra);
        var opzioni = Microsoft.Extensions.Options.Options.Create(new AccessoUnicoOptions());

        string Token(ChiaviFirma chiavi, string aud) => new UscitaUnica(null!, chiavi, opzioni,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<UscitaUnica>.Instance).LogoutToken(Sito + "/", aud, "4242", "sessione-1");

        Assert.Equal("sessione-1", await AccessoUnicoClient.SidDaLogoutTokenAsync(Token(chiaviGiuste, "mappe"), configurazione, "mappe"));
        Assert.Null(await AccessoUnicoClient.SidDaLogoutTokenAsync(Token(chiaviFalse, "mappe"), configurazione, "mappe"));
        Assert.Null(await AccessoUnicoClient.SidDaLogoutTokenAsync(Token(chiaviGiuste, "4sprayers"), configurazione, "mappe"));
        Assert.Null(await AccessoUnicoClient.SidDaLogoutTokenAsync("non-un-token", configurazione, "mappe"));
        Assert.Null(await AccessoUnicoClient.SidDaLogoutTokenAsync(null, configurazione, "mappe"));
    }
}
