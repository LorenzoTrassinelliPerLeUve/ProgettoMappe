using System.Diagnostics;
using Microsoft.Extensions.Options;
using ProgettoMappe.Infrastructure.Fenologia;
using ProgettoMappe.Infrastructure.Repositories.Ndvi;

namespace ProgettoMappe.Api.Servizi;

/// <summary>
/// La previsione delle fasi di tutto il perimetro (task #487): carica il pacchetto del modello (<c>Fenologia:Modello</c>,
/// riletto se il file cambia; scartato se gli alberi non rifanno gli esempi di LightGBM), legge 4Grapes una volta per
/// tutte le aziende, calcola con <see cref="CalcoloFenologia"/> e salva in <see cref="ArchivioPrevisioniFenologia"/>.
/// </summary>
public sealed class PrevisioneFenologia(IFonteFenologia fonte, ArchivioPrevisioniFenologia archivio, PerimetroAziende perimetro,
    IOptions<FenologiaOptions> opzioni, ILogger<PrevisioneFenologia> logger)
{
    /// <summary>Oltre questo scarto fra gli alberi letti in C# e LightGBM il pacchetto non si usa.</summary>
    public const double ScartoMassimo = 1e-6;

    private readonly SemaphoreSlim _giro = new(1, 1);
    private (string Percorso, DateTime Modificato, PacchettoFenologia Pacchetto)? _pacchetto;

    public sealed record StatoGiro(bool InCorso, DateTime? InizioUtc, DateTime? FineUtc, string? Errore);

    public StatoGiro Stato { get; private set; } = new(false, null, null, null);

    public bool GiroInCorso => _giro.CurrentCount == 0;

    /// <summary>Il pacchetto, o perché non c'è (file assente, non leggibile, esempi che non tornano).</summary>
    public (PacchettoFenologia? Pacchetto, string? Problema) Pacchetto()
    {
        // Più percorsi separati da «;»: vale il primo che esiste (produzione, poi la copia per l'anteprima).
        var candidati = opzioni.Value.Modello.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(LettoreNdvi.Espandi).ToList();
        if (candidati.Count == 0) return (null, "Il modello non è configurato (Fenologia:Modello).");
        var percorso = candidati.FirstOrDefault(File.Exists);
        if (percorso is null) return (null, "Il pacchetto del modello non c'è ancora.");
        var modificato = File.GetLastWriteTimeUtc(percorso);
        if (_pacchetto is { } p && p.Percorso == percorso && p.Modificato == modificato) return (p.Pacchetto, null);
        try
        {
            var nuovo = PacchettoFenologia.Carica(percorso);
            var scarto = nuovo.ScartoEsempi();
            if (scarto > ScartoMassimo)
                return (null, $"Il pacchetto del modello non si legge giusto (scarto {scarto:G3} sugli esempi di LightGBM).");
            _pacchetto = (percorso, modificato, nuovo);
            logger.LogInformation("Fenologia: pacchetto del {Creato} caricato (anni {Da}–{A}, {Punti} punti meteo)",
                nuovo.CreatoIl, nuovo.PrimoAnno, nuovo.UltimoAnno, nuovo.Punti.Count);
            return (nuovo, null);
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or KeyNotFoundException
                                       or InvalidOperationException or FormatException or UnauthorizedAccessException)
        {
            return (null, $"Il pacchetto del modello non si legge: {ex.Message}");
        }
    }

    /// <summary>Calcola e salva le previsioni di oggi. False se un giro era già in corso.</summary>
    public async Task<bool> EseguiAsync(CancellationToken ct)
    {
        if (!await _giro.WaitAsync(0, ct))
            return false;
        var oggi = RicalcoloBilancioIdrico.OggiInItalia();
        Stato = new StatoGiro(true, DateTime.UtcNow, null, null);
        string? errore = null;
        try
        {
            var (pacchetto, problema) = Pacchetto();
            if (pacchetto is null)
            {
                errore = problema;
                return true;
            }
            var orologio = Stopwatch.StartNew();
            var aziende = await perimetro.GetAziendeAsync(ct) ?? (await perimetro.GetGruppiAsync(ct)).SelectMany(g => g.AziendeIds).ToHashSet();
            var dati = await fonte.LeggiAsync(aziende, oggi, ct);
            var righe = CalcoloFenologia.Calcola(pacchetto, dati, oggi);
            await archivio.SalvaAsync(oggi, pacchetto.CreatoIl, righe, ct);
            logger.LogInformation("Fenologia: previsioni del {Giorno} per {Vigneti} vigneti di {Aziende} aziende in {Secondi:0.0} s",
                oggi, righe.Count, aziende.Count, orologio.Elapsed.TotalSeconds);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            errore = $"{ex.GetType().Name}: {ex.Message}";
            logger.LogWarning("Fenologia: previsione non riuscita ({Errore}); restano quelle di prima", errore);
            return true;
        }
        finally
        {
            if (errore is not null)
            {
                try { await archivio.SalvaErroreAsync(oggi, _pacchetto?.Pacchetto.CreatoIl, errore, CancellationToken.None); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning("Fenologia: non riesco ad annotare l'errore ({Messaggio})", ex.Message);
                }
            }
            Stato = Stato with { InCorso = false, FineUtc = DateTime.UtcNow, Errore = errore };
            _giro.Release();
        }
    }

    /// <summary>Giro in background; false se ce n'è già uno.</summary>
    public bool Avvia(CancellationToken stop)
    {
        if (GiroInCorso)
            return false;
        _ = Task.Run(() => EseguiAsync(stop), CancellationToken.None);
        return true;
    }
}

/// <summary>
/// Il giro notturno: all'avvio se oggi non c'è un calcolo riuscito (anche dopo un giro fallito, per esempio senza pacchetto),
/// poi ogni notte a <c>Fenologia:OraNotturna</c>.
/// </summary>
public sealed class AggiornamentoPrevisioneFenologia(PrevisioneFenologia previsione, ArchivioPrevisioniFenologia archivio,
    IOptions<FenologiaOptions> opzioni) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!opzioni.Value.CalcoloNotturno)
            return;
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(3), stoppingToken);
            var (_, riuscito) = await archivio.StatoAsync(stoppingToken);
            if (riuscito is null || riuscito.Giorno < RicalcoloBilancioIdrico.OggiInItalia())
                await previsione.EseguiAsync(stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                var attesa = AggiornamentoSnapshotIndice.ProssimoGiro(DateTimeOffset.UtcNow, opzioni.Value.OraNotturna) - DateTimeOffset.UtcNow;
                await Task.Delay(attesa > TimeSpan.Zero ? attesa : TimeSpan.FromMinutes(1), stoppingToken);
                await previsione.EseguiAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
