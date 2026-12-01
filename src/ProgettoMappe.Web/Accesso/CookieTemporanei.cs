using System.Net;

namespace ProgettoMappe.Web.Accesso;

/// <summary>
/// I cookie temporanei del login con l'accesso unico (task #431): ogni partenza verso l'accesso unico lascia un cookie di
/// correlazione e uno di nonce (~400 byte, 15 minuti). Partenze ripetute (la riconnessione di Blazor a sessione scaduta
/// le faceva in automatico) li accumulavano fino al 431 «Request Header Fields Too Large». Qui: solo le navigazioni
/// partono verso l'accesso unico, a ogni partenza e a ogni ritorno riuscito i vecchi si cancellano, e se ne arrivano
/// comunque troppi una pagina li cancella e riprova invece dell'errore.
/// </summary>
public static class CookieTemporanei
{
    /// <summary>Percorso dei cookie: li vedono /accesso/entra (dove si cancellano i vecchi) e /accesso/ritorno.</summary>
    public const string Percorso = "/accesso";

    /// <summary>Il percorso di prima (la libreria li metteva sul ritorno): i cookie rimasti nei browser si cancellano anche lì.</summary>
    public const string PercorsoVecchio = AccessoUnicoClient.PercorsoRitorno;

    public const string PrefissoCorrelazione = ".AspNetCore.Correlation.";
    public const string PrefissoNonce = ".AspNetCore.OpenIdConnect.Nonce.";

    /// <summary>Oltre questi (due login aperti in due schede) a una nuova partenza o a un ritorno riuscito si cancellano tutti.</summary>
    public const int MassimoNormale = 4;

    /// <summary>Oltre questi, o oltre <see cref="MassimiByte"/>, la richiesta non va avanti: pagina che li cancella e riprova.</summary>
    public const int MassimoInRichiesta = 12;

    public const int MassimiByte = 8 * 1024;

    /// <summary>
    /// Intestazioni accettate da Kestrel (predefinito 32 KB). 1 MB come Caddy e Traefik (il predefinito di Go) e più di
    /// quanto un browser possa mandare (Chrome: 180 cookie da 4 KB): anche i cookie enormi di prima della #432 arrivano
    /// alla pagina di pulizia invece del 431 (task #435).
    /// </summary>
    public const int LimiteIntestazioni = 1024 * 1024;

    /// <summary>
    /// Oltre questa intestazione Cookie (il vecchio limite di Kestrel, che nessun uso normale ha mai superato; dopo la #432
    /// resta sotto 8 KB) i cookie sono rotti: si cancellano tutti, quelli di Mappe e dell'accesso unico (task #435).
    /// </summary>
    public const int SogliaCookieEnormi = 32 * 1024;

    /// <summary>Segno sull'indirizzo di riprova dopo la pulizia dei cookie enormi: se tornano ancora, niente giro infinito.</summary>
    public const string ParametroPulizia = "pulizia-cookie";

    public static bool Temporaneo(string nome) =>
        nome.StartsWith(PrefissoCorrelazione, StringComparison.Ordinal) || nome.StartsWith(PrefissoNonce, StringComparison.Ordinal);

    public static IReadOnlyList<string> Presenti(HttpRequest richiesta) => richiesta.Cookies.Keys.Where(Temporaneo).ToList();

