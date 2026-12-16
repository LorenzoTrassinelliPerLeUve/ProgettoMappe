using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using ProgettoMappe.Api.AccessoUnico;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;
using ProgettoMappe.Contracts;
using ProgettoMappe.Contracts.Accesso;
using ProgettoMappe.Infrastructure.Repositories;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ProgettoMappe.Api.Controllers;

/// <summary>
/// Fornitore di identità Perleuve (OpenID Connect, task #234 giro 2): endpoint <c>/connect/*</c> (OpenIddict in
/// passthrough), pagina di accesso <c>/perleuve/accesso</c> e «Ingresso Perleuve» <c>/perleuve/ingresso</c> con le app a
/// cui la persona è abilitata. Il pubblico arriva dal proxy del Web (stesso dominio di Mappe). Registrato solo con
/// <c>AccessoUnico:Database</c> usabile (vedi <see cref="OidcPerleuve.Aggiungi"/>).
/// </summary>
[ApiExplorerSettings(IgnoreApi = true)]
public class OidcController : Controller
{
    private readonly ServizioProfilo _profili;
    private readonly LimitiAccessoUnico _limiti;
    private readonly AccessoUnicoOptions _opzioni;
    private readonly ILogger<OidcController> _logger;
    private readonly RegistroAccessi _registro;
    private readonly UscitaUnica _uscita;
    private readonly ICategorieUtentiRepository _categorie;

    public OidcController(ServizioProfilo profili, LimitiAccessoUnico limiti, IOptions<AccessoUnicoOptions> opzioni, ILogger<OidcController> logger,
        RegistroAccessi registro, UscitaUnica uscita, ICategorieUtentiRepository categorie)
    {
        _profili = profili;
        _limiti = limiti;
        _opzioni = opzioni.Value;
        _logger = logger;
        _registro = registro;
        _uscita = uscita;
        _categorie = categorie;
    }

