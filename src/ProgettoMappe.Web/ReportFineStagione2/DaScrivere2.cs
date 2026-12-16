using System.Text.RegularExpressions;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>
/// Cancello duro per i testi d'esempio del kit (task #513, proprietario 16/12): una slide del modello ancora con il contenuto d'esempio
/// (<c>data-esempio</c>, o segnaposto fra parentesi quadre come «[Obiettivo 1]», «[n]») e mai corretta dal consulente **non va mai** nel
/// PDF né nella versione al cliente; nella pagina di chi prepara resta (si scrive col tasto E o con «Scrivi tutti i testi») ma non si
/// stampa. «Pubblica» rifiuta finché ce n'è una fra le slide scelte.
/// </summary>
public static partial class DaScrivere2
{
    /// <summary>Le parole dei report d'esempio di Marco che non devono mai arrivare a un cliente (controllate anche dai test).</summary>
    public static readonly IReadOnlyList<string> ParoleEsempio = ["Soldera", "Zamò", "Zamo", "Case Basse"];

    /// <summary>
    /// Vero se il blocco &lt;section&gt; è ancora d'esempio: attributo <c>data-esempio</c>, segnaposto fra quadre fuori da didascalie
    /// delle foto e note per il consulente, o il nome di un'azienda dei report d'esempio.
    /// </summary>
    public static bool DaScrivere(string sezione)
    {
        if (sezione.Contains("data-esempio", StringComparison.Ordinal))
            return true;
        var visibile = Nota().Replace(Didascalia().Replace(sezione, ""), "");
        visibile = Tag().Replace(visibile, " ");
        return Segnaposto().IsMatch(visibile) || ParoleEsempio.Any(p => visibile.Contains(p, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Le slide da scrivere della pagina: tolte (<paramref name="togli"/>, PDF e cliente) o segnate per non andare in stampa (chi prepara).
    /// <paramref name="scritta"/> = il consulente ha già corretto i testi di quella slide.
    /// </summary>
    public static (string Html, IReadOnlyList<int> DaScrivere) Applica(string html, Func<int, bool> scritta, bool togli)
    {
        var trovate = new List<int>();
        var risultato = Sezione().Replace(html, m =>
        {
            var n = int.Parse(m.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture);
            if (CatalogoSlide2.Voce(n) is { Fonte: FonteSlide.Automatica } || scritta(n) || !DaScrivere(m.Value))
                return m.Value;
            trovate.Add(n);
            return togli ? "" : m.Value.Replace("<section ", "<section data-mappe-da-scrivere ", StringComparison.Ordinal);
        });
        if (!togli && trovate.Count > 0)
            risultato = risultato.Replace("</head>",
                "<style>/* Mappe (task #513): le slide ancora da scrivere non si stampano. */ @media print { [data-mappe-da-scrivere] { display: none !important; } }</style>\n</head>",
                StringComparison.Ordinal);
        return (risultato, trovate.Distinct().ToList());
    }

    /// <summary>Le slide scelte del modello ancora da scrivere (per «Pubblica» e per il pallino rosso del Prepara).</summary>
    public static IReadOnlyList<int> Fra(IEnumerable<int> scelte, Func<int, bool> scritta) =>
        scelte.Where(n => CatalogoSlide2.Voce(n) is { Fonte: not FonteSlide.Automatica } && !scritta(n)
            && ModelloKit.Kit.Di(n).Any(s => DaScrivere(s.Html))).Distinct().ToList();

    [GeneratedRegex("""<section\b[^>]*\bdata-scheda="(?<n>\d+)[a-z]?"[^>]*>.*?</section>""", RegexOptions.Singleline)]
    private static partial Regex Sezione();

    [GeneratedRegex(@"<figcaption\b.*?</figcaption>", RegexOptions.Singleline)]
    private static partial Regex Didascalia();

    [GeneratedRegex("""<div class="nota">.*?</div>""", RegexOptions.Singleline)]
    private static partial Regex Nota();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"\[[^\]\n]{1,60}\]")]
    private static partial Regex Segnaposto();
}
