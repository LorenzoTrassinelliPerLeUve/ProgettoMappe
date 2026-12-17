using System.Globalization;
using ProgettoMappe.Contracts;
using ProgettoMappe.Web.IndiceBigot;
using ProgettoMappe.Web.ReportFineStagione;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>Le slide automatiche su fenologia, Indice Bigot e mal dell'esca (giro 2 della #444), sui calcoli già in Mappe.</summary>
public static partial class SlideAutomatiche2
{
    /// <summary>Tipo di rilievo del mal dell'esca (come <see cref="CalcoloSanitaReport.MalDellEsca"/>): NrOrgani = piante controllate.</summary>
    public const int TipoEsca = 9;

    private static readonly string[] NomiFasi = ["Germogliamento", "Fioritura", "Invaiatura"];

    private static string Anno(int a) => a.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Slide 18: giorno medio di germogliamento, fioritura e invaiatura nell'annata, l'anno prima e la media dei 10 anni prima
    /// (<see cref="CalcoloSanitaReport.Fenologia"/>: giorno medio per vigneto e anno dello snapshot, su 366 giorni come Qlik).
    /// Null senza le fasi dell'annata o senza un confronto.
    /// </summary>
    public static SlidePronta? Fenologia(CampoReportFineStagioneDto? campo, int annata)
    {
        if (campo?.Sanita?.Fasi is not { Count: > 0 })
            return null;
        var fasi = CalcoloSanitaReport.Fenologia(campo, annata).Where(f => f.Fase <= 3).OrderBy(f => f.Fase).ToList();
        if (fasi.Count(f => f.Annata is not null) < 2 || fasi.All(f => f.AnnataPrima is null && f.Media10 is null))
            return null;
        string? D(double? g) => g is { } v ? CalcoloSanitaReport.GiornoMese(v) : null;
        var annate = new List<object> { new { nome = Anno(annata), date = fasi.Select(f => D(f.Annata)).ToArray(), colore = V } };
        if (fasi.Any(f => f.AnnataPrima is not null))
            annate.Add(new { nome = Anno(annata - 1), date = fasi.Select(f => D(f.AnnataPrima)).ToArray(), colore = L });
        if (fasi.Any(f => f.Media10 is not null))
            annate.Add(new { nome = "media dei 10 anni prima", date = fasi.Select(f => D(f.Media10)).ToArray(), colore = G });
        var ultima = fasi.Select(f => f.Annata ?? f.AnnataPrima ?? f.Media10 ?? 0).Max();
        var dati = new Dictionary<string, object>
        {
            ["fenologia"] = new
            {
                tipo = "fenologia", da = "15/03", a = ultima > 244 ? "30/09" : "31/08", w = 820, h = 360,
                fasi = fasi.Select(f => NomiFasi[f.Fase - 1]).ToArray(), annate,
            },
        };
        var righe = string.Join("\n", fasi.Select(f =>
            $"        <tr class=\"evid\"><td>{NomiFasi[f.Fase - 1]}</td><td class=\"n\">{D(f.Annata) ?? "n.r."}</td><td class=\"n\">{D(f.AnnataPrima) ?? "n.r."}</td><td class=\"n\">{D(f.Media10) ?? "n.r."}</td></tr>"));
        var corpo = "  <div class=\"sezione\">Osservare · la fenologia</div>\n  <h1>Le fasi della vite a confronto con gli anni precedenti</h1>\n" +
            "  <div class=\"corpo\" style=\"gap:44px;margin-top:18px\">\n" +
            "    <div class=\"grafico\" style=\"flex:1.2\"><h3>Data media delle fasi (media dei vigneti)</h3><div class=\"g\" data-grafico=\"fenologia\"></div></div>\n" +
            "    <div style=\"flex:1;display:flex;flex-direction:column;gap:14px;justify-content:center\">\n      <table class=\"tab\">\n" +
            $"        <tr><th>Fase (media dei vigneti)</th><th class=\"n\">{annata}</th><th class=\"n\">{annata - 1}</th><th class=\"n\">10 anni prima</th></tr>\n" +
            righe + "\n      </table>\n    </div>\n  </div>";
        var fonte = $"Rilievi BBCH 4Grapes dell'azienda: giorno medio di ogni fase per vigneto e anno, media dei vigneti (copia dei dati di Mappe). Elaborazione Perleuve con Mappe";
        return new(18, Sezione(18, "slide", corpo, fonte,
            "Date medie delle fasi dai rilievi BBCH, calcolate come nel report di fine stagione di Mappe (stessa regola di Qlik). n.r. = fase non rilevata. Il consulente aggiunge che cosa ha voluto dire l'anticipo o il ritardo per la gestione."),
            dati, fonte);
    }

