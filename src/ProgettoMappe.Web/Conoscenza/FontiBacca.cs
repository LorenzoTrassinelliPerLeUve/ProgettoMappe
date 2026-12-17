using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ProgettoMappe.Web.Conoscenza;

/// <summary>Un pezzo di testo da dare a Claude per una slide, con la fonte da citare.</summary>
public sealed record EstrattoFonte(string Fonte, string Testo);

/// <summary>
/// Gli estratti di Bacca per una slide del consulente (pezzo F della task #513; sì del proprietario del 16/12: solo il minimo che serve
/// alla slide, mai recapiti, fonte citata sotto ogni frase). La tenuta si trova dal nome dell'azienda; documenti, testo e chat si tengono
/// in memoria un'ora per tenuta, così le 29 slide non rileggono Bacca ogni volta. Per ogni slide si tengono i blocchi e i messaggi con
/// le parole del suo argomento (<see cref="Argomenti"/>), i più pertinenti e recenti, fino a <see cref="MassimoCaratteri"/>.
/// </summary>
public sealed partial class FontiBacca(LettoreBacca bacca, ILogger<FontiBacca> logger)
{
    public const int MassimoCaratteri = 6000;
    private const int MassimoPerEstratto = 700;
    private static readonly TimeSpan Durata = TimeSpan.FromHours(1);

    private sealed record Copia(DateTime Letta, string NomeTenuta, IReadOnlyDictionary<string, (string Nome, DateTimeOffset? Data)> Documenti,
        IReadOnlyList<BloccoTestoBacca> Blocchi, IReadOnlyList<MessaggioBacca> Messaggi);

    // Condivisa fra le richieste (il servizio è creato a ogni richiesta, come il lettore col suo HttpClient).
    private static readonly ConcurrentDictionary<string, Copia> _copie = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Le parole (radici, minuscole) dell'argomento di ogni slide del consulente.</summary>
    public static readonly IReadOnlyDictionary<int, string[]> Argomenti = new Dictionary<int, string[]>
    {
        [3] = ["chiamat", "richiest", "offert", "problem", "esigenz", "motiv", "inizi"],
        [4] = ["obiettiv", "traguard", "miglior", "puntare", "ridurre", "aumentare"],
        [7] = ["visita", "sopralluog", "incontr", "riunion", "report"],
        [34] = ["maturazion", "zuccher", "brix", "acidit", "ph", "prelievo", "campionament"],
        [35] = ["linfa", "nutrizional", "fogliar", "carenz", "azoto", "potassio"],
        [56] = ["rame", "bollettin", "limite"],
        [59] = ["suolo", "lavorazion", "inerbiment", "sovescio", "fresatur", "erpicatur", "trinciatur"],
        [60] = ["ore", "costi", "costo", "consuntiv", "€/ha", "euro"],
        [62] = ["prova", "tesi", "sperimentazion", "confronto"],
        [63] = ["prova", "tesi", "protocoll", "parcell"],
        [64] = ["prova", "ipotesi", "risultat", "diagnosi"],
        [65] = ["obiettiv", "raggiunt", "risultat"],
        [66] = ["conclusion", "annata", "bilancio", "stagione", "vendemmia"],
        [67] = ["forza", "miglior", "criticit", "problem", "bene", "male"],
        [69] = ["potatur", "bruno", "speron", "tralci", "capo"],
        [70] = ["rimpiazz", "fallanz", "barbatell", "reimpiant"],
        [71] = ["difesa", "trattament", "peronospor", "oidio", "botrite", "rame", "zolfo"],
        [72] = ["concim", "nutrizion", "fertilizz", "letame", "azoto"],
        [73] = ["suolo", "sostanza organica", "compost", "sovescio", "erosion"],
        [74] = ["chioma", "cimatur", "sfogliatur", "diradament", "scacchiatur", "palizzatur"],
        [75] = ["prova", "tesi", "provare", "sperimentar"],
        [76] = ["monitoraggi", "trappol", "rilievi", "controll"],
        [77] = ["struttur", "investiment", "impiant", "irrigazion", "macchin", "attrezz"],
        [78] = ["calendario", "programmazion", "settimana", "periodo", "entro"],
        [79] = ["priorit", "urgent", "prima cosa", "importante"],
        [80] = ["prossima visita", "prossime visite", "appuntament", "collaborazion", "programmazion"],
    };

