using System.Globalization;
using System.Net;
using ProgettoMappe.Contracts;
using ProgettoMappe.Web.ReportFineStagione;
using ProgettoMappe.Web.Tematismi;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>Una slide automatica pronta: l'HTML della &lt;section&gt; e le voci di <c>DATI</c> dei suoi grafici.</summary>
public sealed record SlidePronta(int Numero, string Html, IReadOnlyDictionary<string, object> Dati, string? Fonte);

/// <summary>
/// Le slide che Mappe riempie da sola (fonte <see cref="FonteSlide.Automatica"/>), con le classi e i grafici del modello di
/// Marco. Ogni metodo restituisce null quando i dati non bastano (la slide si toglie, come «Si toglie se» del catalogo).
/// Testi con le regole del kit: niente trattini lunghi, accenti giusti, numeri all'italiana, fonte nel piè di pagina.
/// </summary>
public static partial class SlideAutomatiche2
{
    // Colori del kit (costanti di DATI nel modello).
    public const string V = "#5E9130", L = "#8CC63E", G = "#BBBBBB", S = "#6B6B6B";

    private static readonly CultureInfo It = CultureInfo.GetCultureInfo("it-IT");
    private static readonly string[] Mesi = ["gen", "feb", "mar", "apr", "mag", "giu", "lug", "ago", "set", "ott", "nov", "dic"];
    private static readonly string[] MesiInteri = ["gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio", "agosto",
        "settembre", "ottobre", "novembre", "dicembre"];

    /// <summary>Le annate precedenti servono almeno in questo numero per un confronto (il kit ne vuole 15, meglio 20).</summary>
    public const int AnnateMinime = 5;

    public static string N(double v, int decimali = 0) => v.ToString("N" + decimali, It);
    public static string H(string s) => WebUtility.HtmlEncode(s);
    private static double R(double v, int d = 0) => Math.Round(v, d, MidpointRounding.AwayFromZero);

    internal static string Sezione(int numero, string classi, string corpo, string fonte, string nota, bool appendice = false) =>
        $"<section class=\"{classi}\" data-scheda=\"{numero}\"{(appendice ? " data-appendice" : "")}>\n{corpo}\n" +
        $"  <div class=\"piede\"><span class=\"fonte\">{fonte}</span><span class=\"num\"></span></div>\n" +
        $"  <div class=\"nota\">{nota}</div>\n</section>";

    /// <summary>
    /// Grafico per vigneto con i nomi **interi** (task #513, Giovanni non capiva i nomi accorciati): barre orizzontali del kit
    /// (<c>pannelliH</c>), nomi a sinistra una volta sola e un pannello per serie (anno, stima/vendemmia, avversità), tutti sulla
    /// stessa scala. Niente nomi ruotati: con 14–16 vigneti in colonna non ci stanno, né interi né su due righe.
    /// </summary>
    public static object PannelliVigneti(IReadOnlyList<string> nomi, string unita, int decimali,
        IReadOnlyList<(string Titolo, double?[] Valori, string Colore)> serie, int w = 1000, string suffisso = "")
    {
        var massimo = serie.SelectMany(s => s.Valori).Where(v => v is not null).Select(v => v!.Value).DefaultIfEmpty(1).Max();
        var passo = massimo <= 10 ? 2.0 : massimo <= 50 ? 10 : massimo <= 100 ? 25 : massimo <= 250 ? 50 : 100;
        var max = Math.Max(passo, Math.Ceiling(massimo / passo) * passo);
        return new
        {
            tipo = "pannelliH", w, altezzaRiga = 30,
            etichette = nomi.Select(n => string.Join(' ', n.Split(' ', StringSplitOptions.RemoveEmptyEntries))).ToArray(),
            pannelli = serie.Select(s => new
            {
                titolo = s.Titolo, sottotitolo = unita, valori = s.Valori, colore = s.Colore, decimali, suffisso, max,
                tacche = new[] { 0, max / 2, max },
            }).ToArray(),
        };
    }