    /// <summary>
    /// Slide 31: i vigneti con l'Indice Bigot più alto nell'annata (solo vigneti con i 9 parametri, come i KPI di Qlik) e la
    /// media aziendale **pesata sugli ettari** dei vigneti completi (regola di Giovanni del 17/12, come Qlik), con le due annate prima.
    /// Null senza indice nell'annata.
    /// </summary>
    public static SlidePronta? IndiceBigot(IndiceBigotReportDto? indice, int annata)
    {
        if (indice is not { Pronto: true })
            return null;
        var righe = indice.Righe.Where(r => r.IdSubVigneto is null && r.Anno == annata).ToList();
        var completi = CalcoloIndiceBigot.Indici(righe).Where(i => i.Completo).OrderByDescending(i => i.Punteggio).ToList();
        if (completi.Count == 0)
            return null;
        var superfici = indice.Vigneti.ToDictionary(v => v.Id, v => v.Superficie);
        var kpi = CalcoloIndiceBigot.Kpi(righe, superfici, annata);
        var nomi = indice.Vigneti.ToDictionary(v => v.Id, v => v.Nome);
        var migliori = completi.Take(12).ToList();
        var etichette = migliori.Select(i => nomi.GetValueOrDefault(i.Id, $"Vigneto {i.Id}")).ToList();
        var valori = migliori.Select(i => R(i.Punteggio, 1)).ToList();
        var colori = migliori.Select(_ => V).ToList();
        // Media aziendale PONDERATA sugli ettari (Giovanni, riunione del 17/12: «un vigneto piccolo con 93 vale meno di uno grande con
        // 92»); senza superfici, la semplice. Anche le due annate prima, sui loro vigneti completi.
        var media = kpi.MediaPesata ?? completi.Average(i => i.Punteggio);
        var prima = Enumerable.Range(1, 2).Select(d => annata - d)
            .Select(a => (Anno: a, Media: CalcoloIndiceBigot.Kpi(indice.Righe.Where(r => r.IdSubVigneto is null && r.Anno == a).ToList(), superfici, a).MediaPesata))
            .Where(x => x.Media is not null).ToList();
        etichette.Add($"Media aziendale ({N(completi.Count)} vigneti)");
        valori.Add(R(media, 1));
        colori.Add(G);
        var dati = new Dictionary<string, object>
        {
            ["indiceBigot"] = new
            {
                tipo = "barreH", unita = "Indice Bigot (punti)", w = 900, altezzaRiga = 34, max = 100, passo = 20, decimali = 1,
                etichette, valori, colori,
                legenda = new[] { new[] { $"i {migliori.Count} vigneti migliori", V }, new[] { "media aziendale pesata sugli ettari", G } },
            },
        };
        var corpo = "  <div class=\"sezione\">Osservare · il vigneto</div>\n" + $"  <h1>L'Indice Bigot {annata}</h1>\n" +
            "  <div class=\"corpo\" style=\"gap:40px\">\n    <div class=\"kpi-griglia\" style=\"grid-template-columns:1fr;flex:.45;gap:16px\">\n" +
            Kpi(N(media, 1), "", "punti, media aziendale",
                $"pesata sugli ettari dei {N(completi.Count)} vigneti con tutti i 9 parametri, su {N(kpi.VignetiConIndice)} con almeno un parametro" +
                (prima.Count > 0 ? " · " + string.Join(" · ", prima.Select(p => $"{p.Anno}: {N(p.Media!.Value, 1)}")) : "")) +
            "\n    </div>\n" +
            "    <div class=\"grafico\" style=\"flex:1.5\"><h3>I vigneti con l'indice più alto</h3><div class=\"g\" data-grafico=\"indiceBigot\"></div></div>\n  </div>";
        var fonte = $"Indice Bigot 4Grapes {annata} (VistaIndicePerParametro{(indice.Snapshot is { } s ? $", dati al {s:dd/MM/yyyy}" : "")}): solo vigneti con tutti i 9 parametri. Elaborazione Perleuve con Mappe";
        return new(31, Sezione(31, "slide", corpo, fonte,
            "Indice = somma dei punteggi dei 9 parametri, come la pagina Indice Bigot di Mappe e Qlik. I punteggi con meno parametri non sono confrontabili e restano fuori. Il consulente dice perché questi vigneti sono i migliori."),
            dati, fonte);
    }

