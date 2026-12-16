using ProgettoMappe.Contracts;
using ProgettoMappe.Web.ReportFineStagione;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>Slide 24 e 51 (giro 7 della #444): vigneti che sono ripartiti, esca per tipo di sintomo.</summary>
public static partial class SlideAutomatiche2
{
    /// <summary>
    /// Slide 24: la vigoria (punteggio 1-10) negli anni dei vigneti cresciuti di più dalla prima annata con il rilievo
    /// all'annata (almeno 1 punto, al massimo 6 vigneti). Null se nessun vigneto è cresciuto di un punto.
    /// </summary>
    public static SlidePronta? VignetiRipartiti(CampoReportFineStagioneDto? campo, int annata)
    {
        if (campo is null)
            return null;
        var punteggi = CalcoloVigoriaReport.PerVignetoEAnno(campo.Vigoria).Where(p => p.Key.Anno <= annata).ToList();
        var nomi = campo.Vigneti.ToDictionary(v => v.IdVigneto, v => v.Nome);
        var cresciuti = punteggi.GroupBy(p => p.Key.IdVigneto)
            .Select(g => (Id: g.Key, Primo: g.MinBy(p => p.Key.Anno), Ultimo: g.FirstOrDefault(p => p.Key.Anno == annata)))
            .Where(x => x.Ultimo.Value > 0 && x.Primo.Key.Anno < annata && x.Ultimo.Value - x.Primo.Value >= 1)
            .OrderByDescending(x => x.Ultimo.Value - x.Primo.Value).Take(6).ToList();
        if (cresciuti.Count == 0)
            return null;
        var anni = punteggi.Where(p => cresciuti.Any(c => c.Id == p.Key.IdVigneto)).Select(p => p.Key.Anno).Distinct().Order().ToList();
        string[] colori = [V, L, "#3B5C1E", G, S, "#C6E29E"];
        var dati = new Dictionary<string, object>
        {
            ["vigoriaVigneti"] = new
            {
                tipo = "linee", unita = "Vigoria visiva (classe 1-10)", w = 800, h = 500, min = 0, max = 10, passo = 2,
                categorie = anni.Select(Anno).ToArray(),
                serie = cresciuti.Select((c, i) => new
                {
                    nome = nomi.GetValueOrDefault(c.Id, $"Vigneto {c.Id}"),
                    valori = anni.Select(a => punteggi.Where(p => p.Key.IdVigneto == c.Id && p.Key.Anno == a).Select(p => (object?)R(p.Value, 1)).FirstOrDefault()).ToArray(),
                    colore = colori[i],
                }).ToArray(),
            },
        };
        var corpo = "  <div class=\"sezione\">Osservare · la vigoria</div>\n  <h1>I vigneti che sono ripartiti</h1>\n" +
            "  <div class=\"corpo\" style=\"gap:36px;margin-top:14px\">\n" +
            $"    <div class=\"grafico\" style=\"flex:1.5\"><h3>Vigoria dei vigneti cresciuti di più, {anni[0]}-{annata}</h3><div class=\"g\" data-grafico=\"vigoriaVigneti\"></div></div>\n" +
            "    <div style=\"flex:.8;display:flex;flex-direction:column;gap:14px;justify-content:center\">\n" +
            "      <div class=\"riquadro\"><div class=\"etichetta\">Che cosa è cambiato</div><p>[Il consulente: concimazione, sovescio o gestione del suolo che ha fatto ripartire questi vigneti.]</p></div>\n" +
            "    </div>\n  </div>";
        var fonte = $"{FonteVigoria}, {anni[0]}-{annata}: i vigneti con la crescita più grande (almeno 1 punto). Elaborazione Perleuve con Mappe";
        return new(24, Sezione(24, "slide", corpo, fonte,
            "I vigneti deboli che sono ripartiti negli anni. Il legame con le scelte di concimazione e di gestione del suolo lo scrive il consulente: Mappe mostra solo la vigoria."),
            dati, fonte);
    }

    /// <summary>Le forme del mal dell'esca, dalla più grave (valori della collezione, nomi del report di fine stagione).</summary>
    private static readonly int[] ValoriSintomi = [100, 60, 50, 40, 30, 10];
    private static readonly string[] ColoriSintomi = ["#1A1A1A", "#3B5C1E", V, L, "#C6E29E", G];

    /// <summary>
    /// Slide 51: piante con sintomi per tipo (colpo apoplettico, tigrature, tralci…) nei vigneti più colpiti dell'annata, impilate
    /// sulla base delle piante osservate. Dalla collezione dell'anno (tutti i censimenti: la collezione per tipo del solo luglio
    /// non è nello snapshot del fine stagione).
    /// </summary>
    public static SlidePronta? EscaSintomi(CampoReportFineStagioneDto? campo, int annata)
    {
        if (campo?.Collezione is not { Count: > 0 })
            return null;
        var piante = (campo.Rilievi ?? []).Where(r => r.TipoRilievo == TipoEsca && r.Anno == annata).GroupBy(r => r.IdVigneto)
            .ToDictionary(g => g.Key, g => g.Sum(r => r.NrOrgani ?? 0));
        var collezione = campo.Collezione.Where(c => c.Anno == annata && c.Valore > 0 && piante.GetValueOrDefault(c.IdVigneto) > 0).ToList();
        if (collezione.Count == 0)
            return null;
        var nomi = campo.Vigneti.ToDictionary(v => v.IdVigneto, v => v.Nome);
        var vigneti = collezione.GroupBy(c => c.IdVigneto).OrderByDescending(g => g.Sum(c => c.NumOrgani) / piante[g.Key]).Take(10)
            .Select(g => g.Key).ToList();
        var valori = ValoriSintomi.Where(v => collezione.Any(c => c.Valore == v)).ToList();
        var nomiEsca = vigneti.Select(id => nomi.GetValueOrDefault(id, $"Vigneto {id}").Trim()).ToArray();
        var dati = new Dictionary<string, object>
        {
            ["escaSintomi"] = new
            {
                tipo = "barreImpilate", unita = "Piante con sintomi (%)", w = 900, h = 470, suffisso = "%", decimali = 1,
                categorie = nomiEsca,
                @base = vigneti.Select(id => R(piante[id], 0)).ToArray(),
                componenti = valori.Select(v => new
                {
                    nome = TestiReport.Testo(LinguaReport.It, $"esca.{v}"),
                    colore = ColoriSintomi[Array.IndexOf(ValoriSintomi, v)],
                }).ToArray(),
                valori = vigneti.Select(id => valori.Select(v => R(collezione.Where(c => c.IdVigneto == id && c.Valore == v).Sum(c => c.NumOrgani), 0)).ToArray()).ToArray(),
            },
        };
        var apoplessia = collezione.Where(c => c.Valore == 100).Sum(c => c.NumOrgani);
        var corpo = "  <div class=\"sezione\">Osservare · il mal dell'esca</div>\n" + $"  <h1>Mal dell'esca: i sintomi per tipo nel {annata}</h1>\n" +
            "  <div class=\"corpo\" style=\"gap:36px;margin-top:14px\">\n" +
            $"    <div class=\"grafico\" style=\"flex:1.6\"><h3>Piante con sintomi per tipo, i vigneti più colpiti (% delle piante osservate)</h3><div class=\"g\" data-grafico=\"escaSintomi\" style=\"{StileNomiRuotati(nomiEsca, 900)}\"></div></div>\n" +
            "    <div class=\"kpi-griglia\" style=\"grid-template-columns:1fr;flex:.6;gap:16px\">\n" +
            Kpi(N(apoplessia), "", "piante con colpo apoplettico", "la forma che fa morire la pianta") +
            "\n    </div>\n  </div>";
        var fonte = $"Censimenti del mal dell'esca in 4Grapes, {annata} (tutti i rilievi dell'anno): piante per tipo di sintomo sulle piante osservate. Elaborazione Perleuve con Mappe";
        return new(51, Sezione(51, "slide", corpo, fonte,
            "Le forme dei sintomi, dalla più grave (colpo apoplettico) alla più lieve. Qui contano tutti i censimenti dell'anno, non solo quello di luglio: la collezione per tipo del solo luglio arriverà con le tabelle del settimanale."),
            dati, fonte);
    }
}
