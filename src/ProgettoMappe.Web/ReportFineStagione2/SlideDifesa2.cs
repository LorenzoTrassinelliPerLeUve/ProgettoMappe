using System.Globalization;
using ProgettoMappe.Contracts;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>
/// Difesa e rame (slide 54, 55, 57; task #444, dati dello snapshot della task #446 del dba). Regole del dba e di Marco:
/// <list type="bullet">
/// <item>contano i trattamenti <b>visibili</b> (effettivi e suggeriti non ancora confermati): i suggeriti si segnalano come tali
///   (a Zamò il 2026 ha solo suggeriti);</item>
/// <item>un prodotto conta una volta per trattamento (le righe per avversità ripetono il prodotto);</item>
/// <item>la dose è per ettaro, in kg o in litri secondo il formulato; per il rame i liquidi valgono 1 l = 1 kg (Marco);</item>
/// <item>kg o litri dell'azienda = dose × ettari del vigneto trattato; per ettaro aziendale si divide per la superficie di tutti
///   i vigneti (come «100 kg di rame sui 41,4 ha» di Marco).</item>
/// </list>
/// </summary>
public static partial class SlideAutomatiche2
{
    private const string NotaSuggeriti = "* comprende trattamenti suggeriti da 4Grapes non ancora confermati come fatti";

    private static double Ettari(CampoReportFineStagioneDto campo, int idVigneto) =>
        campo.Vigneti.FirstOrDefault(v => v.IdVigneto == idVigneto)?.Superficie is > 0 and var s ? s / 10_000 : 0;

    private static double SuperficieAziendale(CampoReportFineStagioneDto campo) =>
        campo.Vigneti.Sum(v => v.Superficie is > 0 and var s ? s / 10_000 : 0);

    /// <summary>Una riga per trattamento e prodotto (le righe per avversità tolte), con la dose più alta se ripetuta.</summary>
    private static List<TrattamentoFineStagioneDto> ProdottiPerTrattamento(DifesaReportFineStagioneDto difesa) =>
        difesa.Trattamenti.Where(t => t.NumReg is not null).GroupBy(t => (t.IdTrattamento, t.NumReg))
            .Select(g => g.MaxBy(t => t.DosePerEttaro ?? 0)!).ToList();

    private static string FonteDifesa(DifesaReportFineStagioneDto difesa) =>
        $"Trattamenti registrati in 4Grapes (effettivi e suggeriti visibili; copia dei dati di Mappe{(difesa.Snapshot is { } s ? $" del {s:dd/MM/yyyy}" : "")})";

