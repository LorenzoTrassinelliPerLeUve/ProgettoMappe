using System.Collections;
using System.Globalization;
using System.Reflection;
using ClosedXML.Excel;
using ProgettoMappe.Contracts;
using ProgettoMappe.Web.ReportFineStagione;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>Una tabella di dati grezzi dietro una slide: da dove viene, le colonne e le righe già scritte come testo.</summary>
public sealed record TabellaDati(string Titolo, string Fonte, IReadOnlyList<string> Colonne, IReadOnlyList<IReadOnlyList<string>> Righe);

/// <summary>Quello che sta dietro una slide: cosa fa Mappe (o il consulente) e le tabelle dei dati usati.</summary>
public sealed record DatiDietroSlide(int Numero, string Titolo, FonteSlide Fonte, string Stato, IReadOnlyList<TabellaDati> Tabelle);

/// <summary>
/// «Da dove vengono i numeri di questa slide» (richiesta del proprietario, 16/12): per ogni slide del report 2.0 le righe che Mappe
/// legge per calcolarla, così come arrivano dall'Api (snapshot del dba, meteo 4Grapes, indice), con vigneto, data, valori e fonte;
/// per le slide del consulente cosa c'è e se è ancora il testo d'esempio. Le colonne sono quelle dei dati (stessi nomi dei DTO, più
/// il nome del vigneto e del tipo di rilievo), senza calcoli: i calcoli sono nella slide. Solo interni Perleuve (pagina e Excel).
/// </summary>
public static class DatiSlide2
{
    private static readonly CultureInfo It = CultureInfo.GetCultureInfo("it-IT");

    private const string FonteSnapshot = "Snapshot del dba (rfs.sqlite), copia notturna di 4Grapes";
    private const string FonteMeteo = "Meteo 4Grapes per vigneto (snapshot del dba)";

    // Le slide per famiglia di dati (numeri del catalogo di Marco).
    private static readonly HashSet<int> Clima = [9, 10, 11, 12, 13, 14, 15, 16];
    private static readonly HashSet<int> Indice = [31, 32];
    private static readonly HashSet<int> Esca = [49, 50, 51, 52];
    private static readonly HashSet<int> Difesa = [54, 55, 56, 57];

    public static DatiDietroSlide Di(int numero, ReportFineStagione2.DatiCaricati c, IReadOnlySet<int> automaticheConDati,
        IReadOnlyDictionary<string, string> correzioni, IReadOnlyList<FotoReportDto> foto)
    {
        var voce = CatalogoSlide2.Voci.FirstOrDefault(v => v.Numero == numero);
        var titolo = voce?.Titolo ?? $"Slide {numero}";
        var fonte = voce?.Fonte ?? FonteSlide.Consulente;
        var tabelle = Tabelle(numero, c);
        return new DatiDietroSlide(numero, titolo, fonte, Stato(numero, fonte, automaticheConDati, correzioni, foto, tabelle.Count), tabelle);
    }

    /// <summary>Legge dall'Api tutto quello che serve (dati del report, correzioni, foto) e prepara la slide; null se l'azienda non c'è.</summary>
    public static async Task<DatiDietroSlide?> CaricaAsync(int azienda, int annata, int numero, Services.VignetiApiClient api,
        Services.AziendeApiClient aziende, Services.ReportisticaApiClient reportistica, Microsoft.Extensions.Logging.ILogger logger,
        CancellationToken ct)
    {
        if (await ReportFineStagione2.CaricaAsync(azienda, annata, api, aziende, reportistica, logger, ct) is not { } c)
            return null;
        var conDati = ReportFineStagione2.Automatiche(c.Dati, c.Impostazioni, c.Censimenti, c.Difesa).Keys.ToHashSet();
        var correzioni = await CorrezioniTesti.LeggiAsync(reportistica, azienda, annata, ct) ?? new Dictionary<string, string>();
        var foto = await FotoReport2.LeggiAsync(reportistica, azienda, annata, ct);
        return Di(numero, c, conDati, correzioni, foto);
    }

