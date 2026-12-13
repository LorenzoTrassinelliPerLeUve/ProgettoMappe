namespace ProgettoMappe.Infrastructure.Fenologia;

/// <summary>Un giorno di meteo del punto: Tmed in °C (se manca: media di Tmin e Tmax, la fa chi legge), pioggia in mm.</summary>
public sealed record GiornoMeteo(DateOnly Data, double? Tmed, double? Pioggia);

/// <summary>Quello che serve per prevedere le fasi di un vigneto in un giorno.</summary>
/// <param name="Vitigno">Nome del vitigno nel DB (si normalizza col pacchetto).</param>
/// <param name="IdPuntoMeteo">Vigneto da cui viene il meteo (se stesso o il più vicino con dati), deve essere nel pacchetto.</param>
/// <param name="Rilievi">Rilievi BBCH dell'anno e dell'anno prima.</param>
/// <param name="Osservato">Meteo osservato del punto, dal 1° settembre dell'anno prima a ieri.</param>
/// <param name="Previsione">
/// Meteo previsto del punto da oggi in avanti (ECMWF 15 giorni): prima della climatologia. Vuota = solo climatologia.
/// </param>
public sealed record IngressiFenologia(
    int IdVigneto, string? Vitigno, double? Latitudine, double? Longitudine, double? QuotaSlm, int? AnnoImpianto,
    int? IdPuntoMeteo, double? DistanzaKm, IReadOnlyList<BbchRilevato> Rilievi,
    IReadOnlyList<GiornoMeteo> Osservato, IReadOnlyList<GiornoMeteo> Previsione);

public sealed record PrevisioneFase(
    string Fase, string Nome, int Bbch, string Stato, DateOnly? DataRaggiunta, DateOnly? DataPrevista, int? Forbice,
    string? Metodo, string? Situazione, int? GiorniMancano);

public sealed record PrevisioneVigneto(
    int IdVigneto, int Anno, DateOnly Giorno, string? VitignoModello, int? IdPuntoMeteo, double? DistanzaKm,
    string? Avviso, IReadOnlyList<PrevisioneFase> Fasi);

/// <summary>
/// La previsione di un vigneto (task #487), come <c>script/04_ml_stagione.py</c> dell'analista nel giorno t0 = ieri
/// (l'ultimo giorno con il meteo osservato): somma termica GFV (osservato fino a t0, poi previsione, poi climatologia del
/// punto), residuo del passo 3 (GDD+ML), metodi RILIEVO e PRECEDENTE e regola SCELTO del passo 3c, poi il «ML in
/// stagione» del passo a. Il ML è stato allenato dal 1° marzo e fino a 90 giorni prima della fase: fuori da lì si usa
/// SCELTO. Forbice = 80% degli errori della prova lascia-fuori-un-anno, per fascia di giorni che mancano.
/// </summary>
public static class MotoreFenologia
{
    public const int FinestraMl = 90;

    public static readonly IReadOnlyDictionary<string, string> Nomi = new Dictionary<string, string>
    {
        ["G09"] = "Germogliamento", ["F65"] = "Fioritura", ["I81"] = "Invaiatura", ["M85"] = "Rammollimento",
        ["V89"] = "Vendemmia",
    };

