using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using ProgettoMappe.Web.Accesso;
using ProgettoMappe.Web.Components;
using ProgettoMappe.Web.Options;
using ProgettoMappe.Web.Services;

var builder = WebApplication.CreateBuilder(args);
// Spazio per i cookie (task #431 e #435): oltre il limite Kestrel risponde 431 prima che la pagina di pulizia possa intervenire.
builder.WebHost.ConfigureKestrel(o =>
{
    o.Limits.MaxRequestHeadersTotalSize = CookieTemporanei.LimiteIntestazioni;
    o.Limits.Http2.MaxRequestHeaderFieldSize = CookieTemporanei.LimiteIntestazioni;
});

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.Configure<MapOptions>(builder.Configuration.GetSection(MapOptions.SectionName));
builder.Services.Configure<PortaleFourGrapesOptions>(builder.Configuration.GetSection(PortaleFourGrapesOptions.SectionName));

// Sorgenti cartografiche validate una sola volta all'avvio: al browser arrivano solo quelle
// abilitate, complete e con la chiave configurata (i log riportano solo Id e motivo).
builder.Services.AddSingleton(sp => ConfigurazioneMappa.Crea(
    sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<MapOptions>>().Value,
    sp.GetRequiredService<ILogger<ConfigurazioneMappa>>()));

// Tematismi: BIGOT fissi nel codice, statistiche 4Grapes con soglie e colori dalla sezione Tematismi.
builder.Services.AddSingleton(sp => ProgettoMappe.Web.Tematismi.CatalogoTematismi.Crea(
    builder.Configuration.GetSection(ProgettoMappe.Web.Tematismi.TematismiOptions.SectionName)
        .Get<ProgettoMappe.Web.Tematismi.TematismiOptions>() ?? new(),
    sp.GetRequiredService<ILogger<ProgettoMappe.Web.Tematismi.CatalogoTematismi>>()));

// Ogni chiamata all'Api porta la chiave condivisa (vedi ChiaveApi) e l'utente entrato (UtenteVersoApi, task #499: l'Api dà
// ai clienti solo le loro aziende).
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<ProgettoMappe.Web.Esperienze.ServiziDelCircuito>();
builder.Services.AddScoped<Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler, ProgettoMappe.Web.Esperienze.ServiziDelCircuitoHandler>();
builder.Services.AddTransient<ProgettoMappe.Web.Esperienze.UtenteVersoApi>();
builder.Services.AddHttpClient<AziendeApiClient>(client => ChiaveApi.Configura(client, builder.Configuration))
    .AddHttpMessageHandler<ProgettoMappe.Web.Esperienze.UtenteVersoApi>();
builder.Services.AddHttpClient<VignetiApiClient>(client => ChiaveApi.Configura(client, builder.Configuration))
    .AddHttpMessageHandler<ProgettoMappe.Web.Esperienze.UtenteVersoApi>();
builder.Services.AddHttpClient<BilancioIdricoApiClient>(client =>
{
    ChiaveApi.Configura(client, builder.Configuration);
    client.Timeout = TimeSpan.FromMinutes(3); // «Ricalcola ora» legge da 4Grapes
}).AddHttpMessageHandler<ProgettoMappe.Web.Esperienze.UtenteVersoApi>();
builder.Services.AddHttpClient<FenologiaApiClient>(client => ChiaveApi.Configura(client, builder.Configuration))
    .AddHttpMessageHandler<ProgettoMappe.Web.Esperienze.UtenteVersoApi>();
// Chat della slide del report 2.0 con Claude (task #513): chiamata diretta all'API di Anthropic, senza l'Api di Mappe.
builder.Services.AddHttpClient<ProgettoMappe.Web.ReportFineStagione2.ChatSlide>(client => client.Timeout = TimeSpan.FromSeconds(60));
// Bacca (pezzo F della task #513): documenti e chat delle tenute, in sola lettura; senza file del token la fonte è spenta.
builder.Services.Configure<ProgettoMappe.Web.Conoscenza.BaccaOptions>(builder.Configuration.GetSection("Bacca"));
builder.Services.AddHttpClient<ProgettoMappe.Web.Conoscenza.LettoreBacca>(client => client.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddTransient<ProgettoMappe.Web.Conoscenza.FontiBacca>();
builder.Services.AddHttpClient<ProgettoMappe.Web.Portale.PortaleApiClient>(client => ChiaveApi.Configura(client, builder.Configuration))
    .AddHttpMessageHandler<ProgettoMappe.Web.Esperienze.UtenteVersoApi>();
// Reportistica (task #416): scelte, commenti e pubblicazioni; pubblicare manda dati e PowerPoint, quindi più tempo.
builder.Services.AddHttpClient<ReportisticaApiClient>(client =>
{
    ChiaveApi.Configura(client, builder.Configuration);
    client.Timeout = TimeSpan.FromMinutes(2);
}).AddHttpMessageHandler<ProgettoMappe.Web.Esperienze.UtenteVersoApi>();

// Login (sezione Accesso, spento per default). Il cookie di sessione esiste sempre; solo con
// Accesso:Abilitato tutte le pagine (e il circuito Blazor) richiedono un utente autenticato.
var accesso = builder.Configuration.GetSection(AccessoOptions.SectionName).Get<AccessoOptions>() ?? new();
builder.Services.Configure<AccessoOptions>(builder.Configuration.GetSection(AccessoOptions.SectionName));
// Predefinito: il cookie, oppure il token di un client di servizio con «Authorization: Bearer» (task #479, il boss).
var autenticazione = builder.Services.AddAuthentication(AccessoServizio.SchemaScelta);
AccessoServizio.Aggiungi(autenticazione, builder.Services, builder.Configuration);
autenticazione.AddCookie(options =>
    {
        options.Cookie.Name = SessioneScaduta.NomeCookieAccesso;
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.LoginPath = "/accesso";
        options.ExpireTimeSpan = accesso.DurataSessione();
        options.SlidingExpiration = false;
        options.Events.OnRedirectToLogin = SessioneScaduta.RimandoAlLogin;
        // Uscita unica (task #403): una sessione chiusa dall'accesso unico non vale più.
        options.Events.OnValidatePrincipal = AccessoUnicoClient.ControllaSessione;
    });
// Single sign-on (task #403, Accesso:AccessoUnico:Abilitato): «Entra» passa dall'accesso unico Perleuve.
if (accesso.AccessoUnico.Abilitato)
    AccessoUnicoClient.Aggiungi(autenticazione, builder.Services, builder.Configuration, accesso);
builder.Services.AddAuthorization(options =>
{
    if (accesso.Abilitato)
        options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
    options.AddPolicy(AccessoServizio.Politica, p => p.AddAuthenticationSchemes(AccessoServizio.Schema).RequireAuthenticatedUser()
        .RequireClaim(AccessoServizio.ClaimVia));
});
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ProgettoMappe.Web.Report.ConvertitorePdf>();
builder.Services.AddSingleton(ProgettoMappe.Web.Report.VisibilitaReport.Da(builder.Configuration));
builder.Services.AddScoped<ProgettoMappe.Web.Report.InternoPerleuve>();
builder.Services.AddSingleton<LimiteTentativi>();
builder.Services.AddHttpClient<IVerificaCredenziali, VerificaCredenzialiApi>(client => ChiaveApi.Configura(client, builder.Configuration));

builder.Services.Configure<ForwardedHeadersOptions>(o => ProxyInverso.Configura(o, builder.Configuration[ProxyInverso.ChiaveReti]));

// Accesso unico Perleuve: solo le sue rotte vanno all'Api (vedi ProxyAccessoUnico).
ProxyAccessoUnico.Aggiungi(builder.Services, builder.Configuration);

// Chiavi di cookie e antiforgery su disco (DataProtection:Cartella, task #210 e #222): senza, ogni rilascio o
// nuovo avvio butterebbe fuori tutti. Vuota o non scrivibile (anteprima, test) = chiavi predefinite.
var cartellaConfigurata = builder.Configuration["DataProtection:Cartella"];
if (CartellaChiavi.Prepara(cartellaConfigurata, out var problemaChiavi) is { } cartellaChiavi)
    builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(cartellaChiavi))
        .SetApplicationName("mappe-web");

var app = builder.Build();

if (problemaChiavi is not null)
    app.Logger.LogWarning("Cartella delle chiavi {Cartella} non scrivibile ({Messaggio}): uso le chiavi predefinite",
        cartellaConfigurata, problemaChiavi);

// Prima di tutto il resto: schema e IP del client vengono da Caddy (vedi ProxyInverso).
app.UseForwardedHeaders();
// Troppi cookie temporanei del login: pagina che li cancella e riprova, non il 431 (task #431).
app.Use(CookieTemporanei.ControllaAsync);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseAuthentication();
// Client di servizio (task #479): solo letture, solo le rotte del boss e dei file dei report.
app.Use(AccessoServizio.ControllaAsync);
// Cookie e moduli di prima di un riavvio con chiavi diverse: accesso da rifare, mai un 400 (task #222).
app.Use(SessioneScaduta.CookieAccessoAsync);
// Script di Blazor mancante = 404 nel log, non il rimando al login (task #462).
app.Use(ProgettoMappe.Web.Services.FileFramework.ControllaAsync);
app.UseAuthorization();
app.UseAntiforgery();
app.Use(SessioneScaduta.TokenModuloAsync);
// CSS, JS e immagini servono anche alla pagina di login.
app.MapStaticAssets().AllowAnonymous();
// Accesso Perleuve: ha il suo login (quello di 4Grapes), non quello del Web.
app.MapReverseProxy().AllowAnonymous();

