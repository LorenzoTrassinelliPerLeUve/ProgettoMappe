using System.Globalization;
using ProgettoMappe.Contracts;
using ProgettoMappe.Web.IndiceBigot;
using ProgettoMappe.Web.ReportFineStagione;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>
/// Le slide automatiche di stato idrico negli anni, produzione, componenti dell'Indice Bigot, fallanze ed esca per vigna (giro 6
/// della #444), sui calcoli del report di fine stagione (<see cref="CalcoloProduzioneReport"/>, <see cref="CalcoloFallanzeReport"/>).
/// </summary>
public static partial class SlideAutomatiche2
{
    /// <summary>Slide 28: stress idrico medio di luglio e agosto per anno (media dei vigneti della media dei loro rilievi).</summary>
    public static SlidePronta? StatoIdricoAnni(CampoReportFineStagioneDto? campo, int annata)
    {
        var perAnno = (campo?.Rilievi ?? []).Where(r => r.Anno <= annata && r.TipoRilievo == CalcoloStatoIdricoReport.Tipo
                && r.StatoIdrico is not null && r.Data.Month is 7 or 8)
            .GroupBy(r => r.Anno).OrderBy(g => g.Key)
            .Select(g => (Anno: g.Key, Valore: g.GroupBy(r => r.IdVigneto).Average(v => v.Average(r => (double)r.StatoIdrico!.Value)),
                Rilievi: g.Count()))
            .ToList();
        if (perAnno.Count < 2 || perAnno[^1].Anno != annata)
            return null;
        var dati = new Dictionary<string, object>
        {
            ["statoIdricoAnni"] = new
            {
                tipo = "barre", unita = "Classe (0-4)", w = 820, h = 420, min = 0, max = 4, passo = 1, decimali = 1, larghezzaBarra = 70,
                categorie = perAnno.Select(p => Anno(p.Anno)).ToArray(),
                sottoCategorie = perAnno.Select(p => $"{p.Rilievi} ril.").ToArray(),
                serie = new[] { new { nome = "Stress idrico medio", valori = perAnno.Select(p => R(p.Valore, 2)).ToArray() } },
                evidenzia = Anno(annata), legenda = false,
            },
        };
        var corpo = "  <div class=\"sezione\">Osservare · l'acqua</div>\n" + $"  <h1>Stato idrico: il {annata} e le annate precedenti</h1>\n" +
            "  <div class=\"corpo\" style=\"margin-top:14px\">\n" +
            "    <div class=\"grafico\" style=\"flex:1\"><h3>Stress idrico medio di luglio e agosto (0 assente, 4 molto severo)</h3><div class=\"g\" data-grafico=\"statoIdricoAnni\"></div></div>\n  </div>";
        var fonte = $"Rilievi dello stato idrico 4Grapes di luglio e agosto, {perAnno[0].Anno}-{annata}: media dei vigneti. Elaborazione Perleuve con Mappe";
        return new(28, Sezione(28, "slide", corpo, fonte,
            "L'annata contro le precedenti nei due mesi più delicati. Sotto ogni anno il numero di rilievi: con pochi rilievi il valore è meno affidabile."),
            dati, fonte);
    }