    /// <summary>
    /// Spazio per i nomi interi ruotati di un grafico a colonne impilate del kit (<c>barreImpilate</c>: margine 80, destro 20,
    /// carattere 17): rifà la scelta del kit (<c>categorieX</c>: righe intere, poi su due righe, poi ruotate di 40°) e, se ruota,
    /// dà lo stile del riquadro del grafico con lo spazio in percentuale della larghezza che il nome più lungo occupa fuori dal
    /// disegno a sinistra e sotto. Fisso nei dati, uguale a schermo e in stampa (task #513). Vuoto se non ruota.
    /// </summary>
    public static string StileNomiRuotati(IReadOnlyList<string> categorie, int w, int ml = 80, int mr = 20, int size = 17)
    {
        if (categorie.Count == 0)
            return "";
        var gw = (double)(w - ml - mr) / categorie.Count;
        static double Largo(string s, int sz) => s.Length * sz * 0.6;
        bool Stanno(IEnumerable<string[]> righe, int sz) => righe.All(r => r.All(x => Largo(x, sz) <= gw - 4));
        var intere = categorie.Select(c => c.Split('|')).ToList();
        var due = categorie.Select(c =>
        {
            var x = c.Replace('|', ' ');
            var spazi = Enumerable.Range(0, x.Length).Where(i => x[i] == ' ').ToList();
            if (spazi.Count == 0)
                return new[] { x };
            var i = spazi.OrderBy(i => Math.Max(i, x.Length - i - 1)).First();
            return new[] { x[..i], x[(i + 1)..] };
        }).ToList();
        for (var sz = size; sz >= size - 3; sz--)
            if (Stanno(intere, sz) || Stanno(due, sz))
                return "";
        var lunghezze = categorie.Select(c => Largo(c.Replace('|', ' '), size)).ToList();
        var lc = lunghezze.Max();
        var alt = Math.Min(lc * 0.66 + 20, 220);
        var sinistra = Math.Max(0, lunghezze.Select((l, i) => l * 0.766 - (ml + gw * (i + 0.5) + 6)).Max() + 8);
        var sotto = Math.Max(0, 18 + lc * 0.643 + size * 0.4 - (alt + 12));
        var pl = sinistra / (w + sinistra);
        var pb = sotto * (1 - pl) / w;
        return string.Create(CultureInfo.InvariantCulture, $"padding-left:{pl * 100:0.##}%;padding-bottom:{pb * 100:0.##}%");
    }

    internal static string Kpi(string numero, string unita, string etichetta, string commento) =>
        $"      <div class=\"kpi\"><div class=\"n\">{numero}{(unita.Length > 0 ? $"<small>{unita}</small>" : "")}</div>" +
        $"<div class=\"l\">{etichetta}</div><div class=\"c\">{commento}</div></div>";

    // ---------------------------------------------------------------- A. Il punto di partenza

    public static SlidePronta Copertina(int annata) => new(1, Sezione(1, "slide racconto con-foto copertina-foto",
        "  <div class=\"sfondo\" style=\"background:#3B5C1E\"></div>\n" +
        "  <div class=\"etichetta\" data-report=\"copertina\"></div>\n" +
        "  <h1 style=\"max-width:700px\" data-report=\"titolo\"></h1>\n" +
        $"  <p class=\"chiave\" style=\"font-size:32px;margin-top:24px;max-width:640px\">Dalle osservazioni in campo al piano operativo {annata + 1}</p>",
        // Fonte vuota (task #513): senza foto la copertina esce pulita, solo il verde; cosa serve lo dice la nota, in Prepara.
        "",
        "Copertina: etichetta e titolo vengono da REPORT. Il consulente sceglie la foto (larga almeno 1600 px, soggetto a destra, niente logo, con l'autore) e corregge il sottotitolo con i temi del report."),
        new Dictionary<string, object>(), null);

    /// <summary>Slide 5: vigneti, ettari, varietà ed età degli impianti dall'anagrafica dei vigneti.</summary>
    public static SlidePronta? AziendaInSintesi(CampoReportFineStagioneDto? campo, int annata)
    {
        if (campo is null || campo.Vigneti.Count == 0)
            return null;
        var vigneti = campo.Vigneti;
        double Ettari(VignetoFineStagioneDto v) => v.Superficie is > 0 and var s ? s / 10_000 : 0;
        var ettari = vigneti.Sum(Ettari);
        var vigne = vigneti.Select(v => v.Vigna).Where(v => !string.IsNullOrWhiteSpace(v)).Distinct().Count();
        var varieta = vigneti.Where(v => !string.IsNullOrWhiteSpace(v.Vitigno))
            .GroupBy(v => v.Vitigno!.Trim()).Select(g => (Nome: g.Key, Ettari: g.Sum(Ettari), Vigneti: g.Count()))
            .OrderByDescending(x => x.Ettari).ThenBy(x => x.Nome).ToList();
        var impianti = vigneti.Where(v => v.AnnoImpianto is >= 1900 && v.AnnoImpianto <= annata).ToList();
        var pesoEta = impianti.Sum(Ettari);
        double? etaMedia = pesoEta > 0 ? impianti.Sum(v => (annata - v.AnnoImpianto!.Value) * Ettari(v)) / pesoEta : null;
        var piuVecchio = impianti.Count > 0 ? impianti.Min(v => v.AnnoImpianto!.Value) : (int?)null;

        var principali = string.Join(", ", varieta.Take(3).Select(x => x.Nome));
        var kpi = string.Join("\n",
            Kpi(N(vigneti.Count), "", "vigneti", vigne > 0 ? $"in {N(vigne)} {(vigne == 1 ? "vigna" : "vigne")}" : ""),
            Kpi(N(ettari, 1), "ha", "di superficie vitata", "superficie registrata in 4Grapes"),
            Kpi(N(varieta.Count), "", "varietà", H(principali)),
            etaMedia is { } e
                ? Kpi(N(e, 0), "anni", "età media degli impianti, pesata sugli ettari",
                    $"impianto più vecchio: {piuVecchio}{(impianti.Count < vigneti.Count ? $" · anno noto per {N(impianti.Count)} vigneti su {N(vigneti.Count)}" : "")}")
                : Kpi("n.d.", "", "età media degli impianti", "anno di impianto non registrato"));

        var dati = new Dictionary<string, object>();
        var grafico = "";
        if (varieta.Count > 0 && ettari > 0)
        {
            var mostrate = varieta.Take(10).ToList();
            dati["varietaSuperficie"] = new
            {
                tipo = "barreH", unita = "Superficie (% della superficie vitata)", w = 820, decimali = 0, suffisso = "%",
                etichette = mostrate.Select(x => x.Nome).ToArray(),
                valori = mostrate.Select(x => R(x.Ettari / ettari * 100, 1)).ToArray(),
                evidenzia = new[] { 0 },
            };
            grafico = "    <div class=\"grafico\" style=\"flex:1.2\"><h3>Le varietà, in % della superficie</h3><div class=\"g\" data-grafico=\"varietaSuperficie\"></div></div>\n";
        }
        var corpo = "  <div class=\"sezione\">Il punto di partenza</div>\n  <h1>L'azienda in sintesi</h1>\n" +
            "  <div class=\"corpo\" style=\"gap:40px\">\n    <div class=\"kpi-griglia\" style=\"grid-template-columns:1fr 1fr;flex:1;gap:16px\">\n" +
            kpi + "\n    </div>\n" + grafico + "  </div>";
        const string fonte = "Anagrafica dei vigneti in 4Grapes (superficie, varietà, anno di impianto). Elaborazione Perleuve con Mappe";
        return new(5, Sezione(5, "slide", corpo, fonte,
            "Fotografia dell'azienda. Ettari = Vigneto.Superficie in m² / 10.000; età media pesata sugli ettari dei vigneti con anno di impianto fra 1900 e l'annata. Mancano ancora (dal consulente o da tappe successive): giacitura, quota, esposizione prevalente, densità e forma di allevamento, mappa dei vigneti."),
            dati, fonte);
    }

