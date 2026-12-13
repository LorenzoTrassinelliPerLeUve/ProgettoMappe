using System.Text.Json;
using ProgettoMappe.Infrastructure.Fenologia;
using Xunit;

namespace ProgettoMappe.Api.Tests;

/// <summary>Previsione delle fasi (task #487): alberi di LightGBM, fasi dai rilievi, motore su un pacchetto finto.</summary>
public class PrevisioneFenologiaTests
{
    // Un albero: x0 <= 5 → (vitigno in {0,2} → 1 : 2), altrimenti 10; x0 mancante (NaN) → a sinistra.
    private const string Albero = """
        {"split_feature":0,"threshold":5.0,"decision_type":"<=","default_left":true,"missing_type":"NaN",
         "left_child":{"split_feature":1,"threshold":"0||2","decision_type":"==","default_left":false,"missing_type":"None",
                       "left_child":{"leaf_value":1.0},"right_child":{"leaf_value":2.0}},
         "right_child":{"leaf_value":10.0}}
        """;

    private static ModelloAlberi Modello(params string[] alberi) => new(
        ["x0", "Vitigno"], ["Merlot", "Glera", "Refosco"],
        alberi.Select(a => JsonDocument.Parse(a).RootElement.Clone()));

    [Fact]
    public void Alberi_SeguonoLeRegoleDiLightGbm()
    {
        var m = Modello(Albero, """{"leaf_value":0.5}""");
        Assert.Equal(1.5, m.Prevedi([3], "Merlot"));
        Assert.Equal(1.5, m.Prevedi([3], "Refosco"));
        Assert.Equal(2.5, m.Prevedi([3], "Glera"));
        Assert.Equal(2.5, m.Prevedi([3], "Cannonau"));       // ALTRO = codice 3, non nell'insieme
        Assert.Equal(10.5, m.Prevedi([7], "Merlot"));
        Assert.Equal(1.5, m.Prevedi([double.NaN], "Merlot")); // mancante → default_left
    }

    [Fact]
    public void Alberi_MancanteSenzaTipo_ValeZero()
    {
        var m = Modello("""
            {"split_feature":0,"threshold":-1.0,"decision_type":"<=","default_left":true,"missing_type":"None",
             "left_child":{"leaf_value":1.0},"right_child":{"leaf_value":2.0}}
            """);
        Assert.Equal(2.0, m.Prevedi([double.NaN], null));     // NaN → 0, e 0 > −1: a destra nonostante default_left
    }

    [Fact]
    public void Fasi_InterpolateFraIlRilievoSottoEQuelloSopra()
    {
        var r = new[] { R(2027, 5, 1, 55), R(2027, 5, 11, 75), R(2027, 5, 11, 60), R(2027, 5, 20, 71) };
        var (g, b) = FasiDaRilievi.Serie(r, 2027);
        Assert.Equal([121, 131, 140], g);
        Assert.Equal([55, 75, 75], b);                         // massimo del giorno, poi progressivo
        var f = FasiDaRilievi.Trova(g, b, 65)!;
        Assert.Equal(126, f.Giorno);                           // 121 + (65−55)/(75−55)·10
        Assert.Equal(131, f.GiornoNoto);
        Assert.Null(FasiDaRilievi.Trova(g, b, 81));
        Assert.Null(FasiDaRilievi.Trova(g, b, 53)!.Giorno);    // c'era già al primo rilievo
        var lontani = FasiDaRilievi.Serie([R(2027, 4, 1, 55), R(2027, 5, 15, 70)], 2027);
        Assert.Null(FasiDaRilievi.Trova(lontani.Giorni, lontani.Bbch, 65)!.Giorno); // oltre 30 giorni: qualità scarsa
    }

