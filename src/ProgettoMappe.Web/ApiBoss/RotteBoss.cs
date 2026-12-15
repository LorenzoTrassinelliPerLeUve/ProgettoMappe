using System.Text.Json;
using System.Text.RegularExpressions;
using ProgettoMappe.Web.Accesso;
using ProgettoMappe.Web.IndiceBigot;
using ProgettoMappe.Web.Portale;
using ProgettoMappe.Web.Services;

namespace ProgettoMappe.Web.ApiBoss;

/// <summary>
/// API in sola lettura per il boss (task #479, docs/api-boss.md): <c>/api-boss/…</c>, solo con il token di un client di
/// servizio (<see cref="AccessoServizio"/>), come la persona per cui agisce. Riusa i client dell'Api e i calcoli delle
/// pagine; i file dei report (PowerPoint, PDF, Excel) restano alle loro rotte, elencate da <c>/api-boss/aziende/{id}/file</c>.
/// </summary>
public static partial class RotteBoss
{
    /// <summary>
    /// Sezioni del portale che il boss legge (GET inoltrata a <c>api/portale/…</c> con i permessi della persona). Fuori:
    /// amministrazione (utenti, abilitazioni, gruppi, notifiche, impostazioni, account), bollettini e scritture.
    /// </summary>
    [GeneratedRegex(@"^(utente|esperienza|indicatori(/[a-z-]+)?|rilievi/esporta|asportazioni|galleria|dashboard-nutrizione|vigneti(/esporta|/\d+)?"
        + @"|produzione/obiettivi(/\d+/\d+)?|concimazioni/(unita|fattori|resoconto|opzioni|esporta)"
        + @"|trattamenti/(giornalieri|pressione|probabilita|protezione|\d+)"
        + @"|(?!utenti|abilitazioni|gruppi-utenti|notifiche|impostazioni|account|bollettini|scritture)[a-z][a-z-]*(/aziende|/vigneti|/sottovigneti)?)$")]
    private static partial Regex SezioniPortale();

    /// <summary>Percorso (dopo <c>api/portale/</c>) che il boss può leggere.</summary>
    public static bool PortaleAmmesso(string percorso) => SezioniPortale().IsMatch(percorso.Trim('/'));