    /// <summary>Piante controllate e piante con sintomi di esca per vigneto e anno (tipo 9 + collezione).</summary>
    private static Dictionary<(int Vigneto, int Anno), (double Controllate, double Sintomi)> Esca(CampoReportFineStagioneDto campo)
    {
        var controllate = (campo.Rilievi ?? []).Where(r => r.TipoRilievo == TipoEsca)
            .GroupBy(r => (r.IdVigneto, r.Anno)).ToDictionary(g => g.Key, g => g.Sum(r => r.NrOrgani ?? 0));
        var sintomi = (campo.Collezione ?? []).Where(c => c.Valore > 0)
            .GroupBy(c => (c.IdVigneto, c.Anno)).ToDictionary(g => g.Key, g => g.Sum(c => c.NumOrgani));
        // Un anno senza nessuna collezione non ha un censimento leggibile (piante contate ma valori non registrati): fuori, non 0%.
        var anniConCollezione = (campo.Collezione ?? []).Select(c => c.Anno).ToHashSet();
        return controllate.Where(c => c.Value > 0 && anniConCollezione.Contains(c.Key.Anno))
            .ToDictionary(c => c.Key, c => (c.Value, sintomi.GetValueOrDefault(c.Key)));
    }

    /// <summary>
    /// Le piante per vigneto e anno: dal censimento di luglio (<see cref="CensimentiEsca"/>) se c'è per l'annata, altrimenti dalla
    /// collezione sommata per anno. <c>Luglio</c> dice quale; <c>Date</c> = giorni del censimento dell'annata («14-15 luglio»).
    /// </summary>
    private static (Dictionary<(int Vigneto, int Anno), (double Controllate, double Sintomi)> Dati, bool Luglio, string? Date) EscaScelta(
        CampoReportFineStagioneDto campo, IReadOnlyList<CensimentoEsca>? censimenti, int annata)
    {
        var dell = (censimenti ?? []).Where(c => c.Anno == annata).ToList();
        if (dell.Count == 0)
            return (Esca(campo), false, null);
        var primo = dell.Min(c => c.Primo);
        var ultimo = dell.Max(c => c.Ultimo);
        var date = primo == ultimo ? $"{primo.Day} luglio" : $"{primo.Day}-{ultimo.Day} luglio";
        return (censimenti!.ToDictionary(c => (c.IdVigneto, c.Anno), c => (c.Piante, c.Sintomi)), true, date);
    }

    /// <summary>Slide 49: % aziendale di piante con sintomi per anno. Null senza censimento nell'annata.</summary>
    public static SlidePronta? EscaStorico(CampoReportFineStagioneDto? campo, int annata, IReadOnlyList<CensimentoEsca>? censimenti = null)
    {
        if (campo is null)
            return null;
        var (esca, luglio, date) = EscaScelta(campo, censimenti, annata);
        var anni = esca.Keys.Select(k => k.Anno).Where(a => a <= annata).Distinct().Order().ToList();
        if (!anni.Contains(annata))
            return null;
        double Perc(int anno)
        {
            var dell = esca.Where(e => e.Key.Anno == anno).Select(e => e.Value).ToList();
            return dell.Sum(e => e.Sintomi) / dell.Sum(e => e.Controllate) * 100;
        }
        var corrente = esca.Where(e => e.Key.Anno == annata).ToList();
        var dati = new Dictionary<string, object>
        {
            ["escaStorico"] = new
            {
                tipo = "barre", unita = "Piante con sintomi (%)", w = 760, h = 440, suffisso = "%", decimali = 1, larghezzaBarra = 72,
                categorie = anni.Select(Anno).ToArray(),
                serie = new[] { new { nome = "Piante con sintomi", valori = anni.Select(a => R(Perc(a), 2)).ToArray() } },
                evidenzia = Anno(annata),
            },
        };
        var corpo = "  <div class=\"sezione\">Osservare · il mal dell'esca</div>\n" + $"  <h1>Piante con sintomi dal {anni[0]} al {annata}</h1>\n" +
            "  <div class=\"corpo\" style=\"gap:40px\">\n" +
            $"    <div class=\"grafico\" style=\"flex:1.4\"><h3>Piante con sintomi di mal dell'esca{(luglio ? ", censimento di luglio" : "")}, % delle piante osservate</h3><div class=\"g\" data-grafico=\"escaStorico\"></div></div>\n" +
            "    <div class=\"kpi-griglia\" style=\"grid-template-columns:1fr;flex:.6;gap:16px\">\n" +
            Kpi(N(Perc(annata), 2), "%", $"piante con sintomi nel {annata}", $"{N(corrente.Sum(e => e.Value.Sintomi))} su {N(corrente.Sum(e => e.Value.Controllate))} piante osservate") + "\n" +
            Kpi(N(corrente.Count), "", "vigneti censiti", $"su {N(campo.Vigneti.Count)} vigneti dell'azienda") +
            "\n    </div>\n  </div>";
        var fonte = luglio
            ? $"Censimenti di luglio del mal dell'esca in 4Grapes, {anni[0]}-{annata} ({annata}: {date}): piante con sintomi sulle piante osservate. Elaborazione Perleuve con Mappe"
            : $"Censimenti del mal dell'esca in 4Grapes, {anni[0]}-{annata}, tutti i rilievi dell'anno: piante con sintomi (tutti i valori della collezione sopra 0) sulle piante osservate. Elaborazione Perleuve con Mappe";
        return new(49, Sezione(49, "slide", corpo, fonte,
            "Percentuale aziendale di piante con sintomi per anno, dai censimenti di 4Grapes (somma delle piante con sintomi sulla somma delle piante osservate). Gli anni in cui si sono censiti vigneti diversi non sono del tutto confrontabili: il consulente lo dice. Le piante con esca si sommano alle fallanze nella superficie improduttiva."),
            dati, fonte);
    }

