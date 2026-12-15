using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using ProgettoMappe.Web.Portale;

namespace ProgettoMappe.Web.Esperienze;

/// <summary>
/// I servizi del circuito Blazor che sta lavorando adesso (schema «Access server-side Blazor services from a different DI
/// scope» della documentazione di ASP.NET Core): i gestori di <c>HttpClient</c> vivono in un altro scope e non vedono
/// l'utente del circuito. Null fuori da un circuito (richieste normali, prerender, rotte dei file).
/// </summary>
public sealed class ServiziDelCircuito
{
    private static readonly AsyncLocal<IServiceProvider?> Corrente = new();

    public IServiceProvider? Servizi
    {
        get => Corrente.Value;
        set => Corrente.Value = value;
    }
}

/// <summary>Mette i servizi del circuito in <see cref="ServiziDelCircuito"/> per ogni attività che arriva dal browser.</summary>
public sealed class ServiziDelCircuitoHandler(ServiziDelCircuito accesso, IServiceProvider servizi) : CircuitHandler
{
    public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(Func<CircuitInboundActivityContext, Task> avanti) =>
        async contesto =>
        {
            accesso.Servizi = servizi;
            await avanti(contesto);
        };
}

/// <summary>
/// Ogni chiamata del Web all'Api porta l'utente entrato in <c>X-Mappe-Utente</c> (task #499): così l'Api dà ai clienti solo
/// le loro aziende (<c>ControlloAziende</c>) e ferma le scritture di chi è in consultazione. L'utente viene dal circuito
/// Blazor o, fuori da un circuito, dalla richiesta HTTP (cookie o token del boss); mai dal browser. Se la chiamata ha già
/// l'intestazione (Portale) resta quella; senza utente (accesso spento) la chiamata parte com'era.
/// </summary>
public sealed class UtenteVersoApi(ServiziDelCircuito circuito, IHttpContextAccessor http) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage richiesta, CancellationToken ct)
    {
        if (!richiesta.Headers.Contains(RichiestaConUtente.Intestazione) && await IdUtenteAsync() is { } id)
        {
            richiesta.Headers.Add(RichiestaConUtente.Intestazione, id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return await base.SendAsync(richiesta, ct);
    }

    private async Task<int?> IdUtenteAsync()
    {
        if (circuito.Servizi?.GetService<AuthenticationStateProvider>() is { } stato)
        {
            try
            {
                return UtentePortale.IdUtente((await stato.GetAuthenticationStateAsync()).User);
            }
            catch (InvalidOperationException)
            {
                // Stato dell'autenticazione non ancora impostato: si prova con la richiesta HTTP.
            }
        }

        return UtentePortale.IdUtente(http.HttpContext?.User);
    }
}
