using System.Globalization;
using System.Text.Json.Nodes;
using ProgettoMappe.Contracts;
using ProgettoMappe.Web.ReportFineStagione;
using ProgettoMappe.Web.Tematismi;

namespace ProgettoMappe.Web.IndiceBigot.Matrici;

/// <summary>
/// I dati della pagina a matrici (task #513) nella forma che legge la versione 3 del prototipo di Giovanni
/// (<c>prototipo-dati-satta.json</c>): per vigneto gli anni dei parametri dell'indice, i rilievi 2026 di stato idrico, SFE e
/// danno sul grappolo per causa, vendemmia, stima, fallanze e fasi; per l'azienda la pioggia e le massime per settimana.
/// Tutto dagli snapshot di Mappe (indice, campo e meteo del fine stagione) e dalle vendemmie caricate: mai dal 4g a ogni clic.
/// </summary>
public static class DatiMatrici
{
    private static readonly CultureInfo It = CultureInfo.InvariantCulture;

    public static JsonObject Crea(IndiceBigotReportDto indice, int anno, CampoReportFineStagioneDto? campo, MeteoReportFineStagioneDto? meteo,
        IReadOnlyList<VendemmiaCaricataDto>? vendemmie, DateTimeOffset? estratto)
    {
        var vigne = indice.Vigne.ToDictionary(v => v.Id, v => v.Nome);
        var vitigni = indice.Vitigni.ToDictionary(v => v.Id, v => v.Nome);
        var campoVigneti = (campo?.Vigneti ?? []).ToDictionary(v => v.IdVigneto);
        var legno = (campo?.Vigoria ?? []).Where(v => v.LegnoPotatura is not null).Select(v => (v.IdVigneto, v.Anno)).ToHashSet();
        var tuttiRilievi = (campo?.Rilievi ?? []).Where(r => r.Anno == anno).ToList();
        var rilievi = tuttiRilievi.Where(r => r.IdSubVigneto is null).ToList();
        var nomiTipi = campo?.Sanita?.NomiTipi ?? new Dictionary<int, string>();
        var fasi = campo?.Sanita?.Fasi ?? [];
        var vendemmieCaricate = (vendemmie ?? []).Where(v => v.Anno == anno && !v.Vuota).ToDictionary(v => v.IdVigneto);

        var elenco = new JsonArray();
        foreach (var v in ControlloIndice.SenzaEstirpati(indice, anno).Vigneti.OrderBy(v => v.Nome, StringComparer.CurrentCulture))
        {
            campoVigneti.TryGetValue(v.Id, out var cv);
            var anni = Anni(indice, v.Id, null, anno, legno);
            var (stress, sfe, danno, cause) = DaRilievi(rilievi.Where(r => r.IdVigneto == v.Id), nomiTipi);

            var viti = VendemmieExcel.Viti(cv);
            var prod = (campo?.Produzione ?? []).Where(p => p.IdVigneto == v.Id).ToList();
            var reale = prod.FirstOrDefault(p => p.Anno == anno && !p.Stima);
            var stimata = prod.FirstOrDefault(p => p.Anno == anno && p.Stima);
            var dataVendemmia = vendemmieCaricate.TryGetValue(v.Id, out var vc) && vc.Data is { } dv ? dv.ToString("yyyy-MM-dd", It)
                : DataFase(fasi, v.Id, anno, 4);
            var kg = vc?.ProduzioneKg ?? reale?.RealeVigneto;
            var vend = new JsonObject
            {
                ["kg"] = kg,
                ["kgVite"] = kg is > 0 && viti is { } vt ? Math.Round(kg.Value / vt.Viti, 2) : null,
                ["data"] = dataVendemmia,
                ["pesoGr"] = vc?.PesoGrappoloG,
                ["fallanze"] = reale?.PercFallanze ?? stimata?.PercFallanze,
            };
            var fallanzeAnno = prod.Where(p => p.PercFallanze is not null && p.Anno <= anno).Select(p => (int?)p.Anno).Max();

            var riga = new JsonObject
            {
                ["id"] = v.Id,
                ["nome"] = v.Nome,
                ["vitigno"] = v.IdVitigno is { } iv && vitigni.TryGetValue(iv, out var nv) ? nv : cv?.Vitigno,
                ["vigna"] = v.IdVigna is { } ig && vigne.TryGetValue(ig, out var ng) ? ng : cv?.Vigna,
                ["impianto"] = v.AnnoImpianto,
                ["sup"] = v.Superficie,
                ["piante"] = viti?.Viti is { } p ? Math.Round(p) : null,
                ["irriguo"] = null,
                ["anni"] = anni,
                ["stress"] = stress,
                ["sfe"] = sfe,
                ["danno"] = danno,
                ["cause"] = cause,
                ["vend"] = vend,
                ["stima"] = new JsonObject
                {
                    ["kgVite"] = stimata?.RealeVigneto is > 0 && viti is { } vs ? Math.Round(stimata.RealeVigneto.Value / vs.Viti, 2) : null,
                },
                ["fallanzeAnno"] = fallanzeAnno,
                ["bbch89"] = DataFase(fasi, v.Id, anno, 4),
                ["fasi"] = new JsonObject { ["germ"] = DataFase(fasi, v.Id, anno, 1), ["fior"] = DataFase(fasi, v.Id, anno, 2), ["inv"] = DataFase(fasi, v.Id, anno, 3) },
            };

            // Sotto-vigneti (feedback di Giovanni sulla v2): solo quelli con rilievi nell'annata o con l'indice; stessi dati del
            // vigneto (vendemmia, fasi, produzione) tranne indice per sotto-vigneto e rilievi propri. Nella pagina id = −IdSubVigneto.
            var sub = new JsonArray();
            foreach (var s in indice.Sottovigneti.Where(s => s.IdVigneto == v.Id).OrderBy(s => s.Nome, StringComparer.CurrentCulture))
            {
                var suoi = tuttiRilievi.Where(r => r.IdVigneto == v.Id && r.IdSubVigneto == s.Id).ToList();
                var anniSub = Anni(indice, v.Id, s.Id, anno, legno);
                if (suoi.Count == 0 && anniSub.Count == 0)
                    continue;
                var (st, sf, dn, ca) = DaRilievi(suoi, nomiTipi);
                var rs = (JsonObject)riga.DeepClone();
                rs["id"] = -s.Id;
                rs["nome"] = s.Nome;
                rs["padre"] = v.Id;
                rs["anni"] = anniSub;
                rs["stress"] = st;
                rs["sfe"] = sf;
                rs["danno"] = dn;
                rs["cause"] = ca;
                sub.Add(rs);
            }
            if (sub.Count > 0)
                riga["sub"] = sub;
            elenco.Add(riga);
        }

        return new JsonObject
        {
            ["azienda"] = indice.NomeAzienda,
            ["ente"] = indice.IdAzienda,
            ["anno"] = anno,
            ["estratto"] = (estratto ?? indice.Snapshot ?? DateTimeOffset.UtcNow).ToString("yyyy-MM-ddTHH:mm", It),
            ["vigneti"] = elenco,
            ["meteoSettimane"] = MeteoSettimane(meteo, anno),
            ["meteoFasi"] = new JsonArray(),
            ["morfologiaScala"] = new JsonObject
            {
                ["6"] = "Molto spargolo", ["5"] = "Spargolo", ["4"] = "Medio spargolo", ["3"] = "Medio compatto", ["2"] = "Compatto", ["1"] = "Molto compatto",
            },
        };
    }

