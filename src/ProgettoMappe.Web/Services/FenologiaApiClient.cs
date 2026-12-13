using System.Net.Http.Json;
using ProgettoMappe.Contracts;

namespace ProgettoMappe.Web.Services;

/// <summary>La previsione delle fasi dall'Api (task #487): ultime previsioni dell'azienda, storia di un vigneto, stato.</summary>
public class FenologiaApiClient(HttpClient http)
{
    /// <summary>Previsioni dell'azienda nell'ultimo giorno calcolato; null se fuori perimetro.</summary>
    public async Task<PrevisioniAziendaDto?> GetAziendaAsync(int aziendaId, CancellationToken ct = default)
    {
        using var risposta = await http.GetAsync($"api/aziende/{aziendaId}/fenologia/previsioni", ct);
        if (risposta.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;
        risposta.EnsureSuccessStatusCode();
        return await risposta.Content.ReadFromJsonAsync<PrevisioniAziendaDto>(ct);
    }

    /// <summary>La previsione di un vigneto giorno per giorno nell'anno; null se fuori perimetro.</summary>
    public async Task<StoriaPrevisioniVignetoDto?> GetStoriaAsync(int aziendaId, int vignetoId, CancellationToken ct = default)
    {
        using var risposta = await http.GetAsync($"api/aziende/{aziendaId}/vigneti/{vignetoId}/fenologia/previsioni", ct);
        if (risposta.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;
        risposta.EnsureSuccessStatusCode();
        return await risposta.Content.ReadFromJsonAsync<StoriaPrevisioniVignetoDto>(ct);
    }

    public async Task<StatoPrevisioniFenologiaDto?> GetStatoAsync(CancellationToken ct = default) =>
        await http.GetFromJsonAsync<StatoPrevisioniFenologiaDto>("api/fenologia/previsioni/stato", ct);
}
