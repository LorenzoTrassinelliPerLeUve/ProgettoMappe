using System.Globalization;
using ProgettoMappe.Contracts;
using ProgettoMappe.Web.ReportFineStagione;
using ProgettoMappe.Web.Tematismi;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>
/// Le slide automatiche della sanità (giro 5 della #444), dai rilievi di campo dello snapshot (<c>/campo</c>): diffusione =
/// <c>PercDiffusione</c> (% di organi colpiti), intensità = <c>PercIntensita</c>, organi della foglia e del grappolo come il
/// report di fine stagione (<see cref="CalcoloSanitaReport.OrganiFoglia"/>, <see cref="CalcoloSanitaReport.OrganiGrappolo"/>).
/// </summary>
public static partial class SlideAutomatiche2
{
    public const int Peronospora = 12, Oidio = 11, Tignole = 13;

    private static string NomeTipo(CampoReportFineStagioneDto campo, int tipo) =>
        campo.Sanita?.NomiTipi.TryGetValue(tipo, out var n) == true ? TematismiRilievi.TipoBreve(n) ?? n : $"Tipo {tipo}";

    private static List<RilievoFineStagioneDto> RilieviSanita(CampoReportFineStagioneDto campo, int annata) =>
        (campo.Rilievi ?? []).Where(r => r.Anno == annata && r.PercDiffusione is not null
            && (CalcoloSanitaReport.TipiGrappolo.Contains(r.TipoRilievo) || CalcoloSanitaReport.TipiFoglia.Contains(r.TipoRilievo))).ToList();

    private static string Data(DateTime d) => $"{d.Day} {MesiInteri[d.Month - 1]}";

    private const string NotaDiffusione = "Diffusione = organi colpiti sul totale osservato nel rilievo (foglie o grappoli); intensità = superficie colpita.";

    /// <summary>Slide 39: una riga per avversità rilevata: rilievi, rilievi con sintomi, prima comparsa, diffusione media e massima.</summary>
    public static SlidePronta? QuadroSanitario(CampoReportFineStagioneDto? campo, int annata)
    {
        if (campo is null)
            return null;
        var rilievi = RilieviSanita(campo, annata);
        if (rilievi.Count == 0)
            return null;
        var righe = rilievi.GroupBy(r => r.TipoRilievo).Select(g =>
        {
            var conSintomi = g.Where(r => r.PercDiffusione > 0).OrderBy(r => r.Data).ToList();
            var massimo = conSintomi.MaxBy(r => r.PercDiffusione);
            var andamento = conSintomi.Count == 0
                ? "Nessun sintomo nei rilievi"
                : $"Diffusione media {N(conSintomi.Average(r => r.PercDiffusione!.Value), 1)}% nei rilievi con sintomi, massima {N(massimo!.PercDiffusione!.Value, 1)}% il {Data(massimo.Data)}" +
                  (massimo.Organo is { } o && CalcoloSanitaReport.OrganiGrappolo.Contains(o) ? " sui grappoli" : massimo.Organo is not null ? " sulle foglie" : "");
            return (Nome: NomeTipo(campo, g.Key), Rilievi: g.Count(), ConSintomi: conSintomi.Count,
                Prima: conSintomi.Count > 0 ? Data(conSintomi[0].Data) : "-", Andamento: andamento);
        }).OrderByDescending(r => r.Rilievi).Take(9).ToList();
        var tabella = string.Join("\n", righe.Select(r =>
            $"    <tr><td class=\"av\">{H(r.Nome)}</td><td class=\"n\">{N(r.Rilievi)}</td><td class=\"n\"><span class=\"pill\">{N(r.ConSintomi)}</span></td><td>{r.Prima}</td><td>{H(r.Andamento)}</td></tr>"));
        var corpo = "  <div class=\"sezione\">Osservare · la sanità</div>\n" + $"  <h1>Le avversità durante la stagione {annata}</h1>\n" +
            "  <table class=\"tab amp\" style=\"margin-top:20px\">\n    <colgroup><col style=\"width:17%\"><col style=\"width:8%\"><col style=\"width:9%\"><col style=\"width:12%\"><col></colgroup>\n" +
            "    <tr><th>Avversità</th><th class=\"n\">Rilievi</th><th class=\"n\">Con sintomi</th><th>Prima comparsa</th><th>Andamento nella stagione</th></tr>\n" +
            tabella + "\n  </table>";
        var fonte = $"Rilievi 4Grapes {annata}. «Con sintomi»: rilievi con diffusione maggiore di zero. Elaborazione Perleuve con Mappe";
        return new(39, Sezione(39, "slide", corpo, fonte,
            $"Una riga per avversità rilevata, dalla più rilevata. {NotaDiffusione} L'esito a parole (pressione dell'annata, difesa che ha tenuto o no) lo scrive il consulente con il tasto E."),
            new Dictionary<string, object>(), fonte);
    }