    [HttpGet("~/connect/authorize"), HttpPost("~/connect/authorize")]
    public async Task<IActionResult> Authorize(CancellationToken ct)
    {
        var richiesta = HttpContext.GetOpenIddictServerRequest() ?? throw new InvalidOperationException("Richiesta OpenID Connect mancante");
        var accesso = await HttpContext.AuthenticateAsync(OidcPerleuve.SchemaCookie);
        var profilo = accesso.Succeeded && IdUtente(accesso.Principal) is { } id ? await ProfiloAsync(id, ct) : null;
        if (profilo is null)
        {
            if (richiesta.HasPromptValue(PromptValues.None))
                return Rifiuta(Errors.LoginRequired, "Accesso richiesto.");
            await HttpContext.SignOutAsync(OidcPerleuve.SchemaCookie);
            var qui = Request.PathBase + Request.Path + QueryString.Create(
                Request.HasFormContentType ? Request.Form.ToList() : Request.Query.ToList());
            return Redirect("/perleuve/accesso?ritorno=" + Uri.EscapeDataString(qui));
        }

        var sessione = SessioneAccesso.Sessione(accesso.Principal);
        if (!_opzioni.App.TryGetValue(richiesta.ClientId ?? "", out var app) || ServizioProfilo.NonAbilitato(profilo, app))
        {
            _logger.LogInformation("OpenID Connect: utente {IdUtente} non abilitato all'app {App}", profilo.IdUtente, richiesta.ClientId);
            await _registro.AnnotaAsync("app-negata", profilo.IdUtente, richiesta.ClientId, sessione, Ip);
            return Rifiuta(Errors.AccessDenied, "La tua utenza 4Grapes non è abilitata a questa app.");
        }

        // Sessione dell'accesso unico già aperta: l'app entra senza chiedere niente (task #403, anche con prompt=none).
        await _registro.AnnotaAsync("app", profilo.IdUtente, richiesta.ClientId, sessione, Ip);
        // Il codice senza aziende (task #432): le rimette il cambio del codice, che rilegge il profilo.
        return SignIn(OidcPerleuve.Principal(profilo, richiesta.ClientId!, richiesta.GetScopes(), sessione, conAziende: false),
            OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    /// <summary>Codice → token e rinnovo con refresh token: il profilo si rilegge ogni volta da 4Grapes.</summary>
    [HttpPost("~/connect/token"), Produces("application/json")]
    public async Task<IActionResult> Token(CancellationToken ct)
    {
        var richiesta = HttpContext.GetOpenIddictServerRequest() ?? throw new InvalidOperationException("Richiesta OpenID Connect mancante");
        if (richiesta.IsClientCredentialsGrantType())
            return await TokenServizioAsync(richiesta, ct);
        if (!richiesta.IsAuthorizationCodeGrantType() && !richiesta.IsRefreshTokenGrantType())
            return Rifiuta(Errors.UnsupportedGrantType, "Tipo di richiesta non previsto.");

        var esito = await HttpContext.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        var profilo = IdUtente(esito.Principal) is { } id ? await ProfiloAsync(id, ct) : null;
        if (profilo is null)
            return Rifiuta(Errors.InvalidGrant, "L'utenza non è più attiva in 4Grapes.");
        if (!_opzioni.App.TryGetValue(richiesta.ClientId ?? "", out var app) || ServizioProfilo.NonAbilitato(profilo, app))
            return Rifiuta(Errors.InvalidGrant, "La tua utenza 4Grapes non è più abilitata a questa app.");

        return SignIn(OidcPerleuve.Principal(profilo, richiesta.ClientId!, esito.Principal!.GetScopes(),
                esito.Principal!.GetClaim(SessioneAccesso.ClaimSessione)),
            OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    /// <summary>
    /// Client di servizio (task #479, il boss): OpenIddict ha già controllato client_id e segreto e il permesso
    /// client_credentials; qui la persona di <see cref="AppEsternaOptions.AgisceCome"/>, riletta adesso da 4Grapes.
    /// </summary>
    private async Task<IActionResult> TokenServizioAsync(OpenIddictRequest richiesta, CancellationToken ct)
    {
        if (!_opzioni.App.TryGetValue(richiesta.ClientId ?? "", out var app) || !app.Abilitata || app.AgisceCome is not > 0)
            return Rifiuta(Errors.UnauthorizedClient, "Questo client non è un client di servizio attivo.");
        var profilo = await ProfiloAsync(app.AgisceCome.Value, ct);
        if (profilo is null || ServizioProfilo.NonAbilitato(profilo, app))
            return Rifiuta(Errors.InvalidGrant, "L'utenza per cui agisce il client non è attiva o non è abilitata.");

        _logger.LogInformation("Token di servizio al client {App} per l'utente {IdUtente}", richiesta.ClientId, profilo.IdUtente);
        await _registro.AnnotaAsync("servizio", profilo.IdUtente, richiesta.ClientId, ip: Ip);
        return SignIn(OidcPerleuve.PrincipalServizio(profilo, richiesta.ClientId!, richiesta.GetScopes()),
            OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    [HttpGet("~/connect/userinfo"), HttpPost("~/connect/userinfo"), Produces("application/json")]
    public async Task<IActionResult> UserInfo(CancellationToken ct)
    {
        var esito = await HttpContext.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        var profilo = IdUtente(esito.Principal) is { } id ? await ProfiloAsync(id, ct) : null;
        if (profilo is null)
            return Challenge(new AuthenticationProperties(new Dictionary<string, string?>
            {
                [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidToken,
                [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = "L'utenza non è più attiva in 4Grapes.",
            }), OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        return Ok(OidcPerleuve.InfoUtente(profilo));
    }

    /// <summary>
    /// Uscita da un'app (end_session di OpenID Connect) = uscita unica (task #403): si chiude la sessione dell'accesso
    /// unico e tutte le app che lo dichiarano ricevono l'uscita (canale server e canale browser). Poi si torna al
    /// post_logout_redirect_uri dell'app (OpenIddict l'ha già confrontato con quelli registrati) o all'accesso.
    /// </summary>
    [HttpGet("~/connect/logout"), HttpPost("~/connect/logout")]
    public async Task<IActionResult> Logout()
    {
        var richiesta = HttpContext.GetOpenIddictServerRequest();
        var prosegui = "/perleuve/accesso?uscito=1";
        if (richiesta?.PostLogoutRedirectUri is { Length: > 0 } dopo)
            prosegui = string.IsNullOrEmpty(richiesta.State) ? dopo
                : dopo + (dopo.Contains('?') ? "&" : "?") + "state=" + Uri.EscapeDataString(richiesta.State);
        return await UscitaAsync(prosegui, richiesta?.ClientId);
    }

    [HttpGet("~/perleuve/accesso")]
    public IActionResult Accesso(string? ritorno, bool uscito = false, string? lingua = null)
    {
        var dove = RitornoSicuro(ritorno);
        var l = LinguaPagina(lingua, dove);
        return PaginaAccesso(dove, l, uscito ? TestiAccesso.T(l, "uscito") : null, null, null);
    }

    [HttpPost("~/perleuve/accesso")]
    public async Task<IActionResult> AccessoInvio([FromForm] string? email, [FromForm] string? password, [FromForm] string? ritorno,
        [FromForm] string? lingua, CancellationToken ct)
    {
        var dove = RitornoSicuro(ritorno);
        var l = LinguaPagina(lingua, dove);
        email = email?.Trim() ?? "";
        password ??= "";
        if (email.Length is 0 or > 50 || password.Length is 0 or > 256)
            return PaginaAccesso(dove, l, null, "errore-vuoti", email, StatusCodes.Status401Unauthorized);
        if (_limiti.ErroriEmail.Conteggio(email) >= _opzioni.MaxErrori)
        {
            await _registro.AnnotaAsync("accesso-bloccato", null, ip: Ip, dettaglio: email);
            return PaginaAccesso(dove, l, null, "bloccato", email, StatusCodes.Status429TooManyRequests);
        }

        try
        {
            var id = await _profili.VerificaAsync(email, password, ct);
            var profilo = id is { } i ? await _profili.ProfiloAsync(i, ct) : null;
            if (profilo is null)
            {
                // Stesso messaggio per email inesistente e password sbagliata: non dice quali email esistono.
                _limiti.ErroriEmail.Conta(email);
                await _registro.AnnotaAsync("accesso-negato", null, ip: Ip, dettaglio: email);
                return PaginaAccesso(dove, l, null, "errore-credenziali", email, StatusCodes.Status401Unauthorized);
            }

            _limiti.ErroriEmail.Azzera(email);
            // Secondo fattore (task #403): solo predisposto. Acceso, chi deve averlo non entra finché non c'è un metodo.
            if (_opzioni.SecondoFattore.Attivo && _opzioni.SecondoFattore.Richiesto(await _categorie.GetCategoriaAsync(profilo.IdUtente, ct)))
            {
                await _registro.AnnotaAsync("accesso-negato", profilo.IdUtente, ip: Ip, dettaglio: "secondo fattore richiesto, non ancora disponibile");
                return PaginaAccesso(dove, l, null, "non-disponibile", email, StatusCodes.Status503ServiceUnavailable);
            }

            var adesso = HttpContext.RequestServices.GetService<TimeProvider>()?.GetUtcNow() ?? DateTimeOffset.UtcNow;
            var sessione = SessioneAccesso.NuovaSessione();
            var identita = new ClaimsIdentity(OidcPerleuve.SchemaCookie, Claims.Name, Claims.Role);
            identita.AddClaim(new Claim(Claims.Subject, profilo.IdUtente.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            identita.AddClaim(new Claim(Claims.Name, profilo.Nome));
            identita.AddClaim(new Claim(SessioneAccesso.ClaimSessione, sessione));
            identita.AddClaim(SessioneAccesso.ClaimDiInizio(adesso));
            // Cookie di sessione del browser (non persistente): chiuso il browser si rientra; il resto lo fanno le regole.
            await HttpContext.SignInAsync(OidcPerleuve.SchemaCookie, new ClaimsPrincipal(identita));
            await _registro.AnnotaAsync("accesso", profilo.IdUtente, sessione: sessione, ip: Ip);
            return Redirect(dove);
        }
        catch (SqlException ex)
        {
            _logger.LogError(ex, "Accesso Perleuve: lettura da 4Grapes non riuscita (errore SQL {Numero})", ex.Number);
            return PaginaAccesso(dove, l, null, "non-disponibile", email, StatusCodes.Status503ServiceUnavailable);
        }
    }

    /// <summary>
    /// «I tuoi servizi» (task #403, la pagina iniziale dell'accesso unico): chi sei e le app che puoi aprire, secondo le
    /// abilitazioni e la categoria di <c>app.UtenteCategoria</c>. Un riquadro porta all'app, che entra senza login (la
    /// sessione c'è già). Mappe compare sempre (basta l'app abilitata), dalla sua voce <c>mappe</c> se ha un indirizzo.
    /// </summary>
    [HttpGet("~/perleuve/ingresso"), HttpGet("~/perleuve/servizi")]
    public async Task<IActionResult> Ingresso(string? lingua, CancellationToken ct)
    {
        var accesso = await HttpContext.AuthenticateAsync(OidcPerleuve.SchemaCookie);
        var profilo = accesso.Succeeded && IdUtente(accesso.Principal) is { } id ? await ProfiloAsync(id, ct) : null;
        if (profilo is null)
            return Redirect("/perleuve/accesso?ritorno=" + Uri.EscapeDataString("/perleuve/ingresso"));

        string? categoria = null;
        try
        {
            categoria = await _categorie.GetCategoriaAsync(profilo.IdUtente, ct);
        }
        catch (SqlException ex)
        {
            _logger.LogWarning("I tuoi servizi: categoria dell'utente {IdUtente} non leggibile (errore SQL {Numero}): conta solo l'abilitazione",
                profilo.IdUtente, ex.Number);
        }

        var l = TestiAccesso.Lingua(TestiAccesso.Normalizza(lingua), Request.Headers.AcceptLanguage.ToString());
        var h = HtmlEncoder.Default;
        var corpo = new StringBuilder();
        corpo.Append($"<p class=\"saluto\">{h.Encode(TestiAccesso.T(l, "ciao"))} {h.Encode(profilo.Nome)}</p><p class=\"piccolo\">{h.Encode(profilo.Email)}</p>");
        corpo.Append("<ul class=\"app\">");
        var app = AppDi(profilo, categoria).ToList();
        if (!app.Any(a => string.Equals(a.Nome, "mappe", StringComparison.OrdinalIgnoreCase)))
            corpo.Append($"<li><a href=\"{h.Encode(IndirizzoMappe(_opzioni.App.GetValueOrDefault("mappe"), Request.Host.Host))}\">Mappe"
                + $"<span>{h.Encode(TestiAccesso.T(l, "descrizione-mappe"))}</span></a></li>");
        foreach (var (nome, a) in app)
        {
            corpo.Append($"<li><a href=\"{h.Encode(a.Indirizzo!)}\">{h.Encode(string.IsNullOrWhiteSpace(a.Nome) ? nome : a.Nome)}");
            if (!string.IsNullOrWhiteSpace(a.Descrizione))
                corpo.Append($"<span>{h.Encode(a.Descrizione)}</span>");
            corpo.Append("</a></li>");
        }
        corpo.Append($"</ul><p class=\"piccolo\">{h.Encode(TestiAccesso.T(l, "senza-login"))}</p>");
        corpo.Append($"<form method=\"post\" action=\"/perleuve/esci\"><button class=\"secondario\">{h.Encode(TestiAccesso.T(l, "esci"))}</button></form>");
        return Pagina(Response, TestiAccesso.T(l, "servizi"), corpo.ToString(), lingua: l, percorsoLingue: "/perleuve/servizi");
    }

    [HttpPost("~/perleuve/esci")]
    public Task<IActionResult> Esci() => UscitaAsync("/perleuve/accesso?uscito=1", null);

    /// <summary>
    /// Dove porta il riquadro di Mappe da «I tuoi servizi» aperta su <paramref name="host"/>: lo stesso sito se Mappe ci ha
    /// un ritorno registrato (anteprima, sslip), altrimenti il Mappe dello stesso dominio (accesso.4grapes.it →
    /// mappe.4grapes.it), altrimenti «/» (stesso Web).
    /// </summary>
    public static string IndirizzoMappe(AppEsternaOptions? mappe, string host)
    {
        var siti = (mappe?.RedirectUri ?? []).Select(u => Uri.TryCreate(u, UriKind.Absolute, out var x) ? x : null).OfType<Uri>().ToList();
        if (siti.Any(s => string.Equals(s.Host, host, StringComparison.OrdinalIgnoreCase)))
            return "/";
        var dominio = host.Contains('.') ? host[(host.IndexOf('.') + 1)..] : null;
        return siti.FirstOrDefault(s => dominio is not null && s.Host.EndsWith("." + dominio, StringComparison.OrdinalIgnoreCase)) is { } stesso
            ? stesso.GetLeftPart(UriPartial.Authority) + "/"
            : "/";
    }

    /// <summary>Chiude la sessione, avvisa le app (server e browser), annota e mostra «Sei uscito», che poi prosegue.</summary>
    private async Task<IActionResult> UscitaAsync(string prosegui, string? daApp)
    {
        var accesso = await HttpContext.AuthenticateAsync(OidcPerleuve.SchemaCookie);
        await HttpContext.SignOutAsync(OidcPerleuve.SchemaCookie);
        var sessione = SessioneAccesso.Sessione(accesso.Principal);
        var sub = accesso.Principal?.FindFirst(Claims.Subject)?.Value;
        if (!accesso.Succeeded || sessione is null || sub is null)
            return Redirect(prosegui);

        var emittente = Emittente();
        var avvisate = await _uscita.CanaleServerAsync(emittente, sub, sessione);
        await _registro.AnnotaAsync("uscita", IdUtente(accesso.Principal), daApp, sessione, Ip, $"app avvisate dal server: {avvisate}");
        var l = TestiAccesso.Lingua(null, Request.Headers.AcceptLanguage.ToString());
        return Pagina(Response, TestiAccesso.T(l, "titolo"), UscitaUnica.PaginaUscita(_uscita.CanaleBrowser(emittente, sessione), prosegui,
            TestiAccesso.T(l, "uscito-tutte"), TestiAccesso.T(l, "continua")), lingua: l);
    }

    /// <summary>L'issuer dei token (quello di OpenIddict: configurato o dall'indirizzo della richiesta), con la barra finale.</summary>
    private string Emittente() =>
        HttpContext.RequestServices.GetService<IOptionsMonitor<OpenIddict.Server.OpenIddictServerOptions>>()?.CurrentValue.Issuer?.AbsoluteUri
        ?? $"{Request.Scheme}://{Request.Host}{Request.PathBase}/";

    private System.Net.IPAddress? Ip => HttpContext.Connection.RemoteIpAddress;

    /// <summary>
    /// Le app di «I tuoi servizi»: con un indirizzo, accese, a cui l'utente è abilitato e, se l'app le indica, della sua
    /// categoria di <c>app.UtenteCategoria</c> (categoria non leggibile = conta solo l'abilitazione). In ordine di nome.
    /// </summary>
    public IEnumerable<(string Nome, AppEsternaOptions App)> AppDi(ProfiloAccessoDto profilo, string? categoria = null) =>
        _opzioni.App
            .Where(a => a.Value.Abilitata && !string.IsNullOrWhiteSpace(a.Value.Indirizzo) && !ServizioProfilo.NonAbilitato(profilo, a.Value)
                        && (categoria is null || a.Value.Categorie.Count == 0 || a.Value.Categorie.Contains(categoria, StringComparer.OrdinalIgnoreCase)))
            .OrderBy(a => a.Value.Nome ?? a.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(a => (a.Key, a.Value));

    /// <summary>Solo percorsi di questo sito: niente rimandi verso altri domini.</summary>
    public static string RitornoSicuro(string? ritorno) =>
        // Nessun carattere di controllo (task #499): il browser toglie tab e a capo, e «/\t/sito» diventerebbe «//sito».
        ritorno is { Length: > 1 } r && r[0] == '/' && r[1] is not '/' and not '\\' && !r.Any(char.IsControl)
            ? r
            : "/perleuve/ingresso";

    private async Task<ProfiloAccessoDto?> ProfiloAsync(int id, CancellationToken ct)
    {
        try
        {
            return await _profili.ProfiloAsync(id, ct);
        }
        catch (SqlException ex)
        {
            _logger.LogError(ex, "Accesso Perleuve: lettura da 4Grapes non riuscita (errore SQL {Numero})", ex.Number);
            return null;
        }
    }

    private static int? IdUtente(ClaimsPrincipal? principal) =>
        int.TryParse(principal?.FindFirst(Claims.Subject)?.Value, out var id) ? id : null;

    private IActionResult Rifiuta(string errore, string descrizione) =>
        Forbid(new AuthenticationProperties(new Dictionary<string, string?>
        {
            [OpenIddictServerAspNetCoreConstants.Properties.Error] = errore,
            [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = descrizione,
        }), OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

    /// <summary>
    /// La lingua della pagina: quella scelta, altrimenti <c>ui_locales</c> della richiesta dell'app (OpenID Connect),
    /// altrimenti quella del browser (<see cref="TestiAccesso.Lingua"/>).
    /// </summary>
    private string LinguaPagina(string? scelta, string ritorno) =>
        TestiAccesso.Lingua(TestiAccesso.Normalizza(scelta) ?? UiLocales(ritorno), Request.Headers.AcceptLanguage.ToString());

    private static string? UiLocales(string ritorno) =>
        ParametriAuthorize(ritorno) is { } q && q.TryGetValue(Parameters.UiLocales, out var v)
            ? v.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(TestiAccesso.Normalizza).FirstOrDefault(x => x is not null)
            : null;

    /// <summary>I parametri della richiesta OpenID Connect, se il ritorno è <c>/connect/authorize?…</c>.</summary>
    private static Dictionary<string, StringValues>? ParametriAuthorize(string ritorno)
    {
        var i = ritorno.IndexOf('?');
        return i > 0 && ritorno[..i] == "/connect/authorize" ? QueryHelpers.ParseQuery(ritorno[i..]) : null;
    }

    /// <summary>
    /// «Stai entrando in» (task #400): l'app che chiede l'accesso (client_id, solo se registrata) e dove si torna (l'host del
    /// redirect_uri, solo se è fra quelli registrati dell'app: un indirizzo inventato non si mostra mai). Senza richiesta di
    /// un'app si entra nell'Ingresso Perleuve; la richiesta di un'app sconosciuta non mostra niente.
    /// </summary>
    public (string Nome, string? Torna)? Destinazione(string ritorno, string lingua)
    {
        if (ParametriAuthorize(ritorno) is not { } q)
            return (TestiAccesso.T(lingua, "ingresso"), null);
        var id = q.TryGetValue(Parameters.ClientId, out var c) ? c.ToString() : "";
        if (!_opzioni.App.TryGetValue(id, out var app))
            return null;
        var nome = string.IsNullOrWhiteSpace(app.Nome) ? id : app.Nome.Trim();
        var redirect = q.TryGetValue(Parameters.RedirectUri, out var r) ? r.ToString() : null;
        var registrati = _opzioni.PermettiLocalhost ? app.RedirectUri.Concat(app.RedirectUriProva) : app.RedirectUri;
        return redirect is not null && registrati.Contains(redirect, StringComparer.Ordinal) && Uri.TryCreate(redirect, UriKind.Absolute, out var u)
            ? (nome, u.IsDefaultPort ? u.Host : u.Authority)
            : (nome, null);
    }

    private ContentResult PaginaAccesso(string ritorno, string lingua, string? avviso, string? errore, string? email,
        int stato = StatusCodes.Status200OK)
    {
        var h = HtmlEncoder.Default;
        string T(string chiave) => h.Encode(TestiAccesso.T(lingua, chiave));
        var testo = new StringBuilder();
        if (Destinazione(ritorno, lingua) is var (nome, torna))
        {
            testo.Append($"<p class=\"destinazione\">{T("stai-entrando")}: <strong>{h.Encode(nome)}</strong>");
            if (torna is not null) testo.Append($"<span>{T("torni-a")} {h.Encode(torna)}</span>");
            testo.Append("</p>");
        }
        testo.Append($"<p class=\"piccolo\">{T("credenziali")}</p>");
        if (avviso is not null) testo.Append($"<p class=\"avviso\" role=\"status\">{h.Encode(avviso)}</p>");
        if (errore is not null) testo.Append($"<p class=\"errore\" role=\"alert\">{T(errore)}</p>");
        testo.Append($"""
            <form method="post" action="/perleuve/accesso">
              <input type="hidden" name="ritorno" value="{h.Encode(ritorno)}">
              <input type="hidden" name="lingua" value="{lingua}">
              <label>{T("email")}<input name="email" type="email" inputmode="email" autocomplete="username" autocapitalize="none" spellcheck="false" maxlength="50" required{(errore is null ? " autofocus" : "")} value="{h.Encode(email ?? "")}"></label>
              {CampoPassword("password", "current-password", lingua, autofocus: errore is not null)}
              <button>{T("entra")}</button>
            </form>
            """);
        if (_opzioni.RecuperoAttivo())
            testo.Append($"<p class=\"piccolo\"><a href=\"/perleuve/password-dimenticata?{TestiAccesso.Parametro}={lingua}\">{T("password-dimenticata")}</a></p>");
        else if (!string.IsNullOrWhiteSpace(_opzioni.PasswordDimenticata))
            testo.Append($"<p class=\"piccolo\"><a href=\"{h.Encode(_opzioni.PasswordDimenticata)}\">{T("password-dimenticata")}</a> {T("dal-portale")}</p>");
        return Pagina(Response, TestiAccesso.T(lingua, "titolo"), testo.ToString(), stato, lingua,
            "/perleuve/accesso?ritorno=" + Uri.EscapeDataString(ritorno));
    }

    /// <summary>JS del pulsante «Mostra»: l'unico script delle pagine Perleuve, scritto nell'attributo.</summary>
    public const string ScriptMostraPassword =
        "var i=this.previousElementSibling,m=i.type==='password';i.type=m?'text':'password';"
        + "this.textContent=m?this.dataset.nascondi:this.dataset.mostra;this.setAttribute('aria-pressed',m)";

    /// <summary>Campo password con «Mostra/Nascondi» (senza JavaScript il pulsante non fa niente e il campo resta nascosto).</summary>
    public static string CampoPassword(string nome, string autocomplete, string lingua, bool autofocus = false, string? etichetta = null,
        string attributi = "")
    {
        var h = HtmlEncoder.Default;
        string T(string chiave) => h.Encode(TestiAccesso.T(lingua, chiave));
        return $"<label>{h.Encode(etichetta ?? TestiAccesso.T(lingua, "password"))}<span class=\"campo-password\">"
            + $"<input name=\"{nome}\" type=\"password\" autocomplete=\"{autocomplete}\" maxlength=\"256\" required{attributi}{(autofocus ? " autofocus" : "")}>"
            + $"<button type=\"button\" class=\"mostra\" aria-pressed=\"false\" aria-label=\"{T("mostra-password")}\" data-mostra=\"{T("mostra")}\" "
            + $"data-nascondi=\"{T("nascondi")}\" onclick=\"{ScriptMostraPassword}\">{T("mostra")}</button></span></label>";
    }

    private ContentResult Pagina(string titolo, string corpo, int stato = StatusCodes.Status200OK) => Pagina(Response, titolo, corpo, stato);

    /// <summary>
    /// Le pagine Perleuve (accesso, ingresso, password dimenticata): HTML semplice, mai in cache né in un frame. Pagina
    /// neutra (task #400): marchio Perleuve · 4Grapes in cima, niente menù di Mappe, piè di pagina con privacy e assistenza
    /// (<see cref="AccessoUnicoOptions.Privacy"/>, <see cref="AccessoUnicoOptions.Assistenza"/>). Con
    /// <paramref name="percorsoLingue"/> in cima si sceglie la lingua (lo stesso indirizzo con <c>lingua=</c>).
    /// </summary>
    public static ContentResult Pagina(HttpResponse response, string titolo, string corpo, int stato = StatusCodes.Status200OK,
        string lingua = TestiAccesso.Italiano, string? percorsoLingue = null)
    {
        response.Headers.CacheControl = "no-store";
        response.Headers["X-Frame-Options"] = "DENY";
        var h = HtmlEncoder.Default;
        var opzioni = response.HttpContext.RequestServices.GetService<IOptions<AccessoUnicoOptions>>()?.Value ?? new AccessoUnicoOptions();
        var lingue = percorsoLingue is null ? "" : $"<nav class=\"lingue\" aria-label=\"{h.Encode(TestiAccesso.T(lingua, "lingua"))}\">"
            + string.Join(" ", TestiAccesso.Lingue.Select(x => x.Codice == lingua
                ? $"<span aria-current=\"true\">{x.Nome}</span>"
                : $"<a href=\"{h.Encode(ConLingua(percorsoLingue, x.Codice))}\" hreflang=\"{x.Codice}\" lang=\"{x.Codice}\">{x.Nome}</a>"))
            + "</nav>";
        var piede = new StringBuilder("<span>Perleuve · 4Grapes</span>");
        if (TestiAccesso.CollegamentoPiede(opzioni.Privacy) is { } privacy)
            piede.Append($" <a href=\"{h.Encode(privacy)}\">{h.Encode(TestiAccesso.T(lingua, "privacy"))}</a>");
        if (TestiAccesso.CollegamentoPiede(opzioni.Assistenza) is { } assistenza)
            piede.Append($" <a href=\"{h.Encode(assistenza)}\">{h.Encode(TestiAccesso.TestoAssistenza(assistenza, lingua))}</a>");
        return new ContentResult
        {
            StatusCode = stato,
            ContentType = "text/html; charset=utf-8",
            Content = $$"""
                <!doctype html><html lang="{{lingua}}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
                <meta name="theme-color" content="#8dc63e"><meta name="robots" content="noindex">
                <title>{{h.Encode(titolo)}} · Perleuve 4Grapes</title><style>
                @font-face{font-family:"Montserrat";src:url("/fonts/Montserrat-wght.ttf") format("truetype");font-weight:100 900;font-display:swap}
                @font-face{font-family:"Source Sans 3";src:url("/fonts/SourceSans3-wght.ttf") format("truetype");font-weight:200 900;font-display:swap}
                body{margin:0;font-family:"Source Sans 3",system-ui,sans-serif;background:#f4f6f2;color:#3c3950;display:flex;flex-direction:column;min-height:100vh}
                .testata{display:flex;align-items:center;gap:.8rem;padding:.8rem 1.2rem;background:#fff;border-bottom:3px solid #8dc63e}
                .marchio{display:grid;padding-left:.6rem;border-left:4px solid #8dc63e;font-family:Montserrat,system-ui,sans-serif;font-weight:700;font-size:.72rem;line-height:1.05;letter-spacing:.22em;text-transform:uppercase;color:#212331}
                .nome{display:grid;padding-left:.8rem;border-left:1px solid #d6dbd2;font-family:Montserrat,system-ui,sans-serif;font-weight:700;letter-spacing:.06em;text-transform:uppercase}
                .nome small{font-family:"Source Sans 3",system-ui,sans-serif;font-weight:400;letter-spacing:0;text-transform:none;color:#5f727f;font-size:.8rem}
                .lingue{margin-left:auto;font-size:.9rem}.lingue a,.lingue span{display:inline-block;padding:.6rem .4rem}.lingue span{font-weight:700}
                main{background:#fff;border-radius:12px;box-shadow:0 2px 12px #0002;padding:2rem;width:min(26rem,92vw);box-sizing:border-box;margin:2.5rem auto 1.5rem}
                h1{font-family:Montserrat,system-ui,sans-serif;font-size:1.4rem;margin:0 0 1rem;border-bottom:4px solid #8dc63e;padding-bottom:.5rem}
                label{display:block;margin:.8rem 0;font-weight:600}input{display:block;width:100%;box-sizing:border-box;margin-top:.3rem;padding:.7rem;font-size:1rem;border:1px solid #5f727f;border-radius:6px;font-family:inherit}
                input:focus{outline:2px solid #8dc63e;outline-offset:1px}
                .campo-password{display:flex;gap:.4rem}.campo-password input{flex:1;min-width:0}
                .campo-password .mostra{margin:.3rem 0 0;width:auto;min-width:5.5rem;background:#fff;color:#3c3950;border:1px solid #5f727f;font-weight:600}
                button{margin-top:1rem;width:100%;min-height:44px;font-size:1rem;background:#8dc63e;color:#fff;border:0;border-radius:6px;font-weight:700;cursor:pointer;font-family:inherit}
                button.secondario{background:#5f727f}.piccolo{font-size:.9rem;color:#5f727f}a{color:#3c3950}
                .errore{color:#b3261e;font-weight:600;background:#fdecea;border:1px solid #f3b8b3;border-radius:6px;padding:.5rem .7rem}.avviso{color:#3c3950}
                .destinazione{margin:0 0 .6rem;padding:.6rem .8rem;background:#f1f8e6;border-left:4px solid #8dc63e;border-radius:4px}
                .destinazione span{display:block;font-size:.9rem;color:#5f727f}
                .app{list-style:none;padding:0}.app a{display:block;padding:.9rem 1rem;margin:.5rem 0;border:1px solid #8dc63e;border-radius:8px;color:#3c3950;text-decoration:none;font-weight:700}
                .app a span{display:block;font-weight:400;font-size:.9rem;color:#5f727f}.saluto{font-size:1.1rem;font-weight:700;margin:0}
                footer{margin-top:auto;padding:1rem;text-align:center;font-size:.85rem;color:#5f727f}footer a{color:#5f727f}footer a::before{content:"·";display:inline-block;margin-right:.3rem;color:#5f727f}
                </style></head><body><header class="testata"><span class="marchio" role="img" aria-label="Perleuve"><span>Per</span><span>Le</span><span>Uve</span></span>
                <span class="nome">4Grapes<small>{{h.Encode(TestiAccesso.T(lingua, "marchio"))}}</small></span>{{lingue}}</header>
                <main><h1>{{h.Encode(titolo)}}</h1>{{corpo}}</main>
                <footer>{{piede}}</footer></body></html>
                """,
        };
    }

    /// <summary>Lo stesso indirizzo (locale) con la lingua scelta.</summary>
    public static string ConLingua(string percorso, string lingua) =>
        percorso + (percorso.Contains('?') ? "&" : "?") + TestiAccesso.Parametro + "=" + Uri.EscapeDataString(lingua);
}
