using Microsoft.AspNetCore.Mvc;
using ProgettoMappe.Api.Servizi;
using ProgettoMappe.Contracts;
using ProgettoMappe.Infrastructure.Fenologia;

namespace ProgettoMappe.Api.Controllers;

/// <summary>
/// La previsione delle fasi (task #487): letture dall'archivio delle previsioni (mai un calcolo in una GET), stato e
/// ricalcolo a comando. Le stesse previsioni servono a bilancio idrico e difesa (<c>api/aziende/{id}/fenologia/previsioni</c>).
/// </summary>
[ApiController]
[Route("api")]
public class PrevisioniFenologiaController(ArchivioPrevisioniFenologia archivio, PerimetroAziende perimetro,
    PrevisioneFenologia? previsione = null) : ControllerBase
{
    [HttpGet("fenologia/previsioni/stato")]
    public async Task<StatoPrevisioniFenologiaDto> Stato(CancellationToken ct)
    {
        var (ultimo, riuscito) = await archivio.StatoAsync(ct);
        var (pacchetto, problema) = previsione?.Pacchetto() ?? (null, "Senza 4Grapes la previsione non si calcola.");
        return new StatoPrevisioniFenologiaDto(pacchetto is not null, problema, pacchetto?.CreatoIl, previsione?.GiroInCorso ?? false,
            riuscito?.Giorno, ultimo?.CalcolatoIlUtc, riuscito?.Vigneti ?? 0, ultimo?.Errore);
    }

    [HttpPost("fenologia/previsioni/ricalcola")]
    public ActionResult Ricalcola(IHostApplicationLifetime vita)
    {
        if (previsione is null) return StatusCode(503, "Senza 4Grapes la previsione non si calcola.");
        return previsione.Avvia(vita.ApplicationStopping) ? StatusCode(202) : StatusCode(409, "Un calcolo è già in corso.");
    }

    [HttpGet("aziende/{aziendaId:int}/fenologia/previsioni")]
    public async Task<ActionResult<PrevisioniAziendaDto>> Azienda(int aziendaId, CancellationToken ct)
    {
        if (!await perimetro.ContieneAsync(aziendaId, ct)) return NotFound();
        var (_, riuscito) = await archivio.StatoAsync(ct);
        if (riuscito is null)
            return new PrevisioniAziendaDto(false, "Le previsioni non sono ancora state calcolate.", null, null, []);
        var righe = await archivio.AziendaAsync(aziendaId, riuscito.Giorno, ct);
        return new PrevisioniAziendaDto(true, null, riuscito.Giorno, riuscito.Pacchetto, PerVigneto(righe));
    }

    [HttpGet("aziende/{aziendaId:int}/vigneti/{vignetoId:int}/fenologia/previsioni")]
    public async Task<ActionResult<StoriaPrevisioniVignetoDto>> Storia(int aziendaId, int vignetoId, [FromQuery] int? anno,
        CancellationToken ct)
    {
        if (!await perimetro.ContieneAsync(aziendaId, ct)) return NotFound();
        var a = anno ?? RicalcoloBilancioIdrico.OggiInItalia().Year;
        var righe = await archivio.StoriaVignetoAsync(aziendaId, vignetoId, a, ct);
        return new StoriaPrevisioniVignetoDto(vignetoId, a, righe.Select(r => new StoriaPrevisioneDto(r.Giorno, r.Fase.Fase,
            r.Fase.Stato, r.Fase.DataRaggiunta, r.Fase.DataPrevista, r.Fase.Forbice)).ToList());
    }

    /// <summary>Righe (una per vigneto e fase) → un DTO per vigneto, fasi nell'ordine della stagione.</summary>
    public static IReadOnlyList<PrevisioneVignetoDto> PerVigneto(IEnumerable<RigaPrevisioneFenologia> righe) =>
        righe.GroupBy(r => r.Vigneto.IdVigneto).OrderBy(g => g.Key).Select(g =>
        {
            var v = g.First().Vigneto;
            return new PrevisioneVignetoDto(v.IdVigneto, v.VitignoModello, v.IdPuntoMeteo, v.DistanzaKm, v.Avviso,
                g.OrderBy(r => Array.IndexOf(PacchettoFenologia.Ordine, r.Fase.Fase)).Select(r => new PrevisioneFaseDto(
                    r.Fase.Fase, r.Fase.Nome, r.Fase.Bbch, r.Fase.Stato, r.Fase.DataRaggiunta, r.Fase.DataPrevista, r.Fase.Forbice,
                    r.Fase.Metodo, r.Fase.GiorniMancano)).ToList());
        }).ToList();
}
