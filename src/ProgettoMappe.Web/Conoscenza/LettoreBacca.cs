using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace ProgettoMappe.Web.Conoscenza;

/// <summary>Impostazioni di Bacca (sezione <c>Bacca</c> del Web): indirizzo dell'API e file del token (mai il token).</summary>
public sealed class BaccaOptions
{
    /// <summary>Indirizzo dell'API dei report di Bacca (oggi lo staging di Evoseed).</summary>
    public string Indirizzo { get; set; } = "https://bacca-staging.aifabric.it/api/report/v1";

    /// <summary>Percorso del file con il token (<c>MAPPE_SEGRETO_BACCA</c> nel compose); vuoto o file assente = fonte spenta.</summary>
    public string FileToken { get; set; } = "";

    /// <summary>Righe per pagina (1–500).</summary>
    public int Limite { get; set; } = 500;
}

public sealed record TenutaBacca(string Id, string Nome, string? Location);

/// <summary>Un documento della tenuta (<c>GET /tenute/{id}/documenti</c>): nome del file e data, per citarlo come fonte.</summary>
public sealed record DocumentoBacca(string Id, string Nome, string? Cartella, DateTimeOffset? Data);

/// <summary>Un blocco di testo di un documento della tenuta (<c>GET /testo</c>).</summary>
public sealed record BloccoTestoBacca(string FileId, int? Posizione, int? Pagina, string? Sezione, string? Intestazione, string Testo,
    DateTimeOffset? Quando, string? Canale);

/// <summary>Un messaggio WhatsApp/Telegram della tenuta (<c>GET /chat</c>); l'autore è il nome, mai il numero.</summary>
public sealed record MessaggioBacca(string EventoId, string? Canale, DateTimeOffset? Quando, string? Autore, string Testo, string? Thread);

/// <summary>Bacca ha risposto con un errore (il messaggio dice il codice, mai il token).</summary>
public sealed class BaccaException(string messaggio, HttpStatusCode? codice = null) : Exception(messaggio)
{
    public HttpStatusCode? Codice { get; } = codice;
}

/// <summary>
/// Lettore di Bacca, la base di conoscenza di Evoseed (documenti e chat delle tenute in consulenza; pezzo F della task #513,
/// documentazione in <c>~/progetti/lavori/2026-12-16-bacca-api/</c>). Solo letture: <c>/tenute</c>, <c>/testo?tenuta=</c>,
/// <c>/chat?tenuta=</c>, con il token in <c>Authorization: Bearer</c> letto dal file a ogni richiesta (mai nei log). Pagine col campo
/// <c>prossimo</c> usato com'è; al massimo una richiesta al secondo (limite di 60 al minuto), 429 = attesa e si riprova, 409 = indice
/// rifatto, si riparte dalla prima pagina. La tenuta di un'azienda si cerca per nome (<see cref="Trova"/>): un nome dubbio non si usa.
/// </summary>
public sealed class LettoreBacca(HttpClient http, IOptions<BaccaOptions> opzioni, ILogger<LettoreBacca> logger)
{
    private readonly BaccaOptions _o = opzioni.Value;
    private readonly SemaphoreSlim _turno = new(1, 1);
    private DateTime _ultima = DateTime.MinValue;

    /// <summary>Attesa fra le richieste (nei test si sostituisce, così non aspettano davvero).</summary>
    public Func<TimeSpan, CancellationToken, Task> Attendi { get; set; } = Task.Delay;

    public static readonly TimeSpan Intervallo = TimeSpan.FromSeconds(1.05);
    private const int MassimiTentativi = 5;

    /// <summary>Acceso se il file del token c'è e non è vuoto.</summary>
    public bool Acceso => Token() is not null;

    public async Task<IReadOnlyList<TenutaBacca>> TenuteAsync(CancellationToken ct) =>
        (await TutteLePagineAsync("tenute", ct)).Select(e => new TenutaBacca(Testo(e, "id") ?? "", Testo(e, "nome") ?? "", Testo(e, "location")))
            .Where(t => t.Id.Length > 0).ToList();

    public async Task<TenutaBacca?> TrovaTenutaAsync(string nomeAzienda, CancellationToken ct) => Trova(await TenuteAsync(ct), nomeAzienda);

    public async Task<IReadOnlyList<DocumentoBacca>> DocumentiAsync(string tenuta, CancellationToken ct) =>
        (await TutteLePagineAsync($"tenute/{Uri.EscapeDataString(tenuta)}/documenti", ct))
            .Select(e => new DocumentoBacca(Testo(e, "id") ?? "", Testo(e, "filename") ?? "documento", Testo(e, "folder_path"),
                Data(e, "captured_at") ?? Data(e, "created_at")))
            .Where(d => d.Id.Length > 0).ToList();

    public async Task<IReadOnlyList<BloccoTestoBacca>> TestoAsync(string tenuta, DateTimeOffset? dal, CancellationToken ct) =>
        (await TutteLePagineAsync($"testo?tenuta={Uri.EscapeDataString(tenuta)}{Dal(dal)}", ct))
            .Select(e => new BloccoTestoBacca(Testo(e, "file_id") ?? "", Intero(e, "posizione"), Intero(e, "pagina"), Testo(e, "sezione"),
                Testo(e, "intestazione"), Testo(e, "testo") ?? "", Data(e, "occurred_at"), Testo(e, "canale")))
            .Where(b => b.Testo.Length > 0).ToList();

