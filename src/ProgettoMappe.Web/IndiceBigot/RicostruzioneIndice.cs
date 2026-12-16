using System.Globalization;
using ProgettoMappe.Contracts;

namespace ProgettoMappe.Web.IndiceBigot;

/// <summary>Un valore proposto per un parametro mancante o debole, con il perché. Si usa solo se il consulente lo conferma.</summary>
public sealed record PropostaRicostruzione(int IdVigneto, string Parametro, double Valore, string Motivo);

/// <summary>L'estate (1/6–31/8) di un'annata su un punto meteo: pioggia, pioggia media degli anni prima, giorni di fila senza pioggia.</summary>
public sealed record EstateMeteo(double PioggiaMm, double? PioggiaStoricaMm, int AnniStorico, int GiorniSenzaPioggia);

/// <summary>
/// Ricostruzione dei dati mancanti dell'indice (task #501, punto 4 delle richieste di Giovanni Bigot): **proposte**, sempre motivate, da
/// rivedere con Giovanni parametro per parametro (le soglie sono costanti qui sotto, non decisioni). Mai scritte da sole: il consulente
/// le conferma e diventano correzioni a mano con il motivo «Ricostruita: …».
/// <list type="bullet">
/// <item>Stress idrico: la mediana degli anni prima del vigneto (o degli altri vigneti dell'azienda nell'annata), +1 classe con l'estate
/// secca (piogge giugno–agosto almeno il 40% sotto lo storico o 30 giorni di fila senza pioggia), −1 con l'estate piovosa; irriguo = al
/// più «medio»; mai sotto quello già rilevato.</item>
/// <item>Morfologia del grappolo: mediana degli anni prima, poi dello stesso vitigno in azienda nell'annata, poi dell'azienda.</item>
/// <item>Biodiversità: l'ultimo anno prima, poi la mediana dell'azienda nell'annata (dato aziendale esteso), poi 3; mai 0 (lo 0 lo mette
/// solo il consulente a mano).</item>
/// </list>
/// </summary>
public static class RicostruzioneIndice
{
    public const double GiornoPiovosoMm = 1;
    public const double EstateSeccaQuota = -0.4, EstatePiovosaQuota = 0.4;
    public const int GiorniSecchiSoglia = 30, GiorniSecchiPiovosa = 15, AnniStoricoMinimi = 5;
    public const double BiodiversitaPredefinita = 3;

    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("it-IT");

    /// <summary>Le righe meteo osservate di un punto (un vigneto o la media dell'azienda), giorno per giorno.</summary>
    public static EstateMeteo? Estate(IReadOnlyCollection<GiornoMeteoReportDto> giorni, int anno)
    {
        static bool InEstate(DateOnly d) => d.Month is >= 6 and <= 8;
        var perAnno = giorni.Where(g => !g.Previsione && g.Precipitazione is not null && InEstate(g.Data))
            .GroupBy(g => g.Data.Year)
            .ToDictionary(g => g.Key, g => g.GroupBy(x => x.Data).Select(d => (Giorno: d.Key, Mm: (double)d.Average(x => x.Precipitazione!.Value)))
                .OrderBy(x => x.Giorno).ToList());
        // Un'estate conta se ha almeno il 90% dei 92 giorni.
        const int GiorniMinimi = 83;
        if (!perAnno.TryGetValue(anno, out var questa) || questa.Count < GiorniMinimi)
            return null;
        var storico = perAnno.Where(kv => kv.Key < anno && kv.Value.Count >= GiorniMinimi).Select(kv => kv.Value.Sum(x => x.Mm)).ToList();
        int fila = 0, massimo = 0;
        foreach (var (_, mm) in questa)
        {
            fila = mm < GiornoPiovosoMm ? fila + 1 : 0;
            massimo = Math.Max(massimo, fila);
        }
        return new EstateMeteo(questa.Sum(x => x.Mm), storico.Count >= AnniStoricoMinimi ? storico.Average() : null, storico.Count, massimo);
    }

