using System.Globalization;
using System.Text.Json;

namespace ProgettoMappe.Infrastructure.Fenologia;

/// <summary>
/// Il pacchetto del modello di fenologia (task #487), scritto una volta all'anno da <c>fenologia/esporta_modello.py</c>
/// con i dati e gli script dell'analista. Formato in <c>docs/specifiche/fenologia/MAPPE.md</c>.
/// </summary>
public sealed class PacchettoFenologia
{
    /// <summary>Le fasi nell'ordine della stagione (l'ordine conta: «fase precedente»).</summary>
    public static readonly string[] Ordine = ["G09", "F65", "I81", "M85", "V89"];

    public required int Versione { get; init; }
    public required string CreatoIl { get; init; }
    public required int PrimoAnno { get; init; }
    public required int UltimoAnno { get; init; }
    public required double BaseGfv { get; init; }
    public required int InizioGfv { get; init; }
    public required double MaxKm { get; init; }
    public required int EtaRilievoMax { get; init; }
    public required int GapMax { get; init; }
    public required IReadOnlyDictionary<string, FaseModello> Fasi { get; init; }
    public required IReadOnlyDictionary<string, double> MediaFaseAnno { get; init; }
    public required IReadOnlyDictionary<string, string> Vitigni { get; init; }
    public required IReadOnlyDictionary<int, Climatologia> Punti { get; init; }

    /// <summary>Nome normalizzato del vitigno (come nei modelli); sconosciuto = il nome com'è.</summary>
    public string? Normalizza(string? vitigno) =>
        vitigno is null ? null : Vitigni.TryGetValue(vitigno.Trim(), out var n) ? n : vitigno.Trim();

    /// <summary>Giorno medio della fase nell'anno, su tutti i vigneti dell'allenamento; null se l'anno non c'è.</summary>
    public double? Media(string fase, int anno) => MediaFaseAnno.TryGetValue($"{fase}|{anno}", out var v) ? v : null;

    public static PacchettoFenologia Carica(string percorso)
    {
        using var flusso = File.OpenRead(percorso);
        using var doc = JsonDocument.Parse(flusso);
        return Leggi(doc.RootElement);
    }

    public static PacchettoFenologia Leggi(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return Leggi(doc.RootElement);
    }

    private static PacchettoFenologia Leggi(JsonElement r)
    {
        var anni = r.GetProperty("anni");
        var fasi = new Dictionary<string, FaseModello>();
        foreach (var p in r.GetProperty("fasi").EnumerateObject()) fasi[p.Name] = LeggiFase(p.Name, p.Value);
        var punti = new Dictionary<int, Climatologia>();
        foreach (var p in r.GetProperty("punti").EnumerateObject())
            punti[int.Parse(p.Name, CultureInfo.InvariantCulture)] = new Climatologia(
                Serie(p.Value.GetProperty("gfv")), Serie(p.Value.GetProperty("tmed")), Serie(p.Value.GetProperty("pioggia")));
        return new PacchettoFenologia
        {
            Versione = r.GetProperty("versione").GetInt32(),
            CreatoIl = r.GetProperty("creatoIl").GetString() ?? "",
            PrimoAnno = anni[0].GetInt32(),
            UltimoAnno = anni[1].GetInt32(),
            BaseGfv = r.GetProperty("baseGfv").GetDouble(),
            InizioGfv = r.GetProperty("inizioGfv").GetInt32(),
            MaxKm = r.GetProperty("maxKm").GetDouble(),
            EtaRilievoMax = r.GetProperty("etaRilievoMax").GetInt32(),
            GapMax = r.GetProperty("gapMax").GetInt32(),
            Fasi = fasi,
            MediaFaseAnno = Numeri(r.GetProperty("mediaFaseAnno")),
            Vitigni = r.GetProperty("vitigni").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? p.Name),
            Punti = punti,
        };
    }

    private static FaseModello LeggiFase(string codice, JsonElement e) => new()
    {
        Codice = codice,
        Bbch = e.GetProperty("bbch").GetInt32(),
        SogliaGlobale = e.GetProperty("sogliaGlobale").GetDouble(),
        SogliaVitigno = Numeri(e.GetProperty("sogliaVitigno")),
        MancaRilievo = Numeri(e.GetProperty("mancaRilievo"))
            .ToDictionary(p => int.Parse(p.Key, CultureInfo.InvariantCulture), p => p.Value),
        MancaPrecedente = Numeri(e.GetProperty("mancaPrecedente")),
        MancaPrecedenteVitigno = Numeri(e.GetProperty("mancaPrecedenteVitigno")),
        Regole = e.GetProperty("regole").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? "GDD+ML"),
        Residuo = Modello(e.GetProperty("residuo"), out var er),
        EsempiResiduo = er,
        Stagione = Modello(e.GetProperty("stagione"), out var es),
        EsempiStagione = es,
        Forbice = e.GetProperty("forbice").EnumerateArray().Select(f => new FasciaForbice(
            f.GetProperty("da").GetInt32(), f.GetProperty("a").GetInt32(), Numero(f.GetProperty("giorni")),
            f.TryGetProperty("errore", out var err) ? Numero(err) : null)).ToList(),
    };

    private static ModelloAlberi Modello(JsonElement e, out IReadOnlyList<EsempioModello> esempi)
    {
        esempi = e.TryGetProperty("esempi", out var ex)
            ? ex.EnumerateArray().Select(x => new EsempioModello(
                x.GetProperty("valori").EnumerateArray().Select(v => Numero(v) ?? double.NaN).ToArray(),
                x.GetProperty("vitigno").GetString(), x.GetProperty("previsione").GetDouble())).ToList()
            : [];
        return new ModelloAlberi(
            e.GetProperty("caratteristiche").EnumerateArray().Select(x => x.GetString() ?? "").ToList(),
            e.GetProperty("vitigni").EnumerateArray().Select(x => x.GetString() ?? "").ToList(),
            e.GetProperty("alberi").EnumerateArray().Select(x => x.Clone()));
    }

    private static Dictionary<string, double> Numeri(JsonElement e) =>
        e.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Number).ToDictionary(p => p.Name, p => p.Value.GetDouble());

    private static double? Numero(JsonElement e) => e.ValueKind == JsonValueKind.Number ? e.GetDouble() : null;

    private static double[] Serie(JsonElement e) => e.EnumerateArray().Select(v => Numero(v) ?? double.NaN).ToArray();

    /// <summary>
    /// Differenza massima fra gli alberi letti in C# e le previsioni di LightGBM salvate negli esempi del pacchetto
    /// (0 se non ci sono esempi). Sopra 1e-6 il pacchetto non si legge giusto e non va usato.
    /// </summary>
    public double ScartoEsempi()
    {
        var massimo = 0.0;
        foreach (var f in Fasi.Values)
        {
            foreach (var x in f.EsempiResiduo)
                massimo = Math.Max(massimo, Math.Abs(f.Residuo.Prevedi(x.Valori, x.Vitigno) - x.Previsione));
            foreach (var x in f.EsempiStagione)
                massimo = Math.Max(massimo, Math.Abs(f.Stagione.Prevedi(x.Valori, x.Vitigno) - x.Previsione));
        }
        return massimo;
    }
}

