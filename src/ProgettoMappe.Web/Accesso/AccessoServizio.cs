using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using ProgettoMappe.Contracts;
using ProgettoMappe.Web.Portale;
using ProgettoMappe.Web.Services;

namespace ProgettoMappe.Web.Accesso;

/// <summary>
/// Client di servizio dell'accesso unico (task #479, docs/api-boss.md): il boss chiama il Web con
/// <c>Authorization: Bearer</c> e un access token <c>client_credentials</c>. Il token lo verifica l'Api
/// (<c>GET api/accesso/servizio</c>, risposta tenuta un minuto: una revoca vale entro un minuto) e l'utente diventa la
/// persona per cui agisce il client, con le stesse claim del cookie più <see cref="ClaimVia"/>. In questa tappa solo
/// lettura: <see cref="ControllaAsync"/> lascia passare solo GET/HEAD sulle rotte di <see cref="Ammessa"/>.
/// </summary>
public static class AccessoServizio
{
    public const string Schema = "Servizio";

    /// <summary>Schema predefinito: il token se c'è <c>Authorization: Bearer</c>, altrimenti il cookie di sempre.</summary>
    public const string SchemaScelta = "MappeScelta";

    /// <summary>Il client che agisce per la persona («boss»): nei log e verso l'Api (<c>X-Mappe-Via</c>).</summary>
    public const string ClaimVia = "mappe:via";

    public const string IntestazioneVia = "X-Mappe-Via";

    /// <summary>Politica delle rotte <c>/api-boss/…</c>: solo con il token di un client di servizio.</summary>
    public const string Politica = "ClientServizio";

    private const string ClientHttp = "accesso-servizio";

    /// <summary>Rotte di file già esistenti che il client può scaricare (oltre a <c>/api-boss/…</c>).</summary>
    private static readonly string[] File =
    [
        "/indice-bigot/esporta", "/indice-bigot/powerpoint",
        "/report-fine-stagione/powerpoint", "/report-fine-stagione/pdf",
        "/report-meta-stagione/powerpoint", "/report-meta-stagione/pdf",
        "/report-settimanale/powerpoint", "/report-settimanale/pdf",
        "/report-settimanale-laore/powerpoint", "/report-settimanale-laore/pdf",
        "/report-analisi-suolo/powerpoint",
        "/portale/rilievi/excel", "/portale/vigneti/excel", "/portale/concimazioni/excel",
        "/bilancio-idrico/excel",
    ];

    public static void Aggiungi(AuthenticationBuilder auth, IServiceCollection servizi, IConfiguration configurazione)
    {
        servizi.AddMemoryCache();
        servizi.AddHttpContextAccessor();
        servizi.AddHttpClient(ClientHttp, client => ChiaveApi.Configura(client, configurazione));
        servizi.AddTransient<IntestazioneViaHandler>();
        servizi.ConfigureHttpClientDefaults(b => b.AddHttpMessageHandler<IntestazioneViaHandler>());
        auth.AddScheme<AuthenticationSchemeOptions, Gestore>(Schema, null);
        // Il token si guarda solo sulle rotte del client di servizio: quelle inoltrate all'Api (/api/app, /connect) hanno
        // il loro Bearer, che il Web non deve verificare.
        auth.AddPolicyScheme(SchemaScelta, null, o => o.ForwardDefaultSelector = contesto =>
            TokenBearer(contesto.Request) is not null && Ammessa(HttpMethods.Get, contesto.Request.Path)
                ? Schema
                : CookieAuthenticationDefaults.AuthenticationScheme);
    }

    /// <summary>Il token di <c>Authorization: Bearer …</c>, null se manca.</summary>
    public static string? TokenBearer(HttpRequest richiesta)
    {
        var testo = richiesta.Headers.Authorization.ToString();
        const string prefisso = "Bearer ";
        return testo.StartsWith(prefisso, StringComparison.OrdinalIgnoreCase) && testo.Length > prefisso.Length
            ? testo[prefisso.Length..].Trim()
            : null;
    }

    /// <summary>Il client di servizio che agisce (null = una persona vera, dal cookie).</summary>
    public static string? Via(ClaimsPrincipal? utente) => utente?.FindFirstValue(ClaimVia);

