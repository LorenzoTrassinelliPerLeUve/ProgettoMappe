using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace ProgettoMappe.Api.AccessoUnico;

/// <summary>
/// I segreti delle app (decisione del 16/11: li genera Mappe, fuori dal repository). File JSON
/// <c>{ "4sprayers": "…", "suite": "…" }</c> in <c>AccessoUnico:FileSegreti</c> (permessi 600): all'avvio si aggiunge un
/// segreto casuale (32 byte, esadecimale) per ogni app di <c>AccessoUnico:App</c> che non ce l'ha. Il segreto vale per
/// <c>X-Mappe-App-Segreto</c> e come client_secret di OpenID Connect. Senza file scrivibile: solo <c>SegretoSha256</c>.
/// </summary>
public sealed class SegretiApp
{
    private readonly Dictionary<string, string> _segreti = new(StringComparer.OrdinalIgnoreCase);

    public SegretiApp(IOptions<AccessoUnicoOptions> opzioni, ILogger<SegretiApp> logger)
    {
        var percorso = PercorsoDati.Scegli(opzioni.Value.FileSegreti);
        File = percorso;
        if (percorso is null)
        {
            if (opzioni.Value.App.Count > 0)
                logger.LogWarning("AccessoUnico:FileSegreti non utilizzabile: le app entrano solo con SegretoSha256");
            return;
        }

        // Si leggono tutti i file dell'elenco che esistono, il primo vince. Task #479: in anteprima il primo è la copia di
        // produzione, leggibile ma non scrivibile; i segreti delle app nuove (es. «boss») vanno nel primo file scrivibile
        // dell'elenco, e da lì si rileggono agli avvii successivi.
        var elenco = Elenco(opzioni.Value.FileSegreti);
        foreach (var file in elenco)
        {
            try
            {
                if (System.IO.File.Exists(file))
                    foreach (var (k, v) in Leggi(file))
                        _segreti.TryAdd(k, v);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                if (file == percorso)
                    logger.LogWarning(ex, "Segreti delle app non leggibili in {Percorso}", file);
            }
        }

        var mancanti = opzioni.Value.App.Keys.Where(k => !_segreti.ContainsKey(k)).ToList();
        if (mancanti.Count == 0)
            return;
        var nuovi = mancanti.ToDictionary(a => a, _ => Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(),
            StringComparer.OrdinalIgnoreCase);
        foreach (var file in elenco.Where(f => f == percorso).Concat(elenco.Where(f => f != percorso)))
        {
            try
            {
                var contenuto = System.IO.File.Exists(file) ? Leggi(file) : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var (k, v) in nuovi)
                    contenuto.TryAdd(k, v);
                Scrivi(file, contenuto);
                foreach (var (k, v) in nuovi)
                    _segreti[k] = v;
                logger.LogInformation("Segreti creati per le app {App} in {Percorso}", string.Join(", ", mancanti), file);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
            }
        }
        logger.LogWarning("Segreti per le app {App} non creati: nessun file di AccessoUnico:FileSegreti è scrivibile", string.Join(", ", mancanti));
    }

    private static List<string> Elenco(string? percorsi) =>
        (percorsi ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private static Dictionary<string, string> Leggi(string file) =>
        new(JsonSerializer.Deserialize<Dictionary<string, string>>(System.IO.File.ReadAllText(file)) ?? [], StringComparer.OrdinalIgnoreCase);

    /// <summary>Il file usato (null = nessuno).</summary>
    public string? File { get; }

    public string? Di(string app) => _segreti.GetValueOrDefault(app);

    private static void Scrivi(string percorso, Dictionary<string, string> segreti)
    {
        var temporaneo = percorso + ".nuovo";
        var opzioni = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
            opzioni.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        using (var scrittore = new StreamWriter(temporaneo, opzioni))
            scrittore.Write(JsonSerializer.Serialize(segreti.OrderBy(s => s.Key).ToDictionary(), new JsonSerializerOptions { WriteIndented = true }));
        System.IO.File.Move(temporaneo, percorso, overwrite: true);
    }
}