    /// <summary>
    /// Slide 8: i rilievi 4Grapes dell'annata, contati come l'export di Marco: <b>tutti</b> i tipi, un rilievo = un
    /// <c>IdRilievo</c> (conteggi dello snapshot, <c>SanitaFineStagioneDto.Conteggi</c>). Giornate e date dai rilievi dei tipi
    /// che Mappe legge in dettaglio. Senza conteggi (snapshot vecchio) conta quei rilievi (vigneto, giorno, tipo).
    /// </summary>
    public static SlidePronta? Rilievi(CampoReportFineStagioneDto? campo, int annata)
    {
        var rilievi = campo?.Rilievi?.Where(r => r.Anno == annata).ToList() ?? [];
        var conteggi = campo?.Sanita?.Conteggi.Where(c => c.Anno == annata && c.Rilievi > 0).ToList() ?? [];
        if (campo is null || (rilievi.Count == 0 && conteggi.Count == 0))
            return null;
        var distinti = rilievi.Select(r => (r.IdVigneto, r.Data, r.TipoRilievo)).Distinct().ToList();
        var nomi = campo.Sanita?.NomiTipi ?? new Dictionary<int, string>();
        var brevi = nomi.ToDictionary(n => n.Key, n => TematismiRilievi.TipoBreve(n.Value) ?? n.Value);
        var doppi = brevi.Values.GroupBy(b => b).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        // Due tipi con lo stesso nome corto (es. i voli di due tignole): il nome intero, con la sola iniziale maiuscola.
        string Nome(int tipo) => brevi.TryGetValue(tipo, out var b)
            ? doppi.Contains(b) ? char.ToUpper(nomi[tipo][0], It) + nomi[tipo][1..].ToLower(It) : b
            : $"Tipo {tipo}";
        var perTipoNumeri = conteggi.Count > 0
            ? conteggi.GroupBy(c => c.TipoRilievo).Select(g => (Tipo: g.Key, Numero: g.Sum(c => c.Rilievi))).ToList()
            : distinti.GroupBy(r => r.TipoRilievo).Select(g => (Tipo: g.Key, Numero: g.Count())).ToList();
        var perTipo = perTipoNumeri.Select(x => (Nome: Nome(x.Tipo), x.Numero)).OrderByDescending(x => x.Numero).ThenBy(x => x.Nome).ToList();
        var totale = perTipo.Sum(x => x.Numero);
        var vigneti = (conteggi.Count > 0 ? conteggi.Select(c => c.IdVigneto ?? 0).Where(v => v > 0) : distinti.Select(r => r.IdVigneto)).ToHashSet();
        var ettari = campo.Vigneti.Where(v => vigneti.Contains(v.IdVigneto)).Sum(v => v.Superficie is > 0 and var s ? s / 10_000 : 0);
        var giornate = distinti.Select(r => r.Data.Date).Distinct().Count();
        var primo = distinti.Count > 0 ? distinti.Min(r => r.Data) : new DateTime(annata, 1, 1);
        var ultimo = distinti.Count > 0 ? distinti.Max(r => r.Data) : new DateTime(annata, 12, 31);
        var periodo = primo.Month == ultimo.Month ? $"{MesiInteri[primo.Month - 1]} {annata}" : $"{MesiInteri[primo.Month - 1]}-{MesiInteri[ultimo.Month - 1]} {annata}";

        var mostrati = perTipo.Take(20).ToList();
        var dati = new Dictionary<string, object>
        {
            ["rilieviTipo"] = new
            {
                tipo = "barreH", unita = "Rilievi (n°)", w = 860, altezzaRiga = 27,
                etichette = mostrati.Select(x => x.Nome).ToArray(), valori = mostrati.Select(x => x.Numero).ToArray(),
            },
        };
        var kpi = string.Join("\n",
            Kpi(N(totale), "", "rilievi georeferenziati con 4Grapes", periodo),
            Kpi(N(vigneti.Count), "", $"vigneti rilevati, {N(ettari, 1)} ettari", $"su {N(campo.Vigneti.Count)} vigneti dell'azienda"),
            Kpi(N(perTipo.Count), "", perTipo.Count == 1 ? "tipo di rilievo" : "tipi di rilievo", H(string.Join(", ", perTipo.Take(3).Select(x => x.Nome.ToLower(It))))),
            giornate > 0
                ? Kpi(N(giornate), "", "giornate di rilievo", $"dal {primo:d/MM} al {ultimo:d/MM}, rilievi di sanità, fenologia e campo")
                : Kpi("n.d.", "", "giornate di rilievo", "nessuna data di rilievo nell'annata"));
        var corpo = "  <div class=\"sezione\">Il punto di partenza · i rilievi</div>\n" + $"  <h1>I rilievi del {annata}</h1>\n" +
            "  <div class=\"corpo\" style=\"gap:40px\">\n    <div class=\"kpi-griglia\" style=\"grid-template-columns:1fr 1fr;flex:.95;gap:16px\">\n" + kpi +
            "\n    </div>\n" +
            $"    <div class=\"grafico\" style=\"flex:1.3\"><h3>Rilievi per tipo, {H(periodo)}{(perTipo.Count > mostrati.Count ? $" (i {mostrati.Count} più frequenti)" : "")}</h3><div class=\"g\" data-grafico=\"rilieviTipo\"></div></div>\n  </div>";
        var fonte = $"Rilievi 4Grapes dell'azienda, {H(periodo)}: {N(totale)} rilievi di {N(perTipo.Count)} tipi, copia dei dati di Mappe. Elaborazione Perleuve con Mappe";
        return new(8, Sezione(8, "slide", corpo, fonte,
            "Dà la misura del lavoro di osservazione. Un rilievo = una scheda registrata in 4Grapes, di qualsiasi tipo, come l'export dei rilievi. Le giornate e le date contano solo i rilievi di sanità, fenologia e campo che Mappe legge in dettaglio. Le ore di rilievo non sono nei dati di Mappe: se servono le scrive il consulente."),
            dati, fonte);
    }