    public async Task<IReadOnlyList<MessaggioBacca>> ChatAsync(string tenuta, DateTimeOffset? dal, CancellationToken ct) =>
        (await TutteLePagineAsync($"chat?tenuta={Uri.EscapeDataString(tenuta)}{Dal(dal)}", ct))
            .Select(e => new MessaggioBacca(Testo(e, "evento_id") ?? "", Testo(e, "canale"), Data(e, "occurred_at"), Testo(e, "autore"),
                Testo(e, "testo") ?? "", Testo(e, "thread")))
            .Where(m => m.Testo.Length > 0).ToList();

    /// <summary>
    /// La tenuta di un'azienda dal nome: uguale dopo aver tolto accenti, maiuscole, punteggiatura e forme societarie, oppure con tutte
    /// le parole dell'uno nell'altro. Più tenute possibili = null (dubbio: la corrispondenza la conferma una persona).
    /// </summary>
    public static TenutaBacca? Trova(IEnumerable<TenutaBacca> tenute, string nomeAzienda)
    {
        var cercato = Parole(nomeAzienda);
        if (cercato.Count == 0)
            return null;
        var lista = tenute.ToList();
        var uguali = lista.Where(t => Parole(t.Nome).SetEquals(cercato)).ToList();
        if (uguali.Count == 1)
            return uguali[0];
        if (uguali.Count > 1)
            return null;
        var simili = lista.Where(t => Parole(t.Nome) is { Count: > 0 } p && (p.IsSubsetOf(cercato) || cercato.IsSubsetOf(p))).ToList();
        return simili.Count == 1 ? simili[0] : null;
    }

    private static readonly HashSet<string> Societarie =
        ["az", "agr", "azienda", "agricola", "soc", "societa", "srl", "ss", "sas", "snc", "spa", "di", "e", "la", "il", "le", "dei", "del"];

    private static HashSet<string> Parole(string nome)
    {
        var senzaAccenti = new StringBuilder();
        foreach (var c in nome.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                senzaAccenti.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        return senzaAccenti.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => !Societarie.Contains(p)).ToHashSet();
    }

    private async Task<List<JsonElement>> TutteLePagineAsync(string percorso, CancellationToken ct)
    {
        var token = Token() ?? throw new BaccaException("Bacca spenta: manca il file del token (Bacca:FileToken).");
        var prima = $"{_o.Indirizzo.TrimEnd('/')}/{percorso}{(percorso.Contains('?') ? '&' : '?')}limite={Math.Clamp(_o.Limite, 1, 500)}";
        for (var ripartenza = 0; ; ripartenza++)
        {
            var righe = new List<JsonElement>();
            string? indirizzo = prima;
            var rifatto = false;
            while (indirizzo is not null)
            {
                using var risposta = await RichiestaAsync(indirizzo, token, ct);
                if (risposta.StatusCode == HttpStatusCode.Conflict)
                {
                    rifatto = true;
                    break;
                }
                if (!risposta.IsSuccessStatusCode)
                    throw new BaccaException($"Bacca ha risposto {(int)risposta.StatusCode} su /{percorso.Split('?')[0]}.", risposta.StatusCode);
                using var doc = JsonDocument.Parse(await risposta.Content.ReadAsStringAsync(ct));
                if (doc.RootElement.TryGetProperty("dati", out var dati) && dati.ValueKind == JsonValueKind.Array)
                    righe.AddRange(dati.EnumerateArray().Select(e => e.Clone()));
                indirizzo = doc.RootElement.TryGetProperty("prossimo", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
            }
            if (!rifatto)
                return righe;
            if (ripartenza >= 2)
                throw new BaccaException($"Bacca: indice rifatto più volte durante la lettura di /{percorso.Split('?')[0]}, riprovare più tardi.",
                    HttpStatusCode.Conflict);
            logger.LogInformation("Bacca: indice rifatto, rileggo /{Percorso} dalla prima pagina", percorso.Split('?')[0]);
        }
    }

    /// <summary>Una richiesta alla volta, almeno <see cref="Intervallo"/> fra l'una e l'altra; sul 429 aspetta (Retry-After) e riprova.</summary>
    private async Task<HttpResponseMessage> RichiestaAsync(string indirizzo, string token, CancellationToken ct)
    {
        for (var tentativo = 1; ; tentativo++)
        {
            await _turno.WaitAsync(ct);
            HttpResponseMessage risposta;
            try
            {
                var passato = DateTime.UtcNow - _ultima;
                if (passato < Intervallo)
                    await Attendi(Intervallo - passato, ct);
                using var richiesta = new HttpRequestMessage(HttpMethod.Get, indirizzo);
                richiesta.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                risposta = await http.SendAsync(richiesta, ct);
                _ultima = DateTime.UtcNow;
            }
            finally
            {
                _turno.Release();
            }
            if (risposta.StatusCode != HttpStatusCode.TooManyRequests || tentativo >= MassimiTentativi)
                return risposta;
            var attesa = risposta.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5 * tentativo);
            risposta.Dispose();
            await Attendi(attesa, ct);
        }
    }

    private string? Token()
    {
        if (string.IsNullOrWhiteSpace(_o.FileToken))
            return null;
        var percorso = _o.FileToken.StartsWith("~/", StringComparison.Ordinal)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), _o.FileToken[2..])
            : _o.FileToken;
        try
        {
            return File.Exists(percorso) && File.ReadAllText(percorso).Trim() is { Length: > 0 } t ? t : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string Dal(DateTimeOffset? dal) =>
        dal is { } d ? "&aggiornati_dal=" + Uri.EscapeDataString(d.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)) : "";

    private static string? Testo(JsonElement e, string nome) =>
        e.TryGetProperty(nome, out var v) ? v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            _ => null,
        } : null;

    private static int? Intero(JsonElement e, string nome) =>
        e.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;

    private static DateTimeOffset? Data(JsonElement e, string nome) =>
        Testo(e, nome) is { } s && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : null;
}
