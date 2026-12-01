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

    /// <summary>Intestazioni accettate da Kestrel (predefinito 32 KB): sopra c'è spazio perché la pagina di pulizia risponda.</summary>
    public const int LimiteIntestazioni = 64 * 1024;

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
        contesto.Response.StatusCode = StatusCodes.Status200OK;
        contesto.Response.Headers.CacheControl = "no-store";
        contesto.Response.ContentType = "text/html; charset=utf-8";
        var dove = WebUtility.HtmlEncode(Riprova(contesto.Request));
        await contesto.Response.WriteAsync(
            "<!doctype html><html lang=\"it\"><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\">"
            + $"<meta http-equiv=\"refresh\" content=\"1;url={dove}\"><title>Mappe</title>"
            + "<body style=\"font-family:system-ui;max-width:30rem;margin:3rem auto;padding:0 1rem\"><h1>Un momento</h1>"
            + "<p>Il browser aveva tanti dati vecchi di accessi non conclusi: li abbiamo cancellati. Riproviamo.</p>"
            + $"<p><a href=\"{dove}\">Continua</a></p></body></html>");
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