    public static PrevisioneVigneto Prevedi(PacchettoFenologia p, IngressiFenologia v, DateOnly oggi)
    {
        var anno = oggi.Year;
        var t0 = oggi.DayOfYear - 1;
        var vitigno = p.Normalizza(v.Vitigno);
        string? avviso = null;
        if (v.DistanzaKm > p.MaxKm) avviso = $"Punto meteo a {v.DistanzaKm:0} km: previsione poco affidabile.";

        var (giorni, bbch) = FasiDaRilievi.Serie(v.Rilievi, anno, t0);
        var raggiunte = PacchettoFenologia.Ordine.ToDictionary(f => f, f =>
            p.Fasi.TryGetValue(f, out var m) ? FasiDaRilievi.Trova(giorni, bbch, m.Bbch) : null);

        Climatologia? clima = v.IdPuntoMeteo is { } id && p.Punti.TryGetValue(id, out var c) ? c : null;
        if (clima is null)
            return new PrevisioneVigneto(v.IdVigneto, anno, oggi, vitigno, v.IdPuntoMeteo, v.DistanzaKm,
                "Nessun punto meteo con la climatologia: previsione non possibile.",
                PacchettoFenologia.Ordine.Where(p.Fasi.ContainsKey).Select(f => SoloRaggiunta(p.Fasi[f], raggiunte[f], anno)).ToList());

        var serie = SerieAnno(p, v, clima, anno, t0);
        var cumT0 = 0.0;
        for (var i = 0; i < t0 && i < serie.Gfv.Length; i++) cumT0 += serie.Gfv[i];
        var annoPrima = FasiDaRilievi.Serie(v.Rilievi, anno - 1);

        var fasi = new List<PrevisioneFase>();
        foreach (var codice in PacchettoFenologia.Ordine)
        {
            if (!p.Fasi.TryGetValue(codice, out var m)) continue;
            var raggiunta = raggiunte[codice];
            if (raggiunta is not null) { fasi.Add(SoloRaggiunta(m, raggiunta, anno)); continue; }

            var soglia = m.Soglia(vitigno);
            var gdd = Arrivo(serie.Gfv, 0, soglia);
            var corr = m.Residuo.Prevedi(Valori(m.Residuo, new Dictionary<string, double>
            {
                ["Latitudine"] = N(v.Latitudine), ["Longitudine"] = N(v.Longitudine), ["QuotaSLM"] = N(v.QuotaSlm),
                ["Eta"] = v.AnnoImpianto is { } ai && anno - ai is >= 0 and < 150 ? anno - ai : double.NaN,
                ["DistanzaKm"] = N(v.DistanzaKm), ["Tmed_genfeb"] = serie.TmedGenFeb, ["Pioggia_novmar"] = serie.PioggiaNovMar,
                ["AnomaliaAnnoPrima"] = AnomaliaAnnoPrima(p, m, codice, annoPrima, anno - 1),
            }), vitigno);

            var x = new Dictionary<string, double>
            {
                ["t0"] = t0, ["cum_t0"] = cumT0, ["cum_su_soglia"] = soglia != 0 ? cumT0 / soglia : double.NaN,
                ["gdd_mancano"] = gdd - t0, ["gddml_mancano"] = gdd + corr - t0,
                ["bbch"] = double.NaN, ["eta_ril"] = double.NaN, ["gap"] = double.NaN, ["ril_mancano"] = double.NaN,
                ["n_ril"] = 0, ["prec"] = -1, ["eta_prec"] = double.NaN, ["prec_mancano"] = double.NaN,
                ["Lat"] = N(v.Latitudine), ["Quota"] = N(v.QuotaSlm), ["Km"] = N(v.DistanzaKm),
            };
            var vicino = false;
            if (giorni.Length > 0)
            {
                var (dr, b) = (giorni[^1], bbch[^1]);
                x["bbch"] = b; x["eta_ril"] = t0 - dr; x["gap"] = m.Bbch - b; x["n_ril"] = giorni.Length;
                x["ril_mancano"] = Arrivo(serie.Gfv, dr, MancaRilievo(m, b / 5 * 5)) - t0;
                vicino = t0 - dr <= p.EtaRilievoMax && m.Bbch - b <= p.GapMax;
            }
            var ordine = Array.IndexOf(PacchettoFenologia.Ordine, codice);
            for (var j = ordine - 1; j >= 0; j--)
            {
                var prec = PacchettoFenologia.Ordine[j];
                if (raggiunte[prec] is not { Giorno: { } gp } rp || rp.GiornoNoto > t0) continue;
                var serve = vitigno is not null && m.MancaPrecedenteVitigno.TryGetValue($"{prec}|{vitigno}", out var sv) ? sv
                    : m.MancaPrecedente.TryGetValue(prec, out var s2) ? s2 : double.NaN;
                x["prec"] = j; x["eta_prec"] = t0 - gp; x["prec_mancano"] = Arrivo(serie.Gfv, gp, serve) - t0;
                break;
            }
            var situazione = vicino && double.IsFinite(x["ril_mancano"]) ? "A"
                : double.IsFinite(x["prec_mancano"]) ? "B" : "C";
            var regola = m.Regole.TryGetValue(situazione, out var r) ? r : "GDD+ML";
            var scelto = regola switch
            {
                "RILIEVO" => x["ril_mancano"],
                "PRECEDENTE" => x["prec_mancano"],
                _ => x["gddml_mancano"],
            };
            if (!double.IsFinite(scelto)) { scelto = x["gddml_mancano"]; regola = "GDD+ML"; }
            x["scelto_mancano"] = scelto;

            double mancano;
            string metodo;
            if (t0 >= p.InizioGfv && double.IsFinite(scelto) && scelto <= FinestraMl)
            {
                mancano = m.Stagione.Prevedi(Valori(m.Stagione, x), vitigno);
                metodo = "ML in stagione";
            }
            else
            {
                mancano = scelto;
                metodo = regola;
            }
            if (!double.IsFinite(mancano))
            {
                fasi.Add(new PrevisioneFase(codice, Nomi[codice], m.Bbch, "non prevedibile", null, null, null, null, situazione, null));
                continue;
            }
            var giorniMancano = Math.Max(1, (int)Math.Round(mancano, MidpointRounding.AwayFromZero));
            var forbice = m.Forbice.FirstOrDefault(f => giorniMancano >= f.Da && giorniMancano <= f.A)?.Giorni
                ?? m.Forbice.LastOrDefault()?.Giorni;
            fasi.Add(new PrevisioneFase(codice, Nomi[codice], m.Bbch, "prevista", null, Data(anno, t0 + giorniMancano),
                forbice is { } fb ? (int)Math.Ceiling(fb) : null, metodo, situazione, giorniMancano));
        }
        return new PrevisioneVigneto(v.IdVigneto, anno, oggi, vitigno, v.IdPuntoMeteo, v.DistanzaKm, avviso, fasi);
    }

