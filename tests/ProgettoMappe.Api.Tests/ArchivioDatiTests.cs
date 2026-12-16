using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using ProgettoMappe.Api.AccessoUnico;
using ProgettoMappe.Contracts;
using ProgettoMappe.Infrastructure.Reportistica;
using ProgettoMappe.Infrastructure.Repositories;
using Xunit;

namespace ProgettoMappe.Api.Tests;

/// <summary>Task #511: l'archivio provvisorio di Mappe (dati fuori dal 4g) e la sua API per i client di servizio.</summary>
public sealed class ArchivioDatiTests : IDisposable
{
    private readonly string _cartella = Path.Combine(Path.GetTempPath(), "mappe-archivio-" + Guid.NewGuid().ToString("N"));
    private static readonly CancellationToken Ct = CancellationToken.None;

    public ArchivioDatiTests() => Directory.CreateDirectory(_cartella);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_cartella, true);
    }

    private ArchivioReportistica Archivio() =>
        new(Options.Create(new ReportisticaOptions { Database = Path.Combine(_cartella, "reportistica.db") }));

    private static NuovoDatoArchivioDto Dato(int vigneto, string parametro, double? valore, string? periodo = null, string? testo = null,
        string? tipo = "forzato", string? motivo = "visto in campo", int anno = 2026) =>
        new(7, vigneto, anno, parametro, periodo, valore, testo, tipo, "pagina_satta", motivo);

    private static (int, NuovoDatoArchivioDto) Buono(int riga, NuovoDatoArchivioDto d) => (riga, ArchivioDati.Controlla(d, null, null).Dato!);

    [Fact]
    public void Controlla_TipiFontiPeriodiEScalaDellIndice()
    {
        Assert.Equal("S07", ArchivioDati.Controlla(Dato(1, "stress", 2, "s7"), null, null).Dato!.Periodo);
        Assert.Equal("2026-07-15", ArchivioDati.Controlla(Dato(1, "uvaSana", 80, "2026-07-15"), null, null).Dato!.Periodo);
        Assert.Equal("da_confermare", ArchivioDati.Controlla(Dato(1, "uvaSana", 80, tipo: "da confermare"), null, null).Dato!.Tipo);
        Assert.Equal("VIGORIA", ArchivioDati.Controlla(Dato(1, "vigoria", 5), null, null).Dato!.Parametro);
        Assert.Equal("certificato", ArchivioDati.Controlla(Dato(0, "certificato", null, testo: "SQNPI", tipo: "rilevato", motivo: null), null, null).Dato!.Parametro);
        // Tipo e fonte dell'invio quando la riga non li ha.
        Assert.Equal("ricostruito", ArchivioDati.Controlla(Dato(1, "SFE", 1.2, tipo: null), "ricostruito", null).Dato!.Tipo);

        Assert.Contains("Periodo", ArchivioDati.Controlla(Dato(1, "stress", 2, "S54"), null, null).Errore);
        Assert.Contains("Tipo", ArchivioDati.Controlla(Dato(1, "stress", 2, tipo: "inventato"), null, null).Errore);
        Assert.Contains("Fonte", ArchivioDati.Controlla(Dato(1, "stress", 2) with { Fonte = "telegram" }, null, null).Errore);
        Assert.Contains("fra 1 e 10", ArchivioDati.Controlla(Dato(1, "VIGORIA", 12), null, null).Errore);
        Assert.Contains("vigneto", ArchivioDati.Controlla(Dato(0, "VIGORIA", 5), null, null).Errore);
        Assert.Contains("motivo", ArchivioDati.Controlla(Dato(1, "kgForzato", 900, motivo: " "), null, null).Errore);
        Assert.Contains("Parametro", ArchivioDati.Controlla(Dato(1, "a<b>", 1), null, null).Errore);
        // Un parametro dell'indice per settimana non è una correzione dell'indice: niente scala.
        Assert.NotNull(ArchivioDati.Controlla(Dato(1, "REGIME IDRICO", 30, "S27"), null, null).Dato);
    }

    [Fact]
    public async Task Import_Idempotente_SostituisceENonCancella()
    {
        var archivio = Archivio();
        var t0 = new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);
        var primo = await archivio.ImportaAsync([Buono(1, Dato(1, "VIGORIA", 5)), Buono(2, Dato(1, "uvaSana", 80, "S36", motivo: null, tipo: "rilevato"))],
            "boss@perleuve.it", "boss", "invio-1", false, t0, Ct);
        Assert.All(primo, e => Assert.Equal(ArchivioDati.Entrato, e.Esito));

        // Lo stesso file di nuovo: niente scritto. Un valore diverso: sostituisce. Stessa chiave due volte: la seconda si scarta.
        var secondo = await archivio.ImportaAsync([Buono(1, Dato(1, "VIGORIA", 5)), Buono(2, Dato(1, "uvaSana", 85, "S36", motivo: null, tipo: "rilevato")),
            Buono(3, Dato(1, "uvasana", 90, "s36", motivo: null, tipo: "rilevato"))], "boss@perleuve.it", "boss", "invio-2", false, t0.AddMinutes(1), Ct);
        Assert.Equal([ArchivioDati.Invariato, ArchivioDati.Entrato, ArchivioDati.Scartato], secondo.Select(e => e.Esito));
        Assert.Equal(primo[0].Id, secondo[0].Id);
        Assert.Contains("riga 2", secondo[2].Motivo);

        // Prova: dice cosa succederebbe senza scrivere.
        var prova = await archivio.ImportaAsync([Buono(1, Dato(1, "VIGORIA", 6))], "boss@perleuve.it", "boss", "invio-3", true, t0.AddMinutes(2), Ct);
        Assert.Equal(ArchivioDati.Entrato, prova.Single().Esito);
        Assert.Null(prova.Single().Id);

        var dati = await archivio.DatiAsync(7, Ct);
        Assert.Equal(3, dati.Count);
        var uva = dati.Where(d => d.Parametro == "uvaSana").ToList();
        Assert.Equal([85d, 80d], uva.Select(d => d.Valore!.Value));
        Assert.Equal([ArchivioDati.Attivo, ArchivioDati.Sostituito], uva.Select(d => d.Stato));
        Assert.Equal("boss", uva[0].Via);
        Assert.Equal("invio-2", uva[0].Invio);
        Assert.Equal(5, dati.Single(d => d.Parametro == "VIGORIA").Valore);
    }

    [Fact]
    public async Task Correzioni_DellIndice_DaPaginaDiPrimaEDallArchivio()
    {
        var archivio = Archivio();
        var t0 = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        // Una correzione salvata dalla pagina prima dell'archivio (tabella correzioni_indice).
        await archivio.ImportaAsync([Buono(1, Dato(9, "certificato", null, testo: "x", tipo: "rilevato"))], "io", "", "crea", false, t0, Ct);
        await using (var c = new SqliteConnection($"Data Source={archivio.Percorso};Pooling=false"))
        {
            await c.OpenAsync();
            await using var q = c.CreateCommand();
            q.CommandText = """
                INSERT INTO correzioni_indice VALUES (7, 1, 2026, 'SFE', 1, 1.1, 'misurata', 'giovanni', '2026-12-01T09:00:00.000Z');
                INSERT INTO correzioni_indice VALUES (7, 1, 2025, 'MORFOLOGIA', 1, 3, 'vista', 'giovanni', '2025-12-01T09:00:00.000Z');
                """;
            await q.ExecuteNonQueryAsync();
        }

        // Il boss corregge SFE dopo la pagina; la pagina salva VIGORIA nell'archivio; un dato «da confermare» non entra nell'indice.
        await archivio.ImportaAsync([Buono(1, Dato(1, "SFE", 1.3, tipo: "ricostruito", motivo: "dai grappoli")),
            Buono(2, Dato(1, "PRODUZIONE", 2, tipo: "da_confermare", motivo: null))], "boss@perleuve.it", "boss", "satta", false, t0.AddDays(1), Ct);
        await archivio.SalvaCorrezioneAsync(new SalvaCorrezioneIndiceDto(7, 1, 2026, "VIGORIA", 6, "Ricostruita: dai rilievi", "lorenzo"), "lorenzo",
            t0.AddDays(2), Ct);

        var correzioni = await archivio.CorrezioniAsync(7, 2026, Ct);
        var sfe = correzioni.Correzioni.Single(c => c.Parametro == "SFE");
        Assert.Equal(1.3, sfe.Valore);
        Assert.Equal(2, sfe.Versione);
        Assert.Contains("pagina Satta del boss", sfe.Motivo);
        Assert.Equal(6, correzioni.Correzioni.Single(c => c.Parametro == "VIGORIA").Valore);
        Assert.DoesNotContain(correzioni.Correzioni, c => c.Parametro == "PRODUZIONE");
        // L'anno prima torna (la pagina la propone «da confermare»).
        Assert.Equal(3, correzioni.Correzioni.Single(c => c.Anno == 2025).Valore);

        Assert.Equal([1.3, 1.1], (await archivio.StoricoCorrezioneAsync(7, 1, 2026, "SFE", Ct)).Select(c => c.Valore!.Value));
        Assert.Equal(3, (await archivio.CorrezioniValideAsync(7, Ct)).Count);

        var dati = await archivio.DatiAsync(7, Ct);
        var vigoria = dati.Single(d => d.Parametro == "VIGORIA");
        Assert.Equal((ArchivioDati.Ricostruito, ArchivioDati.FontePaginaMappe, "lorenzo"), (vigoria.Tipo, vigoria.Fonte, vigoria.Autore));
        var vecchia = dati.Single(d => d.Parametro == "SFE" && d.Id == 0);
        Assert.Equal((ArchivioDati.Sostituito, ArchivioDati.Forzato), (vecchia.Stato, vecchia.Tipo));
    }

    private sealed class Finto : IUtentiRepository, IPermessiRepository, IAccessoUnicoRepository
    {
        public Task<IReadOnlyList<CredenzialiUtente>> GetCredenzialiAsync(string loginName, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<CredenzialiUtente>>([]);

        public Task<PermessiUtente?> GetPermessiAsync(int idUtente, CancellationToken ct = default) =>
            Task.FromResult<PermessiUtente?>(new PermessiUtente(idUtente, true, true, true, false, false, null, new HashSet<string>()));

        public Task<AnagraficaUtente?> GetAnagraficaAsync(int idUtente, CancellationToken ct = default) =>
            Task.FromResult<AnagraficaUtente?>(new AnagraficaUtente(idUtente, $"utente{idUtente}@perleuve.it", "N", "C", true));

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

    /// <summary>Proprietario e Giovanni sono interni Perleuve.</summary>
    private sealed class CategorieFinte : ICategorieUtentiRepository
    {
        public Task<SegnaliCategoria?> GetSegnaliAsync(int idUtente, IReadOnlyCollection<int> gruppiConsulenza, CancellationToken ct = default) =>
            Task.FromResult<SegnaliCategoria?>(new(idUtente, $"utente{idUtente}@perleuve.it", true, false, false, null, true));

        public Task<string> GetCategoriaAsync(int idUtente, CancellationToken ct = default) =>
            Task.FromResult(idUtente is 10058 or 24 ? CategorieUtente.Interno : CategorieUtente.Dormiente);
    }

    private WebApplicationFactory<AccessoUnicoOptions> Avvia() =>
        new WebApplicationFactory<AccessoUnicoOptions>().WithWebHostBuilder(b =>
        {
            b.UseSetting("AccessoUnico:Database", Path.Combine(_cartella, "accesso.db"));
            b.UseSetting("AccessoUnico:FileSegreti", Path.Combine(_cartella, "segreti.json"));
            b.UseSetting("AccessoUnico:ChiavePrivata", Path.Combine(_cartella, "chiave.pem"));
            b.UseSetting("AccessoUnico:App:lettore:AgisceCome", "99");
            b.UseSetting("AccessoUnico:App:lettore:Abilitata", "true");
            b.UseSetting("Reportistica:Database", Path.Combine(_cartella, "reportistica.db"));
            b.ConfigureTestServices(s =>
            {
                var finto = new Finto();
                s.AddSingleton<IUtentiRepository>(finto);
                s.AddSingleton<IPermessiRepository>(finto);
                s.AddSingleton<IAccessoUnicoRepository>(finto);
                s.AddSingleton<ICategorieUtentiRepository>(new CategorieFinte());
            });
        });

    private string Segreto(string app) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(_cartella, "segreti.json")))![app];

    private async Task<HttpResponseMessage> TokenAsync(HttpClient client, string app, string scopi) =>
        await client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials", ["client_id"] = app, ["client_secret"] = Segreto(app), ["scope"] = scopi,
        }));

    private static async Task<string> AccessTokenAsync(HttpResponseMessage risposta)
    {
        var testo = await risposta.Content.ReadAsStringAsync();
        Assert.True(risposta.IsSuccessStatusCode, testo);
        return JsonDocument.Parse(testo).RootElement.GetProperty("access_token").GetString()!;
    }

    private static HttpRequestMessage Con(HttpMethod metodo, string percorso, string token, object? corpo = null)
    {
        var r = new HttpRequestMessage(metodo, percorso) { Content = corpo is null ? null : JsonContent.Create(corpo) };
        r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return r;
    }

    [Fact]
    public async Task Token_ConLoScopoDellArchivio_SoloPerIClientCheScrivono()
    {
        await using var api = Avvia();
        var client = api.CreateClient();

        // Boss e Giovanni (appsettings): lettura e archivio insieme; Giovanni agisce come l'utente 24.
        var boss = new JsonWebToken(await AccessTokenAsync(await TokenAsync(client, "boss", "mappe.lettura mappe.archivio")));
        Assert.Equal("mappe.lettura mappe.archivio", boss.GetClaim("scope").Value);
        var giovanni = new JsonWebToken(await AccessTokenAsync(await TokenAsync(client, "giovanni", OidcPerleuve.ScopoArchivio)));
        Assert.Equal("24", giovanni.Subject);
        Assert.Equal("giovanni", giovanni.GetClaim(OidcPerleuve.ClaimVia).Value);

        // Un client di servizio senza ScriveArchivio non ottiene lo scopo.
        Assert.False((await TokenAsync(client, "lettore", OidcPerleuve.ScopoArchivio)).IsSuccessStatusCode);
        Assert.Equal(4, RegistrazioneApp.Descrittore("x", new AppEsternaOptions { AgisceCome = 1, ScriveArchivio = true }, "s")!.Permissions.Count);
    }

    [Fact]
    public async Task Rotte_DellArchivio_VoglionoLoScopoDiScrittura()
    {
        await using var api = Avvia();
        var client = api.CreateClient();
        var lettura = await AccessTokenAsync(await TokenAsync(client, "boss", OidcPerleuve.ScopoLettura));
        var archivio = await AccessTokenAsync(await TokenAsync(client, "boss", OidcPerleuve.ScopoArchivio));
        var lettore = await AccessTokenAsync(await TokenAsync(client, "lettore", OidcPerleuve.ScopoLettura));

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/app/archivio?azienda=7")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(Con(HttpMethod.Get, "/api/app/archivio?azienda=7", lettura))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(Con(HttpMethod.Get, "/api/app/archivio?azienda=7", lettore))).StatusCode);

        // Con lo scopo si passa: senza azienda 400, invio vuoto 400, righe sbagliate scartate una per una.
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(Con(HttpMethod.Get, "/api/app/archivio", archivio))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(Con(HttpMethod.Post, "/api/app/archivio", archivio, new { dati = Array.Empty<object>() }))).StatusCode);
        var risposta = await client.SendAsync(Con(HttpMethod.Post, "/api/app/archivio?prova=true", archivio, new
        {
            fonte = "pagina_satta", tipo = "rilevato",
            dati = new object[] { new { idEnte = 7, anno = 2026, parametro = "VIGORIA", valore = 40, idVigneto = 1 }, new { idEnte = 0, anno = 2026, parametro = "x" } },
        }));
        var testo = await risposta.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
        var esito = JsonSerializer.Deserialize<EsitoInvioArchivioDto>(testo, JsonSerializerOptions.Web)!;
        Assert.True(esito.Prova);
        Assert.Equal(2, esito.Scartati);
        Assert.StartsWith("boss-", esito.Invio);
    }
}