    /// <summary>Gli estratti per la slide; lista vuota con il motivo se Bacca è spenta, la tenuta non si trova o non c'è niente.</summary>
    public async Task<(IReadOnlyList<EstrattoFonte> Estratti, string? Motivo)> EstrattiAsync(string azienda, int slide, CancellationToken ct)
    {
        if (!bacca.Acceso)
            return ([], "Bacca non è collegata (manca il token).");
        if (!Argomenti.ContainsKey(slide))
            return ([], "Per questa slide Mappe non cerca nelle fonti.");
        try
        {
            if (await CopiaAsync(azienda, ct) is not { } copia)
                return ([], $"In Bacca non trovo una tenuta sola con il nome «{azienda}».");
            var estratti = Scegli(slide, copia.Documenti, copia.Blocchi, copia.Messaggi);
            return (estratti, estratti.Count == 0 ? $"In Bacca («{copia.NomeTenuta}») non trovo niente su questo argomento." : null);
        }
        catch (BaccaException ex)
        {
            logger.LogWarning("Bacca: estratti non letti per la slide {Slide} ({Messaggio})", slide, ex.Message);
            return ([], "Bacca non risponde adesso.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning("Bacca: estratti non letti per la slide {Slide} ({Tipo})", slide, ex.GetType().Name);
            return ([], "Bacca non risponde adesso.");
        }
    }

    private async Task<Copia?> CopiaAsync(string azienda, CancellationToken ct)
    {
        if (_copie.TryGetValue(azienda, out var c) && DateTime.UtcNow - c.Letta < Durata)
            return c;
        if (await bacca.TrovaTenutaAsync(azienda, ct) is not { } tenuta)
            return null;
        var documenti = (await bacca.DocumentiAsync(tenuta.Id, ct)).GroupBy(d => d.Id)
            .ToDictionary(g => g.Key, g => (g.First().Nome, g.First().Data));
        var copia = new Copia(DateTime.UtcNow, tenuta.Nome, documenti, await bacca.TestoAsync(tenuta.Id, null, ct), await bacca.ChatAsync(tenuta.Id, null, ct));
        _copie[azienda] = copia;
        return copia;
    }

    /// <summary>
    /// Sceglie i pezzi per la slide: blocchi di testo e messaggi con almeno una parola dell'argomento, i più pertinenti (quante parole) e
    /// poi i più recenti, ognuno al massimo 700 caratteri, fino a <see cref="MassimoCaratteri"/>. Recapiti tolti di nuovo per sicurezza.
    /// </summary>
    public static IReadOnlyList<EstrattoFonte> Scegli(int slide, IReadOnlyDictionary<string, (string Nome, DateTimeOffset? Data)> documenti,
        IEnumerable<BloccoTestoBacca> blocchi, IEnumerable<MessaggioBacca> messaggi, int massimo = MassimoCaratteri)
    {
        if (!Argomenti.TryGetValue(slide, out var parole))
            return [];
        int Punti(string testo)
        {
            var t = testo.ToLower(CultureInfo.GetCultureInfo("it-IT"));
            return parole.Count(p => p.Length <= 2 ? Regex.IsMatch(t, $@"\b{Regex.Escape(p)}\b") : t.Contains(p, StringComparison.Ordinal));
        }
        string Data(DateTimeOffset? d) => d is { } x ? x.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "data non nota";
        var candidati = blocchi.Select(b =>
            {
                var (nome, data) = documenti.TryGetValue(b.FileId, out var doc) ? doc : ("documento", b.Quando);
                var testo = string.Join(" · ", new[] { b.Intestazione, b.Testo }.Where(x => !string.IsNullOrWhiteSpace(x)));
                return (Punti: Punti(testo), Quando: data ?? b.Quando, Fonte: $"Bacca: {nome}, {Data(data ?? b.Quando)}", Testo: testo);
            })
            .Concat(messaggi.Select(m => (Punti: Punti(m.Testo), Quando: m.Quando,
                Fonte: $"Bacca: chat {(string.IsNullOrWhiteSpace(m.Canale) ? "" : m.Canale + " ")}del {Data(m.Quando)}".Replace("  ", " "),
                Testo: m.Testo)))
            .Where(c => c.Punti > 0)
            .OrderByDescending(c => c.Punti).ThenByDescending(c => c.Quando ?? DateTimeOffset.MinValue);
        var scelti = new List<EstrattoFonte>();
        var totale = 0;
        foreach (var c in candidati)
        {
            var testo = SenzaRecapiti(c.Testo.ReplaceLineEndings(" ").Trim());
            if (testo.Length > MassimoPerEstratto)
                testo = testo[..MassimoPerEstratto].TrimEnd() + "…";
            if (totale + testo.Length > massimo)
                break;
            scelti.Add(new EstrattoFonte(c.Fonte, testo));
            totale += testo.Length;
        }
        return scelti;
    }

    /// <summary>Email e numeri di telefono tolti (Bacca li toglie già: questa è una seconda rete).</summary>
    public static string SenzaRecapiti(string testo) =>
        Telefono().Replace(Email().Replace(testo, "[recapito]"), "[recapito]");

    [GeneratedRegex(@"[\w.+-]+@[\w-]+\.[\w.-]+")]
    private static partial Regex Email();

    // Almeno 9 cifre con spazi o punti in mezzo: le date (8 cifre, con le barre) e i numeri del testo restano.
    [GeneratedRegex(@"(?<![\w/])\+?\d(?:[ .]?\d){8,}(?![\w/])")]
    private static partial Regex Telefono();
}
