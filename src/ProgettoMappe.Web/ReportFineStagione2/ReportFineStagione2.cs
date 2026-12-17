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
        // Secondo periodo di confronto (task #513): la stessa «annata in numeri» fino a un'altra data, subito dopo la prima.
        var secondo = impostazioni?.Periodo2 is { } p2 && p2 != impostazioni.Periodo
            ? SlideAutomatiche2.LeggiClima(dati.Meteo, dati.Annata, impostazioni with { Periodo = p2 })
            : null;
        if (clima is not null)
            pronte.AddRange([SlideAutomatiche2.AnnataInNumeri(clima, secondo is not null), SlideAutomatiche2.AnnateABolle(clima), SlideAutomatiche2.GradiGiorno(clima),
                SlideAutomatiche2.MesePerMese(clima), SlideAutomatiche2.GiornateCalde(clima), SlideAutomatiche2.Giornaliero(clima, dati.Campo)]);
        // Eventi estremi (task #513): dal meteo e dai rilievi di grandine; senza clima solo la grandine.
        pronte.Add(SlideAutomatiche2.EventiEstremiSlide(clima, dati.Campo, dati.Annata));
        var perNumero = pronte.OfType<SlidePronta>().ToDictionary(s => s.Numero);
        if (clima is not null && secondo is not null)
            perNumero[SlideAutomatiche2.AnnataInNumeriSecondoPeriodo] = SlideAutomatiche2.AnnataInNumeri(secondo, true);
        perNumero[81] = SlideAutomatiche2.Fonti(dati.Azienda, dati.Annata,
            perNumero.Values.OrderBy(s => s.Numero).Select(s => s.Fonte).OfType<string>());
        return perNumero;
    }

    /// <summary>Il pallino di ogni slide del catalogo (<see cref="StatoSlide2"/>) per questi dati e queste correzioni dei testi.</summary>
    public static IReadOnlyList<StatoSlide2.Stato> Stati(IReadOnlyDictionary<int, SlidePronta> automatiche, IReadOnlyDictionary<string, string> correzioniTesti,
        int correzioniIndice) =>
        CatalogoSlide2.Voci.Select(v => StatoSlide2.Di(v, automatiche.GetValueOrDefault(v.Numero),
            ModelloKit.Kit.Di(v.Numero).Any(k => DaScrivere2.DaScrivere(k.Html)), Scritta(correzioniTesti, v.Numero),
            correzioniIndice)).ToList();

    /// <summary>Il consulente ha corretto i testi della slide (chiave «N» o «N#k» delle correzioni del tasto E).</summary>
    public static bool Scritta(IReadOnlyDictionary<string, string> correzioniTesti, int numero) =>
        correzioniTesti.Keys.Any(k => k == numero.ToString(System.Globalization.CultureInfo.InvariantCulture)
            || k.StartsWith($"{numero}#", StringComparison.Ordinal));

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
                    if (n == 10 && automatiche.TryGetValue(SlideAutomatiche2.AnnataInNumeriSecondoPeriodo, out var seconda))
                        html.Add(seconda.Html);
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
    /// La pagina intera come la vede il consulente: dati dall'Api, scelte, foto e correzioni salvate in Mappe; null se l'azienda non
    /// c'è. <paramref name="salva"/> = lo script manda al server correzioni e foto nuove (solo per chi è entrato; mai nel PDF né
    /// nella versione pubblicata). <paramref name="slide"/> = «1,5,8» al posto delle scelte salvate.
    /// </summary>
    public static async Task<(string Html, string NomeFile)?> PaginaAsync(int azienda, int annata, string? slide, bool salva,
        ProgettoMappe.Web.Services.VignetiApiClient api, ProgettoMappe.Web.Services.AziendeApiClient aziende,
        ProgettoMappe.Web.Services.ReportisticaApiClient reportistica, ILogger logger, CancellationToken ct)
    {
        if (await CaricaAsync(azienda, annata, api, aziende, reportistica, logger, ct) is not { } c)
            return null;
        IEnumerable<int>? scelte = string.IsNullOrWhiteSpace(slide) ? null
            : slide.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => int.TryParse(s, out var n) ? n : 0).Where(n => n is >= 1 and <= 83).ToList();
        var adesso = DateTimeOffset.UtcNow;
        var html = Crea(c.Dati, scelte, "", adesso, null, c.Impostazioni, c.Censimenti, c.Difesa);
        // Le foto del consulente (tappa B2) al loro posto, dentro la pagina; i tasti per cambiarle solo per chi può salvare.
        html = FotoReport2.Applica(html, await FotoReport2.LeggiAsync(reportistica, azienda, annata, ct));
        var correzioni = await CorrezioniTesti.LeggiAsync(reportistica, azienda, annata, ct) ?? new Dictionary<string, string>();
        EdizioneReportDto? edizione;
        try
        {
            edizione = await reportistica.GetEdizioneAsync(ImpostazioniReport2.Report, azienda,
                annata.ToString(System.Globalization.CultureInfo.InvariantCulture), ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            edizione = null;
        }
        // Bozze scritte da Mappe dalle fonti (pezzo F): finché non sono confermate valgono come slide d'esempio.
        var bozze = BozzeSlide2.Da(edizione);
        // Cancello duro (task #513): le slide ancora d'esempio mai nel PDF né al cliente; per chi prepara restano ma non si stampano.
        html = DaScrivere2.Applica(html, n => Scritta(correzioni, n) && !bozze.Contains(n), togli: !salva).Html;
        html = salva ? BozzeSlide2.Segna(html, bozze) : BozzeSlide2.Togli(html, bozze);
        // Pallini per slide e dati ricostruiti segnati (task #513): la nota nella fonte sempre, il pannello solo per chi prepara.
        int correzioniIndice;
        try
        {
            correzioniIndice = (await api.GetCorrezioniIndiceValoriAsync(azienda, ct)).Count(x => x.Anno == annata && x.Valore is not null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            correzioniIndice = 0;
        }
        var automatiche = Automatiche(c.Dati, c.Impostazioni, c.Censimenti, c.Difesa);
        var stati = Stati(automatiche, correzioni, correzioniIndice);
        var grafici = GraficiSlide2.Da(edizione);
        html = CorrezioniTesti.Inserisci(html, CorrezioniTesti.Script(salva ? $"/report-fine-stagione-2/{azienda}/{annata}/correzioni" : null, correzioni)
            + (salva ? FotoReport2.Script($"/report-fine-stagione-2/{azienda}/{annata}/foto") : "") + AdattaTesti.Script
            + StatoSlide2.Script(stati, salva) + GraficiSlide2.Script(grafici)
            + (salva ? ChatSlide.Script($"/report-fine-stagione-2/{azienda}/{annata}/chat",
                automatiche.Keys.Where(n => CatalogoSlide2.Voce(n) is { Fonte: FonteSlide.Automatica } && n != 81),
                ProgettoMappe.Web.Conoscenza.FontiBacca.Argomenti.Keys) : ""));
        return (html, NomeFile(c.Dati.Azienda, annata, adesso));
    }

    /// <summary>Tutto quello che il report legge dall'Api per un'azienda e un'annata.</summary>
    public sealed record DatiCaricati(DatiFineStagione Dati, ImpostazioniReport2 Impostazioni, IReadOnlyList<CensimentoEsca>? Censimenti,
        DifesaReportFineStagioneDto? Difesa);

    /// <summary>I dati del report (stessi per la pagina, il PDF e la scheda «dati dietro la slide»); null se l'azienda non c'è.</summary>
    public static async Task<DatiCaricati?> CaricaAsync(int azienda, int annata, ProgettoMappe.Web.Services.VignetiApiClient api,
        ProgettoMappe.Web.Services.AziendeApiClient aziende, ProgettoMappe.Web.Services.ReportisticaApiClient reportistica, ILogger logger,
        CancellationToken ct)
    {
        if ((await aziende.GetAziendeAsync(ct)).FirstOrDefault(a => a.Id == azienda) is not { } scelta)
            return null;
        var meteo = await api.GetMeteoReportFineStagioneAsync(azienda, ct);
        var campo = await api.GetCampoReportFineStagioneAsync(azienda, ct);
        // L'indice con le correzioni a mano del consulente (task #501, «Analisi e controllo dell'indice»).
        var indice = await api.GetIndiceBigotCorrettoAsync(azienda, annata, ct);
        var impostazioni = await ImpostazioniAsync(reportistica, azienda, annata, logger, ct);
        var censimenti = await CensimentiEsca.LeggiAsync(api, azienda, annata, ct);
        var difesa = await api.GetDifesaReportFineStagioneAsync(azienda, ct);
        // Vigneti esclusi dal consulente nella pagina di controllo (task #513, v15): fuori da tutte le slide.
        var esclusi = await api.GetVignetiEsclusiAsync(azienda, annata, ct);
        return EsclusiReport2.Togli(new DatiCaricati(new DatiFineStagione(scelta.Nome, annata, meteo, campo, indice), impostazioni, censimenti, difesa),
            esclusi);
    }

    /// <summary>
    /// La versione pubblicata servita a un altro indirizzo (…/pubblicato/…): caratteri e immagini del kit si cercano accanto alla
    /// pagina, quindi si dice al browser dove stanno. Solo quando si serve la pagina, non nel testo congelato (il PDF la apre da file).
    /// </summary>
    public static string ConBase(string html, int azienda, int annata)
    {
        var testa = html.IndexOf("<head>", StringComparison.OrdinalIgnoreCase);
        return testa < 0 ? html : html.Insert(testa + "<head>".Length, $"\n<base href=\"/report-fine-stagione-2/{azienda}/{annata}/\">");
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
