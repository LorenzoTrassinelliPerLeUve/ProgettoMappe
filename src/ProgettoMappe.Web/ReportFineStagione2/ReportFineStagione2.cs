using ProgettoMappe.Contracts;
using Microsoft.Extensions.Logging;
using ProgettoMappe.Web.ReportFineStagione;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>
/// Report fine stagione 2.0 (task #444): il report a slide del kit di Marco Broggi riempito da Mappe. Le slide automatiche
/// vengono dai dati (<see cref="SlideAutomatiche2"/>); le altre restano quelle del modello, con l'etichetta ESEMPIO finché il
/// consulente non le riempie (in stampa «DATI DI ESEMPIO DA SOSTITUIRE»). Il file è l'HTML del kit: tasti N (note),
/// E (modifica dei testi), stampa una slide per pagina.
/// </summary>
public static class ReportFineStagione2
{
    /// <summary>Le slide automatiche dell'azienda e dell'annata che hanno i dati, per numero.</summary>
    public static IReadOnlyDictionary<int, SlidePronta> Automatiche(DatiFineStagione dati, ImpostazioniReport2? impostazioni = null,
        IReadOnlyList<CensimentoEsca>? censimenti = null, DifesaReportFineStagioneDto? difesa = null)
    {
        var clima = SlideAutomatiche2.LeggiClima(dati.Meteo, dati.Annata, impostazioni);
        var pronte = new List<SlidePronta?>
        {
            SlideAutomatiche2.Copertina(dati.Annata),
            SlideAutomatiche2.AziendaInSintesi(dati.Campo, dati.Annata),
            SlideAutomatiche2.Rilievi(dati.Campo, dati.Annata),
            SlideAutomatiche2.PassaggioAnnata(clima, dati.Annata),
            SlideAutomatiche2.Fenologia(dati.Campo, dati.Annata),
            SlideAutomatiche2.IndiceBigot(dati.Indice, dati.Annata),
            SlideAutomatiche2.VigoriaClassi(dati.Campo, dati.Annata),
            SlideAutomatiche2.VigoriaAnni(dati.Campo, dati.Annata),
            SlideAutomatiche2.EquilibrioSfe(dati.Campo, dati.Annata),
            SlideAutomatiche2.StatoIdrico(dati.Campo, dati.Annata),
            SlideAutomatiche2.SfeVarieta(dati.Campo, dati.Annata),
            SlideAutomatiche2.VignetiRipartiti(dati.Campo, dati.Annata),
            SlideAutomatiche2.EscaSintomi(dati.Campo, dati.Annata),
            SlideAutomatiche2.MaturazioneNumeri(dati.Campo, dati.Annata),
            SlideAutomatiche2.StatoIdricoAnni(dati.Campo, dati.Annata),
            SlideAutomatiche2.StimaVendemmia(dati.Campo, dati.Annata),
            SlideAutomatiche2.ProduzioneEttaro(dati.Campo, dati.Annata),
            SlideAutomatiche2.IndiceBigotComponenti(dati.Indice, dati.Annata),
            SlideAutomatiche2.Fallanze(dati.Campo, dati.Annata),
            SlideAutomatiche2.EscaCorpi(dati.Campo, dati.Annata, censimenti),
            SlideAutomatiche2.QuadroSanitario(dati.Campo, dati.Annata),
            SlideAutomatiche2.StrategiaDifesa(difesa, dati.Campo, dati.Annata),
            SlideAutomatiche2.RameAnni(difesa, dati.Campo, dati.Annata),
            SlideAutomatiche2.QuantitaProdotti(difesa, dati.Campo, dati.Annata),
            SlideAutomatiche2.Malattia(dati.Campo, dati.Annata, SlideAutomatiche2.Peronospora),
            SlideAutomatiche2.Malattia(dati.Campo, dati.Annata, SlideAutomatiche2.Oidio),
            SlideAutomatiche2.SanitaGrappoli(dati.Campo, dati.Annata),
            SlideAutomatiche2.Scottature(dati.Campo, dati.Annata),
            SlideAutomatiche2.VoliTignole(dati.Campo, dati.Annata),
            SlideAutomatiche2.EscaStorico(dati.Campo, dati.Annata, censimenti),
            SlideAutomatiche2.EscaVigneti(dati.Campo, dati.Annata, censimenti),
        };
        if (clima is not null)
            pronte.AddRange([SlideAutomatiche2.AnnataInNumeri(clima), SlideAutomatiche2.AnnateABolle(clima), SlideAutomatiche2.GradiGiorno(clima),
                SlideAutomatiche2.MesePerMese(clima), SlideAutomatiche2.GiornateCalde(clima), SlideAutomatiche2.Giornaliero(clima, dati.Campo)]);
        var perNumero = pronte.OfType<SlidePronta>().ToDictionary(s => s.Numero);
        perNumero[81] = SlideAutomatiche2.Fonti(dati.Azienda, dati.Annata,
            perNumero.Values.OrderBy(s => s.Numero).Select(s => s.Fonte).OfType<string>());
        return perNumero;
    }