    /// <summary>Il meteo di un vigneto: il suo, altrimenti la media giornaliera dei vigneti dell'azienda.</summary>
    public static IReadOnlyCollection<GiornoMeteoReportDto> MeteoDel(MeteoReportFineStagioneDto meteo, int idVigneto)
    {
        var suoi = meteo.Giorni.Where(g => g.IdVigneto == idVigneto).ToList();
        if (suoi.Count > 0)
            return suoi;
        return meteo.Giorni.Where(g => !g.Previsione && g.Precipitazione is not null).GroupBy(g => g.Data)
            .Select(g => new GiornoMeteoReportDto(0, g.Key, false, g.Average(x => x.Precipitazione!.Value), null, null, null)).ToList();
    }

    /// <summary>
    /// Le proposte per i (vigneto, parametro) di <paramref name="daRicostruire"/> nell'<paramref name="anno"/>. <paramref name="righe"/>: le
    /// righe dell'indice dell'azienda, tutti gli anni. <paramref name="estate"/>: l'estate del vigneto (null se non c'è meteo);
    /// <paramref name="irriguo"/>: true/false se si sa, null se no.
    /// </summary>
    public static IReadOnlyList<PropostaRicostruzione> Proponi(IReadOnlyCollection<RigaIndiceParametroDto> righe, int anno,
        IEnumerable<(int IdVigneto, string Parametro)> daRicostruire, IReadOnlyDictionary<int, int?> vitigni,
        Func<int, EstateMeteo?> estate, Func<int, bool?> irriguo)
    {
        var perVigneto = righe.Where(r => r.IdSubVigneto is null && r.Valore is not null)
            .ToLookup(r => (r.IdVigneto, P: r.IdParametro.ToUpperInvariant()));
        var dellAnno = righe.Where(r => r.IdSubVigneto is null && r.Anno == anno && r.Valore is not null)
            .ToLookup(r => r.IdParametro.ToUpperInvariant());
        var proposte = new List<PropostaRicostruzione>();

        foreach (var (id, parametro) in daRicostruire.Distinct())
        {
            var p = parametro.ToUpperInvariant();
            var prima = perVigneto[(id, p)].Where(r => r.Anno < anno).OrderBy(r => r.Anno).ToList();
            var altriVigneti = dellAnno[p].Where(r => r.IdVigneto != id).ToList();
            var proposta = p switch
            {
                "REGIME IDRICO" => StressIdrico(id, anno, prima, altriVigneti, perVigneto[(id, p)].FirstOrDefault(r => r.Anno == anno)?.Valore,
                    estate(id), irriguo(id)),
                "MORFOLOGIA" => Morfologia(id, prima, altriVigneti, vitigni),
                "BIODIVERSITA" => Biodiversita(id, prima, altriVigneti),
                _ => null,
            };
            if (proposta is not null)
                proposte.Add(proposta);
        }
        return proposte;
    }

    private static PropostaRicostruzione StressIdrico(int id, int anno, List<RigaIndiceParametroDto> prima, List<RigaIndiceParametroDto> altri,
        double? rilevato, EstateMeteo? estate, bool? irriguo)
    {
        var motivi = new List<string>();
        double base_;
        if (prima.Count > 0)
        {
            base_ = Math.Round(Mediana(prima.Select(r => r.Valore!.Value)));
            motivi.Add($"negli anni prima {Classe(base_)} ({string.Join(", ", prima.Select(r => $"{r.Anno}: {Classe(r.Valore!.Value)}"))})");
        }
        else if (altri.Count > 0)
        {
            base_ = Math.Round(Mediana(altri.Select(r => r.Valore!.Value)));
            motivi.Add($"nessun anno prima: gli altri {altri.Count} vigneti dell'azienda nel {anno} sono {Classe(base_)} (mediana)");
        }
        else
        {
            base_ = 2;
            motivi.Add("nessun dato del vigneto né dell'azienda: si parte da medio");
        }

        var valore = base_;
        if (estate is { } e)
        {
            var quota = e.PioggiaStoricaMm is { } s and > 0 ? e.PioggiaMm / s - 1 : (double?)null;
            var testoPioggia = quota is { } q
                ? $"piogge giugno–agosto {e.PioggiaMm.ToString("0", Cultura)} mm, {(q * 100).ToString("+0;-0;0", Cultura)}% dello storico ({e.AnniStorico} anni)"
                : $"piogge giugno–agosto {e.PioggiaMm.ToString("0", Cultura)} mm (storico troppo corto)";
            motivi.Add($"estate {anno}: {e.GiorniSenzaPioggia} giorni di fila senza pioggia, {testoPioggia}");
            if (quota <= EstateSeccaQuota || e.GiorniSenzaPioggia >= GiorniSecchiSoglia)
            {
                valore += 1;
                motivi.Add("estate secca → +1");
            }
            else if (quota >= EstatePiovosaQuota && e.GiorniSenzaPioggia < GiorniSecchiPiovosa)
            {
                valore -= 1;
                motivi.Add("estate piovosa → −1");
            }
        }
        else
        {
            motivi.Add("meteo dell'estate non disponibile");
        }

        if (irriguo == true && valore > 2)
        {
            valore = 2;
            motivi.Add("irriguo → al più medio");
        }
        else if (irriguo == false)
        {
            motivi.Add("non irriguo");
        }
        else if (irriguo is null)
        {
            motivi.Add("irrigazione non indicata nel bilancio idrico");
        }
        valore = Math.Clamp(valore, 0, 4);
        if (rilevato is { } r && r > valore)
        {
            valore = r;
            motivi.Add($"ma già rilevato {Classe(r)}: si tiene quello");
        }
        return new PropostaRicostruzione(id, "REGIME IDRICO", valore, $"{Classe(valore)}: {string.Join("; ", motivi)}.");
    }