    /// <summary>
    /// Pioggia (somma) e massima media della settimana ISO, media dei vigneti con meteo dell'azienda (solo osservato), e pioggia
    /// media della stessa settimana negli anni prima: servono al «completa fino alla vendemmia» dello stress idrico.
    /// </summary>
    public static JsonObject MeteoSettimane(MeteoReportFineStagioneDto? meteo, int anno)
    {
        var r = new JsonObject();
        if (meteo is null)
            return r;
        var storici = meteo.Vigneti.Where(v => v.DatiMeteoStorico).Select(v => v.Id).ToHashSet();
        var giorni = meteo.Giorni.Where(g => !g.Previsione && (storici.Count == 0 || storici.Contains(g.IdVigneto)))
            .GroupBy(g => g.Data)
            .Select(g => (Data: g.Key, Pioggia: Media(g.Select(x => x.Precipitazione)), TMax: Media(g.Select(x => x.TemperaturaMax))))
            .Where(g => g.Data.Year <= anno).ToList();
        var perSettimana = giorni.GroupBy(g => (g.Data.Year, Settimana: ISOWeek.GetWeekOfYear(g.Data.ToDateTime(TimeOnly.MinValue))))
            .Where(g => g.Key.Settimana <= 52)
            .ToDictionary(g => g.Key, g => (Pioggia: g.Sum(x => x.Pioggia ?? 0),
                TMax: g.Select(x => x.TMax).OfType<double>().DefaultIfEmpty(double.NaN).Average() is var t && !double.IsNaN(t) ? (double?)t : null));
        foreach (var w in perSettimana.Keys.Where(k => k.Year == anno).Select(k => k.Settimana).Distinct().Order())
        {
            var prima = perSettimana.Where(p => p.Key.Year < anno && p.Key.Settimana == w).Select(p => p.Value.Pioggia).ToList();
            var q = perSettimana[(anno, w)];
            r[w.ToString(It)] = new JsonObject
            {
                ["p26"] = Math.Round(q.Pioggia, 1),
                ["tx26"] = q.TMax is { } t ? Math.Round(t, 1) : null,
                ["pMedia"] = prima.Count > 0 ? Math.Round(prima.Average(), 1) : null,
            };
        }
        return r;
    }

