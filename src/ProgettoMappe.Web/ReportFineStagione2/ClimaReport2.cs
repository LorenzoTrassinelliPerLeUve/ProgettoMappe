using ProgettoMappe.Contracts;
using ProgettoMappe.Web.ReportFineStagione;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>Un giorno di meteo dell'azienda: media dei vigneti con meteo storico (solo dati osservati, mai previsioni).</summary>
public sealed record GiornoClima(DateOnly Data, double? Pioggia, double? TMin, double? TMed, double? TMax)
{
    /// <summary>Temperatura media del giorno: quella registrata, altrimenti (minima + massima) / 2.</summary>
    public double? Media => TMed ?? (TMin is { } a && TMax is { } b ? (a + b) / 2 : null);
}

/// <summary>I numeri di un'annata nel periodo di confronto (dal 1 aprile al 30 agosto, come i report di Marco).</summary>
public sealed record AnnataClima(int Anno, double GradiGiorno, double Pioggia, double TMedia, int Giorni30, int Giorni35LugAgo,
    int Notti20LugAgo, double? TMaxAgosto, double PioggiaLugAgo);

/// <summary>Un mese di un'annata: massima e media medie, pioggia, giornate con massima ≥ 30 °C e notti con minima ≥ 20 °C.</summary>
public sealed record MeseClima(int Anno, int Mese, double? TMax, double? TMed, double? Pioggia, int Giorni30, int Notti20);

/// <summary>
/// Il clima delle slide 10-13 e 16 del kit dai dati meteo che Mappe ha già (snapshot <c>rfs.sqlite</c>, vista <c>Meteo</c>):
/// la «stazione» è la media giornaliera dei vigneti dell'azienda con <c>DatiMeteoStorico = 1</c> (gli stessi del report di
/// fine stagione e di Qlik; se nessuno lo è, tutti i vigneti con meteo). Un'annata entra nei confronti solo se ha la
/// temperatura in almeno il 95% dei giorni del periodo: niente medie su annate a metà.
/// </summary>
public static class ClimaReport2
{
    public const int MeseDa = 4, GiornoDa = 1, MeseA = 8, GiornoA = 30;
    public const double BaseGradiGiorno = 10;
    public const double Completezza = 0.95;

    public static IReadOnlyList<GiornoClima> Giorni(MeteoReportFineStagioneDto meteo, out int vigneti)
    {
        var storici = CalcoloMeteoReport.VignetiStorici(meteo);
        var conDati = meteo.Giorni.Where(g => !g.Previsione).Select(g => g.IdVigneto).ToHashSet();
        var usati = storici.Overlaps(conDati) ? storici : conDati;
        vigneti = usati.Count(conDati.Contains);
        return meteo.Giorni.Where(g => !g.Previsione && usati.Contains(g.IdVigneto))
            .GroupBy(g => g.Data)
            .Select(gr => new GiornoClima(gr.Key, Media(gr.Select(g => g.Precipitazione)), Media(gr.Select(g => g.TemperaturaMin)),
                Media(gr.Select(g => g.TemperaturaMed)), Media(gr.Select(g => g.TemperaturaMax))))
            .OrderBy(g => g.Data).ToList();
    }

    public static bool NelPeriodo(DateOnly d) =>
        d >= new DateOnly(d.Year, MeseDa, GiornoDa) && d <= new DateOnly(d.Year, MeseA, GiornoA);

    public static int GiorniPeriodo(int anno) =>
        new DateOnly(anno, MeseA, GiornoA).DayNumber - new DateOnly(anno, MeseDa, GiornoDa).DayNumber + 1;

    /// <summary>Le annate complete nel periodo, dalla più vecchia.</summary>
    public static IReadOnlyList<AnnataClima> Annate(IReadOnlyList<GiornoClima> giorni) =>
        giorni.Where(g => NelPeriodo(g.Data)).GroupBy(g => g.Data.Year)
            .Where(gr => gr.Count(g => g.Media is not null) >= Completezza * GiorniPeriodo(gr.Key))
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
                    lugAgo.Sum(g => g.Pioggia ?? 0));
            })
            .OrderBy(a => a.Anno).ToList();

    /// <summary>I mesi da <paramref name="da"/> ad <paramref name="a"/> di ogni anno (mesi senza dati: valori null).</summary>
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
