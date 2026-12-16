using Microsoft.AspNetCore.Mvc;
using ProgettoMappe.Api.AccessoUnico;
using ProgettoMappe.Api.Portale;
using ProgettoMappe.Api.Servizi;
using ProgettoMappe.Contracts;
using ProgettoMappe.Infrastructure.Reportistica;
using ProgettoMappe.Infrastructure.Repositories.IndiceBigot;

namespace ProgettoMappe.Api.Controllers;

/// <summary>
/// Archivio provvisorio di Mappe via API (task #511, docs/api-boss.md): i client di servizio con
/// <see cref="AppEsternaOptions.ScriveArchivio"/> (il boss, l'agente di Giovanni) leggono e scrivono i dati fuori dal 4g con un
/// access token <c>client_credentials</c> che ha lo scopo <see cref="OidcPerleuve.ScopoArchivio"/>. È l'unica scrittura di questi
/// client: il resto di Mappe resta in sola lettura e nel 4g non si scrive niente. Solo per interni Perleuve.
/// </summary>
public partial class AccessoUnicoController
{
    /// <summary>I dati dell'archivio di un'azienda: gli attivi, o tutto lo storico con <c>storia=true</c>; filtri facoltativi.</summary>
    [HttpGet("api/app/archivio")]
    public async Task<ActionResult<IReadOnlyList<DatoArchivioDto>>> Archivio(int? azienda, int? anno, int? vigneto, string? parametro,
        bool storia, CancellationToken ct)
    {
        var (errore, _, _) = await ClientArchivioAsync(ct);
        if (errore is not null) return errore;
        if (azienda is not { } idEnte)
            return Errore(StatusCodes.Status400BadRequest, "Indica l'azienda: ?azienda=IdEnte (facoltativi anno, vigneto, parametro, storia).");
        if (!await Servizio<PerimetroAziende>().ContieneAsync(idEnte, ct))
            return Errore(StatusCodes.Status404NotFound, "Azienda non disponibile in Mappe.");

        var dati = await Servizio<ArchivioReportistica>().DatiAsync(idEnte, ct);
        return Ok(dati.Where(d => (storia || d.Stato == ArchivioDati.Attivo) && (anno is null || d.Anno == anno)
                && (vigneto is null || d.IdVigneto == vigneto)
                && (string.IsNullOrWhiteSpace(parametro) || string.Equals(d.Parametro, ArchivioDati.NormalizzaParametro(parametro), StringComparison.OrdinalIgnoreCase)))
            .ToList());
    }

