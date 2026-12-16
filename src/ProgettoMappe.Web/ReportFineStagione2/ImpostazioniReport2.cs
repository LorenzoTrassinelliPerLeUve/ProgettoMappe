using System.Globalization;
using System.Text.RegularExpressions;
using ProgettoMappe.Contracts;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>Il periodo di confronto del clima, uguale per tutte le annate (es. dal 1 aprile al 30 agosto).</summary>
public sealed partial record PeriodoClima(int MeseDa, int GiornoDa, int MeseA, int GiornoA)
{
    /// <summary>Il periodo dei report di Marco quando il consulente non ne sceglie un altro.</summary>
    public static readonly PeriodoClima Predefinito = new(4, 1, 8, 30);

    private static readonly string[] Mesi = ["gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio", "agosto",
        "settembre", "ottobre", "novembre", "dicembre"];

    public DateOnly Inizio(int anno) => new(anno, MeseDa, GiornoDa);
    public DateOnly Fine(int anno) => new(anno, MeseA, Math.Min(GiornoA, DateTime.DaysInMonth(anno, MeseA)));
    public bool Contiene(DateOnly d) => d >= Inizio(d.Year) && d <= Fine(d.Year);
    public int Giorni(int anno) => Fine(anno).DayNumber - Inizio(anno).DayNumber + 1;

    /// <summary>«dal 1 aprile al 30 agosto».</summary>
    public string Testo => $"dal {GiornoDa} {Mesi[MeseDa - 1]} al {GiornoA} {Mesi[MeseA - 1]}";

    /// <summary>«1/04-30/08», come si salva e come si scrive nei grafici.</summary>
    public string Codice => $"{GiornoDa}/{MeseDa:00}-{GiornoA}/{MeseA:00}";

    /// <summary>Legge «1/04-30/08» (o «01/04 - 30/08»); null se non è un periodo valido dentro lo stesso anno, di almeno 30 giorni.</summary>
    public static PeriodoClima? Leggi(string? testo)
    {
        if (testo is null || FormaPeriodo().Match(testo.Trim()) is not { Success: true } m)
            return null;
        int N(int i) => int.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture);
        if (N(2) is < 1 or > 12 || N(4) is < 1 or > 12 || N(1) < 1 || N(1) > DateTime.DaysInMonth(2024, N(2))
            || N(3) < 1 || N(3) > DateTime.DaysInMonth(2024, N(4)))
            return null;
        var p = new PeriodoClima(N(2), N(1), N(4), N(3));
        return p.Giorni(2025) >= 30 ? p : null;
    }

    [GeneratedRegex(@"^(\d{1,2})/(\d{1,2})\s*-\s*(\d{1,2})/(\d{1,2})$")]
    private static partial Regex FormaPeriodo();
}

/// <summary>
/// Le scelte del consulente per il report 2.0 (task #444), salvate con le fondamenta R2 (report <c>rfs2</c>):
/// <list type="bullet">
/// <item>per azienda (edizione «tutti»), come commenti in italiano: periodo del clima, prima annata della serie, vigneto 4Grapes
///   da usare come stazione (vuoto = meteo 4Grapes dell'azienda), nome della stazione per la fonte. Decisione del proprietario
///   (03/12): base 4Grapes, il consulente può scegliere un'altra stazione; periodo scelto per azienda con un predefinito;</item>
/// <item>per annata (con «vale per tutte le annate» = predefinita dell'azienda): mostra/nascondi di ogni slide del catalogo
///   (<c>rfs2.slide.N</c>). Una slide senza scelta segue la proposta.</item>
/// </list>
/// </summary>
/// <remarks>
/// <see cref="Periodo2"/> (task #513, Giovanni 16/12: «almeno due date», es. vendemmia dei bianchi e dei rossi): secondo periodo di
/// confronto, facoltativo, per azienda; con lui la slide 10 «L'annata in numeri» esce due volte, una per periodo.
/// </remarks>
public sealed record ImpostazioniReport2(PeriodoClima Periodo, int? PrimaAnnata, int? VignetoMeteo, string? NomeStazione,
    IReadOnlyDictionary<int, bool> Slide, PeriodoClima? Periodo2 = null)
{
    public const string Report = "rfs2";
    public const string EdizioneAzienda = "tutti";
    public const string IdPeriodo = "rfs2.impostazioni.periodo";
    public const string IdPeriodo2 = "rfs2.impostazioni.periodo-2";
    public const string IdPrimaAnnata = "rfs2.impostazioni.prima-annata";
    public const string IdVignetoMeteo = "rfs2.impostazioni.vigneto-meteo";
    public const string IdStazione = "rfs2.impostazioni.stazione";

    public static readonly ImpostazioniReport2 Predefinite = new(PeriodoClima.Predefinito, null, null, null, new Dictionary<int, bool>());

    public static string IdSlide(int numero) => $"rfs2.slide.{numero}";

    /// <summary>Le impostazioni dall'edizione «tutti» (azienda) e da quella dell'annata (slide), mancanti = predefinite.</summary>
    public static ImpostazioniReport2 Da(EdizioneReportDto? azienda, EdizioneReportDto? annata)
    {
        string? Testo(string id) => azienda?.Commenti.Where(c => c.IdSezione == id && c.Lingua == "it")
            .OrderByDescending(c => c.Versione).FirstOrDefault()?.Testo is { Length: > 0 } t ? t.Trim() : null;
        int? Intero(string id) => int.TryParse(Testo(id), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
        var slide = new Dictionary<int, bool>();
        foreach (var voce in CatalogoSlide2.Voci)
        {
            var scelte = (annata?.Scelte ?? []).Where(s => s.IdElemento == IdSlide(voce.Numero)).ToList();
            // La scelta dell'annata vince su quella «per tutte le annate» dell'azienda; dentro ognuna vale l'ultima versione.
            if ((scelte.Where(s => !s.Predefinita).MaxBy(s => s.Versione) ?? scelte.Where(s => s.Predefinita).MaxBy(s => s.Versione)) is { } s)
                slide[voce.Numero] = s.Visibile;
        }
        return new(PeriodoClima.Leggi(Testo(IdPeriodo)) ?? PeriodoClima.Predefinito,
            Intero(IdPrimaAnnata) is >= 1950 and var p ? p : null,
            Intero(IdVignetoMeteo) is > 0 and var v ? v : null,
            Testo(IdStazione), slide, PeriodoClima.Leggi(Testo(IdPeriodo2)));
    }

    /// <summary>Le slide del report: la proposta, più quelle mostrate, meno quelle nascoste.</summary>
    public IReadOnlyList<int> Elenco(IReadOnlyList<int> proposta) =>
        proposta.Where(n => Slide.GetValueOrDefault(n, true)).Concat(Slide.Where(s => s.Value).Select(s => s.Key))
            .Distinct().OrderBy(CatalogoSlide2.Ordine).ToList();
}