    // ---------------------------------------------------------------- B. L'annata

    /// <summary>Tutto il clima che serve alle slide 9-16, letto una volta.</summary>
    public sealed record Clima(int Annata, AnnataClima Corrente, IReadOnlyList<AnnataClima> Precedenti, IReadOnlyList<AnnataClima> Tutte,
        IReadOnlyList<MeseClima> Mesi, int Vigneti, DateTimeOffset? Snapshot, PeriodoClima Periodo, string? NomeStazione = null,
        IReadOnlyList<GiornoClima>? Giorni = null)
    {
        public string Serie => Precedenti.Count == 0 ? "" : $"{Precedenti[0].Anno}-{Precedenti[^1].Anno}";

        /// <summary>«dal 1 aprile al 30 agosto».</summary>
        public string PeriodoTesto => Periodo.Testo;

        private string Ripiego => Tutte.Where(a => a.GiorniRipiego > 0).Select(a => a.Anno).ToList() is { Count: > 0 } anni
            ? $"; per {(anni.Count == 1 ? $"il {anni[0]}" : $"gli anni {string.Join(", ", anni)}")} in parte media degli altri vigneti dell'azienda, che hanno i dati"
            : "";

        public string Fonte => (NomeStazione is { Length: > 0 } nome ? $"Stazione {H(nome)} (meteo 4Grapes)" :
                $"Meteo 4Grapes: media giornaliera dei {N(Vigneti)} {(Vigneti == 1 ? "vigneto" : "vigneti")} dell'azienda usati") +
            $", annate {Tutte[0].Anno}-{Tutte[^1].Anno}, {PeriodoTesto}{Ripiego}{(Snapshot is { } s ? $" (dati al {s:dd/MM/yyyy})" : "")}. Elaborazione Perleuve con Mappe";
    }

    /// <summary>
    /// Il clima dell'annata e delle precedenti con le scelte del consulente (periodo, prima annata, vigneto stazione); null se
    /// l'annata non è completa o le precedenti sono meno di 5.
    /// </summary>
    public static Clima? LeggiClima(MeteoReportFineStagioneDto? meteo, int annata, ImpostazioniReport2? impostazioni = null)
    {
        if (meteo is null || meteo.Giorni.Count == 0)
            return null;
        var scelte = impostazioni ?? ImpostazioniReport2.Predefinite;
        var giorni = ClimaReport2.Giorni(meteo, out var vigneti, scelte.VignetoMeteo);
        var annate = ClimaReport2.Annate(giorni, scelte.Periodo).Where(a => scelte.PrimaAnnata is not { } p || a.Anno >= p).ToList();
        if (annate.FirstOrDefault(a => a.Anno == annata) is not { } corrente)
            return null;
        var precedenti = annate.Where(a => a.Anno < annata).ToList();
        if (precedenti.Count < AnnateMinime)
            return null;
        var mesi = ClimaReport2.Mesi(giorni, 3, 9).Where(m => scelte.PrimaAnnata is not { } p || m.Anno >= p).ToList();
        return new Clima(annata, corrente, precedenti, annate.Where(a => a.Anno <= annata).ToList(), mesi, vigneti, meteo.Snapshot,
            scelte.Periodo, scelte.NomeStazione, giorni);
    }

