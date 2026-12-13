namespace ProgettoMappe.Infrastructure.Fenologia;

/// <summary>La previsione di un giorno per tutti i vigneti letti, con il punto meteo scelto per ciascuno (task #487).</summary>
public static class CalcoloFenologia
{
    /// <summary>Un punto meteo «ha dati» se ha almeno un giorno osservato in questi ultimi giorni.</summary>
    public const int GiorniDatiRecenti = 30;

    public sealed record Riga(int IdEnte, PrevisioneVigneto Previsione);

    public static IReadOnlyList<Riga> Calcola(PacchettoFenologia p, DatiFenologia d, DateOnly oggi)
    {
        var recenti = oggi.AddDays(-GiorniDatiRecenti);
        var conDati = d.Meteo.Where(m => m.Value.Any(g => g.Data >= recenti && g.Tmed is not null)).Select(m => m.Key).ToHashSet();
        var candidati = d.Punti.Where(x => conDati.Contains(x.IdVigneto) && p.Punti.ContainsKey(x.IdVigneto)).ToList();
        var righe = new List<Riga>(d.Vigneti.Count);
        foreach (var v in d.Vigneti)
        {
            var (punto, km) = ScegliPunto(v, candidati);
            var ingressi = new IngressiFenologia(v.IdVigneto, v.Vitigno, v.Latitudine, v.Longitudine, v.QuotaSlm, v.AnnoImpianto,
                punto, km, d.Rilievi.GetValueOrDefault(v.IdVigneto) ?? [],
                punto is { } id ? d.Meteo.GetValueOrDefault(id) ?? [] : [], []);
            righe.Add(new Riga(v.IdEnte, MotoreFenologia.Prevedi(p, ingressi, oggi)));
        }
        return righe;
    }

    /// <summary>
    /// Il punto meteo del vigneto, come la copertura del dba (passo 1): il vigneto stesso se è un punto con dati, altrimenti
    /// il punto con dati più vicino (distanza sulla sfera). Solo punti con la climatologia nel pacchetto.
    /// </summary>
    public static (int? Punto, double? Km) ScegliPunto(VignetoFenologia v, IReadOnlyList<VignetoFenologia> candidati)
    {
        if (candidati.Any(c => c.IdVigneto == v.IdVigneto)) return (v.IdVigneto, 0);
        if (v.Latitudine is not { } lat || v.Longitudine is not { } lon) return (null, null);
        (int? Punto, double? Km) migliore = (null, null);
        foreach (var c in candidati)
        {
            var km = DistanzaKm(lat, lon, c.Latitudine!.Value, c.Longitudine!.Value);
            if (migliore.Km is null || km < migliore.Km) migliore = (c.IdVigneto, km);
        }
        return migliore.Punto is null ? migliore : (migliore.Punto, Math.Round(migliore.Km!.Value, 2));
    }

    public static double DistanzaKm(double lat1, double lon1, double lat2, double lon2)
    {
        static double R(double g) => g * Math.PI / 180;
        var a = Math.Pow(Math.Sin(R(lat2 - lat1) / 2), 2) + Math.Cos(R(lat1)) * Math.Cos(R(lat2)) * Math.Pow(Math.Sin(R(lon2 - lon1) / 2), 2);
        return 2 * 6371.0 * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }
}