    /// <summary>
    /// Slide 55: rame metallo per ettaro aziendale negli ultimi 7 anni (il limite di legge è 28 kg/ha in 7 anni, 4 kg/ha di media),
    /// con il vigneto più trattato dell'annata. Null senza rame nell'annata.
    /// </summary>
    public static SlidePronta? RameAnni(DifesaReportFineStagioneDto? difesa, CampoReportFineStagioneDto? campo, int annata)
    {
        if (difesa is null || campo is null)
            return null;
        var superficie = SuperficieAziendale(campo);
        if (superficie <= 0)
            return null;
        var perAnno = difesa.Rame.Where(r => r.Anno <= annata && r.Anno > annata - 7).GroupBy(r => r.Anno).OrderBy(g => g.Key)
            .Select(g => (Anno: g.Key, Kg: g.Sum(r => r.RameKgHa * Ettari(campo, r.IdVigneto)), Suggeriti: g.Sum(r => r.RigheSuggerite) > 0,
                Massimo: g.MaxBy(r => r.RameKgHa)!))
            .ToList();
        if (perAnno.LastOrDefault().Anno != annata || perAnno[^1].Kg <= 0)
            return null;
        var corrente = perAnno[^1];
        var precedente = perAnno.Count > 1 && perAnno[^2].Anno == annata - 1 ? perAnno[^2] : default;
        var nomi = campo.Vigneti.ToDictionary(v => v.IdVigneto, v => v.Nome);
        var kgHa = corrente.Kg / superficie;
        var settanni = perAnno.Sum(p => p.Kg / superficie);
        var dati = new Dictionary<string, object>
        {
            ["rameAnni"] = new
            {
                tipo = "barre", unita = "Rame metallo (kg/ha)", w = 740, h = 460, decimali = 1, larghezzaBarra = 64, min = 0,
                categorie = perAnno.Select(p => Anno(p.Anno) + (p.Suggeriti ? "*" : "")).ToArray(),
                serie = new[] { new { nome = "Rame metallo per ettaro aziendale", valori = perAnno.Select(p => R(p.Kg / superficie, 2)).ToArray() } },
                evidenzia = perAnno.Count - 1, media = 4, mediaEtichetta = "4 kg/ha, media annua consentita",
                legenda = false, notaLegenda = perAnno.Any(p => p.Suggeriti) ? NotaSuggeriti : null,
            },
        };
        var kpi = string.Join("\n",
            Kpi(N(kgHa, 1), "kg/ha", $"di rame metallo nel {annata}{(corrente.Suggeriti ? "*" : "")}", $"{N(corrente.Kg, 0)} kg sui {N(superficie, 1)} ha dell'azienda"),
            precedente.Anno == annata - 1 && precedente.Kg > 0
                ? Kpi($"{(kgHa >= precedente.Kg / superficie ? "+" : "")}{N((kgHa / (precedente.Kg / superficie) - 1) * 100, 0)}", "%",
                    $"rispetto ai {N(precedente.Kg / superficie, 1)} kg/ha del {annata - 1}", "")
                : Kpi(N(settanni, 1), "kg/ha", $"in {perAnno.Count} anni", "il limite è 28 kg/ha in 7 anni"),
            Kpi(N(corrente.Massimo.RameKgHa, 1), "kg/ha", "nel vigneto più trattato", H(nomi.GetValueOrDefault(corrente.Massimo.IdVigneto, $"Vigneto {corrente.Massimo.IdVigneto}"))));
        var corpo = "  <div class=\"sezione\">Difesa · il rame</div>\n" + $"  <h1>Rame metallo per ettaro, {perAnno[0].Anno}-{annata}</h1>\n" +
            "  <div class=\"corpo\" style=\"gap:40px;margin-top:14px\">\n" +
            "    <div class=\"grafico\" style=\"flex:1.4\"><h3>Rame metallo per ettaro aziendale e per anno</h3><div class=\"g\" data-grafico=\"rameAnni\"></div></div>\n" +
            "    <div class=\"kpi-griglia\" style=\"grid-template-columns:1fr;flex:.7;gap:16px\">\n" + kpi + "\n    </div>\n  </div>";
        var fonte = $"{FonteDifesa(difesa)}: dose per ettaro × titolo di rame del prodotto × ettari del vigneto, diviso la superficie aziendale; prodotti liquidi contati 1 l = 1 kg. Elaborazione Perleuve con Mappe";
        return new(55, Sezione(55, "slide", corpo, fonte,
            $"Il rame metallo distribuito per ettaro aziendale, anno per anno. Il limite di legge è 28 kg/ha in 7 anni (4 kg/ha di media). {NotaSuggeriti}: se l'azienda non ha confermato i trattamenti, i numeri sono quelli consigliati. Per i prodotti liquidi il titolo è sul peso: 1 l = 1 kg è un'approssimazione (regola di Marco)."),
            dati, fonte);
    }

    /// <summary>Slide 54: gli interventi dell'annata in ordine di data: vigneti trattati, prodotti, rame, suggerito o fatto.</summary>
    public static SlidePronta? StrategiaDifesa(DifesaReportFineStagioneDto? difesa, CampoReportFineStagioneDto? campo, int annata)
    {
        if (difesa is null || campo is null)
            return null;
        var prodotti = difesa.Prodotti.GroupBy(p => p.NumReg).ToDictionary(g => g.Key, g => g.First());
        var righe = ProdottiPerTrattamento(difesa).Where(t => t.Anno == annata).ToList();
        if (righe.Count == 0)
            return null;
        var interventi = righe.GroupBy(t => t.Data).OrderBy(g => g.Key).Select(g =>
        {
            var nomi = g.Select(t => prodotti.TryGetValue(t.NumReg!, out var p) ? p.Nome ?? $"n. reg. {t.NumReg}" : $"n. reg. {t.NumReg}")
                .Distinct().ToList();
            return (Data: g.Key, Vigneti: g.Select(t => t.IdVigneto).Distinct().Count(), Prodotti: nomi,
                Rame: g.Any(t => prodotti.TryGetValue(t.NumReg!, out var p) && p.PercRame > 0), Suggerito: g.All(t => !t.Effettivo));
        }).ToList();
        var mostrati = interventi.Take(14).ToList();
        string Prodotti(List<string> nomi) => H(string.Join(", ", nomi.Take(3))) + (nomi.Count > 3 ? $" e altri {nomi.Count - 3}" : "");
        var tabella = string.Join("\n", mostrati.Select(i =>
            $"      <tr><td>{i.Data:d/MM}{(i.Suggerito ? "*" : "")}</td><td class=\"n\">{N(i.Vigneti)}</td><td>{Prodotti(i.Prodotti)}</td><td class=\"n\">{(i.Rame ? "sì" : "")}</td></tr>"));
        var altri = interventi.Count - mostrati.Count;
        var corpo = "  <div class=\"sezione\">Difesa · la strategia</div>\n" + $"  <h1>Gli interventi di difesa del {annata}</h1>\n" +
            "  <div class=\"corpo\" style=\"gap:36px;margin-top:14px\">\n    <div style=\"flex:1.6\">\n      <table class=\"tab\">\n" +
            "      <tr><th>Data</th><th class=\"n\">Vigneti</th><th>Prodotti</th><th class=\"n\">Rame</th></tr>\n" + tabella +
            (altri > 0 ? $"\n      <tr class=\"vuota\"><td colspan=\"4\">e altri {altri} interventi fino al {interventi[^1].Data:d/MM}</td></tr>" : "") +
            "\n      </table>\n    </div>\n    <div class=\"kpi-griglia\" style=\"grid-template-columns:1fr;flex:.6;gap:16px\">\n" +
            Kpi(N(interventi.Count), "", "giornate di trattamento", $"dal {interventi[0].Data:d/MM} al {interventi[^1].Data:d/MM}") + "\n" +
            Kpi(N(interventi.Count(i => i.Rame)), "", "con prodotti rameici", "") + "\n" +
            (interventi.Any(i => i.Suggerito) ? Kpi(N(interventi.Count(i => i.Suggerito)), "", "solo suggerite*", "non ancora confermate come fatte") : "") +
            "\n    </div>\n  </div>";
        var fonte = $"{FonteDifesa(difesa)}, {annata}: una riga per giornata. {NotaSuggeriti}. Elaborazione Perleuve con Mappe";
        return new(54, Sezione(54, "slide", corpo, fonte,
            "La sequenza degli interventi nella stagione. Il consulente aggiunge il perché delle scelte (pressione delle malattie, piogge, fasi) e gli intervalli fra un intervento e l'altro."),
            new Dictionary<string, object>(), fonte);
    }