    public static SlidePronta PassaggioAnnata(Clima? clima, int annata) => new(9, Sezione(9, "slide racconto passaggio",
        "  <div class=\"numero\"></div>\n  <div class=\"etichetta\">Osservare</div>\n" + $"  <h1>L'annata {annata}</h1>\n" +
        (clima is null
            ? "  <p class=\"sottotitolo\">Il clima della stagione, le fasi della vite e gli eventi estremi.</p>"
            : $"  <p class=\"sottotitolo\">Il clima della stagione a confronto con {N(clima.Precedenti.Count)} annate ({clima.Serie}): temperature, piogge e giornate calde.</p>"),
        "", "Apre la sezione sul clima. Il numero grande si scrive da solo."), new Dictionary<string, object>(), null);

    private static string Posizione(IReadOnlyList<AnnataClima> tutte, Func<AnnataClima, double> valore, AnnataClima corrente, string piuAlto, string piuBasso)
    {
        var v = valore(corrente);
        if (tutte.All(a => valore(a) <= v))
            return $" · {piuAlto} su {N(tutte.Count)} annate";
        if (tutte.All(a => valore(a) >= v))
            return $" · {piuBasso} su {N(tutte.Count)} annate";
        return "";
    }

    /// <summary>Chiave della seconda «annata in numeri» (secondo periodo di confronto, task #513) fra le slide automatiche.</summary>
    public const int AnnataInNumeriSecondoPeriodo = 1010;

    /// <summary>
    /// Slide 10: sei numeri dell'annata contro la media delle annate precedenti (i sei del report Soldera). Con due periodi di
    /// confronto (<paramref name="fineNelTitolo"/>) esce una volta per periodo e il titolo dice fino a quando.
    /// </summary>
    public static SlidePronta AnnataInNumeri(Clima c, bool fineNelTitolo = false)
    {
        var a = c.Corrente;
        double M(Func<AnnataClima, double> f) => c.Precedenti.Average(f);
        var agosti = c.Precedenti.Select(x => x.TMaxAgosto).OfType<double>().ToList();
        var kpi = new List<string>
        {
            Kpi(N(a.GradiGiorno), "", "gradi giorno (base 10&nbsp;°C, sulle temperature medie giornaliere)", $"media {N(M(x => x.GradiGiorno))}" + Posizione(c.Tutte, x => x.GradiGiorno, a, "il più alto", "il più basso")),
            Kpi(N(a.Giorni35LugAgo), "", "giornate con massima di almeno 35&nbsp;°C in luglio e agosto", $"media {N(M(x => x.Giorni35LugAgo))}" + Posizione(c.Tutte, x => x.Giorni35LugAgo, a, "il valore più alto", "il valore più basso")),
            Kpi(N(a.Notti20LugAgo), "", "notti con minima di almeno 20&nbsp;°C in luglio e agosto", $"media {N(M(x => x.Notti20LugAgo))}" + Posizione(c.Tutte, x => x.Notti20LugAgo, a, "il valore più alto", "il valore più basso")),
            a.TMaxAgosto is { } ago
                ? Kpi(N(ago, 1), "°C", "media delle temperature massime di agosto", agosti.Count > 0 ? $"media {N(agosti.Average(), 1)}&nbsp;°C" : "")
                : Kpi("n.d.", "", "media delle temperature massime di agosto", "agosto senza dati"),
            Kpi(N(a.Pioggia), "mm", $"di pioggia {c.PeriodoTesto}", $"media {N(M(x => x.Pioggia))} mm" + Posizione(c.Tutte, x => x.Pioggia, a, "la più alta", "la più bassa")),
            Kpi(N(a.PioggiaLugAgo), "mm", "di pioggia in luglio e agosto", $"media {N(M(x => x.PioggiaLugAgo))} mm"),
        };
        var titolo = fineNelTitolo ? $"L'annata {c.Annata} in numeri, {c.PeriodoTesto}" : $"L'annata {c.Annata} in numeri";
        var corpo = "  <div class=\"sezione\">Osservare · il clima</div>\n" + $"  <h1>{titolo}</h1>\n" +
            $"  <p class=\"sotto\">{(c.NomeStazione is { Length: > 0 } st ? $"Stazione {H(st)}" : "Meteo dei vigneti dell'azienda")}, {c.PeriodoTesto}: il {c.Annata} contro la media delle annate {c.Serie}.</p>\n" +
            "  <div class=\"corpo\" style=\"margin-top:24px\">\n    <div class=\"kpi-griglia\" style=\"grid-template-columns:repeat(3,1fr)\">\n" +
            string.Join("\n", kpi) + "\n    </div>\n  </div>";
        return new(10, Sezione(10, "slide", corpo, c.Fonte,
            "Sei numeri che dicono il carattere dell'annata, ognuno con la media delle annate precedenti complete. Sono i sei del report Soldera: il kit chiede di sceglierli in base ai punti salienti dell'annata, quindi il consulente può cambiarli. Gradi giorno = somma di (media giornaliera - 10 °C) quando positiva. Prima di usarli, confrontare con la stazione regionale più vicina (regole del kit)."),
            new Dictionary<string, object>(), c.Fonte);
    }