    /// <summary>I parametri dell'indice per anno del vigneto (o del sotto-vigneto), con l'indice e se c'era il legno di potatura.</summary>
    private static JsonObject Anni(IndiceBigotReportDto indice, int vigneto, int? sub, int anno, HashSet<(int, int)> legno)
    {
        var anni = new JsonObject();
        foreach (var g in indice.Righe.Where(r => r.IdVigneto == vigneto && r.IdSubVigneto == sub && r.Anno <= anno).GroupBy(r => r.Anno).OrderBy(g => g.Key))
        {
            var a = new JsonObject();
            foreach (var r in g)
                if ((r.Avg ?? r.Valore) is { } x)
                    a[r.IdParametro] = Math.Round(x, 2);
            if (g.Any(r => r.Punteggio is not null))
                a["INDICE"] = Math.Round(g.Sum(r => r.Punteggio ?? 0), 1);
            if (g.Any(r => string.Equals(r.IdParametro, "VIGORIA", StringComparison.OrdinalIgnoreCase)))
                a["legno"] = legno.Contains((vigneto, g.Key));
            anni[g.Key.ToString(It)] = a;
        }
        return anni;
    }

    /// <summary>Stato idrico, SFE e danno sul grappolo per causa e giorno (diffusione × intensità; stessa causa nel giorno = il massimo).</summary>
    private static (JsonArray Stress, JsonArray Sfe, JsonArray Danno, JsonObject Cause) DaRilievi(IEnumerable<RilievoFineStagioneDto> rilievi,
        IReadOnlyDictionary<int, string> nomiTipi)
    {
        var mie = rilievi.OrderBy(r => r.Data).ToList();
        var stress = new JsonArray(mie.Where(r => r.StatoIdrico is not null).Select(r => (JsonNode)new JsonArray(Giorno(r.Data), r.StatoIdrico)).ToArray());
        var sfe = new JsonArray(mie.Where(r => r.SfePerVite is > 0).Select(r => (JsonNode)new JsonArray(Giorno(r.Data), Math.Round(r.SfePerVite!.Value, 2))).ToArray());
        var cause = new JsonObject();
        var danno = new JsonArray();
        foreach (var giorno in mie.Where(r => r.Organo is { } o && CalcoloSanitaReport.OrganiGrappolo.Contains(o)
                     && CalcoloSanitaReport.TipiGrappolo.Contains(r.TipoRilievo) && r.PercDiffusione is not null && r.PercIntensita is not null)
                 .GroupBy(r => Giorno(r.Data)))
        {
            var perCausa = giorno.GroupBy(r => NomeCausa(r.TipoRilievo, nomiTipi))
                .ToDictionary(c => c.Key, c => c.Max(r => r.PercDiffusione!.Value * r.PercIntensita!.Value / 100));
            cause[giorno.Key] = new JsonObject(perCausa.Select(c => KeyValuePair.Create(c.Key, (JsonNode?)Math.Round(c.Value, 2))));
            danno.Add(new JsonArray(giorno.Key, Math.Round(Math.Min(100, perCausa.Values.Sum()), 2)));
        }
        return (stress, sfe, danno, cause);
    }

    private static double? Media(IEnumerable<decimal?> valori)
    {
        var l = valori.OfType<decimal>().ToList();
        return l.Count == 0 ? null : (double)l.Average();
    }

    private static string Giorno(DateTime d) => d.ToString("yyyy-MM-dd", It);

    /// <summary>La data media di una fase (1 germogliamento, 2 fioritura, 3 invaiatura, 4 vendemmia) dal giorno dell'anno.</summary>
    private static string? DataFase(IReadOnlyList<FaseFenologicaDto> fasi, int vigneto, int anno, int fase) =>
        fasi.FirstOrDefault(f => f.IdVigneto == vigneto && f.Anno == anno && f.Fase == fase) is { } f && f.Giorno is >= 1 and <= 366
            ? new DateOnly(anno, 1, 1).AddDays((int)Math.Round(f.Giorno) - 1).ToString("yyyy-MM-dd", It)
            : null;

    private static string NomeCausa(int tipo, IReadOnlyDictionary<int, string> nomi) =>
        tipo == CalcoloSanitaReport.Tignole ? "Tignole"
        : nomi.TryGetValue(tipo, out var n) && TematismiRilievi.TipoBreve(n) is { Length: > 0 } breve ? breve
        : $"Tipo {tipo}";
}
