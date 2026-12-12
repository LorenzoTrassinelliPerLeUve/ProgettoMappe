using Microsoft.AspNetCore.Mvc;
using ProgettoMappe.Api.AccessoUnico;
using ProgettoMappe.Contracts;

namespace ProgettoMappe.Api.Controllers;

// Task #479: i client di servizio (il boss) entrano nel Web con il loro access token; il Web lo fa verificare qui.
public partial class AccessoUnicoController
{
    /// <summary>Intestazione con cui il Web passa l'indirizzo pubblico della richiesta (l'issuer dei token di OpenID Connect).</summary>
    public const string IntestazioneEmittente = "X-Mappe-Emittente";

    /// <summary>
    /// Verifica un access token di un client di servizio (Authorization: Bearer): firma, scadenza, client acceso con
    /// <see cref="AppEsternaOptions.AgisceCome"/>, scopo <see cref="OidcPerleuve.ScopoLettura"/> e persona ancora attiva.
    /// Solo per il Web: non è fra <see cref="PercorsiApp"/>, quindi vuole la chiave del Web. 401 = token non valido o revocato.
    /// </summary>
    [HttpGet("api/accesso/servizio")]
    public async Task<ActionResult<ServizioVerificatoDto>> Servizio(CancellationToken ct)
    {
        var servizi = _opzioni.App.Where(a => a.Value.Abilitata && a.Value.AgisceCome is > 0).Select(a => a.Key).ToList();
        var emittenti = Emittenti();
        if (Request.Headers[IntestazioneEmittente].ToString() is { Length: > 0 } pubblico
            && Uri.TryCreate(pubblico, UriKind.Absolute, out var indirizzo) && indirizzo.Scheme is "https" or "http")
            emittenti.Add(indirizzo.GetLeftPart(UriPartial.Authority) + "/");
        if (TokenBearer() is not { } token || await _token.LeggiAsync(token, servizi, emittenti) is not { } verificato
            || !verificato.Scopi.Contains(OidcPerleuve.ScopoLettura) || _opzioni.App[verificato.App].AgisceCome != verificato.IdUtente)
            return TokenNonValido();

        var (errore, chi) = await ProfiloDiAsync(verificato.IdUtente, ct);
        if (errore is not null)
            return errore;
        if (ServizioProfilo.NonAbilitato(chi!, _opzioni.App[verificato.App]))
            return Errore(StatusCodes.Status403Forbidden, "L'utenza per cui agisce il client non è più abilitata.");
        return Ok(new ServizioVerificatoDto(chi!.IdUtente, chi.Email, chi.Nome, verificato.App));
    }
}
