using System.Globalization;
using ProgettoMappe.Contracts;
using ProgettoMappe.Web.ReportFineStagione;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>Le slide automatiche del vigneto (vigoria, equilibrio, stato idrico; giro 4 della #444), sui calcoli del fine stagione.</summary>
public static partial class SlideAutomatiche2
{
    /// <summary>Le classi della vigoria di Qlik (<see cref="CalcoloVigoriaReport.Classe"/>), dalla più bassa, con il nome da scrivere.</summary>
    private static readonly (string Chiave, string Nome)[] ClassiVigoria =
    [
        ("molto-bassa", "molto bassa"), ("bassa", "bassa"), ("medio-bassa", "medio bassa"), ("media", "media"),
        ("medio-alta", "medio alta"), ("alta", "alta"), ("molto-alta", "molto alta"), ("eccessiva", "eccessiva"),
    ];

    private static readonly string[] Bassa = ["molto-bassa", "bassa"];
    private static readonly string[] Alta = ["alta", "molto-alta", "eccessiva"];

    private const string FonteVigoria = "Rilievi della vigoria 4Grapes (punteggio 1-10 della vigoria dell'Indice Bigot, media dei rilievi del vigneto)";

    /// <summary>Slide 21: quanti vigneti in ogni classe di vigoria nell'annata, con media e quote di vigneti deboli e vigorosi.</summary>
    public static SlidePronta? VigoriaClassi(CampoReportFineStagioneDto? campo, int annata)
    {
        if (campo is null)
            return null;
        var punteggi = CalcoloVigoriaReport.PerVignetoEAnno(campo.Vigoria).Where(p => p.Key.Anno == annata).Select(p => p.Value).ToList();
        if (punteggi.Count == 0)
            return null;
        var classi = punteggi.Select(p => CalcoloVigoriaReport.Classe(p)).OfType<string>().ToList();
        var media = punteggi.Average();
        int Quanti(string[] chiavi) => classi.Count(chiavi.Contains);
        var dati = new Dictionary<string, object>
        {
            ["vigoriaClassi"] = new
            {
                tipo = "barre", unita = "Vigneti (n°)", w = 820, h = 330, larghezzaBarra = 56,
                categorie = ClassiVigoria.Select(c => c.Nome.Replace(" ", "|", StringComparison.Ordinal)).ToArray(),
                serie = new[] { new { nome = "Vigneti", valori = ClassiVigoria.Select(c => classi.Count(x => x == c.Chiave)).ToArray() } },
                evidenzia = Array.IndexOf(ClassiVigoria.Select(c => c.Chiave).ToArray(), CalcoloVigoriaReport.Classe(media)),
                legenda = false,
            },
        };
        var kpi = string.Join("\n",
            Kpi(N(media, 1), "", "vigoria media dei vigneti (1-10)", $"classe {ClassiVigoria.FirstOrDefault(c => c.Chiave == CalcoloVigoriaReport.Classe(media)).Nome ?? "n.d."}"),
            Kpi(N(punteggi.Count), "", "vigneti valutati", $"su {N(campo.Vigneti.Count)} vigneti dell'azienda"),
            Kpi(N(Quanti(Bassa)), "", "vigneti a vigoria bassa o molto bassa", $"{N(100.0 * Quanti(Bassa) / punteggi.Count)}% dei vigneti valutati"),
            Kpi(N(Quanti(Alta)), "", "vigneti a vigoria alta o eccessiva", $"{N(100.0 * Quanti(Alta) / punteggi.Count)}% dei vigneti valutati"));
        var corpo = "  <div class=\"sezione\">Osservare · la vigoria</div>\n  <h1>Vigoria visiva dei vigneti</h1>\n" +
            "  <div class=\"corpo\" style=\"flex-direction:column;gap:22px;margin-top:16px\">\n    <div class=\"kpi-griglia\" style=\"grid-template-columns:repeat(4,1fr)\">\n" +
            kpi + "\n    </div>\n" +
            $"    <div class=\"grafico\"><h3>Vigneti per classe di vigoria, {annata}</h3><div class=\"g\" data-grafico=\"vigoriaClassi\"></div></div>\n  </div>";
        var fonte = $"{FonteVigoria}, {annata}; classi del report di fine stagione. Elaborazione Perleuve con Mappe";
        return new(21, Sezione(21, "slide", corpo, fonte,
            "Quanti vigneti in ogni classe di vigoria. Classi del report di fine stagione di 4Grapes (le stesse di Qlik). Il consulente dice dove la vigoria è un problema (troppo bassa nelle zone magre, troppo alta dove c'è troppo azoto o acqua)."),
            dati, fonte);
    }

    /// <summary>I colori delle 8 classi di vigoria della mappa di Mappe (<c>Tematismi:Vigoria</c> del Web), dalla più bassa.</summary>
    private static readonly string[] ColoriVigoria = ["#b35806", "#e08214", "#fdb863", "#fee0b6", "#d8daeb", "#b2abd2", "#8073ac", "#542788"];

    /// <summary>
    /// Slide 23: per ogni anno una colonna impilata con la quota di vigneti in ognuna delle 8 classi di vigoria (task #513: prima
    /// mostrava solo la quota di bassa e molto bassa, Giovanni la vuole per classi e anni). Null con meno di due anni.
    /// </summary>
    public static SlidePronta? VigoriaAnni(CampoReportFineStagioneDto? campo, int annata)
    {
        if (campo is null)
            return null;
        var perAnno = CalcoloVigoriaReport.PerVignetoEAnno(campo.Vigoria).Where(p => p.Key.Anno <= annata)
            .GroupBy(p => p.Key.Anno).OrderBy(g => g.Key)
            .Select(g =>
            {
                var classi = g.Select(p => CalcoloVigoriaReport.Classe(p.Value)).OfType<string>().ToList();
                return (Anno: g.Key, Vigneti: classi.Count, Conteggi: ClassiVigoria.Select(c => classi.Count(x => x == c.Chiave)).ToArray());
            })
            .Where(p => p.Vigneti > 0).ToList();
        if (perAnno.Count < 2 || perAnno[^1].Anno != annata)
            return null;
        var dati = new Dictionary<string, object>
        {
            ["vigoriaClassiAnni"] = new
            {
                tipo = "barreImpilate", unita = "Vigneti (%)", w = 1300, h = 560, suffisso = "%", decimali = 0, max = 100, passo = 25,
                larghezzaBarra = 70,
                categorie = perAnno.Select(p => $"{Anno(p.Anno)}|{p.Vigneti} vign.").ToArray(),
                componenti = ClassiVigoria.Select((c, i) => new { nome = c.Nome, colore = ColoriVigoria[i] }).ToArray(),
                valori = perAnno.Select(p => Percentuali(p.Conteggi)).ToArray(),
            },
        };
        var corpo = "  <div class=\"sezione\">Osservare · la vigoria</div>\n" + $"  <h1>Vigoria dal {perAnno[0].Anno} al {annata}</h1>\n" +
            "  <div class=\"corpo\" style=\"gap:40px;margin-top:16px\">\n" +
            "    <div class=\"grafico\" style=\"flex:1\"><h3>Vigneti per classe di vigoria, % dei vigneti valutati ogni anno</h3><div class=\"g\" data-grafico=\"vigoriaClassiAnni\"></div></div>\n  </div>";
        var fonte = $"{FonteVigoria}, {perAnno[0].Anno}-{annata}; classi del report di fine stagione. Elaborazione Perleuve con Mappe";
        return new(23, Sezione(23, "slide", corpo, fonte,
            "Ogni colonna è un anno: le fasce sono le classi di vigoria, dal basso (molto bassa) all'alto (eccessiva), in % dei vigneti valutati quell'anno. Sotto ogni anno il numero di vigneti valutati: se cambia molto, gli anni non sono del tutto confrontabili. Il consulente lega l'andamento alle scelte di concimazione e gestione del suolo."),
            dati, fonte);
    }

    /// <summary>Percentuali intere che sommano a 100 (resti più grandi), così la colonna impilata non dice 99% o 101%.</summary>
    public static int[] Percentuali(int[] conteggi)
    {
        var totale = conteggi.Sum();
        if (totale == 0)
            return new int[conteggi.Length];
        var esatte = conteggi.Select(c => 100.0 * c / totale).ToArray();
        var intere = esatte.Select(e => (int)Math.Floor(e)).ToArray();
        foreach (var i in Enumerable.Range(0, esatte.Length).OrderByDescending(i => esatte[i] - intere[i]).Take(100 - intere.Sum()))
            intere[i]++;
        return intere;
    }

    /// <summary>
    /// Slide 25: SFE (m² per vite) contro produzione (kg per vite) per vigneto nell'annata, dai parametri SFE e PRODUZIONE
    /// dell'Indice Bigot (<c>VistaIndicePerParametro</c>), con il limite di 1 m² di foglia per kg d'uva.
    /// </summary>
    public static SlidePronta? EquilibrioSfe(CampoReportFineStagioneDto? campo, int annata)
    {
        var parametri = campo?.Parametri?.Where(p => p.Anno == annata && p.Valore is > 0).ToList();
        if (campo is null || parametri is null || parametri.Count == 0)
            return null;
        double? Valore(int vigneto, string parametro) =>
            parametri.Where(p => p.IdVigneto == vigneto && string.Equals(p.Parametro, parametro, StringComparison.OrdinalIgnoreCase))
                .Select(p => p.Valore).FirstOrDefault();
        var nomi = campo.Vigneti.ToDictionary(v => v.IdVigneto, v => v.Nome);
        var punti = parametri.Select(p => p.IdVigneto).Distinct()
            .Select(id => (Nome: nomi.GetValueOrDefault(id, $"Vigneto {id}"), Sfe: Valore(id, "SFE"), Kg: Valore(id, "PRODUZIONE")))
            .Where(p => p.Sfe is not null && p.Kg is not null).Select(p => (p.Nome, Sfe: p.Sfe!.Value, Kg: p.Kg!.Value))
            .OrderBy(p => p.Nome).ToList();
        if (punti.Count < 2)
            return null;
        var sotto = punti.Count(p => p.Sfe < p.Kg);
        var massimo = Math.Ceiling(Math.Max(punti.Max(p => p.Sfe), punti.Max(p => p.Kg)) * 2) / 2 + 0.5;
        var etichette = punti.Count <= 25;
        var dati = new Dictionary<string, object>
        {
            ["sfeProduzione"] = new
            {
                tipo = "dispersione", w = 820, h = 500, colora = "sotto",
                x = new { unita = "Produzione (kg per vite)", min = 0, max = massimo, passo = 0.5 },
                y = new { unita = "SFE (m² per vite)", min = 0, max = massimo, passo = 0.5 },
                retta = new { pendenza = 1, etichetta = "limite 1 m²/kg", zona = "troppa uva per la foglia" },
                punti = punti.Select(p => new { nome = p.Nome, x = R(p.Kg, 2), y = R(p.Sfe, 2), pos = etichette ? null : (object)false }).ToArray(),
            },
        };
        var corpo = "  <div class=\"sezione\">Osservare · l'equilibrio</div>\n" + $"  <h1>Equilibrio vegeto-produttivo {annata}</h1>\n" +
            "  <div class=\"corpo\" style=\"gap:36px;margin-top:14px\">\n" +
            "    <div class=\"grafico\" style=\"flex:1.5\"><h3>Superficie fogliare esposta e produzione per vite</h3><div class=\"g\" data-grafico=\"sfeProduzione\"></div></div>\n" +
            "    <div class=\"kpi-griglia\" style=\"grid-template-columns:1fr;flex:.6;gap:16px\">\n" +
            Kpi(N(punti.Count - sotto), "", "vigneti sopra 1 m² di foglia per kg d'uva", $"su {N(punti.Count)} con SFE e produzione") + "\n" +
            Kpi(N(sotto), "", "vigneti con troppa uva per la foglia", "sotto la retta del limite") +
            "\n    </div>\n  </div>";
        var fonte = $"Parametri SFE e produzione dell'Indice Bigot 4Grapes, {annata} (media per vigneto). Elaborazione Perleuve con Mappe";
        return new(25, Sezione(25, "slide", corpo, fonte,
            "Ogni punto è un vigneto: sopra la retta c'è abbastanza foglia per maturare l'uva (almeno 1 m² per kg), sotto la retta troppa uva. Valori dell'Indice Bigot (media dei rilievi del vigneto). Il kit chiede solo piante adulte: le giovani il consulente le toglie o le segnala."),
            dati, fonte);
    }

    /// <summary>Slide 27: stato idrico per settimana nella stagione, una linea per vigna, sulle classi 0-4 (rilievi del tipo 146).</summary>
    public static SlidePronta? StatoIdrico(CampoReportFineStagioneDto? campo, int annata)
    {
        var rilievi = campo?.Rilievi?.Where(r => r.Anno == annata && r.TipoRilievo == CalcoloStatoIdricoReport.Tipo && r.StatoIdrico is not null
            && r.Data.Month is >= 5 and <= 9).ToList();
        if (campo is null || rilievi is null || rilievi.Count == 0)
            return null;
        var vigne = campo.Vigneti.ToDictionary(v => v.IdVigneto, v => string.IsNullOrWhiteSpace(v.Vigna) ? v.Nome : v.Vigna!);
        // Settimana del lunedì: una categoria per settimana con rilievi, etichetta = il lunedì.
        DateOnly Lunedi(DateTime d) => DateOnly.FromDateTime(d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7)));
        var settimane = rilievi.Select(r => Lunedi(r.Data)).Distinct().Order().ToList();
        if (settimane.Count < 2)
            return null;
        var linee = rilievi.GroupBy(r => vigne.GetValueOrDefault(r.IdVigneto, $"Vigneto {r.IdVigneto}"))
            .OrderByDescending(g => g.Count()).Take(8).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select((g, i) => new
            {
                nome = g.Key,
                valori = settimane.Select(s => g.Where(r => Lunedi(r.Data) == s).Select(r => (double)r.StatoIdrico!.Value).ToList() is { Count: > 0 } l
                    ? (object)R(l.Average(), 1) : null).ToArray(),
                colore = new[] { V, L, G, S, "#1A1A1A", "#3B5C1E", "#C6E29E", "#6B6B6B" }[i],
            }).ToArray();
        var dati = new Dictionary<string, object>
        {
            ["statoIdricoVigneti"] = new
            {
                tipo = "linee", unita = "Stress idrico (classe)", w = 900, h = 560, invertito = true, min = 0, max = 4, passo = 1,
                unitaX = "Settimana (lunedì)",
                categorie = settimane.Select(s => s.ToString("d/MM", CultureInfo.InvariantCulture)).ToArray(),
                livelli = new object[]
                {
                    new { valore = 0, nome = "assente" }, new { valore = 1, nome = "lieve" }, new { valore = 2, nome = "medio" },
                    new { valore = 3, nome = "severo", forte = true }, new { valore = 4, nome = "molto severo", forte = true },
                },
                serie = linee,
            },
        };
        var corpo = "  <div class=\"sezione\">Osservare · l'acqua</div>\n" + $"  <h1>Stato idrico da {MesiInteri[settimane[0].Month - 1]} a {MesiInteri[settimane[^1].Month - 1]}</h1>\n" +
            "  <div class=\"corpo\" style=\"margin-top:12px\">\n" +
            "    <div class=\"grafico\" style=\"flex:1\"><h3>Stress idrico per settimana, media dei rilievi della vigna</h3><div class=\"g\" data-grafico=\"statoIdricoVigneti\"></div></div>\n  </div>";
        var fonte = $"Rilievi dello stato idrico 4Grapes, maggio-settembre {annata}: {N(rilievi.Count)} rilievi, classi 0 assente - 4 molto severo. Elaborazione Perleuve con Mappe";
        return new(27, Sezione(27, "slide", corpo, fonte,
            "Una linea per vigna (le 8 con più rilievi): più in basso, più stress. Classi del rilievo visivo di 4Grapes. Le linee si interrompono nelle settimane senza rilievi. Il consulente lega i picchi al caldo e alle piogge della slide del clima."),
            dati, fonte);
    }
}
