using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>Una slide del modello: il numero del catalogo (<c>data-scheda</c>) e il blocco &lt;section&gt; com'è nel kit.</summary>
public sealed record SlideKit(int Numero, string Html);

/// <summary>I valori di <c>REPORT</c> del modello: titolo dell'incontro, azienda, luogo, data (mese e anno).</summary>
public sealed record IntestazioneReport(string Titolo, string Azienda, string Luogo, string Data);

/// <summary>
/// Il modello del kit di Marco (<c>Kit/modello-report.html</c>, copiato <b>senza modifiche</b>: quando Marco aggiorna il kit
/// si sostituisce il file). Mappe non tocca CSS, funzioni grafiche e tasti (N note, E modifica, stampa): sceglie le slide,
/// sostituisce quelle automatiche e scrive gli oggetti <c>REPORT</c> e <c>DATI</c> dello script.
/// </summary>
public sealed partial class ModelloKit
{
    public const string Risorsa = "ProgettoMappe.Web.rfs2.modello-report.html";

    private static readonly Lazy<ModelloKit> Incorporato = new(() => Leggi(LeggiRisorsa(Risorsa)));

    /// <summary>Il modello incorporato nell'assembly del Web.</summary>
    public static ModelloKit Kit => Incorporato.Value;

    /// <summary>Tutto quello che sta prima della prima slide (head, stile, apertura del «deck»).</summary>
    public string Testa { get; }

    /// <summary>Le slide nell'ordine del modello. La 57 compare cinque volte (la serie del bilancio dei fitosanitari).</summary>
    public IReadOnlyList<SlideKit> Slide { get; }

    /// <summary>Tutto quello che sta dopo l'ultima slide (chiusura del «deck», script con REPORT, DATI e funzioni).</summary>
    public string Coda { get; }

    private ModelloKit(string testa, IReadOnlyList<SlideKit> slide, string coda) => (Testa, Slide, Coda) = (testa, slide, coda);

    public static ModelloKit Leggi(string html)
    {
        var sezioni = SezioneRegex().Matches(html);
        if (sezioni.Count == 0)
            throw new InvalidOperationException("Il modello del kit non contiene slide <section data-scheda>.");
        var slide = sezioni.Select(m => new SlideKit(int.Parse(m.Groups["n"].Value), m.Value)).ToList();
        var ultima = sezioni[^1];
        var coda = html[(ultima.Index + ultima.Length)..];
        if (!coda.Contains("var REPORT = {") || !coda.Contains("var DATI = {"))
            throw new InvalidOperationException("Il modello del kit non ha gli oggetti REPORT e DATI dove Mappe li aspetta.");
        return new ModelloKit(html[..sezioni[0].Index], slide, coda);
    }

    public static string LeggiRisorsa(string nome)
    {
        using var flusso = typeof(ModelloKit).Assembly.GetManifestResourceStream(nome)
            ?? throw new InvalidOperationException($"Risorsa {nome} non trovata nell'assembly del Web.");
        using var lettore = new StreamReader(flusso, Encoding.UTF8);
        return lettore.ReadToEnd();
    }

    /// <summary>
    /// Un carattere o un'immagine del kit (<c>font/…</c>, <c>img/…</c> del modello) con il suo tipo, o null. Solo nomi semplici
    /// già nell'assembly: niente percorsi.
    /// </summary>
    public static (byte[] Contenuto, string Tipo)? FileKit(string cartella, string nome)
    {
        if (cartella is not ("font" or "img") || nome.Length > 80 || nome.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')))
            return null;
        using var flusso = typeof(ModelloKit).Assembly.GetManifestResourceStream($"ProgettoMappe.Web.rfs2.{cartella}.{nome}");
        if (flusso is null)
            return null;
        using var memoria = new MemoryStream();
        flusso.CopyTo(memoria);
        var tipo = Path.GetExtension(nome).ToLowerInvariant() switch
        {
            ".ttf" => "font/ttf",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            _ => "application/octet-stream",
        };
        return (memoria.ToArray(), tipo);
    }

    /// <summary>Tutti i caratteri e le immagini del kit con il percorso relativo («font/…», «img/…»): accanto al report da stampare.</summary>
    public static IReadOnlyList<(string Percorso, byte[] Contenuto)> FileAccanto() =>
        new[] { "font", "img" }.SelectMany(cartella => typeof(ModelloKit).Assembly.GetManifestResourceNames()
                .Where(r => r.StartsWith($"ProgettoMappe.Web.rfs2.{cartella}.", StringComparison.Ordinal))
                .Select(r => r[$"ProgettoMappe.Web.rfs2.{cartella}.".Length..])
                .Select(nome => (Percorso: cartella + "/" + nome, File: FileKit(cartella, nome))))
            .Where(f => f.File is not null)
            .Select(f => (f.Percorso, f.File!.Value.Contenuto))
            .ToList();

    /// <summary>Le slide del modello con quel numero (di solito una; cinque per la 57).</summary>
    public IReadOnlyList<SlideKit> Di(int numero) => Slide.Where(s => s.Numero == numero).ToList();

    private static readonly JsonSerializerOptions Json = new()
    {
        // Nessun carattere che chiuda lo script o rompa l'HTML: <, >, & e apici escono come < ecc.
        Encoder = JavaScriptEncoder.Default,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
    };

    /// <summary>
    /// Compone il report: le slide nell'ordine dato (una slide automatica è già HTML di Mappe, le altre vengono dal modello),
    /// <c>REPORT</c> dall'intestazione e <c>DATI</c> con <b>solo</b> i grafici calcolati da Mappe: un grafico del consulente
    /// senza dati disegna gli assi e «nessun dato», mai i numeri di Soldera o di Zamò.
    /// </summary>
    public string Componi(IEnumerable<string> slideHtml, IntestazioneReport report, IReadOnlyDictionary<string, object> dati)
    {
        var corpo = new StringBuilder(Testa);
        foreach (var s in slideHtml)
            corpo.Append(s).Append("\n\n");

        var reportJs = "var REPORT = " + JsonSerializer.Serialize(new
        {
            titolo = report.Titolo,
            azienda = report.Azienda,
            luogo = report.Luogo,
            data = report.Data,
        }, Json) + ";";
        var datiJs = "var DATI = " + JsonSerializer.Serialize(dati, Json) + ";";

        var coda = ReportRegex().Replace(Coda, _ => reportJs, 1);
        coda = DatiRegex().Replace(coda, _ => datiJs, 1);
        return corpo.Append(coda.TrimStart('\n')).ToString();
    }

    [GeneratedRegex("""<section\b[^>]*\bdata-scheda="(?<n>\d+)[a-z]?"[^>]*>.*?</section>""", RegexOptions.Singleline)]
    private static partial Regex SezioneRegex();

    [GeneratedRegex(@"var REPORT = \{.*?\n\};", RegexOptions.Singleline)]
    private static partial Regex ReportRegex();

    [GeneratedRegex(@"var DATI = \{.*?\n\};(?=\s*</script>)", RegexOptions.Singleline)]
    private static partial Regex DatiRegex();
}