    private static PropostaRicostruzione? Morfologia(int id, List<RigaIndiceParametroDto> prima, List<RigaIndiceParametroDto> altri,
        IReadOnlyDictionary<int, int?> vitigni)
    {
        if (prima.Count > 0)
        {
            var v = Math.Round(Mediana(prima.Select(r => r.Valore!.Value)), 1);
            return new(id, "MORFOLOGIA", v, $"{Testo(v)}: mediana degli anni prima ({string.Join(", ", prima.Select(r => $"{r.Anno}: {Testo(r.Valore!.Value)}"))}).");
        }
        var vitigno = vitigni.GetValueOrDefault(id);
        var stesso = altri.Where(r => vitigno is not null && vitigni.GetValueOrDefault(r.IdVigneto) == vitigno).ToList();
        if (stesso.Count > 0)
        {
            var v = Math.Round(Mediana(stesso.Select(r => r.Valore!.Value)), 1);
            return new(id, "MORFOLOGIA", v, $"{Testo(v)}: nessun anno prima; mediana dei {stesso.Count} vigneti dello stesso vitigno in azienda.");
        }
        if (altri.Count > 0)
        {
            var v = Math.Round(Mediana(altri.Select(r => r.Valore!.Value)), 1);
            return new(id, "MORFOLOGIA", v, $"{Testo(v)}: nessun anno prima né stesso vitigno; mediana dei {altri.Count} vigneti dell'azienda.");
        }
        return null;
    }

    private static PropostaRicostruzione Biodiversita(int id, List<RigaIndiceParametroDto> prima, List<RigaIndiceParametroDto> altri)
    {
        // Mai 0 in automatico: uno 0 degli anni prima o dell'azienda non si estende.
        if (prima.LastOrDefault(r => r.Valore > 0) is { } ultimo)
            return new(id, "BIODIVERSITA", ultimo.Valore!.Value,
                $"{ultimo.Valore.Value.ToString("0.#", Cultura)}: valore del {ultimo.Anno}, l'ultimo anno con il dato.");
        var azienda = altri.Where(r => r.Valore > 0).ToList();
        if (azienda.Count > 0)
        {
            var v = Math.Round(Mediana(azienda.Select(r => r.Valore!.Value)));
            return new(id, "BIODIVERSITA", v, $"{v.ToString("0.#", Cultura)}: dato aziendale esteso al vigneto (mediana di {azienda.Count} vigneti).");
        }
        return new(id, "BIODIVERSITA", BiodiversitaPredefinita, "3: valore predefinito (nessun dato del vigneto né dell'azienda).");
    }

    private static double Mediana(IEnumerable<double> valori)
    {
        var o = valori.Order().ToList();
        return o.Count % 2 == 1 ? o[o.Count / 2] : (o[o.Count / 2 - 1] + o[o.Count / 2]) / 2;
    }

    private static string Classe(double v) => $"{CalcoloIndiceBigot.ClasseStressIdrico(v)?.ToLowerInvariant() ?? "?"} ({v:0})";

    private static string Testo(double v) => $"{v.ToString("0.#", Cultura)} ({CalcoloIndiceBigot.ClasseMorfologia(v)?.ToLowerInvariant() ?? "?"})";
}
