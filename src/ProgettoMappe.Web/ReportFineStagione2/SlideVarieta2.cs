using ProgettoMappe.Contracts;
using ProgettoMappe.Web.ReportFineStagione;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>Slide 26 e 33 (giro 6 della #444): equilibrio per varietà e maturazione in numeri.</summary>
public static partial class SlideAutomatiche2
{
    /// <summary>
    /// Slide 26: SFE contro produzione per varietà (media semplice dei vigneti della varietà, parametri SFE e PRODUZIONE
    /// dell'Indice Bigot), punti grandi in proporzione agli ettari, verdi sotto il limite di 1 m²/kg. Null con una varietà sola.
    /// </summary>
    public static SlidePronta? SfeVarieta(CampoReportFineStagioneDto? campo, int annata)
    {
        var parametri = campo?.Parametri?.Where(p => p.Anno == annata && p.Valore is > 0).ToList();
        if (campo is null || parametri is null || parametri.Count == 0)
            return null;
        double? Valore(int id, string nome) => parametri.Where(p => p.IdVigneto == id && string.Equals(p.Parametro, nome, StringComparison.OrdinalIgnoreCase))
            .Select(p => p.Valore).FirstOrDefault();
        var varieta = campo.Vigneti.Where(v => !string.IsNullOrWhiteSpace(v.Vitigno))
            .Select(v => (Varieta: v.Vitigno!.Trim(), Sfe: Valore(v.IdVigneto, "SFE"), Kg: Valore(v.IdVigneto, "PRODUZIONE"),
                Ettari: v.Superficie is > 0 and var s ? s / 10_000 : 0))
            .Where(v => v.Sfe is not null && v.Kg is not null)
            .GroupBy(v => v.Varieta)
            .Select(g => (Nome: g.Key, Sfe: g.Average(v => v.Sfe!.Value), Kg: g.Average(v => v.Kg!.Value), Ettari: g.Sum(v => v.Ettari), Vigneti: g.Count()))
            .OrderBy(v => v.Nome).ToList();
        if (varieta.Count < 2)
            return null;
        var massimo = Math.Ceiling(Math.Max(varieta.Max(v => v.Sfe), varieta.Max(v => v.Kg)) * 2) / 2 + 0.5;
        var dati = new Dictionary<string, object>
        {
            ["sfeVarieta"] = new
            {
                tipo = "dispersione", w = 900, h = 600, colora = "sotto",
                x = new { unita = "Produzione (kg per vite)", min = 0, max = massimo, passo = 0.5 },
                y = new { unita = "SFE (m² per vite)", min = 0, max = massimo, passo = 0.5 },
                retta = new { pendenza = 1, etichetta = "limite 1 m²/kg", zona = "troppa uva per la foglia" },
                punti = varieta.Select(v => new { nome = v.Nome, x = R(v.Kg, 2), y = R(v.Sfe, 2), peso = R(v.Ettari, 2) }).ToArray(),
            },
        };
        var sotto = varieta.Where(v => v.Sfe < v.Kg).Select(v => v.Nome).ToList();
        var corpo = "  <div class=\"sezione\">Osservare · l'equilibrio</div>\n  <h1>SFE e produzione per varietà</h1>\n" +
            "  <div class=\"corpo\" style=\"gap:36px;margin-top:14px\">\n" +
            $"    <div class=\"grafico\" style=\"flex:1.6\"><h3>Superficie fogliare esposta e produzione per vite, media dei vigneti della varietà, {annata}</h3><div class=\"g\" data-grafico=\"sfeVarieta\"></div></div>\n" +
            "    <div class=\"kpi-griglia\" style=\"grid-template-columns:1fr;flex:.6;gap:16px\">\n" +
            Kpi(N(varieta.Count - sotto.Count), "", "varietà sopra 1 m² di foglia per kg", $"su {N(varieta.Count)} con SFE e produzione") + "\n" +
            Kpi(N(sotto.Count), "", "varietà con troppa uva per la foglia", H(string.Join(", ", sotto.Take(3)))) +
            "\n    </div>\n  </div>";
        var fonte = $"Parametri SFE e produzione dell'Indice Bigot 4Grapes, {annata}: media semplice dei vigneti per varietà; grandezza del punto = ettari. Elaborazione Perleuve con Mappe";
        return new(26, Sezione(26, "slide", corpo, fonte,
            "Lo stesso confronto della slide dell'equilibrio, raggruppato per varietà. Si toglie se l'azienda ha una varietà sola."),
            dati, fonte);
    }

    /// <summary>
    /// Slide 33: invaiatura e vendemmia medie dell'annata dai rilievi BBCH (con il confronto con i 10 anni prima); acidità e pH
    /// dell'ultimo prelievo non sono nei dati di Mappe: restano due riquadri da riempire per il consulente.
    /// </summary>
    public static SlidePronta? MaturazioneNumeri(CampoReportFineStagioneDto? campo, int annata)
    {
        if (campo?.Sanita?.Fasi is not { Count: > 0 })
            return null;
        var fasi = CalcoloSanitaReport.Fenologia(campo, annata);
        var invaiatura = fasi.FirstOrDefault(f => f.Fase == 3);
        var vendemmia = fasi.FirstOrDefault(f => f.Fase == 4);
        if (invaiatura?.Annata is null && vendemmia?.Annata is null)
            return null;
        string Riquadro(FaseAnnate? f, string nome)
        {
            if (f?.Annata is not { } g)
                return Kpi("n.r.", "", nome, "non rilevata nell'annata");
            var data = CalcoloSanitaReport.GiornoMese(g);
            var confronto = f.Media10 is { } m
                ? Math.Round(g - m) is var d && d != 0 ? $"{N(Math.Abs(d))} giorni {(d < 0 ? "prima" : "dopo")} della media dei 10 anni" : "come la media dei 10 anni"
                : "media dei vigneti";
            return Kpi(data.TrimStart('0').Replace("/0", "/", StringComparison.Ordinal), "", $"{nome}, media dei vigneti", confronto);
        }
        var corpo = "  <div class=\"sezione\">Osservare · l'uva</div>\n  <h1>La maturazione in numeri</h1>\n" +
            "  <div class=\"corpo\" style=\"margin-top:34px;flex:none\">\n    <div class=\"kpi-griglia\" style=\"grid-template-columns:repeat(4,1fr)\">\n" +
            Riquadro(invaiatura, "piena invaiatura") + "\n" + Riquadro(vendemmia, "vendemmia") + "\n" +
            // Mai segnaposto fra quadre in una slide automatica (vanno al cliente così): le analisi delle uve (rilievi tipo 110) non sono
            // ancora nello snapshot di Mappe, quindi «n.d.» finché non arrivano (task #513).
            Kpi("n.d.", "", "acidità totale all'ultimo prelievo", "analisi delle uve non ancora nei dati di Mappe") + "\n" +
            Kpi("n.d.", "", "pH all'ultimo prelievo", "analisi delle uve non ancora nei dati di Mappe") +
            "\n    </div>\n  </div>";
        var fonte = $"Invaiatura e vendemmia: rilievi BBCH 4Grapes {annata}, media dei vigneti (giorno medio della fase).";
        return new(33, Sezione(33, "slide", corpo, fonte,
            "Quattro numeri per inquadrare la maturazione. Invaiatura e vendemmia vengono dai rilievi; acidità e pH non sono in 4Grapes per Mappe: il consulente li scrive dalle analisi delle uve (tasto E)."),
            new Dictionary<string, object>(), fonte);
    }
}