    /// <summary>Cosa c'è nella slide: automatica con o senza dati, testo fisso, o del consulente (ancora l'esempio o già corretta).</summary>
    public static string Stato(int numero, FonteSlide fonte, IReadOnlySet<int> automaticheConDati, IReadOnlyDictionary<string, string> correzioni,
        IReadOnlyList<FotoReportDto> foto, int tabelle)
    {
        var testi = correzioni.Keys.Count(k => k == numero.ToString(CultureInfo.InvariantCulture) || k.StartsWith($"{numero}#", StringComparison.Ordinal));
        var mieFoto = foto.Count(f => f.Posto.StartsWith($"{numero}.", StringComparison.Ordinal) || f.Posto.StartsWith($"{numero}#", StringComparison.Ordinal));
        var aggiunte = (testi > 0 ? " Testi corretti dal consulente e salvati in Mappe." : "") +
                       (mieFoto > 0 ? $" {mieFoto} {(mieFoto == 1 ? "foto messa" : "foto messe")} dal consulente." : "");
        var esempio = ModelloKit.Kit.Di(numero).Any(s => s.Html.Contains("data-esempio", StringComparison.Ordinal));
        return fonte switch
        {
            FonteSlide.Automatica when automaticheConDati.Contains(numero) =>
                "Automatica: Mappe la riempie con i dati qui sotto." + aggiunte,
            FonteSlide.Automatica =>
                "Automatica, ma per questa annata i dati non bastano: nel report non entra finché non arrivano." +
                (tabelle > 0 ? " Qui sotto i dati che ci sono." : ""),
            FonteSlide.Fissa => "Testo fisso del kit di Marco." + aggiunte,
            _ when testi > 0 || mieFoto > 0 => "Del consulente: il modello del kit con le sue correzioni." + aggiunte +
                (esempio ? " Se restano parti d'esempio, nel report hanno ancora l'etichetta ESEMPIO." : ""),
            _ => esempio
                ? "Del consulente: è ancora il testo d'esempio del modello (etichetta ESEMPIO, in stampa «DATI DI ESEMPIO DA SOSTITUIRE»)."
                : "Del consulente: testo del modello, da completare.",
        } + (fonte == FonteSlide.Parziale ? " I dati sono in 4Grapes ma il calcolo in Mappe non c'è ancora." : "");
    }