    /// <summary>Slide 11: un punto per annata (pioggia, temperatura media, giornate oltre 30 °C).</summary>
    public static SlidePronta AnnateABolle(Clima c)
    {
        var maxX = c.Tutte.Max(a => a.Pioggia);
        var minY = c.Tutte.Min(a => a.TMedia);
        var maxY = c.Tutte.Max(a => a.TMedia);
        var dati = new Dictionary<string, object>
        {
            ["bolleAnnate"] = new
            {
                tipo = "bolle", w = 1000, h = 540, evidenzia = c.Annata.ToString(CultureInfo.InvariantCulture), medie = true,
                x = new { unita = $"Pioggia {c.PeriodoTesto} (mm)", min = 0, max = Math.Ceiling(maxX / 50) * 50 + 50, passo = 50 },
                y = new { unita = "Media delle T medie giornaliere (°C)", min = Math.Floor(minY * 2) / 2 - 0.5, max = Math.Ceiling(maxY * 2) / 2 + 0.5, passo = 1 },
                punti = c.Tutte.Select(a => new { nome = a.Anno.ToString(CultureInfo.InvariantCulture), x = R(a.Pioggia), y = R(a.TMedia, 2), r = a.Giorni30 }).ToArray(),
            },
        };
        // Come nel modello: grafico su 2,3 parti e testo di fianco. A tutta larghezza il disegno (largo 1000, alto 540, scalato sulla
        // larghezza) diventa più alto della slide e l'asse in basso finisce sulla fonte (PDF di Mirafiore 2026, 16/12).
        var a = c.Corrente;
        double M(Func<AnnataClima, double> f) => c.Precedenti.Average(f);
        var corpo = "  <div class=\"sezione\">Osservare · il clima</div>\n" + $"  <h1>Il {c.Annata} a confronto con le annate {c.Serie}</h1>\n" +
            "  <div class=\"corpo\" style=\"gap:36px;margin-top:18px\">\n" +
            "    <div class=\"grafico\" style=\"flex:2.3\"><div class=\"g\" data-grafico=\"bolleAnnate\"></div></div>\n" +
            "    <div style=\"flex:1;align-self:center;display:flex;flex-direction:column;gap:20px\">\n" +
            $"      <p>Il {c.Annata}: media delle temperature medie giornaliere di <b>{N(a.TMedia, 1)}&nbsp;°C</b> contro {N(M(x => x.TMedia), 1)} e <b>{N(a.Giorni30)} giorni</b> con massima di almeno 30&nbsp;°C contro {N(M(x => x.Giorni30))}.</p>\n" +
            $"      <p>Pioggia {c.PeriodoTesto}: <b>{N(a.Pioggia)} mm</b> contro {N(M(x => x.Pioggia))}.</p>\n" +
            $"      <p class=\"minore\">Ogni bolla è un'annata. In verticale la media delle temperature medie giornaliere del periodo (non delle massime). Dimensione della bolla: giorni con massima di almeno 30&nbsp;°C. Linee tratteggiate: medie delle annate {c.Serie}.</p>\n" +
            "    </div>\n  </div>";
        return new(11, Sezione(11, "slide", corpo, c.Fonte,
            "Ogni punto è un'annata: a destra le più piovose, in alto le più calde, più grande se ha avuto più giornate sopra 30 °C. Le linee tratteggiate sono le medie delle annate precedenti. Le etichette che si sovrappongono si spostano con DATI.bolleAnnate.posizioni."),
            dati, c.Fonte);
    }

    private static object?[] MediaMesi(Clima c, IEnumerable<int> mesi, Func<MeseClima, double?> f, int decimali)
    {
        var anni = c.Precedenti.Select(a => a.Anno).ToHashSet();
        return mesi.Select(m =>
        {
            var valori = c.Mesi.Where(x => x.Mese == m && anni.Contains(x.Anno)).Select(f).OfType<double>().ToList();
            return valori.Count == 0 ? null : (object)R(valori.Average(), decimali);
        }).ToArray();
    }

    private static object?[] MesiAnnata(Clima c, IEnumerable<int> mesi, Func<MeseClima, double?> f, int decimali) =>
        mesi.Select(m => c.Mesi.FirstOrDefault(x => x.Anno == c.Annata && x.Mese == m) is { } x && f(x) is { } v ? (object)R(v, decimali) : null).ToArray();

    /// <summary>
    /// Quante annate al massimo nelle colonne dei gradi giorno: con di più (storico dal 1984) colonne, valori e anni dell'asse
    /// diventano illeggibili (Giovanni, 16/12). La media tratteggiata resta su tutte le annate precedenti.
    /// </summary>
    public const int MassimoAnnateColonne = 15;