    /// <summary>Slide 29: stima di produzione (conta grappoli) contro vendemmia, in quintali per ettaro, per vigneto.</summary>
    public static SlidePronta? StimaVendemmia(CampoReportFineStagioneDto? campo, int annata)
    {
        if (campo is null)
            return null;
        double? PerEttaro(int id, bool stima) => campo.Produzione.Where(p => p.Stima == stima && p.Anno == annata && p.IdVigneto == id)
            .Select(p => p.RealeEttaro).OfType<double>().ToList() is { Count: > 0 } l ? l.Average() / 100 : null;
        var righe = campo.Vigneti.Select(v => (v.Nome, Stima: PerEttaro(v.IdVigneto, true), Vendemmia: PerEttaro(v.IdVigneto, false)))
            .Where(r => r.Stima is not null && r.Vendemmia is not null).OrderBy(r => r.Nome).Take(16).ToList();
        if (righe.Count < 2)
            return null;
        var scarto = righe.Average(r => (r.Stima!.Value - r.Vendemmia!.Value) / r.Vendemmia.Value * 100);
        var dati = new Dictionary<string, object>
        {
            ["stimaProduzione"] = PannelliVigneti(righe.Select(r => r.Nome).ToList(), "q/ha", 0,
            [
                ("Stima", righe.Select(r => (double?)R(r.Stima!.Value, 0)).ToArray(), G),
                ("Vendemmia", righe.Select(r => (double?)R(r.Vendemmia!.Value, 0)).ToArray(), V),
            ], w: 1000),
        };
        var corpo = "  <div class=\"sezione\">Osservare · la produzione</div>\n" + $"  <h1>Stima di produzione e vendemmia {annata}</h1>\n" +
            "  <div class=\"corpo\" style=\"gap:36px;margin-top:14px\">\n" +
            "    <div class=\"grafico\" style=\"flex:1.6\"><h3>Quintali per ettaro: stima dalla conta dei grappoli e vendemmia</h3><div class=\"g\" data-grafico=\"stimaProduzione\"></div></div>\n" +
            "    <div class=\"kpi-griglia\" style=\"grid-template-columns:1fr;flex:.6;gap:16px\">\n" +
            Kpi($"{(scarto >= 0 ? "+" : "")}{N(scarto, 0)}", "%", "scarto medio della stima sulla vendemmia", $"{N(righe.Count)} vigneti con stima e vendemmia") +
            "\n    </div>\n  </div>";
        var fonte = $"Stime di produzione (conta dei grappoli) e vendemmie in 4Grapes, {annata}: kg per ettaro / 100. Elaborazione Perleuve con Mappe";
        return new(29, Sezione(29, "slide", corpo, fonte,
            "Quanto la stima di luglio si è avvicinata alla vendemmia. Uno scarto grande di solito viene dalle fallanze non contate o dal peso del grappolo: il consulente lo spiega."),
            dati, fonte);
    }

    /// <summary>Slide 30: quintali per ettaro per vigneto, nell'annata e nelle due annate prima.</summary>
    public static SlidePronta? ProduzioneEttaro(CampoReportFineStagioneDto? campo, int annata)
    {
        if (campo is null)
            return null;
        var produzioni = CalcoloProduzioneReport.PerVignetoEAnno(campo).Where(p => p.QuintaliEttaro is not null && p.Anno >= annata - 2 && p.Anno <= annata)
            .ToList();
        var nomi = campo.Vigneti.ToDictionary(v => v.IdVigneto, v => v.Nome);
        var vigneti = produzioni.Where(p => p.Anno == annata).Select(p => p.IdVigneto).Distinct()
            .OrderBy(id => nomi.GetValueOrDefault(id, "")).Take(16).ToList();
        if (vigneti.Count == 0)
            return null;
        double?[] Valori(int anno) => vigneti.Select(id => produzioni.FirstOrDefault(p => p.IdVigneto == id && p.Anno == anno) is { QuintaliEttaro: { } q }
            ? (double?)R(q, 0) : null).ToArray();
        var dati = new Dictionary<string, object>
        {
            ["produzioneEttaro"] = PannelliVigneti(vigneti.Select(id => nomi.GetValueOrDefault(id, $"Vigneto {id}")).ToList(), "q/ha", 0,
            [
                (Anno(annata - 2), Valori(annata - 2), "#BBBBBB"),
                (Anno(annata - 1), Valori(annata - 1), G),
                (Anno(annata), Valori(annata), V),
            ], w: 1400),
        };
        var corpo = "  <div class=\"sezione\">Osservare · la produzione</div>\n  <h1>Produzione per ettaro negli ultimi anni</h1>\n" +
            "  <div class=\"corpo\" style=\"margin-top:14px\">\n" +
            $"    <div class=\"grafico\" style=\"flex:1\"><h3>Quintali per ettaro per vigneto, {annata - 2}-{annata}</h3><div class=\"g\" data-grafico=\"produzioneEttaro\"></div></div>\n  </div>";
        var fonte = $"Vendemmie registrate in 4Grapes, {annata - 2}-{annata}: kg per ettaro / 100 (n.r. = non registrata). Elaborazione Perleuve con Mappe";
        return new(30, Sezione(30, "slide", corpo, fonte,
            "La produzione dei vigneti vendemmiati nell'annata, con le due annate prima. Le vendemmie non registrate in 4Grapes non ci sono: se l'azienda le ha, il consulente le aggiunge."),
            dati, fonte);
    }

