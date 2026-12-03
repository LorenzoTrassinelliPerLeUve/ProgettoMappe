using System.Globalization;
using ProgettoMappe.Contracts;
using ProgettoMappe.Web.ReportFineStagione;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>Slide 14 (giro 6 della #444): massime e pioggia giorno per giorno dell'annata contro un'annata di riferimento.</summary>
public static partial class SlideAutomatiche2
{
    /// <summary>
    /// L'annata di riferimento predefinita: la precedente con più gradi giorno nel periodo (a Soldera Marco ha usato il 2022, la
    /// più calda prima del 2026). Il consulente la cambia correggendo il titolo e la nota: la scelta nel backend è una tappa dopo.
    /// </summary>
    public static int? AnnataRiferimento(Clima c) => c.Precedenti.MaxBy(a => a.GradiGiorno)?.Anno;

    /// <summary>
    /// Slide 14: dal 15 marzo alla fine del periodo del clima, massima del giorno dell'annata (verde) e del riferimento (grigio),
    /// soglia di 35 °C, ondate di 3 o più giorni sopra 35 °C, pioggia giornaliera sotto; fioritura e invaiatura medie dell'annata
    /// come marcatori (da <see cref="CalcoloSanitaReport.Fenologia"/>).
    /// </summary>
    public static SlidePronta? Giornaliero(Clima? c, CampoReportFineStagioneDto? campo)
    {
        if (c?.Giorni is not { Count: > 0 } giorni || AnnataRiferimento(c) is not { } riferimento)
            return null;
        var inizio = new DateOnly(c.Annata, 3, 15);
        var fine = c.Periodo.Fine(c.Annata);
        var giorniSerie = fine.DayNumber - inizio.DayNumber + 1;
        var perData = giorni.ToDictionary(g => g.Data);
        object?[] Serie(int anno, Func<GiornoClima, double?> valore, int decimali) => Enumerable.Range(0, giorniSerie).Select(i =>
        {
            var d = inizio.AddDays(i);
            // Il 29 febbraio non è nel periodo: lo stesso giorno e mese nell'annata di riferimento esiste sempre.
            var giorno = new DateOnly(anno, d.Month, d.Day);
            return perData.TryGetValue(giorno, out var g) && valore(g) is { } v ? (object)R(v, decimali) : null;
        }).ToArray();
        var marcatori = new List<object>();
        if (campo?.Sanita?.Fasi is { Count: > 0 })
            foreach (var f in CalcoloSanitaReport.Fenologia(campo, c.Annata).Where(f => f.Fase is 2 or 3 && f.Annata is not null))
            {
                var data = CalcoloSanitaReport.GiornoMese(f.Annata!.Value);
                marcatori.Add(new { data, testo = $"{(f.Fase == 2 ? "fioritura" : "invaiatura")} {c.Annata}" });
            }
        var caldi = Serie(c.Annata, g => g.TMax, 1).Count(v => v is double x && x >= 35);
        var caldiRif = Serie(riferimento, g => g.TMax, 1).Count(v => v is double x && x >= 35);
        var dati = new Dictionary<string, object>
        {
            ["giornalieroRiferimento"] = new
            {
                tipo = "giornaliero", inizio = inizio.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), w = 1420, altezzaTemp = 250,
                unita = "massima (°C)", min = 5, max = 40, passo = 10,
                soglia = new { valore = 35, etichetta = "35 °C" },
                serie = new object[]
                {
                    new { nome = $"massima {riferimento}", valori = Serie(riferimento, g => g.TMax, 1), colore = G, spessore = 2.5 },
                    new { nome = $"massima {c.Annata}", valori = Serie(c.Annata, g => g.TMax, 1), colore = V, spessore = 3.5 },
                },
                ondate = new { serie = 1, giorni = 3, nome = "ondata di caldo (3 o più giorni sopra 35 °C)" },
                marcatori,
                pioggia = new
                {
                    unita = "mm", max = 50, altezza = 96, etichettaDa = 30,
                    serie = new object[]
                    {
                        new { nome = $"pioggia {c.Annata}", valori = Serie(c.Annata, g => g.Pioggia, 1), colore = L },
                        new { nome = $"pioggia {riferimento}", valori = Serie(riferimento, g => g.Pioggia, 1), colore = S },
                    },
                },
            },
        };
        var corpo = "  <div class=\"sezione\">Osservare · il clima</div>\n" + $"  <h1>Andamento giornaliero {c.Annata} a confronto con il {riferimento}</h1>\n" +
            $"  <p class=\"sotto\" style=\"margin-top:8px;font-size:23px\">Giornate con massima di almeno 35&nbsp;°C dal 15 marzo: <span class=\"forte\">{N(caldi)} nel {c.Annata}</span>, {N(caldiRif)} nel {riferimento}.</p>\n" +
            "  <div class=\"grafico\" style=\"margin-top:6px\"><div class=\"g\" data-grafico=\"giornalieroRiferimento\"></div></div>";
        var fonte = c.Fonte.Replace(c.PeriodoTesto, $"dati giornalieri dal 15 marzo al {c.Periodo.GiornoA} {MesiInteri[c.Periodo.MeseA - 1]}", StringComparison.Ordinal);
        return new(14, Sezione(14, "slide", corpo, fonte,
            $"Il {riferimento} è l'annata precedente con più gradi giorno nel periodo: il consulente può sceglierne un'altra (nel titolo e nella nota). Fasi dai rilievi BBCH di 4Grapes (media dei vigneti). Le linee si interrompono nei giorni senza dati."),
            dati, fonte);
    }
}
