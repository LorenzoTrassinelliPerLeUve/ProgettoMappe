using System.Text.Json.Nodes;
using ProgettoMappe.Contracts;

namespace ProgettoMappe.Web.ReportFineStagione;

/// <summary>L'ultimo rilievo delle fallanze di un vigneto: anno, data, percentuale, ceppi controllati, ceppi totali, copertura in %.</summary>
public sealed record RilievoFallanze(int Anno, DateTime? Data, double? Perc, double? Contate, double? Totali, double? Copertura);

/// <summary>
/// Fallanze con livello, anno e attendibilità (regola del proprietario del 17/12, prototipo v12 di Giovanni, task #513): il colore è il
/// livello (verde sotto <see cref="SogliaGialla"/>%, giallo fino a <see cref="SogliaRossa"/>%, rosso oltre; soglie provvisorie), poi l'anno
/// del rilievo sempre scritto, poi l'attendibilità in asterischi = ceppi controllati sul totale dei ceppi del vigneto (soglie di Giovanni
/// del 17/12: *** ≥ 10%, ** ≥ 5%, * ≥ 1%, sotto l'1% niente). Ceppi controllati = <c>NrOrganiControllati</c> dell'ultimo rilievo tipo 109 dell'anno (nel 4g <c>NrPianteControllate</c> è
/// vuoto); totale = NumeroPianteContate, altrimenti NumeroPiante, altrimenti NumeroPianteStimate.
/// </summary>
public static class FallanzeRilievo
{
    public const int TipoRilievo = 109;
    public const double SogliaGialla = 3, SogliaRossa = 7;

    /// <summary>L'ultimo anno fino all'<paramref name="annata"/> con le fallanze del vigneto; null se non ce ne sono.</summary>
    public static RilievoFallanze? Di(CampoReportFineStagioneDto? campo, int idVigneto, int annata)
    {
        if (campo is null)
            return null;
        var prod = campo.Produzione.Where(p => p.IdVigneto == idVigneto && p.PercFallanze is not null && p.Anno <= annata).ToList();
        if (prod.Count == 0)
            return null;
        var anno = prod.Max(p => p.Anno);
        // Come la pagina di controllo: prima la vendemmia, poi la stima dalla conta dei grappoli.
        var perc = prod.Where(p => p.Anno == anno).OrderBy(p => p.Stima).First().PercFallanze;
        var rilievo = (campo.Rilievi ?? []).Where(r => r.IdVigneto == idVigneto && r.TipoRilievo == TipoRilievo && r.Anno == anno && r.IdSubVigneto is null)
            .OrderBy(r => r.Data).LastOrDefault();
        var vigneto = campo.Vigneti.FirstOrDefault(v => v.IdVigneto == idVigneto);
        var totali = new[] { vigneto?.NumeroPianteContate, vigneto?.NumeroPiante, vigneto?.NumeroPianteStimate }.FirstOrDefault(x => x is > 0);
        var contate = rilievo?.NrOrgani is > 0 ? rilievo.NrOrgani : null;
        var copertura = contate is { } c && totali is { } t ? Math.Round(c / t * 100, 1) : (double?)null;
        return new RilievoFallanze(anno, rilievo?.Data, perc, contate, totali, copertura);
    }

    /// <summary>Gli asterischi dell'attendibilità; vuoto senza ceppi controllati o totale.</summary>
    /// <remarks>Soglie di Giovanni (riunione del 17/12): 10% dei ceppi è il massimo (***), 5% medio (**), 1% minimo (*), sotto l'1% «male», niente.</remarks>
    public static string Stelle(double? copertura) => copertura switch
    {
        null => "",
        >= 10 => "***",
        >= 5 => "**",
        >= 1 => "*",
        _ => "",
    };

    /// <summary>Il livello del colore: «ok» verde, «w» giallo, «bad» rosso, «ia» grigio senza dato (le classi della pagina).</summary>
    public static string Livello(double? perc) => perc switch
    {
        null => "ia",
        < SogliaGialla => "ok",
        < SogliaRossa => "w",
        _ => "bad",
    };

    /// <summary>Il blocco <c>fallanzeRil</c> della pagina a matrici (prototipo v12).</summary>
    public static JsonObject? PerPagina(RilievoFallanze? r) => r is null ? null : new JsonObject
    {
        ["anno"] = r.Anno,
        ["data"] = r.Data?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        ["perc"] = r.Perc,
        ["contate"] = r.Contate,
        ["totali"] = r.Totali,
        ["copertura"] = r.Copertura,
    };
}