    /// <summary>Slide 32: i punteggi dei 9 parametri dell'Indice Bigot impilati, per i vigneti completi con l'indice più alto.</summary>
    public static SlidePronta? IndiceBigotComponenti(IndiceBigotReportDto? indice, int annata)
    {
        if (indice is not { Pronto: true })
            return null;
        var righe = indice.Righe.Where(r => r.IdSubVigneto is null && r.Anno == annata).ToList();
        var completi = CalcoloIndiceBigot.Indici(righe).Where(i => i.Completo).OrderByDescending(i => i.Punteggio).Take(10).ToList();
        if (completi.Count < 2)
            return null;
        var nomi = indice.Vigneti.ToDictionary(v => v.Id, v => v.Nome);
        var parametri = CalcoloIndiceBigot.Parametri;
        string[] colori = ["#3B5C1E", V, L, "#C6E29E", "#1A1A1A", S, G, "#DCDCDC", "#E6E6E6"];
        var nomiComponenti = completi.Select(i => nomi.GetValueOrDefault(i.Id, $"Vigneto {i.Id}").Trim()).ToArray();
        var dati = new Dictionary<string, object>
        {
            ["indiceBigotComponenti"] = new
            {
                tipo = "barreImpilate", unita = "Indice Bigot (punti)", w = 900, h = 480, decimali = 0,
                categorie = nomiComponenti,
                componenti = parametri.Select((p, k) => new { nome = p.Breve, colore = colori[k] }).ToArray(),
                valori = completi.Select(i => parametri.Select(p => R(righe.Where(r => r.IdVigneto == i.Id
                    && string.Equals(r.IdParametro, p.Id, StringComparison.OrdinalIgnoreCase)).Sum(r => r.Punteggio ?? 0), 1)).ToArray()).ToArray(),
            },
        };
        var corpo = "  <div class=\"sezione\">Osservare · il vigneto</div>\n  <h1>Le componenti dell'Indice Bigot</h1>\n" +
            "  <div class=\"corpo\" style=\"margin-top:14px\">\n" +
            $"    <div class=\"grafico\" style=\"flex:1\"><h3>Punti di ogni parametro, i {completi.Count} vigneti migliori del {annata}</h3><div class=\"g\" data-grafico=\"indiceBigotComponenti\" style=\"{StileNomiRuotati(nomiComponenti, 900)}\"></div></div>\n  </div>";
        var fonte = $"Indice Bigot 4Grapes {annata}: punteggio di ogni parametro (pesi della tabella dei parametri; il totale massimo è 100). Elaborazione Perleuve con Mappe";
        return new(32, Sezione(32, "slide", corpo, fonte,
            "Quali parametri pesano di più nei vigneti migliori. La sanità dei grappoli e il rapporto foglia/uva sono i parametri con il peso più grande."),
            dati, fonte);
    }

