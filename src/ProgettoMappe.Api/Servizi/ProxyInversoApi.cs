using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace ProgettoMappe.Api.Servizi;

/// <summary>
/// Le pagine e gli endpoint dell'accesso Perleuve arrivano all'Api dal proxy del Web (<c>ProxyAccessoUnico</c>), che passa
/// schema, host e IP del browser in X-Forwarded-Proto/Host/For: da lì nascono l'issuer e i rimandi pubblici.
/// Si accettano solo dal loopback (sul server il Web è sulla stessa macchina) e dalle reti di <c>ProxyInverso:Reti</c>
/// (CIDR separati da <c>;</c>): nei contenitori (Coolify, task #428) il Web arriva da un altro indirizzo della rete interna.
/// Stessa chiave del Web (<c>ProgettoMappe.Web.Services.ProxyInverso</c>); una rete scritta male ferma l'avvio.
/// </summary>
public static class ProxyInversoApi
{
    public const string ChiaveReti = "ProxyInverso:Reti";

    public static void Configura(ForwardedHeadersOptions options, string? reti)
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Add(IPAddress.Loopback);
        options.KnownProxies.Add(IPAddress.IPv6Loopback);
        foreach (var rete in (reti ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!System.Net.IPNetwork.TryParse(rete, out var r))
                throw new InvalidOperationException($"{ChiaveReti}: «{rete}» non è una rete (esempio: 10.0.0.0/8).");
            options.KnownIPNetworks.Add(r);
        }
        // Un solo salto (il proxy del Web): si legge solo l'ultimo valore delle intestazioni.
        options.ForwardLimit = 1;
    }
}