    /// <summary>Rotta che un client di servizio può chiamare in questa tappa (solo lettura).</summary>
    public static bool Ammessa(string metodo, PathString percorso)
    {
        if (!HttpMethods.IsGet(metodo) && !HttpMethods.IsHead(metodo))
            return false;
        var testo = percorso.Value?.TrimEnd('/') ?? "";
        return testo.StartsWith("/api-boss/", StringComparison.OrdinalIgnoreCase) || testo.Equals("/api-boss", StringComparison.OrdinalIgnoreCase)
            || testo.StartsWith("/report-fine-stagione-2/", StringComparison.OrdinalIgnoreCase)
            || testo.Equals("/salute", StringComparison.OrdinalIgnoreCase)
            || File.Contains(testo, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Dopo l'autenticazione: un client di servizio fuori dalle rotte ammesse (pagine, circuito Blazor, scritture) riceve
    /// 403; ogni sua chiamata finisce nel log con «via …».
    /// </summary>
    public static async Task ControllaAsync(HttpContext contesto, Func<Task> prossimo)
    {
        if (Via(contesto.User) is not { } via)
        {
            await prossimo();
            return;
        }

        var log = contesto.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(AccessoServizio));
        if (!Ammessa(contesto.Request.Method, contesto.Request.Path))
        {
            log.LogWarning("Client di servizio {Via} (utente {IdUtente}) fermato su {Metodo} {Percorso}", via,
                UtentePortale.IdUtente(contesto.User), contesto.Request.Method, contesto.Request.Path);
            contesto.Response.StatusCode = StatusCodes.Status403Forbidden;
            await contesto.Response.WriteAsJsonAsync(new { title = "In questa tappa il client di servizio può solo leggere i report e il portale (vedi docs/api-boss.md)." });
            return;
        }

        log.LogInformation("Via {Via}: utente {IdUtente} {Metodo} {Percorso}{Query}", via, UtentePortale.IdUtente(contesto.User),
            contesto.Request.Method, contesto.Request.Path, contesto.Request.QueryString);
        await prossimo();
    }

    /// <summary>Verifica il token con l'Api (un minuto in memoria, per impronta del token: il token non si tiene).</summary>
    private sealed class Gestore(IOptionsMonitor<AuthenticationSchemeOptions> opzioni, ILoggerFactory log, UrlEncoder codifica,
        IHttpClientFactory client, IMemoryCache memoria) : AuthenticationHandler<AuthenticationSchemeOptions>(opzioni, log, codifica)
    {
        protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (TokenBearer(Request) is not { } token)
                return AuthenticateResult.NoResult();

            var chiave = "servizio:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
            if (!memoria.TryGetValue(chiave, out ServizioVerificatoDto? chi))
            {
                using var richiesta = new HttpRequestMessage(HttpMethod.Get, "api/accesso/servizio");
                richiesta.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                richiesta.Headers.Add("X-Mappe-Emittente", $"{Request.Scheme}://{Request.Host}/");
                try
                {
                    using var risposta = await client.CreateClient(ClientHttp).SendAsync(richiesta, Context.RequestAborted);
                    chi = risposta.IsSuccessStatusCode ? await risposta.Content.ReadFromJsonAsync<ServizioVerificatoDto>(Context.RequestAborted) : null;
                    if (!risposta.IsSuccessStatusCode && (int)risposta.StatusCode >= 500)
                        return AuthenticateResult.Fail("L'accesso unico non risponde");
                }
                catch (HttpRequestException ex)
                {
                    Logger.LogWarning("Verifica del token di servizio non riuscita: {Messaggio}", ex.Message);
                    return AuthenticateResult.Fail("L'accesso unico non risponde");
                }
                memoria.Set(chiave, chi, TimeSpan.FromMinutes(1));
            }

            if (chi is null)
                return AuthenticateResult.Fail("Token non valido, scaduto o revocato");
            var id = chi.IdUtente.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var identita = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, string.IsNullOrEmpty(chi.Email) ? id : chi.Email),
                new Claim(ClaimTypes.Name, chi.Nome),
                new Claim(UtentePortale.ClaimIdUtente, id),
                new Claim(ClaimVia, chi.App),
            ], Schema);
            return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identita), Schema));
        }

        protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
        {
            Response.StatusCode = StatusCodes.Status401Unauthorized;
            Response.Headers.WWWAuthenticate = "Bearer";
            await Response.WriteAsJsonAsync(new { title = "Token mancante, scaduto o revocato: chiedine uno nuovo a /connect/token." });
        }
    }

    /// <summary>Verso l'Api, per le chiamate di un client di servizio: <c>X-Mappe-Via</c> (l'Api rifiuta le scritture).</summary>
    private sealed class IntestazioneViaHandler(IHttpContextAccessor contesto) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage richiesta, CancellationToken ct)
        {
            if (Via(contesto.HttpContext?.User) is { } via && !richiesta.Headers.Contains(IntestazioneVia))
                richiesta.Headers.Add(IntestazioneVia, via);
            return base.SendAsync(richiesta, ct);
        }
    }
}