    [Fact]
    public void Motore_PrimaDiMarzo_UsaLaSommaTermicaSullaClimatologia()
    {
        var p = Pacchetto(stagione: 10);
        var v = Vigneto(rilievi: []);
        var r = MotoreFenologia.Prevedi(p, v, new DateOnly(2027, 1, 15));
        var f = r.Fasi.Single(x => x.Fase == "F65");
        // 10 °C al giorno dal 60° giorno: 300 al giorno 89 = 30/3; residuo 2 → giorno 91 = 1/4.
        Assert.Equal(new DateOnly(2027, 4, 1), f.DataPrevista);
        Assert.Equal("GDD+ML", f.Metodo);
        Assert.Equal("C", f.Situazione);
        Assert.Null(r.Avviso);
    }

    [Fact]
    public void Motore_InStagione_UsaIlMlEConLaForbiceDellaFascia()
    {
        var p = Pacchetto(stagione: 10);
        var r = MotoreFenologia.Prevedi(p, Vigneto(rilievi: [R(2027, 3, 10, 5)]), new DateOnly(2027, 3, 21));
        var f = r.Fasi.Single(x => x.Fase == "F65");
        Assert.Equal("ML in stagione", f.Metodo);
        Assert.Equal(10, f.GiorniMancano);
        Assert.Equal(new DateOnly(2027, 3, 30), f.DataPrevista);   // t0 = 20/3 (ieri) + 10
        Assert.Equal(6, f.Forbice);                                // fascia 8-14: 5,2 → 6
    }

    [Fact]
    public void Motore_FaseGiaVistaNeiRilievi_EGiaRaggiunta()
    {
        var p = Pacchetto(stagione: 10);
        var r = MotoreFenologia.Prevedi(p, Vigneto(rilievi: [R(2027, 5, 1, 55), R(2027, 5, 11, 75)]), new DateOnly(2027, 6, 1));
        var f = r.Fasi.Single(x => x.Fase == "F65");
        Assert.Equal("raggiunta", f.Stato);
        Assert.Equal(new DateOnly(2027, 5, 6), f.DataRaggiunta);
        Assert.Null(f.DataPrevista);
    }

    [Fact]
    public void Motore_PrevisioneMeteo_VienePrimaDellaClimatologia()
    {
        var p = Pacchetto(stagione: 10);
        // Dal 1/3 per 15 giorni 30 °C.
        var previsione = Enumerable.Range(0, 15).Select(i => new GiornoMeteo(new DateOnly(2027, 3, 1).AddDays(i), 30, 0)).ToList();
        var v = Vigneto(rilievi: []) with { Previsione = previsione };
        var f = MotoreFenologia.Prevedi(p, v, new DateOnly(2027, 3, 1)).Fasi.Single(x => x.Fase == "F65");
        // t0 = 28/2 (prima della finestra del ML): somma GFV dal 1/3 con la previsione, 30 al giorno → 300 il 10/3;
        // residuo 2 → 12/3. Con la sola climatologia (10 al giorno) sarebbe il 1/4.
        Assert.Equal("GDD+ML", f.Metodo);
        Assert.Equal(new DateOnly(2027, 3, 12), f.DataPrevista);
    }

    [Fact]
    public void Motore_PuntoSenzaClimatologia_AvvisaENonPrevede()
    {
        var p = Pacchetto(stagione: 10);
        var r = MotoreFenologia.Prevedi(p, Vigneto(rilievi: []) with { IdPuntoMeteo = 999 }, new DateOnly(2027, 4, 1));
        Assert.NotNull(r.Avviso);
        Assert.All(r.Fasi, f => Assert.Equal("non prevedibile", f.Stato));
    }

    [Fact]
    public void Motore_PuntoLontano_Avvisa()
    {
        var r = MotoreFenologia.Prevedi(Pacchetto(stagione: 10), Vigneto(rilievi: []) with { DistanzaKm = 35 },
            new DateOnly(2027, 4, 1));
        Assert.Contains("35 km", r.Avviso);
    }