    /// <summary>Le tabelle di dati grezzi della slide (vuoto per le slide senza dati di Mappe).</summary>
    public static IReadOnlyList<TabellaDati> Tabelle(int numero, ReportFineStagione2.DatiCaricati c)
    {
        var dati = c.Dati;
        var annata = dati.Annata;
        var campo = dati.Campo;
        var nomiVigneti = (campo?.Vigneti.Select(v => (v.IdVigneto, v.Nome)) ?? [])
            .Concat(dati.Meteo?.Vigneti.Select(v => (IdVigneto: v.Id, v.Nome)) ?? [])
            .Concat(dati.Indice?.Vigneti.Select(v => (IdVigneto: v.Id, v.Nome)) ?? [])
            .GroupBy(v => v.IdVigneto).ToDictionary(g => g.Key, g => g.First().Nome);
        var nomiTipi = campo?.Sanita?.NomiTipi ?? new Dictionary<int, string>();
        var t = new Tabellatore(nomiVigneti, nomiTipi);
        var rilieviAnnata = campo?.Rilievi?.Where(r => r.Anno == annata).ToList() ?? [];
        var risultato = new List<TabellaDati>();
        void Aggiungi<T>(string titolo, string fonte, IEnumerable<T>? righe)
        {
            if (righe is not null && t.Tabella(titolo, fonte, righe) is { Righe.Count: > 0 } tabella)
                risultato.Add(tabella);
        }

        if (Clima.Contains(numero) && dati.Meteo is { } meteo)
        {
            var clima = SlideAutomatiche2.LeggiClima(meteo, annata, c.Impostazioni);
            if (clima is not null)
            {
                Aggiungi("Annate calcolate (una riga per annata, periodo " + clima.PeriodoTesto + ")", "Calcolo di Mappe sui giorni qui sotto", clima.Tutte);
                Aggiungi("Mesi calcolati", "Calcolo di Mappe sui giorni qui sotto", clima.Mesi);
                Aggiungi("Giorni usati (media dei vigneti; Ripiego = altri vigneti dell'azienda)", clima.Fonte, clima.Giorni);
            }
            Aggiungi("Meteo giornaliero per vigneto, come arriva dall'Api", FonteMeteo, meteo.Giorni.Where(g => !g.Previsione));
            Aggiungi("Vigneti del meteo", FonteMeteo, meteo.Vigneti);
        }
        switch (numero)
        {
            case 5:
            case 24:
            case 26:
            case 33:
                Aggiungi("Vigneti dell'azienda (anagrafica)", FonteSnapshot, campo?.Vigneti);
                if (numero != 5)
                    Aggiungi("SFE e produzione per vigneto e anno (Indice Bigot, Avg)", FonteSnapshot, campo?.Parametri?.Where(p => p.Anno <= annata));
                break;
            case 8:
                Aggiungi($"Rilievi del {annata} per tipo e vigneto (conteggi, tutti i tipi)", FonteSnapshot,
                    campo?.Sanita?.Conteggi.Where(x => x.Anno == annata));
                Aggiungi($"Rilievi del {annata} letti in dettaglio", FonteSnapshot, rilieviAnnata);
                break;
            case 18:
                Aggiungi("Fasi fenologiche per vigneto e anno (giorno dell'anno medio: 1 germogliamento, 2 fioritura, 3 invaiatura, 4 vendemmia)",
                    FonteSnapshot, campo?.Sanita?.Fasi);
                Aggiungi($"Rilievi BBCH del {annata}", FonteSnapshot, rilieviAnnata.Where(r => r.Bbch is not null));
                break;
            case 21:
            case 23:
                Aggiungi("Vigoria per vigneto e anno", FonteSnapshot, campo?.Vigoria.Where(v => numero == 23 ? v.Anno <= annata : v.Anno == annata));
                break;
            case 25:
                Aggiungi("SFE e produzione per vigneto e anno (Indice Bigot, Avg)", FonteSnapshot, campo?.Parametri?.Where(p => p.Anno == annata));
                Aggiungi($"Rilievi della SFE del {annata}", FonteSnapshot, rilieviAnnata.Where(r => r.SfePerVite is not null));
                break;
            case 27:
            case 28:
                Aggiungi(numero == 27 ? $"Rilievi dello stato idrico del {annata}" : "Rilievi dello stato idrico di tutte le annate", FonteSnapshot,
                    (campo?.Rilievi ?? []).Where(r => (r.StatoIdrico is not null || r.PotenzialeIdrico is not null) && (numero == 28 ? r.Anno <= annata : r.Anno == annata)));
                Aggiungi("Suolo dei vigneti", FonteSnapshot, numero == 27 ? campo?.Suolo : null);
                break;
            case 29:
            case 30:
            case 37:
                Aggiungi("Produzione per vigneto e anno (kg; Stima = da conta grappoli)", FonteSnapshot, campo?.Produzione.Where(p => p.Anno <= annata));
                if (numero == 37)
                    Aggiungi($"Rilievi delle fallanze del {annata}", FonteSnapshot, rilieviAnnata.Where(r => r.SpaziVuoti is not null));
                break;
            case 39:
            case 43:
                Aggiungi($"Rilievi di sanità del {annata} (diffusione e intensità)", FonteSnapshot,
                    rilieviAnnata.Where(r => r.PercDiffusione is not null || r.PercIntensita is not null));
                Aggiungi($"Rilievi del {annata} per tipo e vigneto (conteggi)", FonteSnapshot, campo?.Sanita?.Conteggi.Where(x => x.Anno == annata));
                break;
            case 40:
            case 41:
                Aggiungi($"Rilievi di {(numero == 40 ? "peronospora" : "oidio")} del {annata}", FonteSnapshot,
                    rilieviAnnata.Where(r => r.TipoRilievo == (numero == 40 ? SlideAutomatiche2.Peronospora : SlideAutomatiche2.Oidio)));
                break;
            case 45:
                Aggiungi("Scottature (vista del dba)", FonteSnapshot, campo?.ScottatureVista.Where(s => s.Anno == annata));
                Aggiungi("Scottature (dai rilievi)", FonteSnapshot, campo?.ScottatureRilievi.Where(s => s.Anno == annata));
                break;
            case 46:
                Aggiungi($"Rilievi dei voli e delle catture del {annata}", FonteSnapshot,
                    rilieviAnnata.Where(r => r.TipoRilievo == SlideAutomatiche2.Tignole || r.CatturePerTrappola is not null));
                break;
        }
        if (Indice.Contains(numero) && dati.Indice is { } indice)
        {
            Aggiungi("Indice Bigot per vigneto e parametro (con le correzioni a mano, se ci sono)", "Snapshot dell'Indice Bigot di Mappe",
                indice.Righe.Where(r => r.IdSubVigneto is null && r.Anno <= annata));
            Aggiungi("Vigneti dell'indice", "Snapshot dell'Indice Bigot di Mappe", indice.Vigneti);
        }
        if (Esca.Contains(numero))
        {
            Aggiungi("Censimenti di luglio del mal dell'esca (per vigneto e anno)", "Rilievi tipo 9 di luglio (tabelle RS_ dello snapshot)", c.Censimenti);
            Aggiungi("Organi contati del mal dell'esca per valore", FonteSnapshot, campo?.Collezione?.Where(x => x.Anno <= annata));
        }
        if (Difesa.Contains(numero) && c.Difesa is { } difesa)
        {
            Aggiungi(numero == 55 ? "Trattamenti di tutte le annate (una riga per prodotto)" : $"Trattamenti del {annata} (una riga per prodotto)",
                "Snapshot del dba (tabelle della difesa, task #446)", difesa.Trattamenti.Where(x => numero == 55 ? x.Anno <= annata : x.Anno == annata));
            Aggiungi("Prodotti usati", "Snapshot del dba (tabelle della difesa, task #446)", difesa.Prodotti);
            Aggiungi("Rame metallo per vigneto e anno (kg/ha)", "Snapshot del dba (RameVignetoAnno)", difesa.Rame.Where(x => x.Anno <= annata));
        }
        return risultato;
    }

