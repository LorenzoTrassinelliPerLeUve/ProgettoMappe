using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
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

    // --- Giro 2: punto meteo, calcolo su tutti i vigneti, archivio, letture ---

    private static VignetoFenologia V(int id, int ente, double? lat, double? lon, bool punto = false) =>
        new(id, ente, "Merlot N.", lat, lon, 100, 2010, punto);

    [Fact]
    public void Punto_SeStessoSeHaDati_AltrimentiIlPiuVicino()
    {
        var candidati = new[] { V(7, 1, 46.0, 13.0, true), V(8, 2, 46.1, 13.0, true) };
        Assert.Equal((7, 0.0), CalcoloFenologia.ScegliPunto(V(7, 1, 46.0, 13.0, true), candidati));
        var (punto, km) = CalcoloFenologia.ScegliPunto(V(1, 1, 46.09, 13.0), candidati);
        Assert.Equal(8, punto);
        Assert.InRange(km!.Value, 1.0, 1.2);                     // 0,01° di latitudine ≈ 1,1 km
        Assert.Equal((null, null), CalcoloFenologia.ScegliPunto(V(1, 1, null, null), candidati));
        Assert.Equal((null, null), CalcoloFenologia.ScegliPunto(V(1, 1, 46.0, 13.0), []));
    }

    [Fact]
    public void Calcolo_UsaSoloPuntiConDatiRecentiENelPacchetto()
    {
        var oggi = new DateOnly(2027, 3, 21);
        var meteo = new Dictionary<int, List<GiornoMeteo>>
        {
            [7] = [new GiornoMeteo(oggi.AddDays(-2), 12, 0)],
            [8] = [new GiornoMeteo(oggi.AddDays(-60), 12, 0)],   // fermo da due mesi
            [9] = [new GiornoMeteo(oggi.AddDays(-1), 12, 0)],    // non nel pacchetto
        };
        var dati = new DatiFenologia([V(1, 10, 46.01, 13.0), V(2, 10, 46.0, 13.01)],
            [V(7, 99, 45.5, 13.0, true), V(8, 99, 46.0, 13.0, true), V(9, 99, 46.0, 13.0, true)],
            new Dictionary<int, List<BbchRilevato>> { [1] = [R(2027, 3, 10, 5)] }, meteo);
        var righe = CalcoloFenologia.Calcola(Pacchetto(stagione: 10), dati, oggi);
        Assert.Equal(2, righe.Count);
        Assert.All(righe, r => Assert.Equal(10, r.IdEnte));
        Assert.All(righe, r => Assert.Equal(7, r.Previsione.IdPuntoMeteo));
        Assert.Contains("km", righe[0].Previsione.Avviso);          // il punto 7 è a ~56 km
    }

    [Fact]
    public async Task Archivio_SalvaERilegge()
    {
        var file = Path.Combine(Path.GetTempPath(), $"fenologia-{Guid.NewGuid():N}.db");
        try
        {
            var archivio = new ArchivioPrevisioniFenologia(file);
            Assert.Equal((null, null), await archivio.StatoAsync(CancellationToken.None));
            var p = Pacchetto(stagione: 10);
            var dati = new DatiFenologia([V(1, 10, 46.0, 13.0), V(2, 11, 46.0, 13.0)], [V(7, 99, 46.0, 13.0, true)],
                new Dictionary<int, List<BbchRilevato>>(),
                new Dictionary<int, List<GiornoMeteo>> { [7] = [new GiornoMeteo(new DateOnly(2027, 3, 20), 10, 0)] });
            foreach (var giorno in new[] { new DateOnly(2027, 3, 20), new DateOnly(2027, 3, 21), new DateOnly(2027, 3, 21) })
                await archivio.SalvaAsync(giorno, p.CreatoIl, CalcoloFenologia.Calcola(p, dati, giorno), CancellationToken.None);
            await archivio.SalvaErroreAsync(new DateOnly(2027, 3, 22), p.CreatoIl, "4Grapes non risponde", CancellationToken.None);

            var (ultimo, riuscito) = await archivio.StatoAsync(CancellationToken.None);
            Assert.Equal("4Grapes non risponde", ultimo!.Errore);
            Assert.Equal(new DateOnly(2027, 3, 21), riuscito!.Giorno);
            var azienda = await archivio.AziendaAsync(10, riuscito.Giorno, CancellationToken.None);
            Assert.Equal(5, azienda.Count);                                         // un vigneto × 5 fasi, una volta sola
            var dto = ProgettoMappe.Api.Controllers.PrevisioniFenologiaController.PerVigneto(azienda);
            Assert.Equal(["G09", "F65", "I81", "M85", "V89"], Assert.Single(dto).Fasi.Select(f => f.Fase));
            var f65 = dto[0].Fasi[1];
            Assert.Equal(("prevista", new DateOnly(2027, 3, 30), 6), (f65.Stato, f65.DataPrevista, f65.Forbice));
            var storia = await archivio.StoriaVignetoAsync(10, 1, 2027, CancellationToken.None);
            Assert.Equal(2, storia.Count(s => s.Fase.Fase == "F65"));               // 20/3 e 21/3
            Assert.Empty(await archivio.StoriaVignetoAsync(11, 1, 2027, CancellationToken.None)); // vigneto di un'altra azienda
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void Letture_RigheSporche()
    {
        var t = new System.Data.DataTable();
        foreach (var c in new[] { "IdVigneto", "IdEnte", "Vitigno", "Latitudine", "Longitudine", "QuotaSLM", "AnnoImpianto",
                     "ElaboraMeteo", "LatPoligono", "LonPoligono" })
            t.Columns.Add(c, typeof(object));
        t.Rows.Add(1, 10, " Merlot N. ", 0m, 0m, 120, 2010, 1, 46.5, 13.5);
        t.Rows.Add(null, 10, null, null, null, null, null, 0, null, null);
        using var r = t.CreateDataReader();
        r.Read();
        var v = FourGrapesFonteFenologia.LeggiVigneto(r)!;
        Assert.Equal(("Merlot N.", 46.5, 13.5, true), (v.Vitigno, v.Latitudine, v.Longitudine, v.ElaboraMeteo)); // 0/0 = poligono
        r.Read();
        Assert.Null(FourGrapesFonteFenologia.LeggiVigneto(r));

        var m = new System.Data.DataTable();
        foreach (var c in new[] { "Data", "TemperaturaMin", "TemperaturaMed", "TemperaturaMax", "Precipitazione" })
            m.Columns.Add(c, typeof(object));
        m.Rows.Add(new DateTime(2027, 3, 1), 0.0, 0.0, 0.0, 1.5);
        m.Rows.Add(new DateTime(2027, 3, 2), 4.0, null, 10.0, null);
        using var rm = m.CreateDataReader();
        rm.Read();
        Assert.Equal(new GiornoMeteo(new DateOnly(2027, 3, 1), null, 1.5), FourGrapesFonteFenologia.LeggiMeteo(rm));
        rm.Read();
        Assert.Equal(7.0, FourGrapesFonteFenologia.LeggiMeteo(rm)!.Tmed);
    }

    [Fact]
    public async Task Api_SenzaQuattroGrapes_RispondeSenzaPrevisioni()
    {
        var file = Path.Combine(Path.GetTempPath(), $"fenologia-{Guid.NewGuid():N}.db");
        await using var api = new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<ProgettoMappe.Api.Servizi.ChiaveApiOptions>()
            .WithWebHostBuilder(b => b.UseSetting("Fenologia:Database", file).UseSetting("ChiaveApi:Valore", ""));
        var client = api.CreateClient();
        var stato = await client.GetFromJsonAsync<ProgettoMappe.Contracts.StatoPrevisioniFenologiaDto>("/api/fenologia/previsioni/stato",
            JsonSerializerOptions.Web);
        Assert.False(stato!.ModelloPronto);
        Assert.Equal(System.Net.HttpStatusCode.ServiceUnavailable,
            (await client.PostAsync("/api/fenologia/previsioni/ricalcola", null)).StatusCode);
        var azienda = await client.GetAsync("/api/aziende/1/fenologia/previsioni");
        Assert.True(azienda.IsSuccessStatusCode || azienda.StatusCode == System.Net.HttpStatusCode.NotFound);
        if (azienda.IsSuccessStatusCode)
            Assert.False((await azienda.Content.ReadFromJsonAsync<ProgettoMappe.Contracts.PrevisioniAziendaDto>(JsonSerializerOptions.Web))!.Pronto);
        File.Delete(file);
    }

    [Fact]
    public void Meteo_StoricoECorrente_UnGiornoUnaVoltaPrimaIlCorrente()
    {
        var corr = new Dictionary<(int, DateOnly), GiornoMeteo>
        {
            [(7, new DateOnly(2026, 1, 2))] = new(new DateOnly(2026, 1, 2), 3, 0),
            [(7, new DateOnly(2025, 12, 31))] = new(new DateOnly(2025, 12, 31), 5, 0),   // ancora nella tabella corrente
        };
        var sto = new Dictionary<(int, DateOnly), GiornoMeteo>
        {
            [(7, new DateOnly(2025, 12, 31))] = new(new DateOnly(2025, 12, 31), 99, 0),
            [(7, new DateOnly(2025, 9, 1))] = new(new DateOnly(2025, 9, 1), 20, 1),
            [(8, new DateOnly(2025, 10, 1))] = new(new DateOnly(2025, 10, 1), 15, 0),
        };
        var m = FourGrapesFonteFenologia.UnisciMeteo(corr, sto);
        Assert.Equal([20.0, 5.0, 3.0], m[7].Select(g => g.Tmed!.Value));   // in ordine di data, il 31/12 dalla corrente
        Assert.Single(m[8]);
    }

    // --- Giro 3: pagina /fenologia ---

    [Fact]
    public void Pagina_CelleEStoria()
    {
        using var _ = new CulturaIt();
        var prevista = new ProgettoMappe.Contracts.PrevisioneFaseDto("F65", "Fioritura", 65, "prevista", null,
            new DateOnly(2027, 5, 30), 6, "ML in stagione", 10);
        Assert.Equal("30 mag ± 6 gg", ProgettoMappe.Web.Fenologia.TestiPrevisioni.Cella(prevista));
        Assert.Equal("fp-vicina", ProgettoMappe.Web.Fenologia.TestiPrevisioni.Classe(prevista));
        Assert.Equal("fp-prevista", ProgettoMappe.Web.Fenologia.TestiPrevisioni.Classe(prevista with { GiorniMancano = 40 }));
        var raggiunta = prevista with { Stato = "raggiunta", DataRaggiunta = new DateOnly(2027, 5, 6), DataPrevista = null };
        Assert.Equal("raggiunta il 6 mag", ProgettoMappe.Web.Fenologia.TestiPrevisioni.Cella(raggiunta));
        Assert.Equal("—", ProgettoMappe.Web.Fenologia.TestiPrevisioni.Cella(null));
        Assert.NotNull(ProgettoMappe.Web.Fenologia.TestiPrevisioni.Metodo(prevista));

        ProgettoMappe.Contracts.StoriaPrevisioneDto S(int g, int giorno) =>
            new(new DateOnly(2027, 5, g), "F65", "prevista", null, new DateOnly(2027, 5, giorno), 6);
        var cambi = ProgettoMappe.Web.Fenologia.TestiPrevisioni.Cambi([S(1, 30), S(2, 30), S(3, 28), S(4, 28)], "F65");
        Assert.Equal([1, 3], cambi.Select(c => c.Giorno.Day));
    }

    /// <summary>
    /// Sul pacchetto vero (fuori dal repo): <c>MAPPE_FENOLOGIA_PACCHETTO=~/progetti/mappe/dati/modello-fenologia.json</c>.
    /// Gli alberi letti in C# devono rifare le previsioni di LightGBM salvate negli esempi.
    /// </summary>
    [Fact]
    public void PacchettoVero_EsempiTornano()
    {
        var percorso = Environment.GetEnvironmentVariable("MAPPE_FENOLOGIA_PACCHETTO") is { Length: > 0 } v ? v
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "progetti/mappe/dati/modello-fenologia.json");
        if (string.IsNullOrWhiteSpace(percorso) || !File.Exists(percorso)) return;
        var p = PacchettoFenologia.Carica(percorso);
        Assert.Equal(PacchettoFenologia.Ordine, p.Fasi.Keys.Order(Comparer<string>.Create((a, b) =>
            Array.IndexOf(PacchettoFenologia.Ordine, a) - Array.IndexOf(PacchettoFenologia.Ordine, b))));
        Assert.All(p.Fasi.Values, f => Assert.NotEmpty(f.EsempiStagione));
        Assert.InRange(p.ScartoEsempi(), 0, 1e-6);
        Assert.NotEmpty(p.Punti);

        // Una previsione vera: i nomi delle colonne dei modelli devono essere quelli che Mappe calcola (altrimenti eccezione).
        var punto = p.Punti.Keys.First();
        var oggi = new DateOnly(2026, 5, 20);
        var meteo = Enumerable.Range(0, 260).Select(i => new GiornoMeteo(new DateOnly(2025, 9, 1).AddDays(i), 12, 1)).ToList();
        var ingressi = new IngressiFenologia(1, "Merlot", 45.9, 13.3, 100, 2005, punto, 1, [R(2026, 4, 10, 9), R(2026, 5, 15, 57)], meteo, []);
        var r = MotoreFenologia.Prevedi(p, ingressi, oggi);
        Assert.Equal("raggiunta", r.Fasi.Single(f => f.Fase == "G09").Stato);
        foreach (var f in r.Fasi.Where(f => f.Stato == "prevista"))
            Assert.InRange(f.DataPrevista!.Value, oggi, oggi.AddDays(250));
        var f65 = r.Fasi.Single(f => f.Fase == "F65");
        Assert.Equal(("prevista", "ML in stagione"), (f65.Stato, f65.Metodo));    }

    /// <summary>I testi della pagina usano «it-IT» esplicitamente: qui solo per sicurezza sul thread dei test.</summary>
    private sealed class CulturaIt : IDisposable
    {
        private readonly System.Globalization.CultureInfo _prima = System.Globalization.CultureInfo.CurrentCulture;
        public CulturaIt() => System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("it-IT");
        public void Dispose() => System.Globalization.CultureInfo.CurrentCulture = _prima;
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