    /// <summary>Slide 12: gradi giorno per annata (media tratteggiata) e media delle massime mese per mese contro la media.</summary>
    public static SlidePronta GradiGiorno(Clima c)
    {
        int[] mesi = [3, 4, 5, 6, 7, 8];
        var media = R(c.Precedenti.Average(a => a.GradiGiorno));
        var colonne = c.Tutte.TakeLast(MassimoAnnateColonne).ToList();
        var dati = new Dictionary<string, object>
        {
            ["gradiGiorno"] = new
            {
                tipo = "barre", unita = "Gradi giorno (°C giorno)", w = 1000, h = 520,
                categorie = colonne.Select(a => a.Anno.ToString(CultureInfo.InvariantCulture)).ToArray(),
                serie = new[] { new { nome = "Gradi giorno", valori = colonne.Select(a => R(a.GradiGiorno)).ToArray() } },
                evidenzia = c.Annata.ToString(CultureInfo.InvariantCulture), media,
                legenda = new[] { new[] { c.Annata.ToString(CultureInfo.InvariantCulture), V }, new[] { "annate precedenti", G } },
                notaLegenda = $"tratteggio: media delle annate {c.Serie}, {N(media)}",
            },
            ["tmaxMese"] = new
            {
                tipo = "linee", unita = "Media delle T massime (°C)", w = 640, h = 480,
                categorie = mesi.Select(m => Mesi[m - 1]).ToArray(),
                serie = new object[]
                {
                    new { nome = $"media annate {c.Serie}", valori = MediaMesi(c, mesi, m => m.TMax, 1), colore = G, etichette = true, sotto = true },
                    new { nome = c.Annata.ToString(CultureInfo.InvariantCulture), valori = MesiAnnata(c, mesi, m => m.TMax, 1), colore = V, etichette = true },
                },
            },
        };
        var corpo = "  <div class=\"sezione\">Osservare · il clima</div>\n  <h1>Gradi giorno e temperature massime</h1>\n" +
            "  <div class=\"corpo\" style=\"gap:44px;margin-top:22px\">\n" +
            $"    <div class=\"grafico\" style=\"flex:1.35\"><h3>Gradi giorno {c.PeriodoTesto}, {colonne[0].Anno}-{c.Annata} (sulle temperature medie giornaliere)</h3><div class=\"g\" data-grafico=\"gradiGiorno\"></div></div>\n" +
            "    <div class=\"grafico\" style=\"flex:1\"><h3>Media delle temperature massime giornaliere, mese per mese</h3><div class=\"g\" data-grafico=\"tmaxMese\"></div></div>\n  </div>";
        return new(12, Sezione(12, "slide", corpo, c.Fonte,
            $"Somma termica di ogni annata con la media tratteggiata (gradi giorno base 10 °C sulle temperature medie giornaliere, stesso periodo per tutte le annate; colonne delle ultime {MassimoAnnateColonne} annate al massimo, media su tutte le annate precedenti complete) e, mese per mese, la media delle temperature massime giornaliere contro la media delle annate precedenti complete."),
            dati, c.Fonte);
    }

    /// <summary>Slide 13: temperatura media e pioggia mese per mese, marzo-settembre, contro la media.</summary>
    public static SlidePronta? MesePerMese(Clima c)
    {
        int[] mesi = [3, 4, 5, 6, 7, 8, 9];
        var anno = c.Annata.ToString(CultureInfo.InvariantCulture);
        var dati = new Dictionary<string, object>
        {
            ["tmedMese"] = new
            {
                tipo = "linee", unita = "Media delle T medie (°C)", w = 700, h = 470,
                categorie = mesi.Select(m => Mesi[m - 1]).ToArray(),
                serie = new object[]
                {
                    new { nome = $"media annate {c.Serie}", valori = MediaMesi(c, mesi, m => m.TMed, 1), colore = G, etichette = true, sotto = true },
                    new { nome = anno, valori = MesiAnnata(c, mesi, m => m.TMed, 1), colore = V, etichette = true },
                },
            },
            ["pioggiaMese"] = new
            {
                tipo = "barre", unita = "Pioggia (mm)", w = 700, h = 470, dimValori = 15,
                categorie = mesi.Select(m => Mesi[m - 1]).ToArray(),
                serie = new object[]
                {
                    new { nome = anno, valori = MesiAnnata(c, mesi, m => m.Pioggia, 0), colore = V },
                    new { nome = $"media annate {c.Serie}", valori = MediaMesi(c, mesi, m => m.Pioggia, 0), colore = G },
                },
            },
        };
        var corpo = "  <div class=\"sezione\">Osservare · il clima</div>\n  <h1>Temperature e piogge mese per mese</h1>\n" +
            "  <div class=\"corpo\" style=\"gap:44px;margin-top:22px\">\n" +
            "    <div class=\"grafico\" style=\"flex:1\"><h3>Media delle temperature medie giornaliere, mese per mese</h3><div class=\"g\" data-grafico=\"tmedMese\"></div></div>\n" +
            "    <div class=\"grafico\" style=\"flex:1\"><h3>Pioggia mensile</h3><div class=\"g\" data-grafico=\"pioggiaMese\"></div></div>\n  </div>";
        return new(13, Sezione(13, "slide", corpo, c.Fonte,
            "La stagione mese per mese contro la media delle annate precedenti complete. È opzionale: si tiene se non ripete la slide 12."),
            dati, c.Fonte);
    }