    /// <summary>Le righe di un elenco di record in una tabella di testo, con il nome del vigneto e del tipo di rilievo accanto agli Id.</summary>
    private sealed class Tabellatore(IReadOnlyDictionary<int, string> vigneti, IReadOnlyDictionary<int, string> tipi)
    {
        public TabellaDati Tabella<T>(string titolo, string fonte, IEnumerable<T> righe)
        {
            var proprieta = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.GetIndexParameters().Length == 0 && (Semplice(p.PropertyType) || Elenco(p.PropertyType))).ToList();
            var colonne = new List<string>();
            foreach (var p in proprieta)
            {
                colonne.Add(p.Name);
                if (IdVigneto(p))
                    colonne.Add("Vigneto");
                else if (p.Name == "TipoRilievo")
                    colonne.Add("Tipo di rilievo");
            }
            var testo = righe.Select(r =>
            {
                var riga = new List<string>();
                foreach (var p in proprieta)
                {
                    var valore = p.GetValue(r);
                    riga.Add(Testo(valore));
                    if (IdVigneto(p))
                        riga.Add(valore is int v && vigneti.TryGetValue(v, out var n) ? n : "");
                    else if (p.Name == "TipoRilievo")
                        riga.Add(valore is int tp && tipi.TryGetValue(tp, out var nt) ? nt : "");
                }
                return (IReadOnlyList<string>)riga;
            }).ToList();
            return new TabellaDati(titolo, fonte, colonne, testo);
        }

