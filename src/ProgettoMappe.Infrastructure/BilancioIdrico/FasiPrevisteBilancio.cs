using ProgettoMappe.BilancioIdrico;
using ProgettoMappe.Infrastructure.Fenologia;

namespace ProgettoMappe.Infrastructure.BilancioIdrico;

/// <summary>
/// Task #500: da dove vengono le fasi future del vigneto nel bilancio. <c>Fonte</c>: <see cref="FasiPrevisteBilancio.Mappe"/>
/// (previsione di Mappe, task #487, calcolata il <c>CalcolataIl</c>), <see cref="FasiPrevisteBilancio.FourGrapes"/> (vista IA
/// del 4g, ripiego) o <see cref="FasiPrevisteBilancio.Nessuna"/>. <c>UltimoRilievo</c> = ultimo BBCH vero (ModelloBBCH): fino a
/// quel giorno la fase viene dai rilievi, dopo dalla previsione.
/// </summary>
public sealed record FasiPrevisteVigneto(int IdVigneto, string Fonte, DateOnly? CalcolataIl, DateOnly? UltimoRilievo);

/// <summary>
/// Task #500: le fasi previste da Mappe (una data per fase: germogliamento 9, fioritura 65, invaiatura 81, rammollimento 85,
/// vendemmia 89) diventano un BBCH per giorno, come le righe della vecchia vista IA del 4g: linea retta dall'ultimo rilievo
/// vero alla prossima fase, poi da fase a fase, e dopo l'ultima si tiene il suo BBCH. Calcolo puro, testato.
/// </summary>
public static class FasiPrevisteBilancio
{
    public const string Mappe = "mappe";
    public const string FourGrapes = "4grapes";
    public const string Nessuna = "nessuna";

    /// <summary>
    /// La previsione di Mappe vale per il vigneto se ha almeno una fase prevista, o se ha già raggiunto la vendemmia (stagione
    /// finita). Altrimenti (vigneto non calcolato, punto meteo senza climatologia: restano solo le fasi raggiunte) si ripiega sul 4g.
    /// </summary>
    public static bool Utilizzabile(IReadOnlyCollection<PrevisioneFase> fasi) =>
        fasi.Any(f => f.DataPrevista is not null) || fasi.Any(f => f.DataRaggiunta is not null && f.Bbch >= Vendemmia);

    /// <summary>BBCH della vendemmia, l'ultima fase prevista da Mappe.</summary>
    public const int Vendemmia = 89;

    /// <summary>
    /// I giorni di BBCH previsto di un vigneto dal <paramref name="da"/> all'<paramref name="a"/>, dopo l'ultimo rilievo.
    /// Una fase che cade prima dell'ultimo rilievo, o con un BBCH non più alto del punto precedente, non entra (il rilievo vince;
    /// il modello non garantisce l'ordine delle fasi). Senza rilievo la linea parte dalla prima fase.
    /// </summary>
    public static List<FenologiaGiorno> Giorni(int idVigneto, (DateOnly Data, int Bbch)? ultimoRilievo, IEnumerable<PrevisioneFase> fasi,
        DateOnly da, DateOnly a)
    {
        var punti = new List<(DateOnly Data, int Bbch)>();
        if (ultimoRilievo is { } u)
            punti.Add(u);
        foreach (var f in fasi.Where(f => (f.DataRaggiunta ?? f.DataPrevista) is not null).OrderBy(f => f.Bbch))
        {
            var data = (f.DataRaggiunta ?? f.DataPrevista)!.Value;
            if (punti.Count == 0 || data > punti[^1].Data && f.Bbch > punti[^1].Bbch)
                punti.Add((data, f.Bbch));
        }
        var giorni = new List<FenologiaGiorno>();
        if (punti.Count == 0)
            return giorni;
        var inizio = ultimoRilievo is { } r ? r.Data.AddDays(1) : punti[0].Data;
        var i = 0;
        for (var d = inizio > da ? inizio : da; d <= a; d = d.AddDays(1))
        {
            if (d < punti[0].Data)
                continue;
            while (i + 1 < punti.Count && punti[i + 1].Data <= d)
                i++;
            var bbch = punti[i].Bbch;
            if (i + 1 < punti.Count)
            {
                var (d0, b0) = punti[i];
                var (d1, b1) = punti[i + 1];
                bbch = b0 + (b1 - b0) * (d.DayNumber - d0.DayNumber) / (d1.DayNumber - d0.DayNumber);
            }
            giorni.Add(new FenologiaGiorno(idVigneto, d, bbch, FonteFenologia.Previsione));
        }
        return giorni;
    }

    /// <summary>
    /// I vigneti che hanno la previsione di Mappe, con i loro giorni (<paramref name="nuove"/> = righe dell'archivio dell'ultimo
    /// giorno calcolato; <paramref name="storico"/> = rilievi ModelloBBCH).
    /// </summary>
    public static Dictionary<int, List<FenologiaGiorno>> DaMappe(IEnumerable<FenologiaGiorno> storico,
        IEnumerable<RigaPrevisioneFenologia> nuove, DateOnly da, DateOnly a)
    {
        var ultimi = UltimiRilievi(storico);
        return nuove.GroupBy(r => r.Vigneto.IdVigneto)
            .Select(g => (Id: g.Key, Fasi: g.Select(r => r.Fase).ToList()))
            .Where(v => Utilizzabile(v.Fasi))
            .ToDictionary(v => v.Id, v => Giorni(v.Id, ultimi.TryGetValue(v.Id, out var u) ? u : null, v.Fasi, da, a));
    }

    /// <summary>
    /// Unisce: per ogni vigneto i giorni di Mappe se ci sono, altrimenti quelli della vista del 4g (<paramref name="vecchia"/>),
    /// con la fonte usata.
    /// </summary>
    public static (List<FenologiaGiorno> Giorni, List<FasiPrevisteVigneto> Fonti) Unisci(IEnumerable<int> vigneti,
        IEnumerable<FenologiaGiorno> storico, IReadOnlyDictionary<int, List<FenologiaGiorno>> daMappe, DateOnly? calcolataIl,
        IEnumerable<FenologiaGiorno> vecchia)
    {
        var ultimi = UltimiRilievi(storico);
        var vecchiaPerVigneto = vecchia.GroupBy(f => f.IdVigneto).ToDictionary(g => g.Key, g => g.ToList());
        var giorni = new List<FenologiaGiorno>();
        var fonti = new List<FasiPrevisteVigneto>();
        foreach (var id in vigneti.Distinct().Order())
        {
            DateOnly? ultimo = ultimi.TryGetValue(id, out var u) ? u.Data : null;
            if (daMappe.TryGetValue(id, out var nuovi))
            {
                giorni.AddRange(nuovi);
                fonti.Add(new FasiPrevisteVigneto(id, Mappe, calcolataIl, ultimo));
            }
            else if (vecchiaPerVigneto.TryGetValue(id, out var vecchi))
            {
                giorni.AddRange(vecchi);
                fonti.Add(new FasiPrevisteVigneto(id, FourGrapes, null, ultimo));
            }
            else
                fonti.Add(new FasiPrevisteVigneto(id, Nessuna, null, ultimo));
        }
        return (giorni, fonti);
    }

    private static Dictionary<int, (DateOnly Data, int Bbch)> UltimiRilievi(IEnumerable<FenologiaGiorno> storico) =>
        storico.Where(f => f.Fonte == FonteFenologia.Storico).GroupBy(f => f.IdVigneto)
            .ToDictionary(g => g.Key, g => g.MaxBy(f => f.Data) is { } f ? (f.Data, f.Bbch) : default);
}