    /// <summary>
    /// Import in blocco (anche un dato solo): ogni riga si controlla da sola, le buone entrano, le altre si scartano col motivo;
    /// un dato uguale all'ultimo della sua chiave resta «invariato» (rimandare lo stesso file non cambia niente).
    /// <c>?prova=true</c> = dice cosa succederebbe senza scrivere.
    /// </summary>
    [HttpPost("api/app/archivio")]
    public async Task<ActionResult<EsitoInvioArchivioDto>> ScriviArchivio(InvioArchivioDto invio, bool prova, CancellationToken ct)
    {
        var (errore, chi, nomeApp) = await ClientArchivioAsync(ct);
        if (errore is not null) return errore;
        var dati = invio.Dati ?? [];
        if (dati.Count == 0)
            return Errore(StatusCodes.Status400BadRequest, "Nessun dato: manda { \"dati\": [ … ] }.");
        if (dati.Count > ArchivioDati.MassimoDati)
            return Errore(StatusCodes.Status400BadRequest, $"Troppi dati in un invio (massimo {ArchivioDati.MassimoDati}): dividili.");

        var perimetro = Servizio<PerimetroAziende>();
        var snapshot = HttpContext.RequestServices.GetService<SnapshotIndiceBigot>();
        var vignetiAzienda = new Dictionary<int, HashSet<int>?>();
        var esiti = new List<EsitoDatoArchivioDto>();
        var buoni = new List<(int, NuovoDatoArchivioDto)>();
        for (var i = 0; i < dati.Count; i++)
        {
            var riga = i + 1;
            var (dato, motivo) = ArchivioDati.Controlla(dati[i], invio.Tipo, invio.Fonte);
            if (dato is not null && !vignetiAzienda.ContainsKey(dato.IdEnte))
                vignetiAzienda[dato.IdEnte] = !await perimetro.ContieneAsync(dato.IdEnte, ct) ? null
                    : snapshot is not null && await snapshot.AziendaAsync(dato.IdEnte, ct) is { } indice
                        ? indice.Vigneti.Select(v => v.Id).ToHashSet()
                        : [];
            if (dato is not null && vignetiAzienda[dato.IdEnte] is null)
                motivo = $"L'azienda {dato.IdEnte} non è disponibile in Mappe.";
            else if (dato is { IdVigneto: > 0 } && !vignetiAzienda[dato.IdEnte]!.Contains(dato.IdVigneto.Value))
                motivo = vignetiAzienda[dato.IdEnte]!.Count == 0
                    ? "I vigneti dell'azienda non sono ancora noti (dati dell'indice non pronti): riprova fra qualche minuto."
                    : $"Il vigneto {dato.IdVigneto} non è dell'azienda {dato.IdEnte}.";
            if (motivo is not null)
                esiti.Add(new EsitoDatoArchivioDto(riga, ArchivioDati.Scartato, motivo, null));
            else
                buoni.Add((riga, dato!));
        }

        var codice = $"{nomeApp}-{_orologioArchivio.GetUtcNow():yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..6]}";
        if (buoni.Count > 0)
            esiti.AddRange(await Servizio<ArchivioReportistica>().ImportaAsync(buoni, chi!.Email is { Length: > 0 } email ? email : chi.IdUtente.ToString(),
                nomeApp!, codice, prova, _orologioArchivio.GetUtcNow(), ct));
        esiti.Sort((a, b) => a.Riga.CompareTo(b.Riga));

        var esito = new EsitoInvioArchivioDto(codice, prova, esiti.Count(e => e.Esito == ArchivioDati.Entrato),
            esiti.Count(e => e.Esito == ArchivioDati.Invariato), esiti.Count(e => e.Esito == ArchivioDati.Scartato), esiti);
        _logger.LogInformation("Archivio provvisorio{Prova}: invio {Invio} da {App} per l'utente {IdUtente}: {Entrati} entrati, {Invariati} invariati, {Scartati} scartati",
            prova ? " (prova, niente scritto)" : "", codice, nomeApp, chi!.IdUtente, esito.Entrati, esito.Invariati, esito.Scartati);
        return Ok(esito);
    }

    private static readonly TimeProvider _orologioArchivio = TimeProvider.System;

    /// <summary>
    /// Il client di servizio che chiama l'archivio: access token di un client acceso con <see cref="AppEsternaOptions.AgisceCome"/>
    /// e <see cref="AppEsternaOptions.ScriveArchivio"/>, scopo <see cref="OidcPerleuve.ScopoArchivio"/>, persona attiva e interna.
    /// </summary>
    private async Task<(ActionResult? Errore, ProfiloAccessoDto? Chi, string? App)> ClientArchivioAsync(CancellationToken ct)
    {
        var servizi = _opzioni.App.Where(a => a.Value is { Abilitata: true, AgisceCome: > 0, ScriveArchivio: true }).Select(a => a.Key).ToList();
        if (TokenBearer() is not { } token || await _token.LeggiAsync(token, servizi, Emittenti()) is not { } verificato
            || _opzioni.App[verificato.App].AgisceCome != verificato.IdUtente)
            return (TokenNonValido(), null, null);
        if (!verificato.Scopi.Contains(OidcPerleuve.ScopoArchivio))
            return (Errore(StatusCodes.Status403Forbidden, $"Il token non ha lo scopo {OidcPerleuve.ScopoArchivio}: chiedilo a /connect/token."), null, null);
        if (_limiti.RichiesteApp.Conta(verificato.App) > Math.Max(1, _opzioni.App[verificato.App].LimiteAlMinuto))
            return (Errore(StatusCodes.Status429TooManyRequests, "Troppe richieste da questo client: riprova fra un minuto.", 60), null, null);

        var (errore, chi) = await ProfiloDiAsync(verificato.IdUtente, ct);
        if (errore is not null)
            return (errore, null, null);
        if (ServizioProfilo.NonAbilitato(chi!, _opzioni.App[verificato.App]))
            return (Errore(StatusCodes.Status403Forbidden, "L'utenza per cui agisce il client non è più abilitata."), null, null);
        if (HttpContext.RequestServices.GetService<EsperienzeUtenti>() is { } esperienze
            && (await esperienze.GetAsync(chi!.IdUtente, ct))?.Esperienza != TipiEsperienza.Interno)
            return (Errore(StatusCodes.Status403Forbidden, "L'archivio provvisorio è solo per Perleuve."), null, null);
        return (null, chi, verificato.App);
    }
}