/// <summary>Una fase con soglie, tabelle e modelli (vedi <c>script/04_ml_stagione.py</c> dell'analista).</summary>
public sealed class FaseModello
{
    public required string Codice { get; init; }
    public required int Bbch { get; init; }
    /// <summary>Somma GFV mediana alla data della fase, tutti i vitigni.</summary>
    public required double SogliaGlobale { get; init; }
    public required IReadOnlyDictionary<string, double> SogliaVitigno { get; init; }
    /// <summary>Somma che manca dal rilievo alla fase, per gruppo di BBCH (a 5 a 5).</summary>
    public required IReadOnlyDictionary<int, double> MancaRilievo { get; init; }
    /// <summary>Somma che manca dalla fase precedente (codice) alla fase.</summary>
    public required IReadOnlyDictionary<string, double> MancaPrecedente { get; init; }
    /// <summary>Come <see cref="MancaPrecedente"/>, per «precedente|vitigno» (almeno 10 casi).</summary>
    public required IReadOnlyDictionary<string, double> MancaPrecedenteVitigno { get; init; }
    /// <summary>Situazione (A, B, C) → metodo SCELTO: GDD+ML, RILIEVO, PRECEDENTE.</summary>
    public required IReadOnlyDictionary<string, string> Regole { get; init; }
    public required ModelloAlberi Residuo { get; init; }
    public required ModelloAlberi Stagione { get; init; }
    public IReadOnlyList<EsempioModello> EsempiResiduo { get; init; } = [];
    public IReadOnlyList<EsempioModello> EsempiStagione { get; init; } = [];
    public required IReadOnlyList<FasciaForbice> Forbice { get; init; }

    public double Soglia(string? vitigno) =>
        vitigno is not null && SogliaVitigno.TryGetValue(vitigno, out var s) ? s : SogliaGlobale;
}

/// <summary>Per i giorni che mancano fra <see cref="Da"/> e <see cref="A"/>: ± giorni (80% dei casi entro) ed errore medio.</summary>
public sealed record FasciaForbice(int Da, int A, double? Giorni, double? Errore);

public sealed record EsempioModello(double[] Valori, string? Vitigno, double Previsione);

/// <summary>Media per giorno dell'anno (indice 0 = 1° gennaio, 366 valori; NaN = mai un dato) in un punto meteo.</summary>
public sealed record Climatologia(double[] Gfv, double[] Tmed, double[] Pioggia);
