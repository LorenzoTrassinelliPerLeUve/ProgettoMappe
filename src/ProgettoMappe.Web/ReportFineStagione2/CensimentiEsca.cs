using ProgettoMappe.Contracts;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>Il censimento del mal dell'esca di un vigneto in un anno: piante osservate, piante con sintomi, date dei rilievi.</summary>
public sealed record CensimentoEsca(int Anno, int IdVigneto, double Piante, double Sintomi, DateOnly Primo, DateOnly Ultimo);

/// <summary>
/// Il censimento di luglio del mal dell'esca, come i report di Marco («piante con sintomi diviso piante osservate nel censimento di
/// luglio»; decisione del proprietario, 03/12 22:52). Dalle tabelle RS_ dello snapshot (quelle del settimanale), che hanno la
/// collezione <b>per rilievo</b>, quindi con la data: rilievi del tipo 9 di luglio, piante = <c>NrOrgani</c>, piante con sintomi =
/// righe della collezione con valore sopra 0 (una riga per pianta, come <c>CalcoloSettimanale.Esca</c>). La collezione del fine
/// stagione è invece sommata per anno: resta il ripiego quando le RS_ non hanno censimenti (aziende fuori dal settimanale).
/// </summary>
public static class CensimentiEsca
{
    public const int Mese = 7;
    public const int AnniIndietro = 11;

    public static IReadOnlyList<CensimentoEsca> DaSettimanale(IEnumerable<RilieviSettimanaDto> letture)
    {
        var risultato = new List<CensimentoEsca>();
        foreach (var lettura in letture)
        {
            var rilievi = lettura.Rilievi.Where(r => r.TipoRilievo == SlideAutomatiche2.TipoEsca && r.Data.Month == Mese && r.IdRilievo is not null)
                .ToList();
            var sintomiPerRilievo = lettura.Esca.Where(e => e.Valore > 0).GroupBy(e => e.IdRilievo).ToDictionary(g => g.Key, g => g.Count());
            risultato.AddRange(rilievi.GroupBy(r => (r.Data.Year, r.IdVigneto))
                .Select(g => new CensimentoEsca(g.Key.Year, g.Key.IdVigneto, g.Sum(r => r.NrOrgani ?? 0),
                    g.Sum(r => sintomiPerRilievo.GetValueOrDefault(r.IdRilievo!)),
                    DateOnly.FromDateTime(g.Min(r => r.Data)), DateOnly.FromDateTime(g.Max(r => r.Data))))
                .Where(c => c.Piante > 0));
        }
        // Lo stesso vigneto e anno letto due volte (letture sovrapposte) conta una volta sola.
        return risultato.GroupBy(c => (c.Anno, c.IdVigneto)).Select(g => g.First()).OrderBy(c => c.Anno).ThenBy(c => c.IdVigneto).ToList();
    }

    /// <summary>I censimenti di luglio dell'annata e dei 10 anni prima (una lettura per luglio: poche righe); vuoto se non leggibili.</summary>
    public static async Task<IReadOnlyList<CensimentoEsca>> LeggiAsync(Services.VignetiApiClient api, int azienda, int annata, CancellationToken ct)
    {
        var letture = new List<RilieviSettimanaDto>();
        for (var anno = annata - AnniIndietro + 1; anno <= annata; anno++)
        {
            if (await api.GetRilieviSettimanaAsync(azienda, new DateOnly(anno, Mese, 1), new DateOnly(anno, Mese, 31), ct) is { Fonte: "snapshot" } l)
                letture.Add(l);
        }
        return DaSettimanale(letture);
    }
}
