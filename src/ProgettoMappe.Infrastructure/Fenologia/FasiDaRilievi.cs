namespace ProgettoMappe.Infrastructure.Fenologia;

/// <summary>Un rilievo BBCH di un vigneto (per il BBCH 89 la data è quella di vendemmia, come in VistaRilievoBBCH).</summary>
public sealed record BbchRilevato(DateOnly Data, int Bbch);

/// <summary>
/// Quando un vigneto ha raggiunto una fase in un anno, con le regole del passo 1 del dba (<c>dati/LEGGIMI.md</c>):
/// per giorno il BBCH massimo, poi il massimo progressivo; data = interpolazione lineare fra l'ultimo giorno sotto la
/// soglia e il primo sopra. Si usa solo con qualità buona o media (intervallo ≤ 30 giorni, non censurata a sinistra),
/// come le fasi su cui sono stati allenati i modelli.
/// </summary>
public static class FasiDaRilievi
{
    public const int IntervalloMassimo = 30;

    /// <summary>Giorni dell'anno e BBCH (massimo del giorno, poi massimo progressivo), in ordine.</summary>
    public static (int[] Giorni, int[] Bbch) Serie(IEnumerable<BbchRilevato> rilievi, int anno, int finoAlGiorno = 366)
    {
        var perGiorno = rilievi.Where(r => r.Data.Year == anno && r.Bbch > 0 && r.Data.DayOfYear <= finoAlGiorno)
            .GroupBy(r => r.Data.DayOfYear).OrderBy(g => g.Key).Select(g => (Giorno: g.Key, Bbch: g.Max(r => r.Bbch))).ToList();
        var giorni = new int[perGiorno.Count];
        var bbch = new int[perGiorno.Count];
        var massimo = 0;
        for (var i = 0; i < perGiorno.Count; i++)
        {
            massimo = Math.Max(massimo, perGiorno[i].Bbch);
            giorni[i] = perGiorno[i].Giorno;
            bbch[i] = massimo;
        }
        return (giorni, bbch);
    }

    /// <summary>
    /// La fase con soglia <paramref name="soglia"/>: null se non è raggiunta; altrimenti il primo giorno con il rilievo
    /// sopra (<see cref="FaseRaggiunta.GiornoNoto"/>) e, se la qualità lo permette, il giorno stimato.
    /// </summary>
    public static FaseRaggiunta? Trova(int[] giorni, int[] bbch, int soglia)
    {
        var k = Array.FindIndex(bbch, b => b >= soglia);
        if (k < 0) return null;
        if (k == 0) return new FaseRaggiunta(null, giorni[0]);          // censurata a sinistra: c'era già al primo rilievo
        var (g0, b0, g1, b1) = (giorni[k - 1], bbch[k - 1], giorni[k], bbch[k]);
        if (g1 - g0 > IntervalloMassimo) return new FaseRaggiunta(null, g1);
        var stima = g0 + (double)(soglia - b0) / (b1 - b0) * (g1 - g0);
        return new FaseRaggiunta((int)Math.Floor(stima), g1);
    }
}

/// <summary>Giorno dell'anno stimato (null = qualità scarsa o censurata) e primo giorno con il rilievo sopra soglia.</summary>
public sealed record FaseRaggiunta(int? Giorno, int GiornoNoto);