app.MapPost("/accesso/esci", async (HttpContext context, IAntiforgery antiforgery) =>
{
    if (!await antiforgery.IsRequestValidAsync(context))
    {
        // Entrato e token sbagliato: non si esce (un altro sito non deve poter buttare fuori). Token di prima di
        // un riavvio: la sessione è già persa, si torna all'accesso pulito.
        if (context.User.Identity?.IsAuthenticated == true)
            return Results.LocalRedirect("~/");
        SessioneScaduta.TornaAllAccesso(context);
        return Results.Empty;
    }
    // Con l'accesso unico «Esci» è l'uscita unica: Mappe e la sessione Perleuve, e con lei le altre app.
    // Accesso unico che non risponde: si esce almeno da Mappe, senza eccezione (task #430).
    if (accesso.AccessoUnico.Abilitato && context.User.Identity?.IsAuthenticated == true
        && await AccessoUnicoClient.RaggiungibileAsync(context))
        return Results.SignOut(new AuthenticationProperties(),
            [CookieAuthenticationDefaults.AuthenticationScheme, AccessoUnicoClient.Schema]);
    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.LocalRedirect("~/accesso");
}).AllowAnonymous().DisableAntiforgery();
if (accesso.AccessoUnico.Abilitato)
    AccessoUnicoClient.Mappa(app);

