using System.Globalization;
using ProgettoMappe.Contracts;

namespace ProgettoMappe.Web.IndiceBigot;

/// <summary>Che cosa non va nei dati che entrano nell'indice di un vigneto.</summary>
public enum TipoAvvisoQualita
{
    /// <summary>I rilievi non arrivano alla vendemmia (BBCH 89) o manca la data di vendemmia.</summary>
    Vendemmia,
    /// <summary>Produzione stimata dalla conta dei grappoli (peso medio del grappolo) invece che dalla vendemmia reale, o assente.</summary>
    Produzione,
    /// <summary>Stress idrico senza rilievi, o con l'ultimo rilievo entro giugno.</summary>
    StressIdrico,
}

/// <summary>Un avviso di qualità su un vigneto, con i parametri dell'indice che tocca.</summary>
public sealed record AvvisoQualita(int IdVigneto, TipoAvvisoQualita Tipo, string Testo, IReadOnlyList<string> Parametri);

/// <summary>
/// Controllo di qualità dei dati dell'indice (task #501, punto 1b delle richieste di Giovanni Bigot): avvisi per vigneto e annata sui
/// dati dello snapshot del report fine stagione (`/campo`: rilievi con BBCH e stress idrico, date di vendemmia, produzione da
/// vendemmia o da conta grappoli). Solo avvisi: non cambia nessun numero.
/// </summary>
public static class QualitaIndice
{
    /// <summary>BBCH della vendemmia.</summary>
    public const int BbchVendemmia = 89;

    /// <summary>Lo stress idrico va seguito anche d'estate: un ultimo rilievo entro questo mese è troppo presto.</summary>
    public const int UltimoMeseStressTroppoPresto = 6;

    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("it-IT");

    /// <summary>
    /// Gli avvisi dei <paramref name="vigneti"/> nell'<paramref name="anno"/>. <paramref name="vendemmieCaricate"/>: i vigneti con la
    /// vendemmia reale caricata in Mappe (punto 3): per loro produzione e data di vendemmia non mancano più.
    /// </summary>
    public static IReadOnlyList<AvvisoQualita> Avvisi(CampoReportFineStagioneDto campo, int anno, IEnumerable<int> vigneti,
        IReadOnlySet<int>? vendemmieCaricate = null)
    {
        var rilievi = (campo.Rilievi ?? []).Where(r => r.Anno == anno).ToLookup(r => r.IdVigneto);
        var vendemmie = (campo.Sanita?.Fasi ?? []).Where(f => f.Anno == anno && f.Fase == 4).Select(f => f.IdVigneto).ToHashSet();
        var produzione = campo.Produzione.Where(p => p.Anno == anno).ToLookup(p => p.IdVigneto);
        var avvisi = new List<AvvisoQualita>();

        foreach (var id in vigneti.Distinct())
        {
            var caricata = vendemmieCaricate?.Contains(id) == true;
            var suoi = rilievi[id].ToList();

            if (!vendemmie.Contains(id) && !caricata)
            {
                var conBbch = suoi.Where(r => r.Bbch is not null).OrderBy(r => r.Data).ToList();
                var massimo = conBbch.Count > 0 ? conBbch.Max(r => r.Bbch!.Value) : (int?)null;
                var testo = massimo switch
                {
                    null => "Manca la data di vendemmia e non ci sono rilievi della fase (BBCH) nell'annata.",
                    < BbchVendemmia => $"I rilievi si fermano a BBCH {massimo} (ultimo il {Giorno(conBbch.Last().Data)}): non arrivano alla vendemmia (BBCH {BbchVendemmia}) e manca la data di vendemmia.",
                    _ => "Manca la data di vendemmia (i rilievi arrivano a BBCH 89).",
                };
                avvisi.Add(new(id, TipoAvvisoQualita.Vendemmia, testo, ["PRODUZIONE", "SFEKg"]));
            }

            var righe = produzione[id].ToList();
            if (!caricata && !righe.Any(p => !p.Stima && p.RealeVigneto is > 0))
            {
                avvisi.Add(new(id, TipoAvvisoQualita.Produzione,
                    righe.Any(p => p.Stima)
                        ? "Produzione stimata dalla conta dei grappoli e dal peso medio del grappolo: manca la vendemmia reale."
                        : "Nessun dato di produzione: né vendemmia né conta dei grappoli.",
                    ["PRODUZIONE", "SFEKg"]));
            }

            var stress = suoi.Where(r => r.StatoIdrico is not null).OrderBy(r => r.Data).ToList();
            if (stress.Count == 0)
                avvisi.Add(new(id, TipoAvvisoQualita.StressIdrico, "Nessun rilievo dello stress idrico nell'annata.", ["REGIME IDRICO"]));
            else if (stress[^1].Data.Month <= UltimoMeseStressTroppoPresto)
                avvisi.Add(new(id, TipoAvvisoQualita.StressIdrico,
                    $"Ultimo rilievo dello stress idrico il {Giorno(stress[^1].Data)}: manca l'estate (massimo rilevato {CalcoloIndiceBigot.ClasseStressIdrico(stress.Max(r => r.StatoIdrico!.Value))?.ToLowerInvariant()}).",
                    ["REGIME IDRICO"]));
        }
        return avvisi;
    }

    public static string Nome(TipoAvvisoQualita tipo) => tipo switch
    {
        // Task #505: «Fino alla vendemmia» non si capiva; la spiegazione intera è in StatoControllo.Spiegazione.
        TipoAvvisoQualita.Vendemmia => "Rilievi fermi prima della vendemmia",
        TipoAvvisoQualita.Produzione => "Produzione stimata",
        _ => "Stress idrico senza l'estate",
    };

    private static string Giorno(DateTime d) => d.ToString("dd/MM", Cultura);
}
