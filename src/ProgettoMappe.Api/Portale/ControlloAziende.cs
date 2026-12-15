using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace ProgettoMappe.Api.Portale;

/// <summary>
/// I clienti vedono e cambiano solo le loro aziende (task #499, punti 1 e 3 della revisione #497), in un posto solo per tutte le
/// rotte di Mappe con l'azienda nell'indirizzo (<c>api/aziende/{id}/…</c>, <c>api/bilancio-idrico/aziende/{id}</c>,
/// <c>api/reportistica/…/aziende/{id}</c>, <c>api/report-analisi-suolo/aziende/{id}</c>) o nel parametro <c>azienda</c>:
/// un'azienda non abbinata risponde 404, come un'azienda fuori perimetro. Le rotte che valgono per tutte le aziende (ricarica
/// delle copie, ricalcoli generali, LAORE per territorio) sono solo degli interni. Il Portale (<c>api/portale</c>) e le API delle
/// app fanno già i loro controlli e restano fuori. Gli elenchi (aziende, riepilogo, meteo, avvisi…) li filtrano i controller con
/// <see cref="AziendeUtenti"/>. Senza <c>X-Mappe-Utente</c> la richiesta passa com'era, tranne le scritture quando
/// <c>ControlloAziende:UtenteObbligatorio</c> è acceso (punto 15).
/// </summary>
public sealed partial class ControlloAziende(RequestDelegate avanti)
{
    public const string ChiaveUtenteObbligatorio = "ControlloAziende:UtenteObbligatorio";
    public const string MessaggioSenzaUtente = "Serve un utente entrato.";
    public const string MessaggioSoloInterni = "Questa funzione è riservata a Perleuve.";

    [GeneratedRegex(@"^/api/(?:aziende|bilancio-idrico/aziende|reportistica/[^/]+/aziende|report-analisi-suolo/aziende)/(?<id>-?\d+)(?:/|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RottaConAzienda();

    [GeneratedRegex(@"^/api/(?:report-settimanale-laore(?:/|$)|bilancio-idrico/ricalcolo$|[^/]+(?:/[^/]+)?/(?:ricarica|ricalcola)$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RottaSoloInterni();

    /// <summary>Le rotte che questo controllo guarda: le API di Mappe, non il Portale, l'accesso unico e le app di Jan.</summary>
    public static bool DiMappe(PathString percorso) =>
        percorso.StartsWithSegments("/api")
        && !percorso.StartsWithSegments("/api/portale")
        && !percorso.StartsWithSegments("/api/accesso")
        && !percorso.StartsWithSegments("/api/app");

    /// <summary>L'azienda della rotta o del parametro <c>azienda</c>, null se la richiesta non ne nomina una.</summary>
    public static int? Azienda(HttpRequest richiesta)
    {
        if (RottaConAzienda().Match(richiesta.Path.Value ?? "") is { Success: true } trovata
            && int.TryParse(trovata.Groups["id"].Value, out var id))
        {
            return id;
        }

        return richiesta.Query.TryGetValue("azienda", out var valore) && int.TryParse(valore, out var daQuery) ? daQuery : null;
    }

    public static bool SoloInterni(PathString percorso) => RottaSoloInterni().IsMatch(percorso.Value ?? "");

    public async Task InvokeAsync(HttpContext contesto, AziendeUtenti aziende, IConfiguration configurazione, ILogger<ControlloAziende> logger)
    {
        var richiesta = contesto.Request;
        if (!DiMappe(richiesta.Path))
        {
            await avanti(contesto);
            return;
        }

        var scrittura = !(HttpMethods.IsGet(richiesta.Method) || HttpMethods.IsHead(richiesta.Method) || HttpMethods.IsOptions(richiesta.Method));
        if (AziendeUtenti.IdUtente(richiesta) is null)
        {
            if (scrittura && configurazione.GetValue<bool>(ChiaveUtenteObbligatorio))
            {
                await Results.Text(MessaggioSenzaUtente, statusCode: StatusCodes.Status401Unauthorized).ExecuteAsync(contesto);
                return;
            }

            await avanti(contesto);
            return;
        }

        var azienda = Azienda(richiesta);
        var soloInterni = SoloInterni(richiesta.Path);
        if (azienda is null && !soloInterni)
        {
            await avanti(contesto);
            return;
        }

        IReadOnlySet<int>? ammesse;
        try
        {
            ammesse = await aziende.DellaRichiestaAsync(contesto.RequestAborted);
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "Aziende dell'utente non leggibili (errore SQL {Numero})", ex.Number);
            await Results.Text("4Grapes non risponde: non riesco a controllare le tue aziende.",
                statusCode: StatusCodes.Status503ServiceUnavailable).ExecuteAsync(contesto);
            return;
        }

        if (ammesse is not null && (soloInterni || azienda is { } id && !ammesse.Contains(id)))
        {
            logger.LogInformation("Rifiutata {Metodo} {Percorso}: azienda {Azienda} non dell'utente {IdUtente}",
                richiesta.Method, richiesta.Path, azienda, AziendeUtenti.IdUtente(richiesta));
            await (soloInterni
                ? Results.Text(MessaggioSoloInterni, statusCode: StatusCodes.Status403Forbidden)
                : Results.Text(AziendeUtenti.MessaggioNonTua, statusCode: StatusCodes.Status404NotFound)).ExecuteAsync(contesto);
            return;
        }

        await avanti(contesto);
    }
}