    /// <summary>
    /// Vero per una navigazione del browser (o una navigazione «enhanced» di Blazor, che a un 401 mostrerebbe un errore):
    /// solo queste partono verso l'accesso unico. Senza <c>Sec-Fetch-Mode</c> (browser vecchi, test) = navigazione.
    /// </summary>
    public static bool Navigazione(HttpRequest richiesta)
    {
        var modo = richiesta.Headers["Sec-Fetch-Mode"].ToString();
        return modo.Length == 0 || string.Equals(modo, "navigate", StringComparison.OrdinalIgnoreCase)
            || richiesta.Headers.Accept.ToString().Contains("blazor-enhanced-nav", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Alla partenza e al ritorno: se ce ne sono più di <see cref="MassimoNormale"/> si cancellano tutti i vecchi.</summary>
    public static void PulisciSeTroppi(HttpContext contesto)
    {
        var presenti = Presenti(contesto.Request);
        if (presenti.Count > MassimoNormale)
            Cancella(contesto, presenti);
    }

    public static void Cancella(HttpContext contesto, IEnumerable<string> nomi)
    {
        foreach (var nome in nomi)
            foreach (var percorso in new[] { Percorso, PercorsoVecchio })
                contesto.Response.Cookies.Delete(nome, new CookieOptions
                {
                    Path = contesto.Request.PathBase + percorso,
                    Secure = contesto.Request.IsHttps,
                    HttpOnly = true,
                    SameSite = SameSiteMode.Lax,
                });
    }

    /// <summary>Middleware, prima dell'autenticazione: troppi cookie temporanei → pagina che li cancella e riprova.</summary>
    public static async Task ControllaAsync(HttpContext contesto, Func<Task> next)
    {
        var lunghezza = contesto.Request.Headers.Cookie.Sum(v => v?.Length ?? 0);
        if (lunghezza > SogliaCookieEnormi)
        {
            await PulisciTuttiAsync(contesto, lunghezza);
            return;
        }

        var presenti = Presenti(contesto.Request);
        if (presenti.Count <= MassimoInRichiesta
            && presenti.Sum(n => n.Length + (contesto.Request.Cookies[n]?.Length ?? 0)) <= MassimiByte)
        {
            await next();
            return;
        }

        contesto.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(CookieTemporanei))
            .LogWarning("Troppi cookie temporanei del login ({Numero}) su {Percorso}: cancellati", presenti.Count, contesto.Request.Path);
        Cancella(contesto, presenti);
        await PaginaAsync(contesto, Riprova(contesto.Request), true,
            "Il browser aveva tanti dati vecchi di accessi non conclusi: li abbiamo cancellati. Riproviamo.");
    }

    /// <summary>
    /// Cookie enormi (task #435: l'id_token con 2.332 aziende di prima della #432, oltre 200 KB): si cancellano tutti
    /// quelli arrivati, sui percorsi dove Mappe li mette, e con <c>Clear-Site-Data</c> anche quelli dell'accesso unico
    /// sul dominio comune (Chrome, Edge, Firefox). Bisogna rientrare. Se tornano subito dopo (il browser non li ha
    /// cancellati), la pagina non riprova da sola: dice di cancellarli a mano.
    /// </summary>
    private static async Task PulisciTuttiAsync(HttpContext contesto, int lunghezza)
    {
        var richiesta = contesto.Request;
        var seconda = richiesta.Query.ContainsKey(ParametroPulizia);
        contesto.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(CookieTemporanei))
            .LogWarning("Cookie enormi ({Byte} byte, {Numero} cookie) su {Percorso}: cancellati tutti{Ancora}",
                lunghezza, richiesta.Cookies.Count, richiesta.Path, seconda ? " (ancora presenti dopo una pulizia)" : "");
        foreach (var nome in richiesta.Cookies.Keys)
            foreach (var percorso in new[] { "/", Percorso, PercorsoVecchio })
                contesto.Response.Cookies.Delete(nome, new CookieOptions
                {
                    Path = richiesta.PathBase + percorso,
                    Secure = richiesta.IsHttps,
                    HttpOnly = true,
                    SameSite = SameSiteMode.Lax,
                });
        contesto.Response.Headers["Clear-Site-Data"] = "\"cookies\"";

        if (seconda)
        {
            await PaginaAsync(contesto, RiprovaDopoPulizia(richiesta), false,
                "Il browser ha ancora dati di accesso troppo grandi e non siamo riusciti a cancellarli. Cancella i cookie di "
                + "questo sito dalle impostazioni del browser (in Chrome: il lucchetto accanto all'indirizzo, poi «Cookie e "
                + "dati dei siti») e riprova.");
            return;
        }
        await PaginaAsync(contesto, RiprovaDopoPulizia(richiesta), true,
            "Il browser aveva dati di accesso vecchi e troppo grandi: li abbiamo cancellati. Riproviamo: ti chiederemo di "
            + "entrare di nuovo.");
    }

    private static async Task PaginaAsync(HttpContext contesto, string riprova, bool automatica, string messaggio)
    {
        contesto.Response.StatusCode = StatusCodes.Status200OK;
        contesto.Response.Headers.CacheControl = "no-store";
        contesto.Response.ContentType = "text/html; charset=utf-8";
        var dove = WebUtility.HtmlEncode(riprova);
        await contesto.Response.WriteAsync(
            "<!doctype html><html lang=\"it\"><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\">"
            + (automatica ? $"<meta http-equiv=\"refresh\" content=\"1;url={dove}\">" : "") + "<title>Mappe</title>"
            + "<body style=\"font-family:system-ui;max-width:30rem;margin:3rem auto;padding:0 1rem\"><h1>Un momento</h1>"
            + $"<p>{WebUtility.HtmlEncode(messaggio)}</p>"
            + $"<p><a href=\"{dove}\">{(automatica ? "Continua" : "Riprova")}</a></p></body></html>");
    }

    /// <summary>Come <see cref="Riprova"/>, con il segno <see cref="ParametroPulizia"/> (una volta sola).</summary>
    public static string RiprovaDopoPulizia(HttpRequest richiesta)
    {
        var dove = Riprova(richiesta);
        if (richiesta.Query.ContainsKey(ParametroPulizia) && dove != richiesta.PathBase + "/accesso/entra")
            return dove;
        return dove + (dove.Contains('?') ? "&" : "?") + ParametroPulizia + "=1";
    }

    /// <summary>
    /// Dove riprovare: la stessa pagina per un GET; dal ritorno dell'accesso unico (il login in corso è perso con i cookie)
    /// o da un POST si riparte da «Entra», che con la sessione dell'accesso unico aperta non chiede niente.
    /// </summary>
    public static string Riprova(HttpRequest richiesta) =>
        HttpMethods.IsGet(richiesta.Method) && !richiesta.Path.StartsWithSegments(AccessoUnicoClient.PercorsoRitorno)
            ? UrlRitorno.Sicuro(richiesta.PathBase + richiesta.Path + richiesta.QueryString)
            : richiesta.PathBase + "/accesso/entra";
}
