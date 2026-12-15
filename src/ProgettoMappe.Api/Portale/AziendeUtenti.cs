using Microsoft.Extensions.Caching.Memory;
using ProgettoMappe.Contracts;
using ProgettoMappe.Infrastructure.Repositories;

namespace ProgettoMappe.Api.Portale;

/// <summary>
/// Le aziende che l'utente della richiesta (<c>X-Mappe-Utente</c>) può vedere e cambiare fuori dal Portale (task #499, decisione
/// del proprietario 15/12): gli interni Perleuve tutte (poi vale il perimetro), i clienti (abbonati, consulenza) solo quelle
/// abbinate in <c>Utente_Ente</c>, chi è fuori o non trovato nessuna. Senza intestazione (accesso spento, lavori in background)
/// nessuna restrizione, come prima: il Web la mette su ogni chiamata (<c>UtenteVersoApi</c>). Tenute 5 minuti in memoria.
/// </summary>
public sealed class AziendeUtenti(
    IHttpContextAccessor contesto,
    EsperienzeUtenti esperienze,
    ILetturePortale letture,
    IMemoryCache cache)
{
    public const string MessaggioNonTua = "Questa azienda non è fra le tue.";

    private sealed record Ammesse(IReadOnlySet<int>? Ids);

    /// <summary>L'utente dell'intestazione, null se non c'è o non è un numero valido.</summary>
    public static int? IdUtente(HttpRequest richiesta) =>
        richiesta.Headers.TryGetValue(PortaleControllerBase.IntestazioneUtente, out var valore)
        && int.TryParse(valore, out var id) && id > 0
            ? id
            : null;

    /// <summary>Le aziende dell'utente della richiesta; null = nessuna restrizione (interno o richiesta senza utente).</summary>
    public async Task<IReadOnlySet<int>?> DellaRichiestaAsync(CancellationToken ct = default) =>
        contesto.HttpContext?.Request is { } richiesta && IdUtente(richiesta) is { } id
            ? await DiAsync(id, ct)
            : null;

    /// <summary>Le aziende di un utente; null = tutte (interno Perleuve).</summary>
    public async Task<IReadOnlySet<int>?> DiAsync(int idUtente, CancellationToken ct = default)
    {
        if (cache.TryGetValue(("aziende-utente", idUtente), out Ammesse? salvate) && salvate is not null)
        {
            return salvate.Ids;
        }

        var esperienza = (await esperienze.GetAsync(idUtente, ct))?.Esperienza;
        IReadOnlySet<int>? ids = esperienza switch
        {
            TipiEsperienza.Interno => null,
            TipiEsperienza.Consulenza or TipiEsperienza.Abbonato =>
                (await letture.AziendeAbbinateAsync(idUtente, ct)).Select(a => a.Id).ToHashSet(),
            _ => new HashSet<int>(),
        };
        cache.Set(("aziende-utente", idUtente), new Ammesse(ids), EsperienzeUtenti.Durata);
        return ids;
    }

    /// <summary>L'utente della richiesta può vedere questa azienda (senza utente o interno: sì, poi decide il perimetro).</summary>
    public async Task<bool> AmmessaAsync(int idAzienda, CancellationToken ct = default) =>
        await DellaRichiestaAsync(ct) is not { } ammesse || ammesse.Contains(idAzienda);

    /// <summary>L'utente della richiesta è un interno Perleuve, o la richiesta non ha utente (lavori dell'Api, accesso spento).</summary>
    public async Task<bool> SenzaRestrizioniAsync(CancellationToken ct = default) => await DellaRichiestaAsync(ct) is null;

    /// <summary>Solo le righe delle aziende dell'utente.</summary>
    public async Task<List<T>> FiltraAsync<T>(IEnumerable<T> righe, Func<T, int> azienda, CancellationToken ct = default) =>
        await DellaRichiestaAsync(ct) is { } ammesse ? righe.Where(r => ammesse.Contains(azienda(r))).ToList() : righe.ToList();
}
