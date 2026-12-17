using Microsoft.AspNetCore.Mvc;
using ProgettoMappe.Api.Portale;
using ProgettoMappe.Api.Servizi;
using ProgettoMappe.Contracts;
using ProgettoMappe.Infrastructure.Reportistica;
using ProgettoMappe.Infrastructure.Repositories.IndiceBigot;

namespace ProgettoMappe.Api.Controllers;

/// <summary>
/// Correzioni a mano dell'Indice Bigot (task #501, «correzioni post-elaborazione» di Giovanni Bigot) nel SQLite di Mappe
/// (<see cref="ArchivioReportistica"/>), mai nel 4g. Solo interni Perleuve, anche in lettura: la pagina che le usa mostra
/// equazione e pesi dell'indice. L'autore lo mette il Web dall'utente entrato.
/// </summary>
[ApiController]
[Route("api/indice-bigot/correzioni")]
public class CorrezioniIndiceController(ArchivioReportistica archivio, PerimetroAziende perimetro, SnapshotIndiceBigot snapshot,
    TimeProvider? orologio = null, EsperienzeUtenti? esperienze = null) : ControllerBase
{
    private readonly TimeProvider _orologio = orologio ?? TimeProvider.System;

    public const string SoloInterni = "Le correzioni dell'indice sono solo per Perleuve.";

    /// <summary>Le correzioni dell'azienda nell'annata e in quella prima (ultime versioni).</summary>
    [HttpGet]
    public async Task<ActionResult<CorrezioniIndiceDto>> Get(int azienda, int anno, CancellationToken ct)
    {
        if (!await InternoAsync(ct))
            return StatusCode(StatusCodes.Status403Forbidden, SoloInterni);
        if (anno is < ObiettiviBigot.AnnoDa or > ObiettiviBigot.AnnoA)
            return BadRequest("Annata non valida.");
        if (!await perimetro.ContieneAsync(azienda, ct))
            return NotFound();
        return await archivio.CorrezioniAsync(azienda, anno, ct);
    }

    /// <summary>Le versioni di una correzione, dalla più recente.</summary>
    [HttpGet("storico")]
    public async Task<ActionResult<IReadOnlyList<CorrezioneIndiceDto>>> Storico(int azienda, int vigneto, int anno, string parametro, CancellationToken ct)
    {
        if (!await InternoAsync(ct))
            return StatusCode(StatusCodes.Status403Forbidden, SoloInterni);
        if (CorrezioniIndice.Normalizza(parametro) is not { } p)
            return BadRequest("Parametro non valido.");
        if (!await perimetro.ContieneAsync(azienda, ct))
            return NotFound();
        return Ok(await archivio.StoricoCorrezioneAsync(azienda, vigneto, anno, p, ct));
    }

    [HttpPut]
    public async Task<ActionResult<CorrezioniIndiceDto>> Salva(SalvaCorrezioneIndiceDto richiesta, CancellationToken ct)
    {
        if (!await InternoAsync(ct))
            return StatusCode(StatusCodes.Status403Forbidden, SoloInterni);
        if (string.IsNullOrWhiteSpace(richiesta.Autore))
            return StatusCode(StatusCodes.Status403Forbidden, "Serve un utente entrato per correggere l'indice.");
        if (CorrezioniIndice.Controlla(richiesta) is { } errore)
            return BadRequest(errore);
        if (!await perimetro.ContieneAsync(richiesta.IdEnte, ct))
            return NotFound();
        if (await snapshot.AziendaAsync(richiesta.IdEnte, ct) is not { } dati)
            return Conflict("I dati dell'indice non sono ancora pronti: riprova fra qualche minuto.");
        if (dati.Vigneti.All(v => v.Id != richiesta.IdVigneto))
            return BadRequest("Il vigneto non è di questa azienda.");

        await archivio.SalvaCorrezioneAsync(richiesta with { Parametro = CorrezioniIndice.Normalizza(richiesta.Parametro)! },
            richiesta.Autore.Trim(), _orologio.GetUtcNow(), ct);
        return await archivio.CorrezioniAsync(richiesta.IdEnte, richiesta.Anno, ct);
    }

    /// <summary>Le scelte attive della pagina a matrici (task #513) dell'azienda nell'annata, dall'archivio provvisorio.</summary>
    [HttpGet("matrici")]
    public async Task<ActionResult<IReadOnlyList<DatoArchivioDto>>> Matrici(int azienda, int anno, CancellationToken ct)
    {
        if (!await InternoAsync(ct))
            return StatusCode(StatusCodes.Status403Forbidden, SoloInterni);
        if (!await perimetro.ContieneAsync(azienda, ct))
            return NotFound();
        return Ok((await archivio.DatiAsync(azienda, ct))
            .Where(d => d.Stato == ArchivioDati.Attivo && d.Anno == anno && MatriciIndice.DiMatrice(d.Parametro)).ToList());
    }

    /// <summary>Una scelta della pagina a matrici nell'archivio provvisorio (fonte «pagina di Mappe»), mai nel 4g.</summary>
    [HttpPost("matrici")]
    public async Task<ActionResult<EsitoDatoArchivioDto>> SalvaMatrice(SalvaMatriceDto r, CancellationToken ct)
    {
        if (!await InternoAsync(ct))
            return StatusCode(StatusCodes.Status403Forbidden, SoloInterni);
        if (string.IsNullOrWhiteSpace(r.Autore))
            return StatusCode(StatusCodes.Status403Forbidden, "Serve un utente entrato per salvare.");
        if (!MatriciIndice.DiMatrice(r.Parametro))
            return BadRequest($"Il parametro deve cominciare con «{MatriciIndice.Prefisso}».");
        var (dato, errore) = ArchivioDati.Controlla(new NuovoDatoArchivioDto(r.IdEnte, r.IdVigneto, r.Anno, r.Parametro, "", r.Valore,
            string.IsNullOrWhiteSpace(r.Testo) ? null : r.Testo, r.Tipo, ArchivioDati.FontePaginaMappe, r.Motivo), ArchivioDati.Forzato, null);
        if (dato is null)
            return BadRequest(errore);
        if (!await perimetro.ContieneAsync(r.IdEnte, ct))
            return NotFound();
        if (r.IdVigneto > 0)
        {
            if (await snapshot.AziendaAsync(r.IdEnte, ct) is not { } dati)
                return Conflict("I dati dell'indice non sono ancora pronti: riprova fra qualche minuto.");
            if (dati.Vigneti.All(v => v.Id != r.IdVigneto))
                return BadRequest("Il vigneto non è di questa azienda.");
        }
        var esiti = await archivio.ImportaAsync([(1, dato)], r.Autore.Trim(), "", "matrici-" + Guid.NewGuid().ToString("N")[..12],
            prova: false, _orologio.GetUtcNow(), ct);
        return esiti.Single() is { Esito: ArchivioDati.Scartato } scartato ? BadRequest(scartato.Motivo) : Ok(esiti.Single());
    }

    /// <summary>
    /// I valori corretti dell'azienda, tutte le annate, per i report (fine stagione 2.0 usa l'indice corretto): li legge chi vede
    /// l'azienda (lo controlla <c>ControlloAziende</c> sulla rotta), quindi senza motivo né autore, che restano interni.
    /// </summary>
    [HttpGet("/api/aziende/{azienda:int}/indice-bigot/correzioni")]
    public async Task<ActionResult<IReadOnlyList<CorrezioneIndiceDto>>> ValoriCorretti(int azienda, CancellationToken ct)
    {
        if (!await perimetro.ContieneAsync(azienda, ct))
            return NotFound();
        var correzioni = await archivio.CorrezioniValideAsync(azienda, ct);
        return Ok(correzioni.Select(c => c with { Motivo = "", Autore = "" }).ToList());
    }

    /// <summary>
    /// I vigneti esclusi dal report dell'annata dal consulente (parametro <c>ESCLUSO_REPORT</c> dell'archivio, prototipo v15): il report
    /// fine stagione 2.0 li toglie da tutte le slide. Li legge chi vede l'azienda (controllo sulla rotta), solo gli Id.
    /// </summary>
    [HttpGet("/api/aziende/{azienda:int}/report/vigneti-esclusi")]
    public async Task<ActionResult<IReadOnlyList<int>>> VignetiEsclusi(int azienda, int anno, CancellationToken ct)
    {
        if (anno is < ObiettiviBigot.AnnoDa or > ObiettiviBigot.AnnoA)
            return BadRequest("Annata non valida.");
        if (!await perimetro.ContieneAsync(azienda, ct))
            return NotFound();
        return Ok(ArchivioDati.Esclusi(await archivio.DatiAsync(azienda, ct), anno));
    }

    /// <summary>Le vendemmie reali caricate in Mappe (punto 3), ultime versioni.</summary>
    [HttpGet("/api/indice-bigot/vendemmie")]
    public async Task<ActionResult<VendemmieCaricateDto>> Vendemmie(int azienda, int anno, CancellationToken ct)
    {
        if (!await InternoAsync(ct))
            return StatusCode(StatusCodes.Status403Forbidden, SoloInterni);
        if (anno is < ObiettiviBigot.AnnoDa or > ObiettiviBigot.AnnoA)
            return BadRequest("Annata non valida.");
        if (!await perimetro.ContieneAsync(azienda, ct))
            return NotFound();
        return await archivio.VendemmieAsync(azienda, anno, ct);
    }

    /// <summary>Carica (o toglie, con righe vuote) le vendemmie: tutte le righe o nessuna; i vigneti devono essere dell'azienda.</summary>
    [HttpPut("/api/indice-bigot/vendemmie")]
    public async Task<ActionResult<VendemmieCaricateDto>> SalvaVendemmie(SalvaVendemmieDto richiesta, CancellationToken ct)
    {
        if (!await InternoAsync(ct))
            return StatusCode(StatusCodes.Status403Forbidden, SoloInterni);
        if (string.IsNullOrWhiteSpace(richiesta.Autore))
            return StatusCode(StatusCodes.Status403Forbidden, "Serve un utente entrato per caricare le vendemmie.");
        if (VendemmieCaricate.Controlla(richiesta) is { } errore)
            return BadRequest(errore);
        if (!await perimetro.ContieneAsync(richiesta.IdEnte, ct))
            return NotFound();
        if (await snapshot.AziendaAsync(richiesta.IdEnte, ct) is not { } dati)
            return Conflict("I dati dell'indice non sono ancora pronti: riprova fra qualche minuto.");
        var suoi = dati.Vigneti.Select(v => v.Id).ToHashSet();
        if (richiesta.Righe.FirstOrDefault(r => !suoi.Contains(r.IdVigneto)) is { } fuori)
            return BadRequest($"Il vigneto {fuori.IdVigneto} non è di questa azienda.");

        await archivio.SalvaVendemmieAsync(richiesta, richiesta.Autore.Trim(), _orologio.GetUtcNow(), ct);
        return await archivio.VendemmieAsync(richiesta.IdEnte, richiesta.Anno, ct);
    }

    /// <summary>L'utente di <c>X-Mappe-Utente</c> è un interno Perleuve (senza il servizio delle esperienze, solo nei test: sì).</summary>
    private async Task<bool> InternoAsync(CancellationToken ct)
    {
        if (esperienze is null)
            return true;
        if (!Request.Headers.TryGetValue(PortaleControllerBase.IntestazioneUtente, out var valore) || !int.TryParse(valore, out var idUtente))
            return false;
        return (await esperienze.GetAsync(idUtente, ct))?.Esperienza == TipiEsperienza.Interno;
    }
}