        private static bool IdVigneto(PropertyInfo p) => p.Name == "IdVigneto" && (p.PropertyType == typeof(int) || p.PropertyType == typeof(int?));
    }

    private static bool Semplice(Type tipo)
    {
        var t = Nullable.GetUnderlyingType(tipo) ?? tipo;
        return t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal) || t == typeof(DateTime) || t == typeof(DateOnly)
               || t == typeof(DateTimeOffset);
    }

    private static bool Elenco(Type tipo) => tipo != typeof(string) && typeof(IEnumerable).IsAssignableFrom(tipo) && !typeof(IDictionary).IsAssignableFrom(tipo)
                                             && tipo.GetGenericArguments() is [var e] && Semplice(e);

    /// <summary>Un valore come testo all'italiana: numeri con la virgola (fino a 4 decimali), date gg/mm/aaaa, sì/no, elenchi con «; ».</summary>
    public static string Testo(object? valore) => valore switch
    {
        null => "",
        string s => s,
        bool b => b ? "sì" : "no",
        DateOnly d => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
        DateTime d => d.TimeOfDay == TimeSpan.Zero ? d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : d.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
        DateTimeOffset d => d.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
        double d => d.ToString("0.####", It),
        float f => f.ToString("0.####", It),
        decimal m => m.ToString("0.####", It),
        IEnumerable e => string.Join("; ", e.Cast<object?>().Select(Testo)),
        IFormattable f => f.ToString(null, It),
        _ => valore.ToString() ?? "",
    };

    /// <summary>L'Excel della slide: un foglio «Slide» con titolo e stato, poi un foglio per tabella (fonte in prima riga).</summary>
    public static byte[] Excel(DatiDietroSlide slide, string azienda, int annata)
    {
        using var libro = new XLWorkbook();
        var primo = libro.Worksheets.Add("Slide");
        primo.Cell(1, 1).Value = $"Slide {slide.Numero}: {slide.Titolo}";
        primo.Cell(2, 1).Value = $"{azienda} · annata {annata}";
        primo.Cell(3, 1).Value = slide.Stato;
        primo.Cell(5, 1).Value = slide.Tabelle.Count == 0 ? "Nessun dato di Mappe dietro questa slide." : "Fogli:";
        for (var i = 0; i < slide.Tabelle.Count; i++)
            primo.Cell(6 + i, 1).Value = $"{i + 1}. {slide.Tabelle[i].Titolo} ({slide.Tabelle[i].Righe.Count} righe)";
        primo.Cell(1, 1).Style.Font.Bold = true;
        for (var i = 0; i < slide.Tabelle.Count; i++)
        {
            var tabella = slide.Tabelle[i];
            // Nomi dei fogli: al massimo 31 caratteri, senza []:*?/\ (regole di Excel), unici grazie al numero davanti.
            var nome = $"{i + 1} " + new string(tabella.Titolo.Where(ch => !"[]:*?/\\".Contains(ch)).ToArray());
            var foglio = libro.Worksheets.Add(nome[..Math.Min(31, nome.Length)].Trim());
            foglio.Cell(1, 1).Value = tabella.Titolo;
            foglio.Cell(2, 1).Value = "Fonte: " + tabella.Fonte;
            for (var col = 0; col < tabella.Colonne.Count; col++)
            {
                foglio.Cell(4, col + 1).Value = tabella.Colonne[col];
                foglio.Cell(4, col + 1).Style.Font.Bold = true;
            }
            for (var r = 0; r < tabella.Righe.Count; r++)
                for (var col = 0; col < tabella.Righe[r].Count; col++)
                    foglio.Cell(5 + r, col + 1).Value = Valore(tabella.Righe[r][col]);
            foglio.SheetView.FreezeRows(4);
        }
        using var flusso = new MemoryStream();
        libro.SaveAs(flusso);
        return flusso.ToArray();
    }

    /// <summary>Nell'Excel i numeri restano numeri (si possono sommare), il resto testo.</summary>
    private static XLCellValue Valore(string testo) =>
        testo.Length > 0 && testo.Length < 20 && !testo.Contains('/') && double.TryParse(testo, NumberStyles.Number, It, out var n)
            ? n : testo;
}