    /// <summary>Slide 40-41: diffusione media per settimana (lunedì) su foglie e grappoli di una malattia. Null senza sintomi.</summary>
    public static SlidePronta? Malattia(CampoReportFineStagioneDto? campo, int annata, int tipo)
    {
        if (campo is null)
            return null;
        var rilievi = RilieviSanita(campo, annata).Where(r => r.TipoRilievo == tipo && r.Organo is not null).ToList();
        if (rilievi.Count(r => r.PercDiffusione > 0) == 0)
            return null;
        DateOnly Lunedi(DateTime d) => DateOnly.FromDateTime(d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7)));
        var settimane = rilievi.Select(r => Lunedi(r.Data)).Distinct().Order().ToList();
        object?[] Serie(IReadOnlyList<int> organi) => settimane.Select(s =>
        {
            // Media dei vigneti del massimo di ogni vigneto nella settimana.
            var perVigneto = rilievi.Where(r => Lunedi(r.Data) == s && organi.Contains(r.Organo!.Value)).GroupBy(r => r.IdVigneto)
                .Select(g => g.Max(r => r.PercDiffusione!.Value)).ToList();
            return perVigneto.Count == 0 ? null : (object)R(perVigneto.Average(), 1);
        }).ToArray();
        var numero = tipo == Peronospora ? 40 : 41;
        var chiave = tipo == Peronospora ? "peronospora" : "oidio";
        var nome = NomeTipo(campo, tipo);
        var dati = new Dictionary<string, object>
        {
            [chiave] = new
            {
                tipo = "linee", unita = "Diffusione (%)", w = 860, h = 460, min = 0, unitaX = "Settimana (lunedì)",
                categorie = settimane.Select(s => s.ToString("d/MM", CultureInfo.InvariantCulture)).ToArray(),
                serie = new object[]
                {
                    new { nome = "foglie", valori = Serie(CalcoloSanitaReport.OrganiFoglia), colore = G, etichette = false },
                    new { nome = "grappoli", valori = Serie(CalcoloSanitaReport.OrganiGrappolo), colore = V, etichette = false },
                },
            },
        };
        var vigneti = rilievi.Where(r => r.PercDiffusione > 0).Select(r => r.IdVigneto).Distinct().Count();
        var corpo = "  <div class=\"sezione\">Osservare · la sanità</div>\n" + $"  <h1>{H(nome)} {annata}</h1>\n" +
            "  <div class=\"corpo\" style=\"gap:36px;margin-top:14px\">\n" +
            $"    <div class=\"grafico\" style=\"flex:1.6\"><h3>Diffusione per settimana, media dei vigneti rilevati</h3><div class=\"g\" data-grafico=\"{chiave}\"></div></div>\n" +
            "    <div class=\"kpi-griglia\" style=\"grid-template-columns:1fr;flex:.6;gap:16px\">\n" +
            Kpi(N(vigneti), "", "vigneti con sintomi", $"su {N(rilievi.Select(r => r.IdVigneto).Distinct().Count())} rilevati") + "\n" +
            Kpi(Data(rilievi.Where(r => r.PercDiffusione > 0).Min(r => r.Data)), "", "prima comparsa", $"{N(rilievi.Count)} rilievi nella stagione") +
            "\n    </div>\n  </div>";
        var fonte = $"Rilievi 4Grapes di {H(nome.ToLower(It))}, {annata}: massimo di ogni vigneto nella settimana, media dei vigneti. Elaborazione Perleuve con Mappe";
        return new(numero, Sezione(numero, "slide", corpo, fonte,
            $"Andamento della malattia nella stagione, foglie e grappoli separati. {NotaDiffusione} Il consulente lega i picchi alle piogge e ai trattamenti."),
            dati, fonte);
    }

    /// <summary>
    /// Slide 43: sanità dei grappoli alla vendemmia (rilievi sui grappoli da agosto): un riquadro per avversità (media dei vigneti del
    /// massimo di diffusione e intensità) e i grappoli colpiti per vigneto, impilati per avversità.
    /// </summary>
    public static SlidePronta? SanitaGrappoli(CampoReportFineStagioneDto? campo, int annata)
    {
        if (campo is null)
            return null;
        var rilievi = RilieviSanita(campo, annata).Where(r => r.Data.Month >= 8 && r.Organo is { } o && CalcoloSanitaReport.OrganiGrappolo.Contains(o))
            .ToList();
        if (rilievi.Count == 0)
            return null;
        var perTipo = rilievi.GroupBy(r => r.TipoRilievo).Select(g =>
        {
            var vigneti = g.GroupBy(r => r.IdVigneto).ToList();
            return (Tipo: g.Key, Nome: NomeTipo(campo, g.Key),
                Diffusione: vigneti.Average(v => v.Max(r => r.PercDiffusione!.Value)),
                Intensita: vigneti.Select(v => v.Select(r => r.PercIntensita).OfType<double>().DefaultIfEmpty().Max()).Average(),
                PerVigneto: vigneti.ToDictionary(v => v.Key, v => v.Max(r => r.PercDiffusione!.Value)));
        }).OrderByDescending(t => t.Diffusione).ThenBy(t => t.Nome).ToList();
        var principali = perTipo.Take(4).ToList();
        var nomi = campo.Vigneti.ToDictionary(v => v.IdVigneto, v => v.Nome);
        var vignetiRilevati = rilievi.Select(r => r.IdVigneto).Distinct()
            .OrderByDescending(id => principali.Sum(t => t.PerVigneto.GetValueOrDefault(id))).Take(14).ToList();
        var dati = new Dictionary<string, object>
        {
            // Un pannello per avversità con i nomi interi, a tutta larghezza (task #513: il grafico a colonne era piccolo e illeggibile).
            ["sanitaVigneti"] = PannelliVigneti(vignetiRilevati.Select(id => nomi.GetValueOrDefault(id, $"Vigneto {id}")).ToList(),
                "grappoli colpiti (%)", 0,
                principali.Select((t, i) => (t.Nome, vignetiRilevati.Select(id => (double?)R(t.PerVigneto.GetValueOrDefault(id), 1)).ToArray(),
                    new[] { V, L, G, S }[i])).ToList(), w: 1100, suffisso: "%"),
        };
        var riquadri = string.Join("\n", principali.Select(t =>
            $"      <div class=\"kpi\"><div class=\"sezione\">{H(t.Nome)}</div><div class=\"n\">{N(t.Diffusione, 1)}<small>%</small></div><div class=\"l\">grappoli colpiti</div><div class=\"c\">intensità {N(t.Intensita, 2)}%</div></div>"));
        var corpo = "  <div class=\"sezione\">Osservare · la sanità</div>\n  <h1>La sanità dei grappoli alla vendemmia</h1>\n" +
            // Riquadri a destra (task #513): sopra il grafico gli toglievano metà dell'altezza e le scritte diventavano minuscole.
            "  <div class=\"corpo\" style=\"gap:36px;margin-top:14px\">\n" +
            $"    <div class=\"grafico\" style=\"flex:1.7\"><h3>Grappoli colpiti per vigneto, da agosto {annata}</h3><div class=\"g\" data-grafico=\"sanitaVigneti\"></div></div>\n" +
            "    <div class=\"kpi-griglia\" style=\"grid-template-columns:1fr;flex:.5;gap:14px\">\n" + riquadri + "\n    </div>\n  </div>";
        var fonte = $"Rilievi 4Grapes sui grappoli da agosto {annata}: massimo di ogni vigneto, media dei vigneti rilevati ({N(vignetiRilevati.Count)} nel grafico). Elaborazione Perleuve con Mappe";
        return new(43, Sezione(43, "slide", corpo, fonte,
            $"Lo stato dei grappoli all'arrivo in cantina: le quattro avversità con più grappoli colpiti. {NotaDiffusione} Il consulente aggiunge grandine, scottature e fitotossicità se servono, e la sanità complessiva del raccolto."),
            dati, fonte);
    }

    /// <summary>Slide 45: grappoli colpiti da scottature per vigneto (rilievi delle scottature dello snapshot).</summary>
    public static SlidePronta? Scottature(CampoReportFineStagioneDto? campo, int annata)
    {
        var righe = campo?.ScottatureRilievi.Where(s => s.Anno == annata && s.Diffusione is not null).ToList();
        if (campo is null || righe is null || righe.Count == 0 || righe.All(s => s.Diffusione <= 0))
            return null;
        var nomi = campo.Vigneti.ToDictionary(v => v.IdVigneto, v => v.Nome);
        var perVigneto = righe.GroupBy(s => s.IdVigneto)
            .Select(g => (Nome: nomi.GetValueOrDefault(g.Key, $"Vigneto {g.Key}"), Valore: g.Max(s => s.Diffusione!.Value)))
            .OrderByDescending(x => x.Valore).ThenBy(x => x.Nome).Take(14).ToList();
        var dati = new Dictionary<string, object>
        {
            ["scottature"] = new
            {
                // Barre orizzontali (task #513): i nomi interi stanno a sinistra, mai ruotati né tagliati fuori dalla slide.
                tipo = "barreH", unita = "Grappoli colpiti (%)", w = 860, altezzaRiga = 30, dimEtichette = 17, suffisso = "%", decimali = 1,
                etichette = perVigneto.Select(x => x.Nome).ToArray(),
                valori = perVigneto.Select(x => R(x.Valore, 1)).ToArray(),
                evidenzia = 0, legenda = false,
            },
        };
        var colpiti = righe.Where(s => s.Diffusione > 0).Select(s => s.IdVigneto).Distinct().Count();
        var corpo = "  <div class=\"sezione\">Osservare · la sanità</div>\n" + $"  <h1>Scottature {annata}</h1>\n" +
            "  <div class=\"corpo\" style=\"gap:36px;margin-top:14px\">\n" +
            "    <div class=\"grafico\" style=\"flex:1.6\"><h3>Grappoli con scottature per vigneto, massimo della stagione</h3><div class=\"g\" data-grafico=\"scottature\"></div></div>\n" +
            "    <div class=\"kpi-griglia\" style=\"grid-template-columns:1fr;flex:.6;gap:16px\">\n" +
            Kpi(N(colpiti), "", "vigneti con scottature", $"su {N(righe.Select(s => s.IdVigneto).Distinct().Count())} rilevati") +
            "\n    </div>\n  </div>";
        var fonte = $"Rilievi delle scottature 4Grapes, {annata}: massimo della diffusione per vigneto. Elaborazione Perleuve con Mappe";
        return new(45, Sezione(45, "slide", corpo, fonte,
            "I vigneti con più grappoli scottati. Si toglie se l'estate non ha fatto danni. Il consulente lega le scottature all'esposizione e alla gestione della chioma (defogliature)."),
            dati, fonte);
    }

    /// <summary>Slide 46: catture medie per trappola per settimana, una linea per tipo di monitoraggio (<see cref="CalcoloSanitaReport.VoliTignole"/>).</summary>
    public static SlidePronta? VoliTignole(CampoReportFineStagioneDto? campo, int annata)
    {
        if (campo is null)
            return null;
        var voli = CalcoloSanitaReport.VoliTignole(campo, annata).Where(v => v.Serie.PerSettimana.Count > 0).ToList();
        if (voli.Count == 0)
            return null;
        var settimane = voli.SelectMany(v => v.Serie.PerSettimana.Keys).Distinct().Order().ToList();
        var dati = new Dictionary<string, object>
        {
            ["voliTignole"] = new
            {
                tipo = "linee", unita = "Catture per trappola (n°)", unitaX = "Settimana dell'anno", w = 980, h = 460, min = 0,
                categorie = settimane.Select(s => s.ToString(CultureInfo.InvariantCulture)).ToArray(),
                serie = voli.Select((v, i) => new
                {
                    nome = NomeTipo(campo, v.Tipo),
                    valori = settimane.Select(s => v.Serie.PerSettimana.TryGetValue(s, out var x) ? (object)R(x, 1) : null).ToArray(),
                    colore = new[] { V, G, L, S }[i % 4],
                }).ToArray(),
            },
        };
        var corpo = "  <div class=\"sezione\">Osservare · le tignole</div>\n" + $"  <h1>Voli delle tignole {annata}</h1>\n" +
            "  <div class=\"corpo\" style=\"margin-top:14px\">\n" +
            "    <div class=\"grafico\" style=\"flex:1\"><h3>Catture medie per trappola, per settimana</h3><div class=\"g\" data-grafico=\"voliTignole\"></div></div>\n  </div>";
        var fonte = $"Monitoraggio dei voli in 4Grapes, {annata}: catture per trappola, media dei vigneti per settimana (settimana del report di fine stagione). Elaborazione Perleuve con Mappe";
        return new(46, Sezione(46, "slide", corpo, fonte,
            "I voli delle tignole con le trappole a feromoni. Il consulente aggiunge i danni sui grappoli e la confusione sessuale, se c'è."),
            dati, fonte);
    }
}