    /// <summary>La scaletta proposta per questi dati (vedi <see cref="CatalogoSlide2.Proposta"/>).</summary>
    public static IReadOnlyList<int> Proposta(IReadOnlyDictionary<int, SlidePronta> automatiche) =>
        CatalogoSlide2.Proposta(automatiche.Keys.ToHashSet());

    /// <summary>
    /// Il report HTML con le slide scelte (null = la proposta), nell'ordine del catalogo. Una slide automatica senza dati
    /// non c'è anche se scelta; una del modello che non esiste si ignora.
    /// </summary>
    public static string Crea(DatiFineStagione dati, IEnumerable<int>? scelte, string luogo, DateTimeOffset adesso, ModelloKit? modello = null,
        ImpostazioniReport2? impostazioni = null, IReadOnlyList<CensimentoEsca>? censimenti = null, DifesaReportFineStagioneDto? difesa = null)
    {
        modello ??= ModelloKit.Kit;
        var automatiche = Automatiche(dati, impostazioni, censimenti, difesa);
        var proposta = Proposta(automatiche);
        var elenco = (scelte ?? impostazioni?.Elenco(proposta) ?? proposta).Distinct().OrderBy(CatalogoSlide2.Ordine).ToList();
        var html = new List<string>();
        var grafici = new Dictionary<string, object>();
        foreach (var n in elenco)
        {
            if (CatalogoSlide2.Voce(n) is { Fonte: FonteSlide.Automatica })
            {
                if (automatiche.TryGetValue(n, out var pronta))
                {
                    html.Add(pronta.Html);
                    foreach (var (chiave, valore) in pronta.Dati)
                        grafici[chiave] = valore;
                }
                continue;
            }
            html.AddRange(modello.Di(n).Select(s => s.Html));
        }
        var mese = adesso.ToString("MMMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("it-IT"));
        return modello.Componi(html, new IntestazioneReport($"Report fine stagione {dati.Annata}", dati.Azienda, luogo, mese), grafici);
    }

    /// <summary>Le impostazioni salvate (azienda e annata) dalla reportistica; non leggibili = predefinite, il report esce lo stesso.</summary>
    public static async Task<ImpostazioniReport2> ImpostazioniAsync(ProgettoMappe.Web.Services.ReportisticaApiClient reportistica, int azienda, int annata,
        ILogger logger, CancellationToken ct)
    {
        try
        {
            var perAzienda = await reportistica.GetEdizioneAsync(ImpostazioniReport2.Report, azienda, ImpostazioniReport2.EdizioneAzienda, ct);
            var perAnnata = await reportistica.GetEdizioneAsync(ImpostazioniReport2.Report, azienda,
                annata.ToString(System.Globalization.CultureInfo.InvariantCulture), ct);
            return ImpostazioniReport2.Da(perAzienda, perAnnata);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning("Report 2.0: impostazioni dell'azienda {Azienda} non lette ({Messaggio})", azienda, ex.Message);
            return ImpostazioniReport2.Predefinite;
        }
    }

    /// <summary>
    /// L'ultimo pezzo dell'indirizzo del report, «Report fine stagione AAAA.html»: senza data, così la chiave delle correzioni del
    /// tasto E (il percorso intero, con azienda e annata) resta la stessa da un giorno all'altro.
    /// </summary>
    public static string NomePagina(int annata) => $"Report fine stagione {annata}.html";

    /// <summary>Nome del file come la regola Perleuve: «AAAAMMGG - Azienda - Report fine stagione AAAA.html».</summary>
    public static string NomeFile(string azienda, int annata, DateTimeOffset adesso)
    {
        var pulito = string.Concat(azienda.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' ? ' ' : c)).Trim();
        return $"{adesso:yyyyMMdd} - {pulito} - Report fine stagione {annata}.html";
    }
}
