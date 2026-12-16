namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>
/// Sotto la slide nel Prepara solo le cose da guardare, non le tabelle intere (task #513, Giovanni 16/12: «una resa che parla, che
/// evidenzia solo le cose strane»): dati che mancano, ripieghi del meteo, testi ancora d'esempio, calcoli non ancora in Mappe. Le righe
/// grezze restano a un clic nella pagina della slide.
/// </summary>
public static class CoseStrane2
{
    /// <param name="slide">La slide automatica già calcolata (null se non c'è o non ha dati).</param>
    /// <param name="esempio">Il modello del kit ha ancora parti d'esempio per questa slide.</param>
    /// <param name="corretta">Il consulente ha già corretto testi o messo foto in questa slide.</param>
    public static IReadOnlyList<string> Di(VoceCatalogo2 voce, SlidePronta? slide, bool esempio, bool corretta)
    {
        var cose = new List<string>();
        switch (voce.Fonte)
        {
            case FonteSlide.Automatica when slide is null:
                cose.Add("Per questa annata i dati non bastano: la slide non entra nel report finché non arrivano.");
                break;
            case FonteSlide.Automatica:
                var fonte = slide.Fonte ?? "";
                if (fonte.Contains("in parte media degli altri vigneti", StringComparison.OrdinalIgnoreCase)
                    || fonte.Contains("ripiego", StringComparison.OrdinalIgnoreCase))
                    cose.Add("Meteo in parte preso da altri vigneti dell'azienda: la stazione scelta ha dei buchi.");
                if (slide.Html.Contains("ESEMPIO", StringComparison.Ordinal))
                    cose.Add("Contiene ancora parti d'esempio del modello.");
                break;
            case FonteSlide.Parziale:
                cose.Add("I dati sono in 4Grapes ma Mappe non li calcola ancora: va riempita a mano.");
                break;
            case FonteSlide.Consulente when esempio && !corretta:
                cose.Add("Da scrivere: è ancora il testo d'esempio del modello. Finché non la scrivi (tasto E o «Scrivi tutti i testi») non va nel PDF né al cliente.");
                break;
        }
        return cose;
    }
}