    /// <summary>Data del giorno dell'anno (1 = 1° gennaio; oltre la fine dell'anno va nell'anno dopo).</summary>
    public static DateOnly Data(int anno, int giorno) => new DateOnly(anno, 1, 1).AddDays(giorno - 1);

    /// <summary>
    /// Il giorno in cui la somma, partendo dopo il giorno <paramref name="da"/>, arriva a <paramref name="serve"/>
    /// (<c>arrivo</c> dello script); NaN se non ci arriva entro l'anno.
    /// </summary>
    public static double Arrivo(double[] incrementi, int da, double serve)
    {
        if (!double.IsFinite(serve)) return double.NaN;
        var somma = 0.0;
        for (var j = Math.Max(da, 0); j < incrementi.Length; j++)
        {
            somma += incrementi[j];
            if (somma >= serve) return j + 1;
        }
        return double.NaN;
    }

    internal sealed record SerieMeteo(double[] Gfv, double TmedGenFeb, double PioggiaNovMar);

    /// <summary>
    /// Incrementi GFV dell'anno (indice 0 = 1° gennaio): osservato fino a t0 (giorno mancante = climatologia, lo script
    /// interpolava i buchi fino a 10 giorni), poi la previsione se c'è, poi la climatologia. Più le due variabili del
    /// residuo: Tmed media 1/1–28/2 e pioggia 1/11 dell'anno prima – 31/3, con lo stesso riempimento.
    /// </summary>
    internal static SerieMeteo SerieAnno(PacchettoFenologia p, IngressiFenologia v, Climatologia c, int anno, int t0)
    {
        var oss = new Dictionary<DateOnly, GiornoMeteo>();
        foreach (var g in v.Osservato) oss[g.Data] = g;
        var prev = new Dictionary<DateOnly, GiornoMeteo>();
        foreach (var g in v.Previsione) prev[g.Data] = g;

        GiornoMeteo? Giorno(int i)
        {
            var d = Data(anno, i + 1);
            if (i < t0) return oss.GetValueOrDefault(d);
            return prev.GetValueOrDefault(d);
        }

        var gfv = new double[366];
        var tmed = new double[366];
        var pioggia = new double[366];
        for (var i = 0; i < 366; i++)
        {
            var g = Giorno(i);
            tmed[i] = g?.Tmed ?? c.Tmed[i];
            pioggia[i] = g?.Pioggia ?? (i < t0 ? 0 : c.Pioggia[i]);
            var inc = g?.Tmed is { } t ? Math.Max(t - p.BaseGfv, 0) : c.Gfv[i];
            gfv[i] = i < p.InizioGfv - 1 || double.IsNaN(inc) ? 0 : inc;
        }
        var genFeb = tmed.Take(59).Where(double.IsFinite).DefaultIfEmpty(double.NaN).Average();
        var primaNov = new DateOnly(anno - 1, 1, 1).AddDays(304);
        var annoPrima = v.Osservato.Where(g => g.Data >= primaNov && g.Data.Year == anno - 1).ToList();
        var novMar = annoPrima.Count == 0 ? double.NaN
            : annoPrima.Sum(g => g.Pioggia ?? 0) + pioggia.Take(90).Where(double.IsFinite).Sum();
        return new SerieMeteo(gfv, genFeb, novMar);
    }