    /// <summary>
    /// Slide 57 (la quarta della serie del kit): quanto prodotto si è usato, per ettaro aziendale, nell'annata e nelle due prima; i
    /// 5 prodotti più usati (al massimo 5: con 6 l'ultimo usciva dalla slide, PDF di Satta, task #513), ognuno con la sua unità (kg/ha o l/ha).
    /// </summary>
    public static SlidePronta? QuantitaProdotti(DifesaReportFineStagioneDto? difesa, CampoReportFineStagioneDto? campo, int annata)
    {
        if (difesa is null || campo is null)
            return null;
        var superficie = SuperficieAziendale(campo);
        if (superficie <= 0)
            return null;
        var prodotti = difesa.Prodotti.GroupBy(p => p.NumReg).ToDictionary(g => g.Key, g => g.First());
        var anni = Enumerable.Range(annata - 2, 3).ToList();
        var quantita = ProdottiPerTrattamento(difesa).Where(t => anni.Contains(t.Anno) && t.DosePerEttaro > 0)
            .GroupBy(t => (t.NumReg!, t.Anno)).ToDictionary(g => g.Key, g => g.Sum(t => t.DosePerEttaro!.Value * Ettari(campo, t.IdVigneto)));
        var principali = quantita.Where(q => q.Key.Item2 == annata).OrderByDescending(q => q.Value).Take(5).Select(q => q.Key.Item1).ToList();
        if (principali.Count == 0)
            return null;
        var dati = new Dictionary<string, object>
        {
            ["fitoQuantita"] = new
            {
                tipo = "barreHVoci", w = 900, titoloNota = $"totale {annata}",
                unita = "Quantità per ettaro aziendale (ogni voce ha la sua scala)",
                serie = anni.Select((a, i) => new { nome = Anno(a), colore = new[] { G, S, V }[i] }).ToArray(),
                voci = principali.Select(n =>
                {
                    var unita = prodotti.TryGetValue(n, out var p) && p.UnitaFormulato == "l" ? "l" : "kg";
                    return new
                    {
                        nome = prodotti.TryGetValue(n, out var q) && q.Nome is { } nome ? nome : $"n. reg. {n}",
                        unita = $"{unita}/ha", decimali = 1,
                        valori = anni.Select(a => R(quantita.GetValueOrDefault((n, a)) / superficie, 2)).ToArray(),
                        note = anni.Select(a => a == annata ? $"{N(quantita.GetValueOrDefault((n, a)), 0)} {unita}" : "").ToArray(),
                    };
                }).ToArray(),
            },
        };
        var corpo = "  <div class=\"sezione\">Difesa · i prodotti</div>\n" + $"  <h1>Quanto prodotto si è usato, {annata - 2}-{annata}</h1>\n" +
            "  <div class=\"corpo\" style=\"margin-top:14px\">\n" +
            $"    <div class=\"grafico\" style=\"flex:1\"><h3>I {principali.Count} prodotti più usati nel {annata}, per ettaro aziendale</h3><div class=\"g\" data-grafico=\"fitoQuantita\"></div></div>\n  </div>";
        var fonte = $"{FonteDifesa(difesa)}, {annata - 2}-{annata}: dose per ettaro × ettari del vigneto trattato, diviso i {N(superficie, 1)} ha dell'azienda; kg o litri secondo il formulato. Elaborazione Perleuve con Mappe";
        return new(57, Sezione(57, "slide", corpo, fonte,
            $"Una voce per prodotto, una barra per anno: le barre confrontano gli anni dentro la voce, non i prodotti fra loro. {NotaSuggeriti} negli anni in cui l'azienda non li ha confermati."),
            dati, fonte);
    }
}