    /// <summary>Slide 50: i vigneti con più piante sintomatiche nell'annata (i primi 10, gli altri in media).</summary>
    public static SlidePronta? EscaVigneti(CampoReportFineStagioneDto? campo, int annata, IReadOnlyList<CensimentoEsca>? censimenti = null)
    {
        if (campo is null)
            return null;
        var nomi = campo.Vigneti.ToDictionary(v => v.IdVigneto, v => v.Nome);
        var (esca, luglio, date) = EscaScelta(campo, censimenti, annata);
        var perVigneto = esca.Where(e => e.Key.Anno == annata)
            .Select(e => (Nome: nomi.GetValueOrDefault(e.Key.Vigneto, $"Vigneto {e.Key.Vigneto}"), e.Value.Controllate, e.Value.Sintomi,
                Perc: e.Value.Sintomi / e.Value.Controllate * 100))
            .OrderByDescending(x => x.Perc).ThenBy(x => x.Nome).ToList();
        if (perVigneto.Count < 2)
            return null;
        var primi = perVigneto.Take(10).ToList();
        var altri = perVigneto.Skip(10).ToList();
        var etichette = primi.Select(x => x.Nome).ToList();
        var valori = primi.Select(x => R(x.Perc, 2)).ToList();
        if (altri.Count > 0)
        {
            etichette.Add($"Altri {altri.Count} vigneti (media)");
            valori.Add(R(altri.Sum(x => x.Sintomi) / altri.Sum(x => x.Controllate) * 100, 2));
        }
        var dati = new Dictionary<string, object>
        {
            ["escaVigneti"] = new
            {
                tipo = "barreH", unita = "Piante con sintomi (% delle piante osservate)", w = 900, altezzaRiga = 38, decimali = 2, suffisso = "%",
                etichette, valori, evidenzia = Enumerable.Range(0, Math.Min(3, primi.Count)).ToArray(),
            },
        };
        var corpo = "  <div class=\"sezione\">Osservare · il mal dell'esca</div>\n  <h1>I vigneti con più piante sintomatiche</h1>\n" +
            "  <div class=\"corpo\" style=\"gap:40px\">\n" +
            $"    <div class=\"grafico\" style=\"flex:1\"><h3>Piante con sintomi per vigneto, {(luglio ? $"censimento del {date} {annata}" : annata.ToString(CultureInfo.InvariantCulture))}</h3><div class=\"g\" data-grafico=\"escaVigneti\"></div></div>\n  </div>";
        var fonte = $"Censimento {(luglio ? $"di luglio ({date}) " : "")}del mal dell'esca in 4Grapes, {annata}: {N(perVigneto.Count)} vigneti, {N(perVigneto.Sum(x => x.Controllate))} piante osservate. Elaborazione Perleuve con Mappe";
        return new(50, Sezione(50, "slide", corpo, fonte,
            "Percentuale di piante con sintomi per vigneto. In verde scuro i tre più colpiti: sono quelli da cui partire con rimpiazzi e potatura rispettosa. Il consulente sceglie se mostrare tutti i vigneti o solo i più colpiti."),
            dati, fonte);
    }
}
