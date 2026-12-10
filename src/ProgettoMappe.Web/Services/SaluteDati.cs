using System.Diagnostics;
using System.Net;

namespace ProgettoMappe.Web.Services;

/// <summary>
/// <c>GET /salute/dati</c> (task #462): prova la catena che usano tutte le pagine, Web → Api (con la chiave) → 4Grapes,
/// chiedendo l'elenco delle aziende. <c>/salute</c> dice solo che il Web è acceso: con l'Api ferma, la chiave diversa o il
/// perimetro vuoto risponde «ok» lo stesso, e ogni pagina resta senza dati. Senza login e senza dati: solo quale passo
/// non va (codice o tipo d'errore), così si capisce da fuori anche senza leggere i log dei contenitori.
/// </summary>
public static class SaluteDati
{
    public static readonly TimeSpan Attesa = TimeSpan.FromSeconds(20);

    public sealed record Esito(bool Ok, string Testo);

    public static async Task<Esito> ProvaAsync(AziendeApiClient api, CancellationToken ct)
    {
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(Attesa);
        var tempo = Stopwatch.StartNew();
        try
        {
            var aziende = await api.GetAziendeAsync(limite.Token);
            var secondi = tempo.Elapsed.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            return aziende.Count > 0
                ? new Esito(true, $"ok ({secondi} s)")
                : new Esito(false, $"api: nessuna azienda (perimetro vuoto o 4Grapes senza dati?) ({secondi} s)");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException
                                   && !ct.IsCancellationRequested)
        {
            return new Esito(false, Descrivi(ex));
        }
    }

    /// <summary>Una riga che dice quale passo non va, senza segreti.</summary>
    public static string Descrivi(Exception ex) => ex switch
    {
        HttpRequestException { StatusCode: HttpStatusCode.Forbidden } =>
            "api: 403, chiave rifiutata (ChiaveApi__Valore diversa fra Web e Api)",
        HttpRequestException { StatusCode: { } codice } => $"api: {(int)codice} {codice}",
        HttpRequestException h => $"api non raggiungibile: {h.HttpRequestError} ({h.InnerException?.Message ?? h.Message})",
        TaskCanceledException => $"api: nessuna risposta in {Attesa.TotalSeconds:0} s (4Grapes lento o Api bloccata)",
        System.Text.Json.JsonException => "api: risposta non leggibile",
        _ => "api: " + ex.GetType().Name,
    };
}
