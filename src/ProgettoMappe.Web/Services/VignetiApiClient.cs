using System.Net.Http.Json;
using ProgettoMappe.Contracts;

namespace ProgettoMappe.Web.Services;

public class VignetiApiClient
{
    private readonly HttpClient _http;

    public VignetiApiClient(HttpClient http)
    {
        _http = http;
    }

    /// <summary>Elenco dei vigneti dell'azienda e FeatureCollection GeoJSON per MapLibre, in una chiamata sola.</summary>
    public async Task<VignetiAziendaDto> GetVignetiPerAziendaAsync(int aziendaId, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<VignetiAziendaDto>($"api/aziende/{aziendaId}/vigneti", ct)
        ?? throw new InvalidOperationException($"Risposta vuota per i vigneti dell'azienda {aziendaId}");

    /// <summary>Indici BIGOT (tutti gli anni) dei vigneti dell'azienda.</summary>
    public async Task<IndiciBigotAziendaDto> GetIndiciBigotAsync(int aziendaId, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<IndiciBigotAziendaDto>($"api/aziende/{aziendaId}/indici-bigot", ct)
        ?? new IndiciBigotAziendaDto(false, []);

    /// <summary>Report «Indice Bigot» dell'azienda dallo snapshot notturno (task #189); null se fuori perimetro.</summary>
    public async Task<IndiceBigotReportDto?> GetIndiceBigotReportAsync(int aziendaId, CancellationToken ct = default)
    {
        using var risposta = await _http.GetAsync($"api/aziende/{aziendaId}/indice-bigot", ct);
        if (risposta.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
        risposta.EnsureSuccessStatusCode();
        return await risposta.Content.ReadFromJsonAsync<IndiceBigotReportDto>(ct);
    }

    /// <summary>
    /// L'indice dell'azienda con le correzioni a mano del consulente applicate (task #501: lo usa il report fine stagione 2.0). Se le
    /// correzioni non si leggono resta l'indice del database. Senza i vigneti estirpati dall'anno dell'estirpo in poi (task #509);
    /// con <paramref name="annata"/> fuori anche dall'anagrafica quelli già estirpati quell'anno.
    /// </summary>
    public async Task<IndiceBigotReportDto?> GetIndiceBigotCorrettoAsync(int aziendaId, int? annata, CancellationToken ct = default)
    {
        if (await GetIndiceBigotReportAsync(aziendaId, ct) is not { } indice)
            return null;
        using var risposta = await _http.GetAsync($"api/aziende/{aziendaId}/indice-bigot/correzioni", ct);
        if (!risposta.IsSuccessStatusCode)
            return ProgettoMappe.Web.IndiceBigot.ControlloIndice.SenzaEstirpati(indice, annata);
        var correzioni = await risposta.Content.ReadFromJsonAsync<List<CorrezioneIndiceDto>>(ct) ?? [];
        // Prima le correzioni, poi via gli estirpati: anche le righe nate da una correzione su un vigneto estirpato.
        return ProgettoMappe.Web.IndiceBigot.ControlloIndice.SenzaEstirpati(
            ProgettoMappe.Web.IndiceBigot.ControlloIndice.ConCorrezioni(indice, correzioni), annata);
    }

    /// <summary>I valori corretti dell'indice dell'azienda (archivio, senza motivi), per segnare i dati ricostruiti nel report; vuoto se non leggibili.</summary>
    public async Task<IReadOnlyList<CorrezioneIndiceDto>> GetCorrezioniIndiceValoriAsync(int aziendaId, CancellationToken ct = default)
    {
        using var risposta = await _http.GetAsync($"api/aziende/{aziendaId}/indice-bigot/correzioni", ct);
        return risposta.IsSuccessStatusCode ? await risposta.Content.ReadFromJsonAsync<List<CorrezioneIndiceDto>>(ct) ?? [] : [];
    }

    /// <summary>I vigneti esclusi dal report dell'annata dal consulente (archivio, task #513 v15); vuoto se non leggibili.</summary>
    public async Task<IReadOnlyList<int>> GetVignetiEsclusiAsync(int aziendaId, int annata, CancellationToken ct = default)
    {
        using var risposta = await _http.GetAsync($"api/aziende/{aziendaId}/report/vigneti-esclusi?anno={annata}", ct);
        return risposta.IsSuccessStatusCode ? await risposta.Content.ReadFromJsonAsync<List<int>>(ct) ?? [] : [];
    }

    /// <summary>Meteo giornaliero per vigneto del report fine stagione (task #201); null se fuori perimetro.</summary>
    public async Task<MeteoReportFineStagioneDto?> GetMeteoReportFineStagioneAsync(int aziendaId, CancellationToken ct = default)
    {
        using var risposta = await _http.GetAsync($"api/aziende/{aziendaId}/report-fine-stagione/meteo", ct);
        if (risposta.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
        risposta.EnsureSuccessStatusCode();
        return await risposta.Content.ReadFromJsonAsync<MeteoReportFineStagioneDto>(ct);
    }

    /// <summary>Suolo e scottature del report fine stagione; null se lo snapshot non c'è (204).</summary>
    public async Task<CampoReportFineStagioneDto?> GetCampoReportFineStagioneAsync(int aziendaId, CancellationToken ct = default)
    {
        using var risposta = await _http.GetAsync($"api/aziende/{aziendaId}/report-fine-stagione/campo", ct);
        risposta.EnsureSuccessStatusCode();
        return risposta.StatusCode == System.Net.HttpStatusCode.NoContent
            ? null
            : await risposta.Content.ReadFromJsonAsync<CampoReportFineStagioneDto>(ct);
    }

    /// <summary>Trattamenti, prodotti e rame dell'azienda per il report 2.0 (task #444); null senza snapshot.</summary>
    public async Task<DifesaReportFineStagioneDto?> GetDifesaReportFineStagioneAsync(int aziendaId, CancellationToken ct = default)
    {
        using var risposta = await _http.GetAsync($"api/aziende/{aziendaId}/report-fine-stagione/difesa", ct);
        risposta.EnsureSuccessStatusCode();
        return risposta.StatusCode == System.Net.HttpStatusCode.NoContent
            ? null
            : await risposta.Content.ReadFromJsonAsync<DifesaReportFineStagioneDto>(ct);
    }

    /// <summary>Rilievi dell'azienda fra due date per il report settimanale (task #213); null se fuori perimetro.</summary>
    public async Task<RilieviSettimanaDto?> GetRilieviSettimanaAsync(int aziendaId, DateOnly da, DateOnly a, CancellationToken ct = default)
    {
        using var risposta = await _http.GetAsync(
            $"api/aziende/{aziendaId}/report-settimanale/rilievi?da={da:yyyy-MM-dd}&a={a:yyyy-MM-dd}", ct);
        if (risposta.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
        risposta.EnsureSuccessStatusCode();
        return await risposta.Content.ReadFromJsonAsync<RilieviSettimanaDto>(ct);
    }

    /// <summary>Reportistica R3 (task #417): un rilievo dello snapshot con valori per pianta e foto; null se non c'è (più).</summary>
    public async Task<DettaglioRilievoDto?> GetDettaglioRilievoAsync(int aziendaId, string idRilievo, CancellationToken ct = default)
    {
        using var risposta = await _http.GetAsync(
            $"api/aziende/{aziendaId}/report-settimanale/rilievo?id={Uri.EscapeDataString(idRilievo)}", ct);
        if (risposta.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
        risposta.EnsureSuccessStatusCode();
        return await risposta.Content.ReadFromJsonAsync<DettaglioRilievoDto>(ct);
    }

    /// <summary>Report analisi del suolo (task #317): le aziende con analisi di laboratorio (tutte, non solo il perimetro).</summary>
    public async Task<IReadOnlyList<AziendaAnalisiSuoloDto>> GetAziendeAnalisiSuoloAsync(CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<IReadOnlyList<AziendaAnalisiSuoloDto>>("api/report-analisi-suolo/aziende", ct) ?? [];

    /// <summary>Le analisi del suolo di un'azienda con le terne di tessitura; null se non ne ha.</summary>
    public async Task<AnalisiSuoloAziendaDto?> GetAnalisiSuoloAsync(int aziendaId, CancellationToken ct = default)
    {
        using var risposta = await _http.GetAsync($"api/report-analisi-suolo/aziende/{aziendaId}", ct);
        if (risposta.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
        risposta.EnsureSuccessStatusCode();
        return await risposta.Content.ReadFromJsonAsync<AnalisiSuoloAziendaDto>(ct);
    }

    /// <summary>Report settimanale LAORE (task #217): vigneti del perimetro con provincia e comune; null senza snapshot.</summary>
    public async Task<LuoghiLaoreDto?> GetLuoghiLaoreAsync(CancellationToken ct = default)
    {
        using var risposta = await _http.GetAsync("api/report-settimanale-laore/luoghi", ct);
        risposta.EnsureSuccessStatusCode();
        return risposta.StatusCode == System.Net.HttpStatusCode.NoContent
            ? null
            : await risposta.Content.ReadFromJsonAsync<LuoghiLaoreDto>(ct);
    }

    /// <summary>Rilievi LAORE fra due date, ristretti a provincia e comune se dati; null senza snapshot.</summary>
    public async Task<RilieviSettimanaDto?> GetRilieviLaoreAsync(string? provincia, string? comune, DateOnly da, DateOnly a,
        CancellationToken ct = default)
    {
        var filtro = (provincia is { Length: > 0 } ? $"&provincia={Uri.EscapeDataString(provincia)}" : "")
            + (comune is { Length: > 0 } ? $"&comune={Uri.EscapeDataString(comune)}" : "");
        using var risposta = await _http.GetAsync($"api/report-settimanale-laore/rilievi?da={da:yyyy-MM-dd}&a={a:yyyy-MM-dd}{filtro}", ct);
        risposta.EnsureSuccessStatusCode();
        return risposta.StatusCode == System.Net.HttpStatusCode.NoContent
            ? null
            : await risposta.Content.ReadFromJsonAsync<RilieviSettimanaDto>(ct);
    }

    /// <summary>Controlli del dba sui dati del report fine stagione, solo le righe dell'azienda.</summary>
    public async Task<IReadOnlyList<ControlloReportDto>> GetControlliReportFineStagioneAsync(int aziendaId, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<List<ControlloReportDto>>($"api/aziende/{aziendaId}/report-fine-stagione/controlli", ct) ?? [];

    /// <summary>Rischi, vigoria (tutti gli anni) e potenziale idrico dei vigneti dell'azienda.</summary>
    public async Task<StatisticheAziendaDto> GetStatisticheAsync(int aziendaId, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<StatisticheAziendaDto>($"api/aziende/{aziendaId}/statistiche", ct)
        ?? StatisticheAziendaDto.NonPronte;

    /// <summary>Ultimo rilievo di ogni vigneto dell'azienda (anche quelli mai rilevati).</summary>
    public async Task<UltimiRilieviAziendaDto> GetUltimiRilieviAsync(int aziendaId, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<UltimiRilieviAziendaDto>($"api/aziende/{aziendaId}/rilievi", ct)
        ?? UltimiRilieviAziendaDto.NonPronti;

    /// <summary>Ultimo trattamento e linea di difesa di ogni vigneto dell'azienda (anche quelli senza).</summary>
    public async Task<DifesaAziendaDto> GetDifesaAsync(int aziendaId, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<DifesaAziendaDto>($"api/aziende/{aziendaId}/difesa", ct)
        ?? DifesaAziendaDto.NonPronta;

    /// <summary>NDVI dei vigneti dell'azienda: ultimo passaggio pulito e serie dell'anno e del precedente.</summary>
    public async Task<NdviAziendaDto> GetNdviAsync(int aziendaId, int anno, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<NdviAziendaDto>($"api/aziende/{aziendaId}/ndvi?anno={anno}", ct)
        ?? NdviAziendaDto.NonPronto;

    /// <summary>Passaggi di Sentinel-2 elaborati per l'azienda, dal più recente.</summary>
    public async Task<PassaggiNdviDto> GetPassaggiNdviAsync(int aziendaId, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<PassaggiNdviDto>($"api/aziende/{aziendaId}/ndvi/passaggi", ct)
        ?? PassaggiNdviDto.Nessuno;

    /// <summary>Stazioni meteo, dispositivi e trappole dell'azienda, con posizione e colore.</summary>
    public async Task<DispositiviAziendaDto> GetDispositiviAsync(int aziendaId, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<DispositiviAziendaDto>($"api/aziende/{aziendaId}/dispositivi", ct)
        ?? DispositiviAziendaDto.NonPronti;

    /// <summary>Sottovigneti dei vigneti dell'azienda: elenco per la scheda e GeoJSON per la mappa.</summary>
    public async Task<SottovignetiAziendaDto> GetSottovignetiAsync(int aziendaId, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<SottovignetiAziendaDto>($"api/aziende/{aziendaId}/sottovigneti", ct)
        ?? SottovignetiAziendaDto.NonPronti;

    /// <summary>Meteo dell'azienda: pioggia dei 7 giorni, temperature di ieri, probabilità di infezione di oggi.</summary>
    public async Task<MeteoAziendaDto?> GetMeteoAsync(int aziendaId, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<MeteoAziendaDto>($"api/aziende/{aziendaId}/meteo", ct);

    /// <summary>Fenologia (ultima fase BBCH per anno, tutti gli anni) dei vigneti dell'azienda.</summary>
    public async Task<FenologiaAziendaDto> GetFenologiaAsync(int aziendaId, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<FenologiaAziendaDto>($"api/aziende/{aziendaId}/fenologia", ct)
        ?? FenologiaAziendaDto.NonPronta;

    /// <summary>Filari validi dei vigneti dell'azienda (task #95): riassunti per la scheda e GeoJSON per la mappa.</summary>
    public async Task<FilariAziendaDto> GetFilariAsync(int aziendaId, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<FilariAziendaDto>($"api/aziende/{aziendaId}/filari", ct)
        ?? FilariAziendaDto.NonDisponibili;

    /// <summary>Tutte le versioni dei filari del vigneto, dalla più recente.</summary>
    public async Task<StoricoFilariDto> GetStoricoFilariAsync(int aziendaId, int vignetoId, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<StoricoFilariDto>($"api/aziende/{aziendaId}/vigneti/{vignetoId}/filari", ct)
        ?? new StoricoFilariDto([]);

    /// <summary>Una versione dei filari con le linee; null se non c'è.</summary>
    public async Task<VersioneFilariDto?> GetVersioneFilariAsync(int aziendaId, int vignetoId, int versione, CancellationToken ct = default)
    {
        using var risposta = await _http.GetAsync($"api/aziende/{aziendaId}/vigneti/{vignetoId}/filari/{versione}", ct);
        if (risposta.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
        risposta.EnsureSuccessStatusCode();
        return await risposta.Content.ReadFromJsonAsync<VersioneFilariDto>(ct);
    }

    /// <summary>Filari generati dal primo filare (non salvati); se l'Api non può (400) il motivo è in <see cref="EsitoFilari{T}.Errore"/>.</summary>
    public async Task<EsitoFilari<FilariGeneratiDto>> GeneraFilariAsync(int aziendaId, int vignetoId, GeneraFilariDto richiesta, CancellationToken ct = default)
    {
        using var risposta = await _http.PostAsJsonAsync($"api/aziende/{aziendaId}/vigneti/{vignetoId}/filari/genera", richiesta, ct);
        return await EsitoAsync<FilariGeneratiDto>(risposta, ct);
    }

    /// <summary>Salva una nuova versione dei filari; l'autore lo mette il chiamante (utente entrato).</summary>
    public async Task<EsitoFilari<FilariVignetoDto>> SalvaFilariAsync(int aziendaId, int vignetoId, SalvaFilariDto richiesta,
        int? idUtente = null, CancellationToken ct = default)
    {
        using var messaggio = Esperienze.RichiestaConUtente.Crea(HttpMethod.Put, $"api/aziende/{aziendaId}/vigneti/{vignetoId}/filari", richiesta, idUtente);
        using var risposta = await _http.SendAsync(messaggio, ct);
        return await EsitoAsync<FilariVignetoDto>(risposta, ct);
    }

    /// <summary>Primo filare e interfila dai dati 4Grapes del vigneto (task #146); 400 → il motivo.</summary>
    public async Task<EsitoFilari<FilariDa4GrapesDto>> FilariDa4GrapesAsync(int aziendaId, int vignetoId, CancellationToken ct = default)
    {
        using var risposta = await _http.GetAsync($"api/aziende/{aziendaId}/vigneti/{vignetoId}/filari/da-4grapes", ct);
        return await EsitoAsync<FilariDa4GrapesDto>(risposta, ct);
    }

    /// <summary>Cosa cambierebbe in 4Grapes con l'ultima versione salvata (task #146); 409 → il motivo.</summary>
    public async Task<EsitoFilari<CaricoFilari4GrapesDto>> GetCaricoFilariAsync(int aziendaId, int vignetoId, CancellationToken ct = default)
    {
        using var risposta = await _http.GetAsync($"api/aziende/{aziendaId}/vigneti/{vignetoId}/filari/carico-4grapes", ct);
        return await EsitoAsync<CaricoFilari4GrapesDto>(risposta, ct);
    }

    /// <summary>Manda la proposta di carico all'esecutore (passa dal ✅ del proprietario); l'autore lo mette il chiamante.</summary>
    public async Task<EsitoFilari<CaricoFilari4GrapesDto>> CaricaFilariAsync(int aziendaId, int vignetoId, CaricaFilari4GrapesDto richiesta,
        int? idUtente = null, CancellationToken ct = default)
    {
        using var messaggio = Esperienze.RichiestaConUtente.Crea(HttpMethod.Post,
            $"api/aziende/{aziendaId}/vigneti/{vignetoId}/filari/carico-4grapes", richiesta, idUtente);
        using var risposta = await _http.SendAsync(messaggio, ct);
        return await EsitoAsync<CaricoFilari4GrapesDto>(risposta, ct);
    }

    /// <summary>200 → il valore; 400/403/409/503 → il testo dell'Api come errore; altro → eccezione.</summary>
    private static async Task<EsitoFilari<T>> EsitoAsync<T>(HttpResponseMessage risposta, CancellationToken ct) where T : class
    {
        if (risposta.IsSuccessStatusCode)
        {
            return new EsitoFilari<T>(await risposta.Content.ReadFromJsonAsync<T>(ct), null);
        }

        if (risposta.StatusCode is System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.Forbidden
            or System.Net.HttpStatusCode.Conflict or System.Net.HttpStatusCode.ServiceUnavailable)
        {
            var testo = (await risposta.Content.ReadAsStringAsync(ct)).Trim().Trim('"');
            // Gli errori di validazione di ASP.NET arrivano come JSON: al posto loro un messaggio semplice.
            return new EsitoFilari<T>(null, testo.Length is > 0 and < 300 && !testo.StartsWith('{') ? testo : "Richiesta non valida.");
        }

        risposta.EnsureSuccessStatusCode();
        return new EsitoFilari<T>(null, "Risposta inattesa.");
    }

    /// <summary>File dei vigneti dall'Api; con un confronto la richiesta è un POST con le variazioni.</summary>
    public async Task<FileEsportato?> EsportaAsync(string indirizzoApi, ConfrontoEsportatoDto? confronto = null, CancellationToken ct = default)
    {
        using var risposta = confronto is null
            ? await _http.GetAsync(indirizzoApi, ct)
            : await _http.PostAsJsonAsync(indirizzoApi, confronto, ct);
        if (risposta.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
        risposta.EnsureSuccessStatusCode();

        var intestazione = risposta.Content.Headers.ContentDisposition;
        var nome = intestazione?.FileNameStar ?? intestazione?.FileName?.Trim('"') ?? "vigneti";
        return new FileEsportato(
            await risposta.Content.ReadAsByteArrayAsync(ct),
            risposta.Content.Headers.ContentType?.MediaType ?? "application/octet-stream",
            nome);
    }
}
