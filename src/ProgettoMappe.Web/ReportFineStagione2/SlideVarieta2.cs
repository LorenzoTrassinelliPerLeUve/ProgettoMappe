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
        // Etichette che non si coprono (task #513, PDF di Satta: nomi delle varietà uno sull'altro e sulla scritta del limite):
        // le posizioni le sceglie Mappe con le stesse misure del kit, la scritta del limite va in alto a destra sulla retta.
        var posEtichetta = new[] { massimo * 0.74, massimo * 0.74 - massimo * 0.1 };
        var posizioni = PosizioniEtichette(varieta.Select(v => (v.Kg, v.Sfe, v.Ettari, v.Nome)).ToList(), massimo, posEtichetta);
        var dati = new Dictionary<string, object>
        {
            ["sfeVarieta"] = new
            {
                tipo = "dispersione", w = LarghezzaDispersione, h = AltezzaDispersione, colora = "sotto",
                x = new { unita = "Produzione (kg per vite)", min = 0, max = massimo, passo = 0.5 },
                y = new { unita = "SFE (m² per vite)", min = 0, max = massimo, passo = 0.5 },
                retta = new { pendenza = 1, etichetta = "limite 1 m²/kg", zona = "troppa uva per la foglia", posEtichetta },
                punti = varieta.Select((v, i) => new { nome = v.Nome, x = R(v.Kg, 2), y = R(v.Sfe, 2), peso = R(v.Ettari, 2), pos = posizioni[i] }).ToArray(),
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

    internal const int LarghezzaDispersione = 900, AltezzaDispersione = 600;

    /// <summary>
    /// Posizione dell'etichetta di ogni punto della dispersione ([dx, dy, ancoraggio] del kit), scelta fra otto intorno al punto: la
    /// prima che non copre etichette già messe, altri punti né la scritta del limite e resta dentro il disegno; se nessuna è libera,
    /// quella che copre meno. Misure del kit: margini 84/24/14/72, raggio 6 + 3,2·√ettari, testo 18 px (largo circa 0,6 per lettera).
    /// </summary>
    public static object[] PosizioniEtichette(IReadOnlyList<(double X, double Y, double Peso, string Nome)> punti, double massimo, double[] posLimite)
    {
        const double ml = 84, mr = 24, mt = 14, mb = 72;
        double iw = LarghezzaDispersione - ml - mr, ih = AltezzaDispersione - mt - mb;
        double Px(double v) => ml + iw * v / massimo;
        double Py(double v) => mt + ih * (massimo - v) / massimo;
        static double Largo(string s) => s.Length * 18 * 0.62 + 4;
        var occupati = new List<(double X0, double Y0, double X1, double Y1)>();
        var limite = (X0: Px(posLimite[0]), Y0: Py(posLimite[1]) - 20, X1: Px(posLimite[0]) + Largo("limite 1 m²/kg") + 6, Y1: Py(posLimite[1]) + 6);
        occupati.Add(limite);
        var cerchi = punti.Select(p => (X: Px(p.X), Y: Py(p.Y), R: 6 + 3.2 * Math.Sqrt(Math.Max(p.Peso, 0)))).ToList();
        foreach (var c in cerchi)
            occupati.Add((c.X - c.R, c.Y - c.R, c.X + c.R, c.Y + c.R));
        static double Copre((double X0, double Y0, double X1, double Y1) a, (double X0, double Y0, double X1, double Y1) b) =>
            Math.Max(0, Math.Min(a.X1, b.X1) - Math.Max(a.X0, b.X0)) * Math.Max(0, Math.Min(a.Y1, b.Y1) - Math.Max(a.Y0, b.Y0));
        (double Dx, double Dy, string A)[] Candidati(double r) =>
        [
            (r + 6, 6, "start"), (-(r + 6), 6, "end"), (0, -(r + 8), "middle"), (0, r + 22, "middle"),
            (r + 4, -(r + 2), "start"), (-(r + 4), -(r + 2), "end"), (r + 4, r + 18, "start"), (-(r + 4), r + 18, "end"),
            (0, -(r + 32), "middle"), (0, r + 46, "middle"), (r + 4, -(r + 26), "start"), (r + 4, r + 42, "start"),
            (-(r + 4), -(r + 26), "end"), (-(r + 4), r + 42, "end"),
        ];
        (double X0, double Y0, double X1, double Y1) Rettangolo(int i, (double Dx, double Dy, string A) c)
        {
            var (x, y, _) = cerchi[i];
            var w = Largo(punti[i].Nome);
            var tx = x + c.Dx;
            var x0 = c.A == "end" ? tx - w : c.A == "middle" ? tx - w / 2 : tx;
            return (x0 - 2, y + c.Dy - 17, x0 + w, y + c.Dy + 6);
        }
        var scelte = new (double Dx, double Dy, string A)?[punti.Count];
        double Costo(int i, (double Dx, double Dy, string A) c)
        {
            var rett = Rettangolo(i, c);
            var costo = occupati.Where((o, k) => k != i + 1).Sum(o => Copre(rett, o));
            for (var j = 0; j < punti.Count; j++)
                if (j != i && scelte[j] is { } altra)
                    costo += Copre(rett, Rettangolo(j, altra));
            if (rett.X0 < ml || rett.X1 > LarghezzaDispersione - mr || rett.Y0 < 0 || rett.Y1 > mt + ih)
                costo += 100_000;
            return costo;
        }
        // Prima i punti più affollati, così hanno più scelta; poi qualche giro in cui ogni etichetta si risposta se trova di meglio.
        var ordine = Enumerable.Range(0, punti.Count)
            .OrderByDescending(i => cerchi.Count(c => Math.Abs(c.X - cerchi[i].X) < 160 && Math.Abs(c.Y - cerchi[i].Y) < 60)).ToList();
        for (var giro = 0; giro < 6; giro++)
        {
            var cambiato = false;
            foreach (var i in ordine)
            {
                var attuale = scelte[i];
                var meglio = attuale is { } a ? Costo(i, a) : double.MaxValue;
                if (meglio == 0)
                    continue;
                foreach (var cand in Candidati(cerchi[i].R))
                {
                    var costo = Costo(i, cand);
                    if (costo < meglio)
                        (meglio, scelte[i], cambiato) = (costo, cand, true);
                    if (costo == 0)
                        break;
                }
            }
            if (!cambiato)
                break;
        }
        var risultato = new object[punti.Count];
        for (var i = 0; i < punti.Count; i++)
        {
            var c = scelte[i] ?? Candidati(cerchi[i].R)[0];
            risultato[i] = new object[] { Math.Round(c.Dx, 1), Math.Round(c.Dy, 1), c.A };
        }
        return risultato;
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
        var analisi = (campo.Rilievi ?? []).Where(r => r.Anno == annata && r.TipoRilievo == 110 && (r.AciditaTotale is > 0 || r.Ph is > 0)).ToList();
        DateTime? ultimoPrelievo = analisi.Count > 0 ? analisi.Max(r => r.Data.Date) : null;
        string Analisi(Func<RilievoFineStagioneDto, double?> valore, int decimali, string unita, string nome)
        {
            var giorno = analisi.Where(r => r.Data.Date == ultimoPrelievo && valore(r) is > 0).GroupBy(r => r.IdVigneto)
                .Select(g => g.Average(r => valore(r)!.Value)).ToList();
            return giorno.Count == 0
                ? Kpi("n.d.", "", nome, ultimoPrelievo is null ? "analisi delle uve non ancora nei dati di Mappe" : "non misurato all'ultimo prelievo")
                : Kpi(N(giorno.Average(), decimali), unita, nome, $"{ultimoPrelievo:dd/MM}, media di {N(giorno.Count)} vigneti");
        }
        var corpo = "  <div class=\"sezione\">Osservare · l'uva</div>\n  <h1>La maturazione in numeri</h1>\n" +
            "  <div class=\"corpo\" style=\"margin-top:34px;flex:none\">\n    <div class=\"kpi-griglia\" style=\"grid-template-columns:repeat(4,1fr)\">\n" +
            Riquadro(invaiatura, "piena invaiatura") + "\n" + Riquadro(vendemmia, "vendemmia") + "\n" +
            // Mai segnaposto fra quadre in una slide automatica (vanno al cliente così): acidità e pH dall'ultimo giorno di analisi delle
            // uve (rilievi tipo 110, dba #513), «n.d.» finché lo snapshot non ha le colonne o l'annata non ha analisi.
            Analisi(a => a.AciditaTotale, 1, "g/l", "acidità totale all'ultimo prelievo") + "\n" +
            Analisi(a => a.Ph, 2, "", "pH all'ultimo prelievo") +
            "\n    </div>\n  </div>";
        var fonte = $"Invaiatura e vendemmia: rilievi BBCH 4Grapes {annata}, media dei vigneti (giorno medio della fase)." +
            (ultimoPrelievo is { } up ? $" Acidità e pH: analisi delle uve 4Grapes del {up:dd/MM/yyyy}, media dei vigneti analizzati quel giorno." : "");
        return new(33, Sezione(33, "slide", corpo, fonte,
            "Quattro numeri per inquadrare la maturazione. Invaiatura e vendemmia vengono dai rilievi; acidità e pH non sono in 4Grapes per Mappe: il consulente li scrive dalle analisi delle uve (tasto E)."),
            new Dictionary<string, object>(), fonte);
    }
}
