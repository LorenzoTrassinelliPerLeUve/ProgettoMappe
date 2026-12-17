using System.Text.RegularExpressions;
using ProgettoMappe.Contracts;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>
/// Le bozze delle slide del consulente scritte da Mappe con Claude dalle fonti di Bacca (pezzo F della task #513): la slide è segnata
/// «da confermare» nel commento <c>rfs2.bozza.N</c> dell'annata (ultima versione: <see cref="DaConfermare"/> o <see cref="Confermata"/>).
/// Finché è da confermare vale come una slide d'esempio per il cancello duro (<see cref="DaScrivere2"/>: mai nel PDF né al cliente), e
/// per chi prepara è gialla con la scritta «Bozza scritta da Mappe, da confermare»; «Confermo» del pannello la libera.
/// </summary>
public static partial class BozzeSlide2
{
    public const string DaConfermare = "da-confermare", Confermata = "confermata";

    public static string IdSlide(int numero) => $"rfs2.bozza.{numero}";

    /// <summary>Le slide con una bozza ancora da confermare (ultima versione del commento), dall'edizione dell'annata.</summary>
    public static IReadOnlySet<int> Da(EdizioneReportDto? edizione) =>
        (edizione?.Commenti ?? []).Where(c => c.Lingua == "it" && c.IdSezione.StartsWith("rfs2.bozza.", StringComparison.Ordinal))
            .GroupBy(c => c.IdSezione)
            .Where(g => g.MaxBy(c => c.Versione)?.Testo == DaConfermare)
            .Select(g => int.TryParse(g.Key["rfs2.bozza.".Length..], out var n) ? n : 0).Where(n => n > 0).ToHashSet();

    /// <summary>Per chi prepara: le slide in bozza gialle, con la scritta, e mai in stampa.</summary>
    public static string Segna(string html, IReadOnlySet<int> bozze)
    {
        if (bozze.Count == 0)
            return html;
        var risultato = Sezione().Replace(html, m => bozze.Contains(int.Parse(m.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture))
            ? m.Value.Replace("<section ", "<section data-mappe-bozza ", StringComparison.Ordinal) : m.Value);
        return risultato.Replace("</head>", Stile + "\n</head>", StringComparison.Ordinal);
    }

    /// <summary>Per il PDF e la versione al cliente: le slide in bozza tolte (anche se non hanno più segni d'esempio).</summary>
    public static string Togli(string html, IReadOnlySet<int> bozze) =>
        bozze.Count == 0 ? html : SezioneIntera().Replace(html, m =>
            bozze.Contains(int.Parse(m.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture)) ? "" : m.Value);

    [GeneratedRegex("""<section\b[^>]*\bdata-scheda="(?<n>\d+)[a-z]?"[^>]*>.*?</section>""", RegexOptions.Singleline)]
    private static partial Regex SezioneIntera();

    private const string Stile = """
        <style>/* Mappe (task #513, pezzo F): bozze scritte da Mappe dalle fonti, da confermare; mai in stampa. */
        [data-mappe-bozza]{box-shadow:inset 0 0 0 8px #F2C94C}
        [data-mappe-bozza]::before{content:"Bozza scritta da Mappe dalle fonti, da confermare";position:absolute;top:0;left:50%;transform:translateX(-50%);z-index:21;background:#F2C94C;color:#1A1A1A;font:700 15px Montserrat,Arial,sans-serif;padding:5px 16px;border-radius:0 0 8px 8px}
        @media print{ [data-mappe-bozza]{display:none !important} }
        </style>
        """;

    [GeneratedRegex("""<section\b[^>]*\bdata-scheda="(?<n>\d+)"[^>]*>""")]
    private static partial Regex Sezione();
}