    /// <summary>
    /// Slide 37: fallanze e piante in allevamento per vigneto (dalla stima di produzione, <see cref="CalcoloFallanzeReport"/>), con
    /// gli ettari vuoti. Le piante con esca non si sommano qui (il censimento è in % sulle piante osservate, slide 49-50).
    /// </summary>
    public static SlidePronta? Fallanze(CampoReportFineStagioneDto? campo, int annata)
    {
        if (campo is null)
            return null;
        var calcolo = CalcoloFallanzeReport.Calcola(campo, annata);
        var vigneti = campo.Vigneti.ToDictionary(v => v.IdVigneto);
        var righe = calcolo.Vigneti.Where(v => v.Fallanze is not null)
            .Select(v => (Nome: vigneti.TryGetValue(v.IdVigneto, out var x) ? x.Nome : $"Vigneto {v.IdVigneto}",
                Piante: vigneti.TryGetValue(v.IdVigneto, out var y) ? y.NumeroPianteContate : null, v.Fallanze, v.InAllevamento,
                Rilievo: FallanzeRilievo.Di(campo, v.IdVigneto, annata)))
            .OrderByDescending(r => r.Fallanze).ThenBy(r => r.Nome).ToList();
        if (righe.Count == 0)
            return null;
        // Al massimo 7 righe e una riga sola per gli altri (task #513, PDF di Satta: con 9 righe e due note la tabella finiva sulla fonte).
        var mostrate = righe.Take(7).ToList();
        string Perc(double? v) => v is { } x ? $"{N(x, 1)}%" : "n.r.";
        var tabella = string.Join("\n", mostrate.Select(r =>
            $"        <tr><td><b>{H(r.Nome)}</b></td><td class=\"n\">{(r.Piante is > 0 and var p ? N(p) : "n.r.")}</td>" +
            $"<td><span class=\"barretta\" style=\"--w:{Math.Min(r.Fallanze!.Value, 60).ToString("0.0", CultureInfo.InvariantCulture)}\"></span><b>{Perc(r.Fallanze)}</b>{Attendibilita(r.Rilievo, annata)}</td><td class=\"n\">{Perc(r.InAllevamento)}</td></tr>"));
        var altri = righe.Count - mostrate.Count;
        var senza = campo.Vigneti.Count - righe.Count;
        var corpo = "  <div class=\"sezione\">Osservare · fallanze</div>\n  <h1>Piante mancanti e in allevamento</h1>\n" +
            "  <div class=\"corpo\" style=\"gap:44px;margin-top:20px\">\n    <div style=\"flex:1.3;display:flex;flex-direction:column;gap:18px\">\n" +
            $"      <h3 style=\"font-size:23px;font-weight:700\">Fallanze e piante in allevamento, conteggi {annata}</h3>\n      <table class=\"tab stretta fallanze\">\n" +
            "        <tr><th>Vigneto</th><th class=\"n\">Piante contate</th><th>Fallanze</th><th class=\"n\">In allevamento</th></tr>\n" + tabella +
            (altri > 0 || senza > 0 ? $"\n        <tr class=\"vuota\"><td colspan=\"4\">{AltriFallanze(altri, senza)}</td></tr>" : "") +
            "\n      </table>\n    </div>\n    <div class=\"kpi-griglia\" style=\"grid-template-columns:1fr;flex:.7;gap:16px\">\n" +
            (calcolo.EttariMancanti is { } ha
                ? Kpi(N(ha, 1), "ha", "di superficie senza piante", $"{N(ha / Math.Max(calcolo.Ettari, 0.0001) * 100, 1)}% dei {N(calcolo.Ettari, 1)} ettari dell'azienda")
                : Kpi("n.d.", "", "ettari senza piante", "superficie dei vigneti non registrata")) + "\n" +
            (calcolo.PianteMancanti is { } pm ? Kpi(N(pm), "", "piante mancanti stimate", "da rimpiazzare o da riconsiderare") : "") +
            "\n    </div>\n  </div>";
        var fonte = $"Stime di produzione 4Grapes {annata} (percentuale di fallanze e di piante in allevamento per vigneto); ettari = fallanze × superficie del vigneto. Accanto: anno del rilievo e attendibilità (*** almeno il 10% dei ceppi controllati, ** almeno il 5%, * almeno l'1%). n.r.: non rilevato. Elaborazione Perleuve con Mappe";
        return new(37, Sezione(37, "slide", corpo, fonte,
            "Tabella delle fallanze per vigneto, dalla più alta. Le piante con esca (slide seguenti) sono di fatto improduttive: il consulente le somma alle fallanze nella superficie improduttiva e nel piano dei rimpiazzi."),
            new Dictionary<string, object>(), fonte);
    }