    public static void Mappa(WebApplication app)
    {
        var boss = app.MapGroup("/api-boss").RequireAuthorization(AccessoServizio.Politica)
            .AddEndpointFilter(async (contesto, prossimo) =>
            {
                try
                {
                    return await prossimo(contesto);
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException
                                           && !contesto.HttpContext.RequestAborted.IsCancellationRequested)
                {
                    return Results.Json(new { title = "Il servizio dei dati non risponde adesso: riprova tra poco." },
                        statusCode: StatusCodes.Status502BadGateway);
                }
            });

        // Chi sta usando l'API: la persona per cui agisce il client e il client.
        boss.MapGet("/io", (HttpContext contesto) => Results.Ok(new
        {
            idUtente = UtentePortale.IdUtente(contesto.User),
            nome = contesto.User.Identity?.Name,
            via = AccessoServizio.Via(contesto.User),
        }));

        // Le aziende del perimetro di Mappe (quelle dei report), con il riepilogo della pagina iniziale.
        boss.MapGet("/aziende", async (AziendeApiClient aziende, CancellationToken ct) =>
            Results.Ok(await aziende.GetAziendeAsync(ct)));

        // Le annate e gli anni dell'azienda: anni dell'Indice Bigot e annate del report fine stagione (dal 1/11).
        boss.MapGet("/aziende/{azienda:int}/annate", async (int azienda, AziendeApiClient aziende, VignetiApiClient api, CancellationToken ct) =>
        {
            if ((await aziende.GetAziendeAsync(ct)).FirstOrDefault(a => a.Id == azienda) is not { } scelta)
                return Results.NotFound(new { title = "Azienda non disponibile." });
            var indice = await api.GetIndiceBigotReportAsync(azienda, ct);
            var anniIndice = indice is { Pronto: true } ? CalcoloIndiceBigot.Anni(indice.Righe) : [];
            var oggi = DateOnly.FromDateTime(DateTime.UtcNow);
            var annataCorrente = AnnataDi(oggi);
            return Results.Ok(new
            {
                azienda = scelta.Id,
                nome = scelta.Nome,
                anniIndiceBigot = anniIndice,
                indiceBigotPronto = indice?.Pronto ?? false,
                annataCorrente,
                settimanaCorrente = ProgettoMappe.Web.ReportSettimanale.SettimanaReport.Di(oggi).Codice,
            });
        });

        // Indice Bigot dell'azienda e dell'anno (assente = l'ultimo con dati): i numeri della pagina /indice-bigot.
        boss.MapGet("/aziende/{azienda:int}/indice-bigot", async (int azienda, int? anno, VignetiApiClient api, CancellationToken ct) =>
        {
            if (await api.GetIndiceBigotReportAsync(azienda, ct) is not { } report)
                return Results.NotFound(new { title = "Azienda non disponibile." });
            if (!report.Pronto)
                return Results.Json(new { title = "I dati dell'indice non sono ancora pronti, riprova tra poco." }, statusCode: StatusCodes.Status503ServiceUnavailable);
            return Results.Ok(DatiIndiceBigot(report, anno, DateTime.UtcNow.Year));
        });

        // Report fine stagione dell'annata: le slide che Mappe calcola da sola (report 2.0), con testo e numeri dei grafici.
        boss.MapGet("/aziende/{azienda:int}/fine-stagione", async (int azienda, int? annata, VignetiApiClient api, AziendeApiClient aziende,
            ReportisticaApiClient reportistica, ILoggerFactory log, CancellationToken ct) =>
        {
            if ((await aziende.GetAziendeAsync(ct)).FirstOrDefault(a => a.Id == azienda) is not { } scelta)
                return Results.NotFound(new { title = "Azienda non disponibile." });
            var anno = annata ?? AnnataDi(DateOnly.FromDateTime(DateTime.UtcNow));
            var dati = new ReportFineStagione.DatiFineStagione(scelta.Nome, anno, await api.GetMeteoReportFineStagioneAsync(azienda, ct),
                await api.GetCampoReportFineStagioneAsync(azienda, ct), await api.GetIndiceBigotReportAsync(azienda, ct));
            var impostazioni = await ReportFineStagione2.ReportFineStagione2.ImpostazioniAsync(reportistica, azienda, anno,
                log.CreateLogger(typeof(RotteBoss)), ct);
            var censimenti = await ReportFineStagione2.CensimentiEsca.LeggiAsync(api, azienda, anno, ct);
            var difesa = await api.GetDifesaReportFineStagioneAsync(azienda, ct);
            return Results.Ok(DatiFineStagione(dati, ReportFineStagione2.ReportFineStagione2.Automatiche(dati, impostazioni, censimenti, difesa)));
        });

        // I file dei report per l'azienda: indirizzi pronti da scaricare con lo stesso token.
        boss.MapGet("/aziende/{azienda:int}/file", (int azienda, int? annata, string? settimana, int? anno) =>
            Results.Ok(FileReport(azienda, annata ?? AnnataDi(DateOnly.FromDateTime(DateTime.UtcNow)), settimana, anno)));

        // Portale in sola lettura: la stessa risposta dell'Api, con i permessi della persona.
        boss.MapGet("/portale/{**percorso}", async (string percorso, HttpContext contesto, PortaleApiClient api, CancellationToken ct) =>
        {
            if (!PortaleAmmesso(percorso))
                return Results.Json(new { title = "Questa sezione del portale non è nell'API del boss." }, statusCode: StatusCodes.Status403Forbidden);
            var risposta = await api.LeggiAsync<JsonElement?>(UtentePortale.IdUtente(contesto.User)!.Value,
                $"api/portale/{percorso.Trim('/')}{contesto.Request.QueryString}", ct);
            return Rispondi(risposta);
        });

        // Bilancio idrico: stato dell'azienda e giorni di un vigneto (le stesse letture della pagina, mai un ricalcolo).
        boss.MapGet("/bilancio-idrico/{azienda:int}", async (int azienda, HttpContext contesto, PortaleApiClient api, CancellationToken ct) =>
            Rispondi(await api.LeggiAsync<JsonElement?>(UtentePortale.IdUtente(contesto.User)!.Value,
                $"api/bilancio-idrico/aziende/{azienda}/stato", ct)));
        boss.MapGet("/bilancio-idrico/{azienda:int}/vigneti/{vigneto:int}", async (int azienda, int vigneto, HttpContext contesto,
            PortaleApiClient api, CancellationToken ct) =>
            Rispondi(await api.LeggiAsync<JsonElement?>(UtentePortale.IdUtente(contesto.User)!.Value,
                $"api/bilancio-idrico/aziende/{azienda}/vigneti/{vigneto}{contesto.Request.QueryString}", ct)));
    }

    /// <summary>Annata agraria di una data: dal 1/11 è quella dell'anno dopo (come il report fine stagione).</summary>
    public static int AnnataDi(DateOnly giorno) => giorno.Month >= 11 ? giorno.Year + 1 : giorno.Year;

    private static IResult Rispondi(RispostaPortale<JsonElement?> risposta) =>
        risposta.Riuscita
            ? risposta.Dati is { } dati ? Results.Json(dati) : Results.NoContent()
            : Results.Json(new { title = risposta.Errore }, statusCode: risposta.Stato is >= 400 ? risposta.Stato : StatusCodes.Status502BadGateway);

