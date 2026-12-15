using Microsoft.AspNetCore.Mvc;
using ProgettoMappe.Api.Portale;

namespace ProgettoMappe.Api.Controllers;

/// <summary>
/// Gli elenchi di tutte le aziende ristretti a quelle dell'utente della richiesta (task #499, <see cref="AziendeUtenti"/>). Senza
/// contesto (controller creati dai test) o senza il servizio, l'elenco resta com'è.
/// </summary>
public static class ElenchiPerUtente
{
    public static async Task<List<T>> SoloDellUtenteAsync<T>(this ControllerBase controller, IEnumerable<T> righe,
        Func<T, int> azienda, CancellationToken ct = default) =>
        controller.HttpContext?.RequestServices.GetService<AziendeUtenti>() is { } utente
            ? await utente.FiltraAsync(righe, azienda, ct)
            : righe.ToList();

    /// <summary>Le aziende dell'utente; null = nessuna restrizione.</summary>
    public static async Task<IReadOnlySet<int>?> AziendeDellUtenteAsync(this ControllerBase controller, CancellationToken ct = default) =>
        controller.HttpContext?.RequestServices.GetService<AziendeUtenti>() is { } utente ? await utente.DellaRichiestaAsync(ct) : null;
}