    /// <summary>
    /// Accanto alla percentuale (regola del 17/12, v12): l'anno del rilievo, sempre (grigio se non è l'annata), e l'attendibilità in
    /// asterischi = ceppi controllati sul totale del vigneto.
    /// </summary>
    public static string Attendibilita(RilievoFallanze? r, int annata) => r is null ? "" :
        $" <span style=\"font-size:18px;color:{(r.Anno == annata ? "#1A1A1A" : "#6B6B6B")}\">{r.Anno}</span>" +
        (FallanzeRilievo.Stelle(r.Copertura) is { Length: > 0 } s ? $" <span style=\"font-size:18px;color:#5E9130\" title=\"{N(r.Contate ?? 0)} ceppi controllati su {N(r.Totali ?? 0)}\">{s}</span>" : "");

    private static string AltriFallanze(int altri, int senza)
    {
        var parti = new List<string>();
        if (altri > 0)
            parti.Add($"altri {N(altri)} vigneti contati, con meno fallanze");
        if (senza > 0)
            parti.Add($"{N(senza)} vigneti non contati");
        var testo = string.Join("; ", parti);
        return char.ToUpper(testo[0], It) + testo[1..];
    }

    /// <summary>Slide 52: piante con sintomi di esca per vigna (corpo) nelle ultime tre annate con censimento.</summary>
    public static SlidePronta? EscaCorpi(CampoReportFineStagioneDto? campo, int annata, IReadOnlyList<CensimentoEsca>? censimenti = null)
    {
        if (campo is null)
            return null;
        var (esca, luglio, _) = EscaScelta(campo, censimenti, annata);
        var vigne = campo.Vigneti.ToDictionary(v => v.IdVigneto, v => string.IsNullOrWhiteSpace(v.Vigna) ? "senza vigna" : v.Vigna!);
        var anni = esca.Keys.Select(k => k.Anno).Where(a => a <= annata).Distinct().OrderDescending().Take(3).Order().ToList();
        if (anni.Count < 2 || !anni.Contains(annata))
            return null;
        var corpi = esca.Where(e => e.Key.Anno == annata).Select(e => vigne.GetValueOrDefault(e.Key.Vigneto, "senza vigna")).Distinct().Order().ToList();
        if (corpi.Count < 2)
            return null;
        object? Perc(string corpo, int anno)
        {
            var righe = esca.Where(e => e.Key.Anno == anno && vigne.GetValueOrDefault(e.Key.Vigneto, "senza vigna") == corpo).Select(e => e.Value).ToList();
            var piante = righe.Sum(r => r.Controllate);
            return piante > 0 ? R(righe.Sum(r => r.Sintomi) / piante * 100, 2) : null;
        }
        string[] colori = ["#DCDCDC", G, V];
        var dati = new Dictionary<string, object>
        {
            ["escaCorpi"] = new
            {
                tipo = "barre", unita = "Piante con sintomi (%)", w = 900, h = 460, suffisso = "%", decimali = 1,
                categorie = corpi.ToArray(),
                serie = anni.Select((a, i) => new { nome = Anno(a), valori = corpi.Select(c => Perc(c, a)).ToArray(), colore = colori[3 - anni.Count + i] }).ToArray(),
            },
        };
        var corpo2 = "  <div class=\"sezione\">Osservare · il mal dell'esca</div>\n  <h1>I sintomi vigna per vigna negli anni</h1>\n" +
            "  <div class=\"corpo\" style=\"margin-top:14px\">\n" +
            $"    <div class=\"grafico\" style=\"flex:1\"><h3>Piante con sintomi per vigna, {string.Join(", ", anni)} (% delle piante osservate)</h3><div class=\"g\" data-grafico=\"escaCorpi\"></div></div>\n  </div>";
        var fonte = $"Censimenti {(luglio ? "di luglio " : "")}del mal dell'esca in 4Grapes, {string.Join(", ", anni)}: piante con sintomi sulle piante osservate, per vigna. Elaborazione Perleuve con Mappe";
        return new(52, Sezione(52, "slide", corpo2, fonte,
            "Come cambiano i sintomi vigna per vigna. Gli anni in cui si sono censiti vigneti diversi non sono del tutto confrontabili: il consulente lo dice."),
            dati, fonte);
    }
}