// Pulsante «Scarica» della mappa: il file lo prepara l'Api, il Web lo inoltra (stesso accesso delle pagine).
// Con il confronto fra due anni (da= e tema=) il Web calcola la variazione di ogni vigneto (classi e
// soglie sono sue) e la passa all'Api, che la scrive nel file.
app.MapGet("/esporta/{aziendaId:int}", async (int aziendaId, string? formato, string? anno, string? ids, string? da, string? tema,
    VignetiApiClient api, ProgettoMappe.Web.Tematismi.CatalogoTematismi catalogo, ILogger<Program> logger, CancellationToken ct) =>
{
    if (EsportazioneVigneti.IndirizzoApi(aziendaId, formato, anno, ids) is not { } indirizzo
        || !EsportazioneVigneti.TryRichiestaConfronto(catalogo, tema, anno, da, out var richiesta))
        return Results.BadRequest("Richiesta non valida.");
    try
    {
        ProgettoMappe.Contracts.ConfrontoEsportatoDto? confronto = null;
        if (richiesta is { } r)
        {
            var bigot = r.Tema.Fonte == ProgettoMappe.Web.Tematismi.FonteTematismo.Bigot ? await api.GetIndiciBigotAsync(aziendaId, ct) : null;
            var statistiche = bigot is null ? await api.GetStatisticheAsync(aziendaId, ct) : null;
            if (EsportazioneVigneti.Righe(r.Tema.Fonte, bigot, statistiche) is not { } righe)
                return Results.Problem("I dati del confronto non sono ancora pronti, riprova tra poco.", statusCode: StatusCodes.Status503ServiceUnavailable);
            confronto = EsportazioneVigneti.Confronto(r.Tema, catalogo.Regola(r.Tema), righe, r.AnnoDa, r.Anno);
        }

        return await api.EsportaAsync(indirizzo, confronto, ct) is { } file
            ? Results.File(file.Contenuto, file.TipoContenuto, file.NomeFile)
            : Results.NotFound("Azienda non disponibile.");
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
    {
        logger.LogWarning("Esportazione vigneti dell'azienda {AziendaId} non riuscita ({Tipo}: {Messaggio})",
            aziendaId, ex.GetType().Name, ex.Message);
        return Results.Problem("Non riesco a preparare il file adesso, riprova tra poco.", statusCode: StatusCodes.Status502BadGateway);
    }
});

// «Scarica in Excel» della pagina Indice Bigot (task #189): stessi filtri della pagina, dati dallo snapshot.
app.MapGet("/indice-bigot/esporta", async (int azienda, int? vigna, int? vitigno, int? vigneto, int? sub, int? anno,
    VignetiApiClient api, ILogger<Program> logger, CancellationToken ct) =>
{
    try
    {
        if (await api.GetIndiceBigotReportAsync(azienda, ct) is not { } report)
            return Results.NotFound("Azienda non disponibile.");
        if (!report.Pronto)
            return Results.Problem("I dati dell'indice non sono ancora pronti, riprova tra poco.", statusCode: StatusCodes.Status503ServiceUnavailable);
        var filtro = new ProgettoMappe.Web.IndiceBigot.FiltroIndice(vigna, vitigno, vigneto, sub);
        var annoScelto = ProgettoMappe.Web.IndiceBigot.CalcoloIndiceBigot.AnnoScelto(filtro.Righe(report), anno);
        return Results.File(ProgettoMappe.Web.IndiceBigot.ExcelIndiceBigot.Crea(report, filtro, anno),
            ProgettoMappe.Web.IndiceBigot.ExcelIndiceBigot.TipoContenuto,
            ProgettoMappe.Web.IndiceBigot.ExcelIndiceBigot.NomeFile(report, annoScelto, DateTimeOffset.UtcNow));
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
    {
        logger.LogWarning("Excel Indice Bigot dell'azienda {AziendaId} non riuscito ({Tipo}: {Messaggio})",
            azienda, ex.GetType().Name, ex.Message);
        return Results.Problem("Non riesco a preparare il file adesso, riprova tra poco.", statusCode: StatusCodes.Status502BadGateway);
    }
});

// «Scarica Excel» del bilancio idrico di un vigneto (task #386): tutti i giorni della stagione e i dati del vigneto.
app.MapGet("/bilancio-idrico/excel", async (int azienda, int vigneto, BilancioIdricoApiClient bilancio, VignetiApiClient vigneti,
    AziendeApiClient aziende, ILogger<Program> logger, CancellationToken ct) =>
{
    try
    {
        if (await bilancio.GetVignetoAsync(azienda, vigneto, ct) is not { } dati)
            return Results.NotFound("Vigneto non disponibile.");
        if (dati.Giorni.Count == 0)
            return Results.NotFound("Questo vigneto non è nel calcolo del bilancio idrico.");
        var nomeVigneto = (await vigneti.GetVignetiPerAziendaAsync(azienda, ct)).Vigneti.FirstOrDefault(v => v.Id == vigneto)?.Nome ?? $"Vigneto {vigneto}";
        var nomeAzienda = (await aziende.GetAziendeAsync(ct)).FirstOrDefault(a => a.Id == azienda)?.Nome ?? $"Azienda {azienda}";
        return Results.File(ProgettoMappe.Web.BilancioIdrico.ExcelBilancioVigneto.Crea(dati, nomeAzienda, nomeVigneto),
            ProgettoMappe.Web.BilancioIdrico.ExcelBilancioVigneto.TipoContenuto,
            ProgettoMappe.Web.BilancioIdrico.ExcelBilancioVigneto.NomeFile(nomeVigneto, vigneto, dati.Calcolo?.Anno ?? dati.Oggi.Year));
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
    {
        logger.LogWarning("Excel del bilancio idrico del vigneto {Vigneto} non riuscito ({Tipo}: {Messaggio})", vigneto, ex.GetType().Name, ex.Message);
        return Results.Problem("Non riesco a preparare il file adesso, riprova tra poco.", statusCode: StatusCodes.Status502BadGateway);
    }
});

// Portale, sezione 5 (task #225): l'Excel dei rilievi. L'utente viene dal cookie, mai dall'indirizzo.
app.MapGet("/portale/rilievi/excel", async (int azienda, int anno, string tipo, HttpContext contesto,
    ProgettoMappe.Web.Portale.PortaleApiClient api, CancellationToken ct) =>
{
    if (ProgettoMappe.Web.Portale.UtentePortale.IdUtente(contesto.User) is not { } idUtente)
        return Results.Problem("Accedi con il tuo utente 4Grapes per scaricare i rilievi.", statusCode: StatusCodes.Status401Unauthorized);
    var risposta = await api.GetRilieviAsync(idUtente, azienda, anno, tipo, ct);
    if (!risposta.Riuscita || risposta.Dati is not { } export)
        return Results.Problem(risposta.Errore, statusCode: risposta.Stato is >= 400 ? risposta.Stato : StatusCodes.Status502BadGateway);
    return Results.File(ProgettoMappe.Web.Portale.ExcelRilievi.Crea(export), ProgettoMappe.Web.Portale.ExcelRilievi.TipoContenuto,
        ProgettoMappe.Web.Portale.ExcelRilievi.NomeFile(export.Azienda));
});

// «EXPORT VIGNETI» (Portale, sezione 4, task #293): VistaExportVigneti_IT, azienda facoltativa (senza = tutte le permesse).
app.MapGet("/portale/vigneti/excel", async (int? azienda, HttpContext contesto,
    ProgettoMappe.Web.Portale.PortaleApiClient api, CancellationToken ct) =>
{
    if (ProgettoMappe.Web.Portale.UtentePortale.IdUtente(contesto.User) is not { } idUtente)
        return Results.Problem("Accedi con il tuo utente 4Grapes per scaricare l'export.", statusCode: StatusCodes.Status401Unauthorized);
    var risposta = await api.LeggiAsync<ProgettoMappe.Contracts.EsportazioneRilieviDto>(idUtente,
        "api/portale/vigneti/esporta" + (azienda is { } a ? $"?azienda={a}" : ""), ct);
    if (!risposta.Riuscita || risposta.Dati is not { } export)
        return Results.Problem(risposta.Errore, statusCode: risposta.Stato is >= 400 ? risposta.Stato : StatusCodes.Status502BadGateway);
    return Results.File(ProgettoMappe.Web.Portale.ExcelRilievi.CreaVigneti(export.Tabella),
        ProgettoMappe.Web.Portale.ExcelRilievi.TipoContenuto, ProgettoMappe.Web.Portale.ExcelRilievi.NomeFileVigneti);
});

// «EXPORT» delle unità di concimazione (Portale, sezione 18, task #260): tre fogli dalle viste di 4Grapes.
app.MapGet("/portale/concimazioni/excel", async (int azienda, int anno, HttpContext contesto,
    ProgettoMappe.Web.Portale.PortaleApiClient api, CancellationToken ct) =>
{
    if (ProgettoMappe.Web.Portale.UtentePortale.IdUtente(contesto.User) is not { } idUtente)
        return Results.Problem("Accedi con il tuo utente 4Grapes per scaricare l'export.", statusCode: StatusCodes.Status401Unauthorized);
    var risposta = await api.LeggiAsync<ProgettoMappe.Contracts.EsportazioneConcimazioniDto>(idUtente,
        $"api/portale/concimazioni/esporta?anno={anno}&azienda={azienda}", ct);
    if (!risposta.Riuscita || risposta.Dati is not { } export)
        return Results.Problem(risposta.Errore, statusCode: risposta.Stato is >= 400 ? risposta.Stato : StatusCodes.Status502BadGateway);
    return Results.File(ProgettoMappe.Web.Portale.ExcelRilievi.Crea(export), ProgettoMappe.Web.Portale.ExcelRilievi.TipoContenuto,
        ProgettoMappe.Web.Portale.ExcelRilievi.NomeFile(export.Azienda));
});

// «Export» delle tabelle Pressione e Probabilità dei Trattamenti (Portale, sezione 11, task #269): stessi filtri della pagina,
// passati all'Api solo con le chiavi conosciute.
app.MapGet("/portale/trattamenti/{tabella:regex(^(pressione|probabilita)$)}/excel", async (string tabella, HttpContext contesto,
    ProgettoMappe.Web.Portale.PortaleApiClient api, CancellationToken ct) =>
{
    if (ProgettoMappe.Web.Portale.UtentePortale.IdUtente(contesto.User) is not { } idUtente)
        return Results.Problem("Accedi con il tuo utente 4Grapes per scaricare l'export.", statusCode: StatusCodes.Status401Unauthorized);
    string[] chiavi = ["data", "avversita", "regione", "provincia", "comune", "azienda", "gruppo", "linea", "vitigno", "rischio"];
    var query = string.Join("&", chiavi.Where(k => contesto.Request.Query.ContainsKey(k))
        .Select(k => $"{k}={Uri.EscapeDataString(contesto.Request.Query[k].ToString())}"));
    var tipo = ProgettoMappe.Web.Portale.ExcelRilievi.TipoContenuto;
    if (tabella == "pressione")
    {
        var r = await api.LeggiAsync<ProgettoMappe.Contracts.PressioneTrattamentiDto>(idUtente, $"api/portale/trattamenti/pressione?{query}", ct);
        return r.Dati is { } p
            ? Results.File(ProgettoMappe.Web.Portale.ExcelTrattamenti.Pressione(p), tipo, ProgettoMappe.Web.Portale.ExcelTrattamenti.FilePressione)
            : Results.Problem(r.Errore, statusCode: r.Stato is >= 400 ? r.Stato : StatusCodes.Status502BadGateway);
    }

    var risposta = await api.LeggiAsync<ProgettoMappe.Contracts.ProbabilitaTrattamentiDto>(idUtente, $"api/portale/trattamenti/probabilita?{query}", ct);
    return risposta.Dati is { } d
        ? Results.File(ProgettoMappe.Web.Portale.ExcelTrattamenti.Probabilita(d), tipo, ProgettoMappe.Web.Portale.ExcelTrattamenti.FileProbabilita)
        : Results.Problem(risposta.Errore, statusCode: risposta.Stato is >= 400 ? risposta.Stato : StatusCodes.Status502BadGateway);
});

// «Scarica il report PowerPoint» della pagina Indice Bigot (task #198): stessi filtri, stesso snapshot, generato qui.
app.MapGet("/indice-bigot/powerpoint", async (int azienda, int? vigna, int? vitigno, int? vigneto, int? sub, int? anno,
    VignetiApiClient api, ReportisticaApiClient reportistica, ILogger<Program> logger, CancellationToken ct) =>
{
    try
    {
        if (await api.GetIndiceBigotReportAsync(azienda, ct) is not { } report)
            return Results.NotFound("Azienda non disponibile.");
        if (!report.Pronto)
            return Results.Problem("I dati dell'indice non sono ancora pronti, riprova tra poco.", statusCode: StatusCodes.Status503ServiceUnavailable);
        var filtro = new ProgettoMappe.Web.IndiceBigot.FiltroIndice(vigna, vitigno, vigneto, sub);
        var annoScelto = ProgettoMappe.Web.IndiceBigot.CalcoloIndiceBigot.AnnoScelto(filtro.Righe(report), anno);
        var adesso = DateTimeOffset.UtcNow;
        // Reportistica (task #418): sezioni nascoste e commenti dell'anno dell'indice, come la pagina.
        var scelte = annoScelto is { } a
            ? await ProgettoMappe.Web.IndiceBigot.CatalogoIndiceBigot.ScelteAsync(reportistica, azienda, a, logger, ct)
            : null;
        return Results.File(ProgettoMappe.Web.IndiceBigot.PowerPointIndiceBigot.Crea(report, filtro, anno, adesso, scelte),
            ProgettoMappe.Web.Report.PresentazionePptx.TipoContenuto,
            ProgettoMappe.Web.IndiceBigot.PowerPointIndiceBigot.NomeFile(report, annoScelto, adesso));
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
    {
        logger.LogWarning("PowerPoint Indice Bigot dell'azienda {AziendaId} non riuscito ({Tipo}: {Messaggio})",
            azienda, ex.GetType().Name, ex.Message);
        return Results.Problem("Non riesco a preparare il file adesso, riprova tra poco.", statusCode: StatusCodes.Status502BadGateway);
    }
});

// «Scarica il report PowerPoint / PDF» del report fine stagione (task #203): gli stessi dati della pagina, 71 slide IT /
// 75 ENG; il PDF è il PowerPoint convertito da LibreOffice (503 se non c'è).
app.MapGet("/report-fine-stagione/{formato:regex(^(powerpoint|pdf)$)}", async (string formato, int azienda, int annata, string? lingua,
    VignetiApiClient api, AziendeApiClient aziende, ReportisticaApiClient reportistica, ProgettoMappe.Web.Report.ConvertitorePdf pdf,
    ILogger<Program> logger, CancellationToken ct) =>
{
    try
    {
        if ((await aziende.GetAziendeAsync(ct)).FirstOrDefault(a => a.Id == azienda) is not { } scelta)
            return Results.NotFound("Azienda non disponibile.");
        var lingua_ = ProgettoMappe.Web.ReportFineStagione.TestiReport.DaCodice(lingua);
        var meteo = await api.GetMeteoReportFineStagioneAsync(azienda, ct);
        var campo = await api.GetCampoReportFineStagioneAsync(azienda, ct);
        var indice = await api.GetIndiceBigotReportAsync(azienda, ct);
        var adesso = DateTimeOffset.UtcNow;
        var dati = new ProgettoMappe.Web.ReportFineStagione.DatiFineStagione(scelta.Nome, annata, meteo, campo, indice);
        // Reportistica (task #418): le stesse sezioni nascoste e gli stessi commenti della pagina.
        var scelte = await ProgettoMappe.Web.ReportFineStagione.CatalogoFineStagione.ScelteAsync(reportistica, azienda, annata, lingua_, logger, ct);
        if (formato == "powerpoint")
            return Results.File(ProgettoMappe.Web.ReportFineStagione.PowerPointFineStagione.Crea(dati, lingua_, adesso, scelte),
                ProgettoMappe.Web.Report.PresentazionePptx.TipoContenuto,
                ProgettoMappe.Web.ReportFineStagione.PowerPointFineStagione.NomeFile(scelta.Nome, annata, lingua_, adesso));
        // Il PDF non si converte mai dentro la richiesta: coda da uno e cache (per azienda, annata, lingua, dati e scelte).
        var versioneDati = (meteo?.Snapshot ?? adesso).ToString("yyyyMMddHHmm", System.Globalization.CultureInfo.InvariantCulture);
        var (stato, file) = pdf.Richiedi($"rfs-{azienda}-{annata}-{lingua_}-{versioneDati}-{scelte.Impronta()}",
            () => ProgettoMappe.Web.ReportFineStagione.PowerPointFineStagione.Crea(dati, lingua_, adesso, scelte));
        return stato switch
        {
            ProgettoMappe.Web.Report.StatoPdf.Pronto => Results.File(file!, ProgettoMappe.Web.Report.ConvertitorePdf.TipoContenuto,
                ProgettoMappe.Web.ReportFineStagione.PowerPointFineStagione.NomeFile(scelta.Nome, annata, lingua_, adesso, ".pdf")),
            ProgettoMappe.Web.Report.StatoPdf.InPreparazione => Results.Content(
                "<!doctype html><meta charset=\"utf-8\"><meta http-equiv=\"refresh\" content=\"30\"><title>PDF in preparazione</title>" +
                "<p style=\"font-family:sans-serif\">" + System.Net.WebUtility.HtmlEncode(
                    ProgettoMappe.Web.ReportFineStagione.TestiReport.Testo(lingua_, "pdf.in-preparazione")) + "</p>",
                "text/html; charset=utf-8", statusCode: StatusCodes.Status202Accepted),
            _ => Results.Problem("Il PDF non si può preparare adesso: scarica il PowerPoint.", statusCode: StatusCodes.Status503ServiceUnavailable),
        };
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
    {
        logger.LogWarning("PowerPoint del report fine stagione dell'azienda {AziendaId} non riuscito ({Tipo}: {Messaggio})",
            azienda, ex.GetType().Name, ex.Message);
        return Results.Problem("Non riesco a preparare il file adesso, riprova tra poco.", statusCode: StatusCodes.Status502BadGateway);
    }
});

// Report fine stagione 2.0 (task #444): l'HTML del kit di Marco Broggi riempito da Mappe. slide=1,5,8 sceglie le slide
// (assente = la proposta). Il report si apre a un indirizzo suo per azienda e annata, «/report-fine-stagione-2/{azienda}/{annata}/
// {nome}.html»: il tasto E del kit salva le correzioni nel browser con il percorso come chiave (con un percorso comune la correzione
// di un'azienda ricomparirebbe in un'altra, sui testi d'esempio uguali) e Ctrl+S usa l'ultimo pezzo come nome del file. Caratteri e
// immagini del kit accanto al report (il modello li cerca in font/ e img/).
app.MapGet("/report-fine-stagione-2/report", (int azienda, int annata, string? slide, bool? scarica, bool? pdf) =>
    Results.Redirect($"/report-fine-stagione-2/{azienda}/{annata}/" +
        (pdf == true ? "pdf" : Uri.EscapeDataString(ProgettoMappe.Web.ReportFineStagione2.ReportFineStagione2.NomePagina(annata))) +
        (string.IsNullOrWhiteSpace(slide) && scarica != true ? "" : "?" + string.Join("&", new[]
        {
            string.IsNullOrWhiteSpace(slide) ? null : "slide=" + Uri.EscapeDataString(slide),
            scarica == true ? "scarica=true" : null,
        }.OfType<string>()))));
app.MapGet("/report-fine-stagione-2/{azienda:int}/{annata:int}/{cartella:regex(^(font|img)$)}/{nome}", (string cartella, string nome) =>
    ProgettoMappe.Web.ReportFineStagione2.ModelloKit.FileKit(cartella, nome) is { } file
        ? Results.File(file.Contenuto, file.Tipo)
        : Results.NotFound());
app.MapGet("/indice-bigot/matrici", async (int azienda, int? anno, HttpContext contesto, VignetiApiClient api, ReportisticaApiClient reportistica,
    ILogger<Program> logger, CancellationToken ct) =>
{
    // Pagina a matrici del controllo dell'indice (task #513, versione 3 del prototipo di Giovanni): solo interni, come il controllo
    // (lo decide l'Api: senza permesso le scelte salvate tornano null).
    var annata = anno ?? DateTime.Today.Year;
    if (annata is < 2000 or > 2100)
        return Results.BadRequest();
    try
    {
        if (await reportistica.GetMatriciAsync(azienda, annata, ct) is not { } scelte)
            return Results.Content("<p>Pagina solo per Perleuve, o azienda non disponibile.</p>", "text/html; charset=utf-8", statusCode: StatusCodes.Status403Forbidden);
        if (await api.GetIndiceBigotReportAsync(azienda, ct) is not { Pronto: true } indice)
            return Results.Content("<p>I dati dell'indice non sono ancora pronti: riprova fra qualche minuto.</p>", "text/html; charset=utf-8", statusCode: StatusCodes.Status503ServiceUnavailable);
        var campo = await api.GetCampoReportFineStagioneAsync(azienda, ct);
        var meteo = await api.GetMeteoReportFineStagioneAsync(azienda, ct);
        var vendemmie = (await reportistica.GetVendemmieCaricateAsync(azienda, annata, ct))?.Vendemmie;
        var impostazioni = await ProgettoMappe.Web.ReportFineStagione2.ReportFineStagione2.ImpostazioniAsync(reportistica, azienda, annata, logger, ct);
        IReadOnlyList<ProgettoMappe.Contracts.SottovignetoDto>? sottovigneti = null;
        try
        {
            sottovigneti = (await api.GetSottovignetiAsync(azienda, ct)).Sottovigneti;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning("Matrici: superfici dei sotto-vigneti dell'azienda {AziendaId} non lette ({Messaggio})", azienda, ex.Message);
        }
        var dati = ProgettoMappe.Web.IndiceBigot.Matrici.DatiMatrici.Crea(indice, annata, campo, meteo, vendemmie, indice.Snapshot, impostazioni, sottovigneti);
        var html = ProgettoMappe.Web.IndiceBigot.Matrici.PaginaMatrici.Crea(dati, ProgettoMappe.Web.IndiceBigot.Matrici.MatriciArchivio.Iniziali(scelte),
            $"/indice-bigot/matrici/salva?azienda={azienda}&anno={annata}", $"/indice-bigot/controllo?azienda={azienda}&anno={annata}");
        return Results.Content(html, "text/html; charset=utf-8");
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
    {
        logger.LogWarning("Matrici dell'azienda {AziendaId} non disponibili ({Messaggio})", azienda, ex.Message);
        return Results.Content("<p>Mappe non riesce a leggere i dati adesso: riprova fra poco.</p>", "text/html; charset=utf-8", statusCode: StatusCodes.Status502BadGateway);
    }
});
app.MapPost("/indice-bigot/matrici/salva", async (int azienda, int anno, System.Text.Json.Nodes.JsonObject corpo, HttpContext contesto,
    ReportisticaApiClient reportistica, VignetiApiClient api, ILogger<Program> logger, CancellationToken ct) =>
{
    var autore = contesto.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
    if (string.IsNullOrWhiteSpace(autore) || contesto.User.FindFirst(AccessoServizio.ClaimVia) is not null)
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    try
    {
        var id = corpo["id"]?.ToString();
        // Sotto-vigneto («vigneto-sottovigneto» nella pagina): il dato va sul vigneto, se il sotto-vigneto è suo.
        var sottovigneti = id is { Length: > 0 } && id.Split('_')[0].Contains('-') ? (await api.GetIndiceBigotReportAsync(azienda, ct))?.Sottovigneti : null;
        if (ProgettoMappe.Web.IndiceBigot.Matrici.MatriciArchivio.DaDocumento(azienda, anno, corpo["coll"]?.GetValue<string>(), id,
                corpo["doc"] as System.Text.Json.Nodes.JsonObject, autore, sub => sottovigneti?.FirstOrDefault(s => s.Id == sub)?.IdVigneto) is not { } dato)
            return Results.BadRequest("Scelta non valida.");
        var esito = await reportistica.SalvaMatriceAsync(dato, ProgettoMappe.Web.Portale.UtentePortale.IdUtente(contesto.User), ct);
        return esito.Valore is not null ? Results.NoContent() : Results.BadRequest(esito.Errore ?? "Non salvata.");
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
    {
        logger.LogWarning("Scelta delle matrici dell'azienda {AziendaId} non salvata ({Messaggio})", azienda, ex.Message);
        return Results.Problem("Non riesco a salvare adesso.", statusCode: StatusCodes.Status502BadGateway);
    }
});
app.MapPost("/report-fine-stagione-2/{azienda:int}/{annata:int}/chat", async (int azienda, int annata, System.Text.Json.Nodes.JsonObject corpo,
    HttpContext contesto, ProgettoMappe.Web.ReportFineStagione2.ChatSlide chat, ProgettoMappe.Web.Conoscenza.FontiBacca fontiBacca,
    AziendeApiClient aziende, ILogger<Program> logger, CancellationToken ct) =>
{
    // La slide «parlando» (task #513): solo chi è entrato e può correggere il report; Claude propone solo testi.
    var autore = contesto.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
    if (string.IsNullOrWhiteSpace(autore) || contesto.User.FindFirst(AccessoServizio.ClaimVia) is not null)
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    // «scrivi»: il report che esce già fatto (Claude scrive i commenti dai dati della slide, richiesta fissa di Mappe).
    // «bozza»: slide del consulente scritta dalle fonti di Bacca (pezzo F), che resta da confermare.
    var scrivi = corpo["scrivi"]?.GetValue<bool>() == true;
    var bozza = corpo["bozza"]?.GetValue<bool>() == true;
    var richiesta = bozza ? ProgettoMappe.Web.ReportFineStagione2.ChatSlide.RichiestaBozza
        : scrivi ? ProgettoMappe.Web.ReportFineStagione2.ChatSlide.RichiestaScriviTesti : corpo["richiesta"]?.GetValue<string>()?.Trim() ?? "";
    var dati = corpo["dati"]?.GetValue<string>();
    var testi = (corpo["testi"] as System.Text.Json.Nodes.JsonArray ?? []).Select(t => t?.GetValue<string>() ?? "").ToList();
    var slide = corpo["slide"]?.GetValue<int>() ?? 0;
    if (dati is { Length: > ProgettoMappe.Web.ReportFineStagione2.ChatSlide.MassimoDati })
        dati = dati[..ProgettoMappe.Web.ReportFineStagione2.ChatSlide.MassimoDati];
    if ((!scrivi && !bozza && richiesta.Length > ProgettoMappe.Web.ReportFineStagione2.ChatSlide.MassimoRichiesta) || richiesta.Length == 0
        || testi.Count is 0 or > ProgettoMappe.Web.ReportFineStagione2.ChatSlide.MassimoTesti
        || testi.Any(t => t.Length > ProgettoMappe.Web.ReportFineStagione2.ChatSlide.MassimoTesto))
        return Results.BadRequest(new { messaggio = "Richiesta vuota o slide troppo lunga." });
    try
    {
        IReadOnlyList<ProgettoMappe.Web.Conoscenza.EstrattoFonte>? fonti = null;
        if (bozza)
        {
            // Solo le slide del consulente, solo il minimo che serve alla slide (sì del proprietario del 16/12); senza fonti niente bozza.
            if (ProgettoMappe.Web.ReportFineStagione2.CatalogoSlide2.Voce(slide) is not { Fonte: ProgettoMappe.Web.ReportFineStagione2.FonteSlide.Consulente })
                return Results.BadRequest(new { messaggio = "La bozza dalle fonti è solo per le slide del consulente." });
            if ((await aziende.GetAziendeAsync(ct)).FirstOrDefault(a => a.Id == azienda) is not { } scelta)
                return Results.NotFound();
            var (estratti, motivo) = await fontiBacca.EstrattiAsync(scelta.Nome, slide, ct);
            if (estratti.Count == 0)
                return Results.Json(new { messaggio = motivo ?? "Nessuna fonte per questa slide.", modifiche = Array.Empty<object>(), fonti = 0 });
            fonti = estratti;
        }
        if (await chat.ChiediAsync(slide, testi, richiesta, ct, dati, fonti) is not { } risposta)
            return Results.Json(new { messaggio = "La chat con Claude non è ancora accesa: manca la chiave (la mette Perleuve)." },
                statusCode: StatusCodes.Status503ServiceUnavailable);
        logger.LogInformation("Chat della slide {Slide} del report 2.0 dell'azienda {AziendaId} ({Annata}): {Modifiche} modifiche proposte a {Autore}",
            slide, azienda, annata, risposta.Modifiche.Count, autore);
        return Results.Json(new
        {
            messaggio = risposta.Messaggio,
            modifiche = risposta.Modifiche.Select(m => new { i = m.I, testo = m.Testo }),
            grafici = (risposta.Grafici ?? []).Select(g => new { chiave = g.Chiave, proprieta = g.Proprieta }),
            fonti = fonti?.Count ?? 0,
        });
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException && !ct.IsCancellationRequested)
    {
        logger.LogWarning("Chat della slide non riuscita ({Tipo})", ex.GetType().Name);
        return Results.Json(new { messaggio = "Claude non risponde adesso: riprova fra poco." }, statusCode: StatusCodes.Status502BadGateway);
    }
});
app.MapPost("/report-fine-stagione-2/{azienda:int}/{annata:int}/grafici", async (int azienda, int annata, System.Text.Json.Nodes.JsonObject corpo,
    HttpContext contesto, ReportisticaApiClient reportistica, ILogger<Program> logger, CancellationToken ct) =>
{
    // Aspetto dei grafici di una slide cambiato parlando (task #513): sostituisce le scelte della slide, una versione per salvataggio.
    var autore = contesto.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
    if (string.IsNullOrWhiteSpace(autore) || contesto.User.FindFirst(AccessoServizio.ClaimVia) is not null)
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    var slide = corpo["slide"]?.GetValue<int>() ?? 0;
    if (annata is < 2000 or > 2100 || slide is < 1 or > 83)
        return Results.BadRequest();
    var scelte = corpo["grafici"] is System.Text.Json.Nodes.JsonObject o ? ProgettoMappe.Web.ReportFineStagione2.GraficiSlide2.Pulito(o) : new();
    try
    {
        var esito = await reportistica.SalvaCommentoAsync(ProgettoMappe.Web.ReportFineStagione2.ImpostazioniReport2.Report, azienda,
            annata.ToString(System.Globalization.CultureInfo.InvariantCulture),
            new ProgettoMappe.Contracts.SalvaCommentoReportDto(ProgettoMappe.Web.ReportFineStagione2.GraficiSlide2.IdSlide(slide), "it", scelte.Count > 0 ? scelte.ToJsonString() : "", autore),
            ProgettoMappe.Web.Portale.UtentePortale.IdUtente(contesto.User), ct);
        return esito.Valore is not null ? Results.NoContent() : Results.BadRequest(esito.Errore ?? "Non salvato.");
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
    {
        logger.LogWarning("Grafici del report 2.0 dell'azienda {AziendaId} non salvati ({Messaggio})", azienda, ex.Message);
        return Results.Problem("Non riesco a salvare adesso.", statusCode: StatusCodes.Status502BadGateway);
    }
});
app.MapPost("/report-fine-stagione-2/{azienda:int}/{annata:int}/bozza", async (int azienda, int annata, System.Text.Json.Nodes.JsonObject corpo,
    HttpContext contesto, ReportisticaApiClient reportistica, ILogger<Program> logger, CancellationToken ct) =>
{
    // Bozza di una slide del consulente scritta da Mappe dalle fonti (pezzo F): «da-confermare» la tiene fuori dal PDF e dal cliente,
    // «confermata» la libera (la conferma la dà una persona, nel pannello del report). Una versione per cambio, chi e quando.
    var autore = contesto.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
    if (string.IsNullOrWhiteSpace(autore) || contesto.User.FindFirst(AccessoServizio.ClaimVia) is not null)
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    var slide = corpo["slide"]?.GetValue<int>() ?? 0;
    var stato = corpo["stato"]?.GetValue<string>();
    if (annata is < 2000 or > 2100 || slide is < 1 or > 83
        || stato is not (ProgettoMappe.Web.ReportFineStagione2.BozzeSlide2.DaConfermare or ProgettoMappe.Web.ReportFineStagione2.BozzeSlide2.Confermata))
        return Results.BadRequest();
    try
    {
        var esito = await reportistica.SalvaCommentoAsync(ProgettoMappe.Web.ReportFineStagione2.ImpostazioniReport2.Report, azienda,
            annata.ToString(System.Globalization.CultureInfo.InvariantCulture),
            new ProgettoMappe.Contracts.SalvaCommentoReportDto(ProgettoMappe.Web.ReportFineStagione2.BozzeSlide2.IdSlide(slide), "it", stato, autore),
            ProgettoMappe.Web.Portale.UtentePortale.IdUtente(contesto.User), ct);
        return esito.Valore is not null ? Results.NoContent() : Results.BadRequest(esito.Errore ?? "Non salvato.");
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
    {
        logger.LogWarning("Bozza del report 2.0 dell'azienda {AziendaId} non salvata ({Messaggio})", azienda, ex.Message);
        return Results.Problem("Non riesco a salvare adesso.", statusCode: StatusCodes.Status502BadGateway);
    }
});
app.MapPost("/report-fine-stagione-2/{azienda:int}/{annata:int}/correzioni", async (int azienda, int annata,
    System.Text.Json.JsonElement corpo, HttpContext contesto, ReportisticaApiClient reportistica, ILogger<Program> logger, CancellationToken ct) =>
{
    // Le correzioni dei testi del report 2.0 (tasto E del kit), una versione per slide nella reportistica (CorrezioniTesti).
    var autore = contesto.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
    if (string.IsNullOrWhiteSpace(autore) || contesto.User.FindFirst(AccessoServizio.ClaimVia) is not null)
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    if (annata is < 2000 or > 2100 || ProgettoMappe.Web.ReportFineStagione2.CorrezioniTesti.Leggi(corpo) is not { } nuove)
        return Results.BadRequest();
    try
    {
        var errore = await ProgettoMappe.Web.ReportFineStagione2.CorrezioniTesti.SalvaAsync(reportistica, azienda, annata, nuove, autore,
            ProgettoMappe.Web.Portale.UtentePortale.IdUtente(contesto.User), ct);
        return errore is null ? Results.NoContent() : Results.BadRequest(errore);
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
    {
        logger.LogWarning("Correzioni del report 2.0 dell'azienda {AziendaId} non salvate ({Messaggio})", azienda, ex.Message);
        return Results.Problem("Non riesco a salvare adesso.", statusCode: StatusCodes.Status502BadGateway);
    }
});
app.MapPost("/report-fine-stagione-2/{azienda:int}/{annata:int}/foto", async (int azienda, int annata,
    ProgettoMappe.Web.ReportFineStagione2.FotoReport2.Inviata corpo, HttpContext contesto, ReportisticaApiClient reportistica, ILogger<Program> logger, CancellationToken ct) =>
{
    // Le foto del consulente del report 2.0 (tappa B2): già rimpicciolite dal browser; tipo e grandezza li controlla l'Api.
    var autore = contesto.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
    if (string.IsNullOrWhiteSpace(autore) || contesto.User.FindFirst(AccessoServizio.ClaimVia) is not null)
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    if (annata is < 2000 or > 2100 || string.IsNullOrWhiteSpace(corpo.Posto))
        return Results.BadRequest();
    try
    {
        var esito = await reportistica.SalvaFotoAsync(ProgettoMappe.Web.ReportFineStagione2.ImpostazioniReport2.Report, azienda,
            annata.ToString(System.Globalization.CultureInfo.InvariantCulture),
            new ProgettoMappe.Contracts.SalvaFotoReportDto(corpo.Posto, "", corpo.Dati ?? "", autore), ProgettoMappe.Web.Portale.UtentePortale.IdUtente(contesto.User), ct);
        return esito.Valore is not null ? Results.NoContent() : Results.BadRequest(esito.Errore);
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
    {
        logger.LogWarning("Foto del report 2.0 dell'azienda {AziendaId} non salvata ({Messaggio})", azienda, ex.Message);
        return Results.Problem("Non riesco a salvare adesso.", statusCode: StatusCodes.Status502BadGateway);
    }
}).WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(8 * 1024 * 1024));
app.MapGet("/report-fine-stagione-2/{azienda:int}/{annata:int}/{pagina}", async (int azienda, int annata, string pagina, string? slide, bool? scarica,
    HttpContext contesto, VignetiApiClient api, AziendeApiClient aziende, ReportisticaApiClient reportistica,
    ProgettoMappe.Web.Portale.PortaleApiClient portale, ILogger<Program> logger, CancellationToken ct) =>
{
    try
    {
        if (!pagina.EndsWith(".html", StringComparison.OrdinalIgnoreCase) || annata is < 2000 or > 2100)
            return Results.NotFound();
        // Tappa B3: chi è in consulenza vede solo la versione pubblicata.
        if (await SoloPubblicatiAsync(contesto, portale, ct))
            return Results.Redirect($"/report-fine-stagione-2/{azienda}/{annata}/pubblicato/{Uri.EscapeDataString(pagina)}");
        // Opzione B (15/12): le correzioni del tasto E si salvano in Mappe solo da chi è entrato (non dal client di servizio).
        var puoSalvare = contesto.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier) is not null
            && contesto.User.FindFirst(AccessoServizio.ClaimVia) is null;
        if (await ProgettoMappe.Web.ReportFineStagione2.ReportFineStagione2.PaginaAsync(azienda, annata, slide, puoSalvare, api, aziende,
                reportistica, logger, ct) is not { } report)
            return Results.NotFound("Azienda non disponibile.");
        if (scarica == true)
            return Results.File(System.Text.Encoding.UTF8.GetBytes(report.Html), "text/html; charset=utf-8", report.NomeFile);
        return Results.Content(report.Html, "text/html; charset=utf-8");
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
    {
        logger.LogWarning("Report fine stagione 2.0 dell'azienda {AziendaId} non riuscito ({Tipo}: {Messaggio})",
            azienda, ex.GetType().Name, ex.Message);
        return Results.Problem("Non riesco a preparare il report adesso, riprova tra poco.", statusCode: StatusCodes.Status502BadGateway);
    }
});
// Il PDF del report 2.0 (opzione B, tappa B4): la stessa pagina, correzioni comprese, stampata da Chromium (Report:Chromium) in coda e
// in cache come gli altri PDF; la chiave è l'impronta della pagina, quindi cambia con i dati, le slide scelte e le correzioni.
app.MapGet("/report-fine-stagione-2/{azienda:int}/{annata:int}/pdf", async (int azienda, int annata, string? slide, HttpContext contesto,
    VignetiApiClient api, AziendeApiClient aziende, ReportisticaApiClient reportistica, ProgettoMappe.Web.Report.ConvertitorePdf pdf,
    ProgettoMappe.Web.Portale.PortaleApiClient portale, ILogger<Program> logger, CancellationToken ct) =>
{
    try
    {
        if (annata is < 2000 or > 2100)
            return Results.NotFound();
        if (await SoloPubblicatiAsync(contesto, portale, ct))
            return Results.Redirect($"/report-fine-stagione-2/{azienda}/{annata}/pubblicato/pdf");
        if (!pdf.AccesoHtml)
            return Results.Problem("Il PDF dal server non è acceso qui: apri il report con ?stampa e stampa dal browser.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        if (await ProgettoMappe.Web.ReportFineStagione2.ReportFineStagione2.PaginaAsync(azienda, annata, slide, false, api, aziende,
                reportistica, logger, ct) is not { } report)
            return Results.NotFound("Azienda non disponibile.");
        return PdfReport2(pdf, $"rfs2-{azienda}-{annata}", report.Html, report.NomeFile);
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
    {
        logger.LogWarning("PDF del report fine stagione 2.0 dell'azienda {AziendaId} non riuscito ({Tipo}: {Messaggio})",
            azienda, ex.GetType().Name, ex.Message);
        return Results.Problem("Non riesco a preparare il file adesso, riprova tra poco.", statusCode: StatusCodes.Status502BadGateway);
    }
});
// I dati grezzi dietro una slide del report 2.0 in Excel (richiesta del proprietario, 16/12): solo interni Perleuve.
app.MapGet("/report-fine-stagione-2/{azienda:int}/{annata:int}/slide/{numero:int}/excel", async (int azienda, int annata, int numero,
    HttpContext contesto, VignetiApiClient api, AziendeApiClient aziende, ReportisticaApiClient reportistica,
    ProgettoMappe.Web.Portale.PortaleApiClient portale, IWebHostEnvironment ambiente, ILogger<Program> logger, CancellationToken ct) =>
{
    try
    {
        var interno = ProgettoMappe.Web.Portale.UtentePortale.IdUtente(contesto.User) is { } idUtente
            ? (await portale.GetEsperienzaAsync(idUtente, ct)).Dati?.Esperienza == ProgettoMappe.Contracts.TipiEsperienza.Interno
            : ambiente.IsDevelopment();
        if (!interno)
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        if (annata is < 2000 or > 2100 || numero is < 1 or > 83)
            return Results.NotFound();
        if (await ProgettoMappe.Web.ReportFineStagione2.DatiSlide2.CaricaAsync(azienda, annata, numero, api, aziende, reportistica, logger, ct)
            is not { } slide)
            return Results.NotFound("Azienda non disponibile.");
        var nome = (await aziende.GetAziendeAsync(ct)).First(a => a.Id == azienda).Nome;
        var pulito = string.Concat(nome.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? ' ' : ch)).Trim();
        return Results.File(ProgettoMappe.Web.ReportFineStagione2.DatiSlide2.Excel(slide, nome, annata),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{pulito} - {annata} - dati della slide {numero}.xlsx");
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
    {
        logger.LogWarning("Dati della slide {Slide} dell'azienda {AziendaId} non riusciti ({Messaggio})", numero, azienda, ex.Message);
        return Results.Problem("Non riesco a preparare il file adesso, riprova tra poco.", statusCode: StatusCodes.Status502BadGateway);
    }
});
// La versione pubblicata (tappa B3): la pagina congelata al momento della pubblicazione (dati, slide, foto e correzioni), l'ultima in
// vista o quella chiesta con versione=N; il suo PDF con …/pubblicato/pdf. Per il cliente in consulenza è l'unica.
app.MapGet("/report-fine-stagione-2/{azienda:int}/{annata:int}/pubblicato/{pagina}", async (int azienda, int annata, string pagina, int? versione,
    ReportisticaApiClient reportistica, ProgettoMappe.Web.Report.ConvertitorePdf pdf, ILogger<Program> logger, CancellationToken ct) =>
{
    try
    {
        if (annata is < 2000 or > 2100 || !(pagina == "pdf" || pagina.EndsWith(".html", StringComparison.OrdinalIgnoreCase)))
            return Results.NotFound();
        var edizione = annata.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (await reportistica.GetPubblicataAsync(ProgettoMappe.Web.ReportFineStagione2.ImpostazioniReport2.Report, azienda, edizione, "it",
                versione, ct) is not { } pubblicata)
            return Results.Content("<!doctype html><meta charset=\"utf-8\"><title>Report non pubblicato</title><p style=\"font-family:sans-serif\">" +
                "Il report di fine stagione di questa annata non è ancora pubblicato.</p>", "text/html; charset=utf-8",
                statusCode: StatusCodes.Status404NotFound);
        if (pagina == "pdf")
            return PdfReport2(pdf, $"rfs2p-{azienda}-{annata}-{pubblicata.Pubblicazione.Versione}", pubblicata.Contenuto,
                pubblicata.Pubblicazione.NomeFile);
        return Results.Content(ProgettoMappe.Web.ReportFineStagione2.ReportFineStagione2.ConBase(pubblicata.Contenuto, azienda, annata),
            "text/html; charset=utf-8");
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
    {
        logger.LogWarning("Report 2.0 pubblicato dell'azienda {AziendaId} non letto ({Messaggio})", azienda, ex.Message);
        return Results.Problem("Non riesco a leggere il report adesso, riprova tra poco.", statusCode: StatusCodes.Status502BadGateway);
    }
});
app.MapGet("/report-fine-stagione-2/{cartella:regex(^(font|img)$)}/{nome}", (string cartella, string nome) =>
    ProgettoMappe.Web.ReportFineStagione2.ModelloKit.FileKit(cartella, nome) is { } file
        ? Results.File(file.Contenuto, file.Tipo)
        : Results.NotFound());

// «Scarica il report PowerPoint / PDF» del report metà stagione (task #420): le slide del fine stagione sui dati tagliati alla
// data di taglio (fino=, assente = l'invaiatura); il PDF dalla stessa coda e cache.
app.MapGet("/report-meta-stagione/{formato:regex(^(powerpoint|pdf)$)}", async (string formato, int azienda, int annata, string? fino,
    string? lingua, VignetiApiClient api, AziendeApiClient aziende, ReportisticaApiClient reportistica,
    ProgettoMappe.Web.Report.ConvertitorePdf pdf, ILogger<Program> logger, CancellationToken ct) =>
{
    try
    {
        if ((await aziende.GetAziendeAsync(ct)).FirstOrDefault(a => a.Id == azienda) is not { } scelta)
            return Results.NotFound("Azienda non disponibile.");
        var lingua_ = ProgettoMappe.Web.ReportFineStagione.TestiReport.DaCodice(lingua);
        var adesso = DateTimeOffset.UtcNow;
        var oggi = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(adesso, ProgettoMappe.Web.Tematismi.TematismiBigot.FusoItalia).DateTime);
        DateOnly? finoRichiesto = DateOnly.TryParseExact(fino, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var f) ? f : null;
        if (await ProgettoMappe.Web.ReportMetaStagione.DatiMetaStagione.LeggiAsync(api, azienda, annata, finoRichiesto, oggi, ct) is not { } dati)
            return Results.NotFound("Meteo dell'azienda non disponibile.");
        var scelte = await ProgettoMappe.Web.ReportMetaStagione.CatalogoMetaStagione.ScelteAsync(reportistica, azienda, annata, lingua_, logger, ct);
        byte[] Crea() => ProgettoMappe.Web.ReportMetaStagione.PowerPointMetaStagione.Crea(scelta.Nome, dati, lingua_, adesso, scelte);
        if (formato == "powerpoint")
            return Results.File(Crea(), ProgettoMappe.Web.Report.PresentazionePptx.TipoContenuto,
                ProgettoMappe.Web.ReportMetaStagione.PowerPointMetaStagione.NomeFile(scelta.Nome, annata, lingua_, adesso));
        var versioneDati = (dati.Meteo.Snapshot ?? adesso).ToString("yyyyMMddHHmm", System.Globalization.CultureInfo.InvariantCulture);
        var (stato, file) = pdf.Richiedi(
            $"rms-{azienda}-{annata}-{dati.Taglio.Fino:yyyyMMdd}-{lingua_}-{versioneDati}-{scelte.Impronta()}", Crea);
        return stato switch
        {
            ProgettoMappe.Web.Report.StatoPdf.Pronto => Results.File(file!, ProgettoMappe.Web.Report.ConvertitorePdf.TipoContenuto,
                ProgettoMappe.Web.ReportMetaStagione.PowerPointMetaStagione.NomeFile(scelta.Nome, annata, lingua_, adesso, ".pdf")),
            ProgettoMappe.Web.Report.StatoPdf.InPreparazione => Results.Content(
                "<!doctype html><meta charset=\"utf-8\"><meta http-equiv=\"refresh\" content=\"30\"><title>PDF in preparazione</title>" +
                "<p style=\"font-family:sans-serif\">" + System.Net.WebUtility.HtmlEncode(
                    ProgettoMappe.Web.ReportFineStagione.TestiReport.Testo(lingua_, "pdf.in-preparazione")) + "</p>",
                "text/html; charset=utf-8", statusCode: StatusCodes.Status202Accepted),
            _ => Results.Problem("Il PDF non si può preparare adesso: scarica il PowerPoint.", statusCode: StatusCodes.Status503ServiceUnavailable),
        };
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
    {
        logger.LogWarning("PowerPoint del report metà stagione dell'azienda {AziendaId} non riuscito ({Tipo}: {Messaggio})",
            azienda, ex.GetType().Name, ex.Message);
        return Results.Problem("Non riesco a preparare il file adesso, riprova tra poco.", statusCode: StatusCodes.Status502BadGateway);
    }
});

// «Scarica il report PowerPoint / PDF» del report settimanale (task #213): gli stessi dati della pagina, 18 slide IT /
// 12 ENG; il PDF passa dalla stessa coda e cache del fine stagione.
app.MapGet("/report-settimanale/{formato:regex(^(powerpoint|pdf)$)}", async (string formato, int azienda, string? settimana, string? lingua,
    VignetiApiClient api, AziendeApiClient aziende, ReportisticaApiClient reportistica, ProgettoMappe.Web.Report.ConvertitorePdf pdf,
    ProgettoMappe.Web.Portale.PortaleApiClient portale, HttpContext contesto, ILogger<Program> logger, CancellationToken ct) =>
{
    try
    {
        // Task #499 (punto 5 della revisione #497): chi è in consulenza scarica solo i pubblicati, come nella pagina.
        if (ProgettoMappe.Web.Portale.UtentePortale.IdUtente(contesto.User) is { } idUtente
            && ProgettoMappe.Contracts.TipiEsperienza.SoloConsultazione((await portale.GetEsperienzaAsync(idUtente, ct)).Dati?.Esperienza))
            return Results.Text(ProgettoMappe.Web.Esperienze.RichiestaConUtente.MessaggioSoloPubblicati, statusCode: StatusCodes.Status403Forbidden);
        if ((await aziende.GetAziendeAsync(ct)).FirstOrDefault(a => a.Id == azienda) is not { } scelta)
            return Results.NotFound("Azienda non disponibile.");
        if (ProgettoMappe.Web.ReportSettimanale.SettimanaReport.DaCodice(settimana) is not { } sett)
            return Results.BadRequest("Settimana non valida.");
        var lingua_ = ProgettoMappe.Web.ReportFineStagione.TestiReport.DaCodice(lingua);
        if (await api.GetRilieviSettimanaAsync(azienda, new DateOnly(sett.Anno - 5, 1, 1), sett.A, ct) is not { } rilievi)
            return Results.NotFound("Azienda non disponibile.");
        var campo = await api.GetCampoReportFineStagioneAsync(azienda, ct);
        var adesso = DateTimeOffset.UtcNow;
        var dati = new ProgettoMappe.Web.ReportSettimanale.DatiSettimanale(scelta.Nome, sett, rilievi, campo);
        // Reportistica (task #416): le stesse sezioni nascoste e gli stessi commenti della pagina.
        var scelte = await ProgettoMappe.Web.ReportSettimanale.CatalogoSettimanale.ScelteAsync(reportistica, azienda, sett, lingua_, logger, ct);
        if (formato == "powerpoint")
            return Results.File(ProgettoMappe.Web.ReportSettimanale.PowerPointSettimanale.Crea(dati, lingua_, adesso, scelte),
                ProgettoMappe.Web.Report.PresentazionePptx.TipoContenuto,
                ProgettoMappe.Web.ReportSettimanale.PowerPointSettimanale.NomeFile(scelta.Nome, sett, lingua_, adesso));
        var versioneDati = (rilievi.Snapshot ?? adesso).ToString("yyyyMMddHHmm", System.Globalization.CultureInfo.InvariantCulture);
        var (stato, file) = pdf.Richiedi($"rs-{azienda}-{sett.Codice}-{lingua_}-{versioneDati}-{scelte.Impronta()}",
            () => ProgettoMappe.Web.ReportSettimanale.PowerPointSettimanale.Crea(dati, lingua_, adesso, scelte));
        return RispostaPdf(stato, file, ProgettoMappe.Web.ReportSettimanale.PowerPointSettimanale.NomeFile(scelta.Nome, sett, lingua_, adesso, ".pdf"),
            ProgettoMappe.Web.ReportSettimanale.TestiSettimanale.Testo(lingua_, "pdf.in-preparazione"));
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
    {
        logger.LogWarning("PowerPoint del report settimanale dell'azienda {AziendaId} non riuscito ({Tipo}: {Messaggio})",
            azienda, ex.GetType().Name, ex.Message);
        return Results.Problem("Non riesco a preparare il file adesso, riprova tra poco.", statusCode: StatusCodes.Status502BadGateway);
    }
});

// Il PowerPoint congelato di una pubblicazione del settimanale (task #416): il file salvato quel giorno, non rifatto.
app.MapGet("/report-settimanale/pubblicato/powerpoint", async (int azienda, string? settimana, string? lingua, int versione,
    ReportisticaApiClient reportistica, CancellationToken ct) =>
{
    if (ProgettoMappe.Web.ReportSettimanale.SettimanaReport.DaCodice(settimana) is not { } sett)
        return Results.BadRequest("Settimana non valida.");
    var codice = ProgettoMappe.Web.ReportFineStagione.TestiReport.Codice(ProgettoMappe.Web.ReportFineStagione.TestiReport.DaCodice(lingua));
    var pubblicata = await reportistica.GetPubblicataAsync(ProgettoMappe.Web.ReportSettimanale.CatalogoSettimanale.Report, azienda, sett.Codice,
        codice, versione, ct);
    var file = pubblicata is null ? null
        : await reportistica.GetPptxAsync(ProgettoMappe.Web.ReportSettimanale.CatalogoSettimanale.Report, azienda, sett.Codice, codice, versione, ct);
    return file is null || pubblicata is null
        ? Results.NotFound("Pubblicazione non trovata.")
        : Results.File(file, ProgettoMappe.Web.Report.PresentazionePptx.TipoContenuto, pubblicata.Pubblicazione.NomeFile);
});

// Il PowerPoint congelato di una pubblicazione di qualsiasi report (task #418: fine stagione, Indice Bigot, suolo; anche il
// settimanale): il file salvato quel giorno, non rifatto.
app.MapGet("/report/pubblicato/powerpoint", async (string report, int azienda, string edizione, string? lingua, int versione,
    ReportisticaApiClient reportistica, CancellationToken ct) =>
{
    if (!ProgettoMappe.Web.Report.DefinizionePrepara.Tutte.Any(d => d.Report == report))
        return Results.BadRequest("Report non valido.");
    var codice = ProgettoMappe.Web.ReportFineStagione.TestiReport.Codice(ProgettoMappe.Web.ReportFineStagione.TestiReport.DaCodice(lingua));
    var pubblicata = await reportistica.GetPubblicataAsync(report, azienda, edizione, codice, versione, ct);
    var file = pubblicata is null ? null : await reportistica.GetPptxAsync(report, azienda, edizione, codice, versione, ct);
    return file is null || pubblicata is null
        ? Results.NotFound("Pubblicazione non trovata.")
        : Results.File(file, ProgettoMappe.Web.Report.PresentazionePptx.TipoContenuto, pubblicata.Pubblicazione.NomeFile);
});

// «Scarica il report PowerPoint / PDF» del report settimanale LAORE (task #217): per provincia e comune, gli stessi dati
// della pagina; PDF dalla stessa coda e cache (chiave «rsl-»).
app.MapGet("/report-settimanale-laore/{formato:regex(^(powerpoint|pdf)$)}", async (string formato, string? provincia, string? comune,
    string? settimana, VignetiApiClient api, ProgettoMappe.Web.Report.ConvertitorePdf pdf, ILogger<Program> logger, CancellationToken ct) =>
{
    try
    {
        if (ProgettoMappe.Web.ReportSettimanale.SettimanaReport.DaCodice(settimana) is not { } sett)
            return Results.BadRequest("Settimana non valida.");
        if (await api.GetLuoghiLaoreAsync(ct) is not { } luoghi
            || await api.GetRilieviLaoreAsync(provincia, comune, new DateOnly(sett.Anno - 5, 1, 1), sett.A, ct) is not { } rilievi)
            return Results.NotFound("I dati LAORE non sono ancora nello snapshot.");
        var territorio = ProgettoMappe.Web.ReportSettimanaleLaore.CalcoloLaore.Territorio(provincia, comune);
        var adesso = DateTimeOffset.UtcNow;
        var dati = new ProgettoMappe.Web.ReportSettimanaleLaore.DatiLaore(territorio, sett, rilievi,
            ProgettoMappe.Web.ReportSettimanaleLaore.CalcoloLaore.Filtra(luoghi.Vigneti, provincia, comune));
        if (formato == "powerpoint")
            return Results.File(ProgettoMappe.Web.ReportSettimanaleLaore.PowerPointLaore.Crea(dati, adesso),
                ProgettoMappe.Web.Report.PresentazionePptx.TipoContenuto,
                ProgettoMappe.Web.ReportSettimanaleLaore.PowerPointLaore.NomeFile(territorio, adesso));
        var versioneDati = (rilievi.Snapshot ?? adesso).ToString("yyyyMMddHHmm", System.Globalization.CultureInfo.InvariantCulture);
        var (stato, file) = pdf.Richiedi($"rsl-{Uri.EscapeDataString(provincia ?? "")}-{Uri.EscapeDataString(comune ?? "")}-{sett.Codice}-{versioneDati}",
            () => ProgettoMappe.Web.ReportSettimanaleLaore.PowerPointLaore.Crea(dati, adesso));
        return RispostaPdf(stato, file, ProgettoMappe.Web.ReportSettimanaleLaore.PowerPointLaore.NomeFile(territorio, adesso, ".pdf"),
            ProgettoMappe.Web.ReportSettimanaleLaore.TestiLaore.Testo("pdf.in-preparazione"));
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
    {
        logger.LogWarning("PowerPoint del report settimanale LAORE non riuscito ({Tipo}: {Messaggio})", ex.GetType().Name, ex.Message);
        return Results.Problem("Non riesco a preparare il file adesso, riprova tra poco.", statusCode: StatusCodes.Status502BadGateway);
    }
});

// «Scarica il report PowerPoint» del report analisi del suolo (task #317): le stesse selezioni della pagina, nome del file
// come l'automazione Qlik.
app.MapGet("/report-analisi-suolo/powerpoint", async (int azienda, int? anno, string? vigna, string? vitigno, string? sub,
    DateOnly? data, int? prof, string? vigneto, string? punto, VignetiApiClient api, ReportisticaApiClient reportistica,
    ILogger<Program> logger, CancellationToken ct) =>
{
    try
    {
        if (await api.GetAnalisiSuoloAsync(azienda, ct) is not { } dati)
            return Results.NotFound("Questa azienda non ha analisi del suolo.");
        var selezione = new ProgettoMappe.Web.ReportAnalisiSuolo.SelezioneSuolo(anno, vigna, vitigno, sub, data, prof, vigneto, punto);
        var righe = ProgettoMappe.Web.ReportAnalisiSuolo.CalcoloAnalisiSuolo.Filtra(
            ProgettoMappe.Web.ReportAnalisiSuolo.CalcoloAnalisiSuolo.Righe(dati), selezione);
        // Reportistica (task #418): fogli nascosti e commenti dell'anno scelto (o di «tutti gli anni»), come la pagina.
        var scelte = await ProgettoMappe.Web.ReportAnalisiSuolo.CatalogoAnalisiSuolo.ScelteAsync(reportistica, azienda, anno, logger, ct);
        return Results.File(ProgettoMappe.Web.ReportAnalisiSuolo.PowerPointAnalisiSuolo.Crea(dati.RagioneSociale, righe, selezione, DateTimeOffset.UtcNow, scelte),
            ProgettoMappe.Web.Report.PresentazionePptx.TipoContenuto,
            ProgettoMappe.Web.ReportAnalisiSuolo.PowerPointAnalisiSuolo.NomeFile(dati.RagioneSociale));
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
    {
        logger.LogWarning("PowerPoint dell'analisi del suolo dell'azienda {AziendaId} non riuscito ({Tipo}: {Messaggio})",
            azienda, ex.GetType().Name, ex.Message);
        return Results.Problem("Non riesco a preparare il file adesso, riprova tra poco.", statusCode: StatusCodes.Status502BadGateway);
    }
});

// Il PDF del report 2.0 (pagina dal vivo o pubblicata) dalla coda dei PDF; la chiave cambia con l'impronta della pagina.
static IResult PdfReport2(ProgettoMappe.Web.Report.ConvertitorePdf pdf, string chiave, string html, string nomeFile)
{
    if (!pdf.AccesoHtml)
        return Results.Problem("Il PDF dal server non è acceso qui: apri il report con ?stampa e stampa dal browser.",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    var impronta = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(html)))[..16];
    var (stato, file) = pdf.RichiediHtml($"{chiave}-{impronta}",
        () => new ProgettoMappe.Web.Report.PaginaHtml(html, ProgettoMappe.Web.ReportFineStagione2.ModelloKit.FileAccanto()));
    return stato == ProgettoMappe.Web.Report.StatoPdf.Spento
        ? Results.Problem("Il PDF non si può preparare adesso: apri il report con ?stampa e stampa dal browser.",
            statusCode: StatusCodes.Status503ServiceUnavailable)
        : RispostaPdf(stato, file, Path.ChangeExtension(nomeFile, ".pdf"), "Il PDF è in preparazione: questa pagina si ricarica da sola fra 30 secondi.");
}

// Chi è in consulenza (task #499) vede e scarica solo i report pubblicati.
static async Task<bool> SoloPubblicatiAsync(HttpContext contesto, ProgettoMappe.Web.Portale.PortaleApiClient portale, CancellationToken ct) =>
    ProgettoMappe.Web.Portale.UtentePortale.IdUtente(contesto.User) is { } idUtente
    && ProgettoMappe.Contracts.TipiEsperienza.SoloConsultazione((await portale.GetEsperienzaAsync(idUtente, ct)).Dati?.Esperienza);

// La risposta di un PDF dalla coda dei report: il file, la pagina «in preparazione» che si ricarica, o 503.
static IResult RispostaPdf(ProgettoMappe.Web.Report.StatoPdf stato, byte[]? file, string nome, string attesa) => stato switch
{
    ProgettoMappe.Web.Report.StatoPdf.Pronto => Results.File(file!, ProgettoMappe.Web.Report.ConvertitorePdf.TipoContenuto, nome),
    ProgettoMappe.Web.Report.StatoPdf.InPreparazione => Results.Content(
        "<!doctype html><meta charset=\"utf-8\"><meta http-equiv=\"refresh\" content=\"30\"><title>PDF in preparazione</title>" +
        "<p style=\"font-family:sans-serif\">" + System.Net.WebUtility.HtmlEncode(attesa) + "</p>",
        "text/html; charset=utf-8", statusCode: StatusCodes.Status202Accepted),
    _ => Results.Problem("Il PDF non si può preparare adesso: scarica il PowerPoint.", statusCode: StatusCodes.Status503ServiceUnavailable),
};

// Salute per il contenitore (HEALTHCHECK, Coolify): risponde se il programma è acceso, senza login.
app.MapGet("/salute", () => Results.Text("ok")).AllowAnonymous();

// API in sola lettura per il boss (task #479, docs/api-boss.md): solo con il token di un client di servizio.
ProgettoMappe.Web.ApiBoss.RotteBoss.Mappa(app);
// La catena dei dati (task #462): Web → Api con la chiave → 4Grapes. 503 con il passo che non va.
app.MapGet("/salute/dati", async (AziendeApiClient api, CancellationToken ct) =>
{
    var esito = await ProgettoMappe.Web.Services.SaluteDati.ProvaAsync(api, ct);
    return Results.Text(esito.Testo, statusCode: esito.Ok ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
}).AllowAnonymous();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
