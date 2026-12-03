using ProgettoMappe.Contracts;
using ProgettoMappe.Web.ReportFineStagione;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>Un giorno di meteo dell'azienda (solo dati osservati, mai previsioni); <c>Ripiego</c> = dagli altri vigneti.</summary>
public sealed record GiornoClima(DateOnly Data, double? Pioggia, double? TMin, double? TMed, double? TMax, bool Ripiego = false)
{
    /// <summary>Temperatura media del giorno: quella registrata, altrimenti (minima + massima) / 2.</summary>
    public double? Media => TMed ?? (TMin is { } a && TMax is { } b ? (a + b) / 2 : null);
}

/// <summary>I numeri di un'annata nel periodo di confronto. <c>GiorniRipiego</c> = giorni presi dagli altri vigneti.</summary>
public sealed record AnnataClima(int Anno, double GradiGiorno, double Pioggia, double TMedia, int Giorni30, int Giorni35LugAgo,
    int Notti20LugAgo, double? TMaxAgosto, double PioggiaLugAgo, int GiorniRipiego = 0);

/// <summary>Un mese di un'annata: massima e media medie, pioggia, giornate con massima ≥ 30 °C e notti con minima ≥ 20 °C.</summary>
public sealed record MeseClima(int Anno, int Mese, double? TMax, double? TMed, double? Pioggia, int Giorni30, int Notti20);

/// <summary>
/// Il clima delle slide 10-13 e 16 del kit dai dati meteo che Mappe ha già (snapshot <c>rfs.sqlite</c>, vista <c>Meteo</c>).
/// La «stazione» è, giorno per giorno:
/// <list type="number">
/// <item>il vigneto scelto dal consulente come stazione, se c'è e ha il dato quel giorno;</item>
/// <item>altrimenti la media dei vigneti dell'azienda con <c>DatiMeteoStorico = 1</c> (la serie lunga, come Qlik);</item>
/// <item>nei giorni in cui nessuno di quelli ha dati, la media di tutti gli altri vigneti dell'azienda con meteo (ripiego: a
///   Soldera il vigneto storico si ferma al 2025, il 2026 c'è sugli altri; richiesta del boss del 03/12).</item>
/// </list>
/// Un'annata entra nei confronti solo se ha la temperatura in almeno il 95% dei giorni del periodo.
/// </summary>
public static class ClimaReport2
{
    public const double BaseGradiGiorno = 10;
    public const double Completezza = 0.95;

    public static IReadOnlyList<GiornoClima> Giorni(MeteoReportFineStagioneDto meteo, out int vigneti, int? vignetoStazione = null)
    {
        var osservati = meteo.Giorni.Where(g => !g.Previsione).ToList();
        var conDati = osservati.Select(g => g.IdVigneto).ToHashSet();
        var storici = CalcoloMeteoReport.VignetiStorici(meteo);
        storici.IntersectWith(conDati);
        var primari = vignetoStazione is { } s && conDati.Contains(s) ? new HashSet<int> { s } : storici;
        var usati = new HashSet<int>();
        var giorni = osservati.GroupBy(g => g.Data).Select(gr =>
        {
            var scelti = gr.Where(g => primari.Contains(g.IdVigneto) && g.TemperaturaMax is not null).ToList();
            if (scelti.Count == 0 && vignetoStazione is not null)
                scelti = gr.Where(g => storici.Contains(g.IdVigneto) && g.TemperaturaMax is not null).ToList();
            var ripiego = scelti.Count == 0;
            if (ripiego)
                scelti = gr.ToList();
            usati.UnionWith(scelti.Select(g => g.IdVigneto));
            return new GiornoClima(gr.Key, Media(scelti.Select(g => g.Precipitazione)), Media(scelti.Select(g => g.TemperaturaMin)),
                Media(scelti.Select(g => g.TemperaturaMed)), Media(scelti.Select(g => g.TemperaturaMax)), ripiego && primari.Count > 0);
        }).OrderBy(g => g.Data).ToList();
        vigneti = usati.Count;
        return giorni;
    }

    /// <summary>Le annate complete nel periodo, dalla più vecchia.</summary>
    public static IReadOnlyList<AnnataClima> Annate(IReadOnlyList<GiornoClima> giorni, PeriodoClima? periodo = null)
    {
        var p = periodo ?? PeriodoClima.Predefinito;
        return giorni.Where(g => p.Contiene(g.Data)).GroupBy(g => g.Data.Year)
            .Where(gr => gr.Count(g => g.Media is not null) >= Completezza * p.Giorni(gr.Key))
            .Select(gr =>
            {
                var lista = gr.ToList();
                var lugAgo = lista.Where(g => g.Data.Month is 7 or 8).ToList();
                var agosto = lista.Where(g => g.Data.Month == 8).Select(g => g.TMax).OfType<double>().ToList();
                return new AnnataClima(gr.Key,
                    lista.Sum(g => g.Media is { } m ? Math.Max(0, m - BaseGradiGiorno) : 0),
                    lista.Sum(g => g.Pioggia ?? 0),
                    lista.Select(g => g.Media).OfType<double>().Average(),
                    lista.Count(g => g.TMax >= 30),
                    lugAgo.Count(g => g.TMax >= 35),
                    lugAgo.Count(g => g.TMin >= 20),
                    agosto.Count > 0 ? agosto.Average() : null,
                    lugAgo.Sum(g => g.Pioggia ?? 0),
                    lista.Count(g => g.Ripiego));
            })
            .OrderBy(a => a.Anno).ToList();
    }

    /// <summary>I mesi da <paramref name="da"/> ad <paramref name="a"/> di ogni anno.</summary>
    public static IReadOnlyList<MeseClima> Mesi(IReadOnlyList<GiornoClima> giorni, int da, int a) =>
        giorni.Where(g => g.Data.Month >= da && g.Data.Month <= a)
            .GroupBy(g => (g.Data.Year, g.Data.Month))
            .Select(gr => new MeseClima(gr.Key.Year, gr.Key.Month, Media(gr.Select(g => g.TMax)), Media(gr.Select(g => g.Media)),
                gr.Any(g => g.Pioggia is not null) ? gr.Sum(g => g.Pioggia ?? 0) : null,
                gr.Count(g => g.TMax >= 30), gr.Count(g => g.TMin >= 20)))
            .OrderBy(m => m.Anno).ThenBy(m => m.Mese).ToList();

    private static double? Media(IEnumerable<decimal?> valori)
    {
        var lista = valori.OfType<decimal>().ToList();
        return lista.Count == 0 ? null : (double)lista.Average();
    }

    private static double? Media(IEnumerable<double?> valori)
    {
        var lista = valori.OfType<double>().ToList();
        return lista.Count == 0 ? null : lista.Average();
    }
}