    [GeneratedRegex(@"<(script|style)[\s\S]*?</\1>|<[^>]+>")]
    private static partial Regex Etichette();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spazi();

    /// <summary>Il testo leggibile di un pezzo di HTML: senza etichette, entità decodificate, spazi uniti.</summary>
    public static string Testo(string html) =>
        Spazi().Replace(System.Net.WebUtility.HtmlDecode(Etichette().Replace(html, " ")), " ").Trim();

    /// <summary>Le slide automatiche del fine stagione 2.0 in ordine: numero, titolo del catalogo, testo, dati dei grafici, fonte.</summary>
    public static object DatiFineStagione(ReportFineStagione.DatiFineStagione dati,
        IReadOnlyDictionary<int, ReportFineStagione2.SlidePronta> automatiche) => new
    {
        azienda = dati.Azienda,
        annata = dati.Annata,
        slide = automatiche.Values.OrderBy(s => ReportFineStagione2.CatalogoSlide2.Ordine(s.Numero)).Select(s => new
        {
            numero = s.Numero,
            titolo = ReportFineStagione2.CatalogoSlide2.Voce(s.Numero)?.Titolo,
            testo = Testo(s.Html),
            dati = s.Dati,
            fonte = s.Fonte,
        }),
    };

    /// <summary>I numeri della pagina Indice Bigot per l'azienda intera in un anno.</summary>
    public static object DatiIndiceBigot(ProgettoMappe.Contracts.IndiceBigotReportDto report, int? anno, int annoCorrente)
    {
        var filtro = new FiltroIndice(null, null, null, null);
        var righe = filtro.Righe(report);
        var anni = CalcoloIndiceBigot.Anni(righe);
        if (CalcoloIndiceBigot.AnnoScelto(righe, anno) is not { } a)
            return new { anni, anno = (int?)null };
        return new
        {
            anni,
            anno = (int?)a,
            kpi = CalcoloIndiceBigot.Kpi(righe, FiltroIndice.Superfici(report), a),
            istogramma = CalcoloIndiceBigot.Istogramma(righe, a),
            perVigna = RiassuntoIndice.Tabella(report, filtro, Raggruppamento.Vigna, a, annoCorrente),
            perVitigno = RiassuntoIndice.Tabella(report, filtro, Raggruppamento.Vitigno, a, annoCorrente),
            vigneti = CalcoloIndiceBigot.Indici(righe.Where(r => r.Anno == a)),
            avvisi = PowerPointIndiceBigot.Avvisi(report, filtro, a),
        };
    }

    /// <summary>Gli indirizzi dei file dei report di un'azienda (relativi al sito: si chiamano con lo stesso token).</summary>
    public static IReadOnlyList<object> FileReport(int azienda, int annata, string? settimana, int? anno)
    {
        var s = string.IsNullOrWhiteSpace(settimana) ? "" : "&settimana=" + Uri.EscapeDataString(settimana.Trim());
        var a = anno is { } x ? $"&anno={x}" : "";
        var file = new List<object>();
        foreach (var lingua in new[] { "it", "en" })
        {
            file.Add(new { report = "fine-stagione", formato = "pptx", lingua, url = $"/report-fine-stagione/powerpoint?azienda={azienda}&annata={annata}&lingua={lingua}" });
            file.Add(new { report = "fine-stagione", formato = "pdf", lingua, url = $"/report-fine-stagione/pdf?azienda={azienda}&annata={annata}&lingua={lingua}" });
            file.Add(new { report = "settimanale", formato = "pptx", lingua, url = $"/report-settimanale/powerpoint?azienda={azienda}{s}&lingua={lingua}" });
            file.Add(new { report = "settimanale", formato = "pdf", lingua, url = $"/report-settimanale/pdf?azienda={azienda}{s}&lingua={lingua}" });
        }
        file.Add(new { report = "fine-stagione-2", formato = "html", lingua = "it", url = $"/report-fine-stagione-2/report?azienda={azienda}&annata={annata}" });
        file.Add(new { report = "meta-stagione", formato = "pptx", lingua = "it", url = $"/report-meta-stagione/powerpoint?azienda={azienda}&annata={annata}" });
        file.Add(new { report = "indice-bigot", formato = "pptx", lingua = "it", url = $"/indice-bigot/powerpoint?azienda={azienda}{a}" });
        file.Add(new { report = "indice-bigot", formato = "xlsx", lingua = "it", url = $"/indice-bigot/esporta?azienda={azienda}{a}" });
        file.Add(new { report = "analisi-suolo", formato = "pptx", lingua = "it", url = $"/report-analisi-suolo/powerpoint?azienda={azienda}{a}" });
        return file;
    }
}