    [Fact]
    public void Pacchetto_EsempiUgualiAgliAlberi()
    {
        var p = Pacchetto(stagione: 10);
        Assert.Equal(0, p.ScartoEsempi());
        Assert.Equal("Merlot", p.Normalizza("Merlot N."));
        Assert.Equal("Sconosciuto", p.Normalizza(" Sconosciuto "));
    }

    private static BbchRilevato R(int a, int m, int g, int bbch) => new(new DateOnly(a, m, g), bbch);

    private static IngressiFenologia Vigneto(IReadOnlyList<BbchRilevato> rilievi) => new(
        1, "Merlot N.", 46.0, 13.0, 100, 2010, 7, 1.0, rilievi, [], []);

    /// <summary>
    /// Un pacchetto con una fase sola che conta (F65, soglia 300) e le altre irraggiungibili; climatologia del punto 7 =
    /// 10 °C tutti i giorni; residuo = 2 giorni; ML in stagione = <paramref name="stagione"/> giorni.
    /// </summary>
    private static PacchettoFenologia Pacchetto(double stagione)
    {
        var numeriResiduo = new[] { "Latitudine", "Longitudine", "QuotaSLM", "Eta", "DistanzaKm", "Tmed_genfeb",
            "Pioggia_novmar", "AnomaliaAnnoPrima", "Vitigno" };
        var numeriStagione = new[] { "t0", "cum_t0", "cum_su_soglia", "gdd_mancano", "gddml_mancano", "bbch", "eta_ril",
            "gap", "ril_mancano", "n_ril", "prec", "eta_prec", "prec_mancano", "scelto_mancano", "Lat", "Quota", "Km", "Vitigno" };
        object Fase(int bbch, double soglia) => new
        {
            bbch, sogliaGlobale = soglia, sogliaVitigno = new Dictionary<string, double>(),
            mancaRilievo = new Dictionary<string, double> { ["0"] = 280 },
            mancaPrecedente = new Dictionary<string, double>(), mancaPrecedenteVitigno = new Dictionary<string, double>(),
            regole = new Dictionary<string, string> { ["A"] = "RILIEVO", ["B"] = "PRECEDENTE", ["C"] = "GDD+ML" },
            residuo = new
            {
                caratteristiche = numeriResiduo, vitigni = new[] { "Merlot" },
                alberi = new[] { new { leaf_value = 2.0 } },
                esempi = new[] { new { valori = new double?[] { 46, 13, 100, null, 1, 3, 200, null }, vitigno = "Merlot", previsione = 2.0 } },
            },
            stagione = new
            {
                caratteristiche = numeriStagione, vitigni = new[] { "Merlot" },
                alberi = new[] { new { leaf_value = stagione } },
            },
            forbice = new[]
            {
                new { da = 1, a = 7, giorni = (double?)3.5, errore = (double?)2.0 },
                new { da = 8, a = 14, giorni = (double?)5.2, errore = (double?)3.0 },
                new { da = 15, a = 400, giorni = (double?)9.0, errore = (double?)6.0 },
            },
        };
        var dieci = Enumerable.Repeat(10.0, 366).ToArray();
        var json = JsonSerializer.Serialize(new
        {
            versione = 1, creatoIl = "2026-12-13T16:00", anni = new[] { 2013, 2026 }, baseGfv = 0.0, inizioGfv = 60,
            maxKm = 20.0, etaRilievoMax = 21, gapMax = 10,
            fasi = new Dictionary<string, object>
            {
                ["G09"] = Fase(9, 1e9), ["F65"] = Fase(65, 300), ["I81"] = Fase(81, 1e9), ["M85"] = Fase(85, 1e9),
                ["V89"] = Fase(89, 1e9),
            },
            mediaFaseAnno = new Dictionary<string, double> { ["F65|2026"] = 150 },
            vitigni = new Dictionary<string, string> { ["Merlot N."] = "Merlot" },
            punti = new Dictionary<string, object> { ["7"] = new { gfv = dieci, tmed = dieci, pioggia = new double[366] } },
        });
        return PacchettoFenologia.Leggi(json);
    }
}