    private static double AnomaliaAnnoPrima(PacchettoFenologia p, FaseModello m, string codice, (int[] G, int[] B) serie, int anno)
    {
        var f = FasiDaRilievi.Trova(serie.G, serie.B, m.Bbch);
        return f?.Giorno is { } g && p.Media(codice, anno) is { } media ? g - media : double.NaN;
    }

    /// <summary><c>manca_ril</c>: il gruppo di BBCH, altrimenti il più vicino entro 10 punti.</summary>
    private static double MancaRilievo(FaseModello m, int gruppo)
    {
        if (m.MancaRilievo.TryGetValue(gruppo, out var v)) return v;
        if (m.MancaRilievo.Count == 0) return double.NaN;
        var vicino = m.MancaRilievo.Keys.OrderBy(k => Math.Abs(k - gruppo)).ThenBy(k => k).First();
        return Math.Abs(vicino - gruppo) <= 10 ? m.MancaRilievo[vicino] : double.NaN;
    }

    private static double[] Valori(ModelloAlberi modello, IReadOnlyDictionary<string, double> x)
    {
        var nomi = modello.Caratteristiche;
        var valori = new double[nomi.Count - 1];
        for (var i = 0; i < valori.Length; i++)
            valori[i] = x.TryGetValue(nomi[i], out var val) ? val
                : throw new InvalidOperationException($"Il modello chiede «{nomi[i]}», che Mappe non calcola.");
        return valori;
    }

    private static PrevisioneFase SoloRaggiunta(FaseModello m, FaseRaggiunta? r, int anno) => r is null
        ? new PrevisioneFase(m.Codice, Nomi[m.Codice], m.Bbch, "non prevedibile", null, null, null, null, null, null)
        : new PrevisioneFase(m.Codice, Nomi[m.Codice], m.Bbch, "raggiunta", Data(anno, r.Giorno ?? r.GiornoNoto), null, null,
            r.Giorno is null ? "primo rilievo oltre la soglia" : "rilievi", null, null);

    private static double N(double? x) => x ?? double.NaN;
}