    /// <summary>Slide 16: giornate con massima ≥ 30 °C e notti con minima ≥ 20 °C per mese, aprile-settembre.</summary>
    public static SlidePronta GiornateCalde(Clima c)
    {
        int[] mesi = [4, 5, 6, 7, 8, 9];
        var dati = new Dictionary<string, object>
        {
            ["giornateCalde"] = new
            {
                tipo = "barre", unita = "Giorni (n°)", w = 760, h = 470, larghezzaBarra = 44,
                categorie = mesi.Select(m => Mesi[m - 1]).ToArray(),
                serie = new object[]
                {
                    new { nome = "massima di almeno 30 °C", valori = MesiAnnata(c, mesi, m => m.Giorni30, 0), colore = V },
                    new { nome = "minima di almeno 20 °C", valori = MesiAnnata(c, mesi, m => m.Notti20, 0), colore = L },
                },
            },
        };
        var medie30 = MediaMesi(c, [7, 8], m => m.Giorni30, 0);
        var corpo = "  <div class=\"sezione\">Osservare · il clima</div>\n  <h1>Giornate calde e notti calde per mese</h1>\n" +
            "  <div class=\"corpo\" style=\"gap:44px;margin-top:22px\">\n" +
            $"    <div class=\"grafico\" style=\"flex:1.4\"><h3>Giorni per mese nel {c.Annata}</h3><div class=\"g\" data-grafico=\"giornateCalde\"></div></div>\n" +
            "    <div style=\"flex:.8;display:flex;flex-direction:column;gap:14px;justify-content:center\">\n" +
            $"      <div class=\"riquadro\"><div class=\"etichetta\">Luglio e agosto</div><p>{N(c.Corrente.Giorni35LugAgo)} giornate con massima di almeno 35 °C e {N(c.Corrente.Notti20LugAgo)} notti con minima di almeno 20 °C.</p></div>\n" +
            (medie30.All(x => x is not null)
                ? $"      <div class=\"riquadro\"><div class=\"etichetta\">La media {c.Serie}</div><p>Giornate con massima di almeno 30 °C: {N(Convert.ToDouble(medie30[0], It))} a luglio, {N(Convert.ToDouble(medie30[1], It))} ad agosto.</p></div>\n"
                : "") +
            "    </div>\n  </div>";
        return new(16, Sezione(16, "slide", corpo, c.Fonte,
            "Quante giornate calde (massima di almeno 30 °C) e quante notti calde (minima di almeno 20 °C) ci sono state mese per mese. Si toglie se l'estate è nella norma."),
            dati, c.Fonte);
    }

    // ---------------------------------------------------------------- I. Appendice

    /// <summary>Una fonte senza «Elaborazione Perleuve con Mappe» in fondo (scritto una volta sola nella slide delle fonti).</summary>
    public static string SenzaElaborazione(string fonte)
    {
        var f = fonte.Trim().TrimEnd('.');
        foreach (var coda in new[] { "Elaborazione Perleuve con Mappe" })
            while (f.EndsWith(coda, StringComparison.Ordinal))
                f = f[..^coda.Length].TrimEnd(' ', '.', ';', ',', '·');
        return f.Replace("Elaborazione Perleuve con Mappe; ", "", StringComparison.Ordinal);
    }

    /// <summary>Slide 81: le fonti delle slide automatiche; i documenti della consulenza li aggiunge il consulente.</summary>
    public static SlidePronta Fonti(string azienda, int annata, IEnumerable<string> fontiAutomatiche)
    {
        // Task #513 (PDF di Satta: il testo usciva dal fondo pagina): «Elaborazione Perleuve con Mappe» una volta sola in fondo,
        // righe uguali una volta, carattere più piccolo (.compatta in AdattaTesti); niente segnaposto dei documenti al cliente.
        var fonti = fontiAutomatiche.Select(SenzaElaborazione).Where(f => f.Length > 0).Distinct().Select(f => $"    <p>{f}.</p>");
        var corpo = "  <div class=\"sezione\">Appendice</div>\n  <h1 style=\"font-size:40px\">Fonti dei dati</h1>\n  <div class=\"fonti-lista compatta\" style=\"margin-top:18px\">\n" +
            $"    <h4>Dati di campo e meteo, {H(azienda)} {annata}</h4>\n" + string.Join("\n", fonti) +
            "\n    <p>Tutte le elaborazioni: Perleuve con Mappe.</p>\n  </div>";
        return new(81, Sezione(81, "slide", corpo, "Fonti delle slide automatiche: Mappe. Documenti: il consulente",
            "Elenco completo delle fonti. Le righe dei dati le scrive Mappe dalle slide automatiche tenute; documenti della consulenza, dati non Perleuve e riferimenti tecnici li aggiunge il consulente.", appendice: true),
            new Dictionary<string, object>(), null);
    }
}
