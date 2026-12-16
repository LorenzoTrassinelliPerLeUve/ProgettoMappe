using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.Extensions.Logging;
using ProgettoMappe.Contracts;
using ProgettoMappe.Web.Portale;

namespace ProgettoMappe.Web.Report;

/// <summary>
/// Se chi è entrato è un interno Perleuve, per le voci di menù riservate (task #501: «Analisi e controllo dell'indice» nel menù
/// Report). Chiede l'esperienza all'Api e la ricorda 5 minuti per utente, così la tendina non chiama l'Api a ogni pagina. In dubbio
/// (Api che non risponde, utente non entrato) dice no; in Development senza login sì con <c>Reportistica:AutoreDiProva</c>, come le
/// pagine riservate.
/// </summary>
public sealed class InternoPerleuve(PortaleApiClient portale, IConfiguration configurazione, IWebHostEnvironment ambiente,
    ILogger<InternoPerleuve> logger)
{
    private static readonly ConcurrentDictionary<int, (bool Interno, DateTimeOffset Scade)> Memoria = new();
    private static readonly TimeSpan Durata = TimeSpan.FromMinutes(5);

    public async Task<bool> EInternoAsync(ClaimsPrincipal? utente)
    {
        if (utente is not { Identity.IsAuthenticated: true })
            return ambiente.IsDevelopment() && configurazione["Reportistica:AutoreDiProva"] is { Length: > 0 };
        if (UtentePortale.IdUtente(utente) is not { } id)
            return false;
        var adesso = DateTimeOffset.UtcNow;
        if (Memoria.TryGetValue(id, out var noto) && noto.Scade > adesso)
            return noto.Interno;
        try
        {
            var interno = (await portale.GetEsperienzaAsync(id)).Dati?.Esperienza == TipiEsperienza.Interno;
            Memoria[id] = (interno, adesso + Durata);
            return interno;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning("Menù Report: esperienza dell'utente {Utente} non letta ({Messaggio})", id, ex.Message);
            return false;
        }
    }
}
