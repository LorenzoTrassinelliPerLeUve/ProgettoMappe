using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using ProgettoMappe.Contracts;
using ProgettoMappe.Infrastructure.Reportistica;
using ProgettoMappe.Web.IndiceBigot;
using Xunit;
using Xunit.Abstractions;

namespace ProgettoMappe.Api.Tests;

/// <summary>
/// «Analisi e controllo dell'indice» (task #501): doppio calcolo e correzioni a mano. Sui dati veri:
/// MAPPE_INDICE_SNAPSHOT (predefinito /srv/mappe-indice/indice-bigot.db, se c'è) dotnet test --filter ControlloIndice
/// </summary>
public class ControlloIndiceTests(ITestOutputHelper uscita)
{
    private static RigaIndiceParametroDto Riga(int vigneto, string parametro, double valore, double? punteggio = null) =>
        new(2025, vigneto, null, parametro, null, null, null, valore, null,
            punteggio ?? ControlloIndice.Equazione(parametro)!.Punteggio(valore));

    [Fact]
    public void Equazione_ConTuttiIParametriAlMassimo_FaCirca100()
    {
        // I punti migliori delle curve (analisi del 21/10): la somma dei punteggi al massimo è ~100.
        double[] migliori = [7, 6, 2.75, 1, 1.75, 2, 0, 9, 4];
        var somma = ControlloIndice.Equazioni.Select((e, i) => e.Punteggio(migliori[i])).Sum();
        Assert.InRange(somma, 95, 125);
        Assert.Equal(223, ControlloIndice.Equazioni.Sum(e => e.Peso));
    }

    [Fact]
    public void Equazione_BloccaIlValoreEPortaLaVigoriaSu7()
    {
        var sfe = ControlloIndice.Equazione("SFE")!;
        Assert.Equal(sfe.Score(5.5), sfe.Score(9), 6);
        var vigoria = ControlloIndice.Equazione("VIGORIA")!;
        Assert.Equal(5, vigoria.Ingresso(7));
        Assert.Equal(7, vigoria.Ingresso(10));
        Assert.Equal(1, vigoria.Ingresso(1));
    }

    [Fact]
    public void Vigneti_TrovaLeDifferenzeEApplicaLeCorrezioni()
    {
        var righe = new List<RigaIndiceParametroDto>
        {
            Riga(1, "SFE", 2.5),
            Riga(1, "AMPELOPATIE", 10, punteggio: 3),
            Riga(2, "SFE", 2.5),
        };
        var adesso = DateTimeOffset.UtcNow;
        var correzioni = new List<CorrezioneIndiceDto>
        {
            // Sanità scritta come si legge nella pagina: 95 % sano = 5 % di danno.
            new(7, 2, 2025, "AMPELOPATIE", 95, "Selezione in campo", 1, "consulente", adesso),
            new(7, 1, 2024, "REGIME IDRICO", 3, "Estate secca", 1, "consulente", adesso),
        };

        var vigneti = ControlloIndice.Vigneti(righe, 2025, correzioni, new Dictionary<int, string> { [1] = "A", [2] = "B" });

        var a = vigneti.Single(v => v.IdVigneto == 1);
        Assert.True(a.Differenze);
        Assert.False(a.Corretto);
        Assert.Equal(3, a.Parametri.Single(p => p.Parametro.Id == "REGIME IDRICO").DaAnnoPrima?.Valore);

        var b = vigneti.Single(v => v.IdVigneto == 2);
        Assert.False(b.Differenze);
        Assert.True(b.Corretto);
        Assert.Equal(1, b.NumParametriDb);
        Assert.Equal(2, b.NumParametriFinali);
        var ampelopatie = ControlloIndice.Equazione("AMPELOPATIE")!;
        Assert.Equal(b.IndiceDb!.Value + ampelopatie.Punteggio(5), b.IndiceFinale!.Value, 6);
    }

    /// <summary>Il caso Satta: sanità al 100% e produzione + la quota scartata; SFE/kg segue la produzione corretta.</summary>
    [Fact]
    public void Vigneti_CasoSatta_SanitaProduzioneESfeKgCoerente()
    {
        var righe = new List<RigaIndiceParametroDto>
        {
            Riga(1, "SFE", 2.4) with { Avg = 2.4 },
            Riga(1, "PRODUZIONE", 1.5) with { Avg = 1.5 },
            Riga(1, "SFEKg", 1.6) with { Avg = 1.6 },
            Riga(1, "AMPELOPATIE", 20),
        };
        var produzione = ControlloIndice.LeggiValore("+20%", 1.5, out var errore);
        Assert.Null(errore);
        Assert.Equal(1.8, produzione);
        var adesso = DateTimeOffset.UtcNow;
        var correzioni = new List<CorrezioneIndiceDto>
        {
            new(7, 1, 2025, "AMPELOPATIE", 100, "Selezione in campo", 1, "consulente", adesso),
            new(7, 1, 2025, "PRODUZIONE", produzione, "Quota scartata (+20%)", 1, "consulente", adesso),
        };

        var v = ControlloIndice.Vigneti(righe, 2025, correzioni, new Dictionary<int, string>()).Single();

        var sfeKg = v.Parametri.Single(p => p.Parametro.Id == "SFEKg");
        Assert.Equal(ControlloIndice.VersioneAutomatica, sfeKg.Correzione!.Versione);
        Assert.Equal(2.4 / 1.8, sfeKg.Correzione.Valore!.Value, 3);
        Assert.Equal(ControlloIndice.Equazione("SFEKg")!.Punteggio(2.4 / 1.8), sfeKg.PunteggioCorretto!.Value, 3);
        Assert.Equal(ControlloIndice.Equazione("AMPELOPATIE")!.Punteggio(0),
            v.Parametri.Single(p => p.Parametro.Id == "AMPELOPATIE").PunteggioCorretto!.Value, 6);
        Assert.Null(ControlloIndice.LeggiValore("+20%", null, out errore));
        Assert.NotNull(errore);
        Assert.Equal(2.5, ControlloIndice.LeggiValore("2,5", null, out _));
    }

    private static RilievoFineStagioneDto Rilievo(int vigneto, DateTime data, int? bbch = null, int? stress = null) =>
        new(vigneto, null, data, data.Year, 1, null, null, null, null, null, null, null, null, stress, bbch, null, null, null, null, null, null);

    [Fact]
    public void Qualita_AvvisiDiVendemmiaProduzioneEStressIdrico()
    {
        var campo = new CampoReportFineStagioneDto(new Dictionary<int, double?>(), [], [], [], [], [],
            [
                new(1, 2025, false, 5000, 10000, null, null),
                new(2, 2025, true, 4000, 8000, null, null),
            ],
            Rilievi:
            [
                Rilievo(1, new DateTime(2025, 9, 10), bbch: 89),
                Rilievo(1, new DateTime(2025, 8, 20), stress: 2),
                Rilievo(2, new DateTime(2025, 7, 15), bbch: 81),
                Rilievo(2, new DateTime(2025, 6, 12), stress: 3),
            ],
            Sanita: new SanitaFineStagioneDto([], new Dictionary<int, string>(), new Dictionary<int, int>(), [new(1, 2025, 4, 250)]));

        var avvisi = QualitaIndice.Avvisi(campo, 2025, [1, 2, 3]);

        Assert.DoesNotContain(avvisi, a => a.IdVigneto == 1);
        var due = avvisi.Where(a => a.IdVigneto == 2).ToList();
        Assert.Contains(due, a => a.Tipo == TipoAvvisoQualita.Vendemmia && a.Testo.Contains("BBCH 81"));
        Assert.Contains(due, a => a.Tipo == TipoAvvisoQualita.Produzione && a.Testo.Contains("conta dei grappoli"));
        Assert.Contains(due, a => a.Tipo == TipoAvvisoQualita.StressIdrico && a.Testo.Contains("12/06"));
        Assert.Equal(3, avvisi.Count(a => a.IdVigneto == 3));

        // La vendemmia caricata in Mappe toglie gli avvisi di vendemmia e produzione.
        var conCaricata = QualitaIndice.Avvisi(campo, 2025, [2], new HashSet<int> { 2 });
        Assert.Equal([TipoAvvisoQualita.StressIdrico], conCaricata.Select(a => a.Tipo));
    }

    [Fact]
    public void Vendemmie_LeggeIlFileDaCompilare()
    {
        using var libro = new ClosedXML.Excel.XLWorkbook();
        libro.AddWorksheet("Leggimi");
        var f = libro.AddWorksheet("Vendemmie 2026");
        f.Cell(1, 12).Value = "Produzione totale vera (kg)";
        f.Cell(1, 16).Value = "ID (non toccare)";
        void Riga(int r, object? kg, object? data, object? peso, object id)
        {
            if (kg is not null) f.Cell(r, 12).Value = ClosedXML.Excel.XLCellValue.FromObject(kg);
            if (data is not null) f.Cell(r, 13).Value = ClosedXML.Excel.XLCellValue.FromObject(data);
            if (peso is not null) f.Cell(r, 14).Value = ClosedXML.Excel.XLCellValue.FromObject(peso);
            f.Cell(r, 16).Value = ClosedXML.Excel.XLCellValue.FromObject(id);
        }
        Riga(2, 12500, new DateTime(2026, 9, 15), 180, 10);
        Riga(3, "12.500,5", "16/09/2026", null, "11");
        Riga(4, null, null, null, 12);              // vuota
        Riga(5, "tanti", null, null, 13);           // scartata
        Riga(6, 100, new DateTime(2025, 9, 1), null, 14); // data fuori annata
        Riga(7, 100, null, null, 99);               // altra azienda
        using var flusso = new MemoryStream();
        libro.SaveAs(flusso);
        flusso.Position = 0;

        var l = VendemmieExcel.Leggi(flusso, 2026, new HashSet<int> { 10, 11, 12, 13, 14 }.Contains);

        Assert.Equal([10, 11], l.Righe.Select(r => r.IdVigneto));
        Assert.Equal(12500.5, l.Righe[1].ProduzioneKg);
        Assert.Equal(new DateOnly(2026, 9, 16), l.Righe[1].Data);
        Assert.Equal(180, l.Righe[0].PesoGrappoloG);
        Assert.Equal(1, l.Vuote);
        Assert.Equal(1, l.AltreAziende);
        Assert.Equal(2, l.Scartate.Count);

        var vigneto = new VignetoFineStagioneDto(10, "V", null, null, null, 10000, NumeroPianteContate: 5000);
        var caricata = new VendemmiaCaricataDto(7, 10, 2026, 12500, null, null, "", "file", 1, "io", DateTimeOffset.UtcNow);
        Assert.Equal(2.5, VendemmieExcel.KgPerVite(caricata, vigneto));
        Assert.Equal(4000, VendemmieExcel.Viti(vigneto with { NumeroPianteContate = null, SullaFila = 100, TraFila = 250 })!.Value.Viti);
    }

    /// <summary>Il file vero di Cusumano (dati del cliente: letto dove sta, mai copiato nel repository).</summary>
    [Fact]
    public void Vendemmie_FileCusumano_SiLegge()
    {
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "progetti/lavori/2026-12-15-cusumano-vendemmie-2026/dati/20261215 - Cusumano - Vendemmie 2026 da compilare.xlsx");
        if (!File.Exists(file))
            return;
        using var flusso = File.OpenRead(file);
        var l = VendemmieExcel.Leggi(flusso, 2026, _ => true);
        Assert.Empty(l.Scartate);
        Assert.True(141 == l.Righe.Count + l.Vuote, $"{l.Righe.Count} righe, {l.Vuote} vuote, {l.AltreAziende} altre");
    }

    [Fact]
    public async Task Archivio_Vendemmie_VersioniETolte()
    {
        var file = Path.Combine(Path.GetTempPath(), $"vendemmie-{Guid.NewGuid():N}.db");
        try
        {
            var archivio = new ArchivioReportistica(Options.Create(new ReportisticaOptions { Database = file }));
            var adesso = DateTimeOffset.UtcNow;
            await archivio.SalvaVendemmieAsync(new(7, 2026, "file", [new(1, 1000, new DateOnly(2026, 9, 1), 150, "x"), new(2, 500, null, null, null)], "io"),
                "io", adesso, CancellationToken.None);
            await archivio.SalvaVendemmieAsync(new(7, 2026, "a mano", [new(2, null, null, null, null)], "io"), "io", adesso, CancellationToken.None);

            var dto = await archivio.VendemmieAsync(7, 2026, CancellationToken.None);

            Assert.Equal(new DateOnly(2026, 9, 1), dto.Vendemmie.Single(v => v.IdVigneto == 1).Data);
            Assert.True(dto.Vendemmie.Single(v => v.IdVigneto == 2).Vuota);
            Assert.Equal(2, dto.Vendemmie.Single(v => v.IdVigneto == 2).Versione);
            Assert.Equal("Il vigneto 1 compare più volte.",
                VendemmieCaricate.Controlla(new(7, 2026, "f", [new(1, 1, null, null, null), new(1, 2, null, null, null)], "io")));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(file);
        }
    }

    private static RigaIndiceParametroDto Valore(int vigneto, int anno, string parametro, double valore) =>
        new(anno, vigneto, null, parametro, null, null, null, valore, null, 1);

    [Fact]
    public void Ricostruzione_StressIdrico_EstateSeccaNonIrriguo()
    {
        var righe = new List<RigaIndiceParametroDto>
        {
            Valore(1, 2023, "REGIME IDRICO", 2), Valore(1, 2024, "REGIME IDRICO", 2), Valore(1, 2025, "REGIME IDRICO", 1),
        };
        var secca = new EstateMeteo(60, 150, 10, 34);

        var p = RicostruzioneIndice.Proponi(righe, 2026, [(1, "REGIME IDRICO")], new Dictionary<int, int?>(), _ => secca, _ => false).Single();

        Assert.Equal(3, p.Valore);
        Assert.Contains("34 giorni", p.Motivo);
        Assert.Contains("-60%", p.Motivo);
        Assert.Contains("non irriguo", p.Motivo);

        // Irriguo: al più medio.
        Assert.Equal(2, RicostruzioneIndice.Proponi(righe, 2026, [(1, "REGIME IDRICO")], new Dictionary<int, int?>(), _ => secca, _ => true).Single().Valore);
        // Già rilevato severo a giugno: non si scende.
        var conRilievo = righe.Append(Valore(1, 2026, "REGIME IDRICO", 4)).ToList();
        Assert.Equal(4, RicostruzioneIndice.Proponi(conRilievo, 2026, [(1, "REGIME IDRICO")], new Dictionary<int, int?>(), _ => secca, _ => null).Single().Valore);
    }

    [Fact]
    public void Ricostruzione_BiodiversitaMaiZeroEMorfologiaDalVitigno()
    {
        var righe = new List<RigaIndiceParametroDto>
        {
            Valore(1, 2025, "BIODIVERSITA", 0),
            Valore(2, 2026, "BIODIVERSITA", 0),
            Valore(3, 2026, "MORFOLOGIA", 4), Valore(4, 2026, "MORFOLOGIA", 2),
        };
        var vitigni = new Dictionary<int, int?> { [1] = 10, [3] = 10, [4] = 20 };

        var proposte = RicostruzioneIndice.Proponi(righe, 2026, [(1, "BIODIVERSITA"), (1, "MORFOLOGIA")], vitigni, _ => null, _ => null);

        Assert.Equal(3, proposte.Single(p => p.Parametro == "BIODIVERSITA").Valore);
        Assert.Equal(4, proposte.Single(p => p.Parametro == "MORFOLOGIA").Valore);
    }

    [Fact]
    public void Ricostruzione_EstateDalMeteo()
    {
        var giorni = new List<GiornoMeteoReportDto>();
        for (var anno = 2015; anno <= 2026; anno++)
            for (var d = new DateOnly(anno, 6, 1); d.Month <= 8; d = d.AddDays(1))
                // Ogni anno 1 mm al giorno tranne il 2026: secco fino al 10/7.
                giorni.Add(new(1, d, false, anno == 2026 && d < new DateOnly(2026, 7, 11) ? 0 : 1, null, null, null));

        var e = RicostruzioneIndice.Estate(giorni, 2026)!;

        Assert.Equal(40, e.GiorniSenzaPioggia);
        Assert.Equal(92, e.PioggiaStoricaMm);
        Assert.Equal(11, e.AnniStorico);
        Assert.Null(RicostruzioneIndice.Estate(giorni.Where(g => g.Data.Month != 7).ToList(), 2026));
    }

    [Fact]
    public void SenzaEstirpati_ToglieIlVignetoDaTuttoIlControllo()
    {
        // Task #509: «Cabernet Sauvignon Pozzo» di Satta, estirpato nel 2025, dal 2025 non deve comparire né contare.
        var righe = new List<RigaIndiceParametroDto>
        {
            Riga(1, "SFE", 2.4), Riga(1, "PRODUZIONE", 1.5),
            Riga(2, "SFE", 2.0), Riga(2, "PRODUZIONE", 1.0), Riga(2, "SFE", 2.0) with { IdSubVigneto = 20 },
            Riga(2, "SFE", 2.0) with { Anno = 2026 },
            Riga(2, "SFE", 2.0) with { Anno = 2024 },
        };
        var indice = new IndiceBigotReportDto(true, DateTimeOffset.UtcNow, 7, "Satta",
            [new(10, "Vigna A"), new(11, "Vigna Pozzo")], [new(100, "Sangiovese"), new(101, "Cabernet Sauvignon")],
            [new(1, "Sangiovese A", 10, 100, 1000, 2000),
             new(2, "Cabernet Sauvignon Pozzo", 11, 101, 1000, 2000, Estirpato: true, AnnoEstirpo: 2025)],
            [new(20, "Sub Pozzo", 2)], righe);

        var senza = ControlloIndice.SenzaEstirpati(indice, 2025);

        Assert.Equal([2], ControlloIndice.Estirpati(indice, 2025));
        Assert.Equal([1], senza.Vigneti.Select(v => v.Id));
        Assert.Equal([10], senza.Vigne.Select(v => v.Id));
        Assert.Equal([100], senza.Vitigni.Select(v => v.Id));
        Assert.Empty(senza.Sottovigneti);
        // Dal 2025 in poi via; il 2024 resta per lo storico.
        Assert.Equal([(1, 2025), (1, 2025), (2, 2024)], senza.Righe.Select(r => (r.IdVigneto, r.Anno)));
        var controllo = ControlloIndice.Vigneti(senza.Righe, 2025, [], senza.Vigneti.ToDictionary(v => v.Id, v => v.Nome));
        Assert.Equal([1], controllo.Select(v => v.IdVigneto));
        Assert.Equal(1, StatoControllo.Vigneti(controllo, []).Count);

        // Nel 2024 il vigneto c'era ancora: resta in anagrafica e nel controllo.
        Assert.Empty(ControlloIndice.Estirpati(indice, 2024));
        var prima = ControlloIndice.SenzaEstirpati(indice, 2024);
        Assert.Equal([1, 2], prima.Vigneti.Select(v => v.Id));
        Assert.Single(prima.Sottovigneti);
        Assert.Equal([2], ControlloIndice.Vigneti(prima.Righe, 2024, [], prima.Vigneti.ToDictionary(v => v.Id, v => v.Nome))
            .Select(v => v.IdVigneto));

        var senzaEstirpi = indice with { Vigneti = [indice.Vigneti[0]] };
        Assert.Same(senzaEstirpi, ControlloIndice.SenzaEstirpati(senzaEstirpi, 2025)); // niente da togliere: lo stesso indice
    }

    [Fact]
    public void EstirpatoNel_DallAnnoDellEstirpo_SenzaAnnoSempre()
    {
        var conAnno = new VignetoReportDto(1, "V", null, null, null, null, Estirpato: true, AnnoEstirpo: 2026);
        Assert.False(ControlloIndice.EstirpatoNel(conAnno, 2025));
        Assert.True(ControlloIndice.EstirpatoNel(conAnno, 2026));
        Assert.True(ControlloIndice.EstirpatoNel(conAnno, 2027));
        Assert.True(ControlloIndice.EstirpatoNel(conAnno with { AnnoEstirpo = null }, 2010));
        Assert.False(ControlloIndice.EstirpatoNel(conAnno with { Estirpato = false }, 2026));
    }

    [Fact]
    public void SenzaEstirpati_DopoLeCorrezioni_ToglieAncheLeRigheCorrette()
    {
        // Il report fine stagione 2.0 applica le correzioni e poi toglie gli estirpati (VignetiApiClient.GetIndiceBigotCorrettoAsync).
        var indice = new IndiceBigotReportDto(true, DateTimeOffset.UtcNow, 7, "A", [], [],
            [new(1, "V1", null, null, null, null), new(2, "V2", null, null, null, null, Estirpato: true)], [],
            [Riga(1, "SFE", 2.4), Riga(2, "SFE", 2.0)]);
        var corretto = ControlloIndice.ConCorrezioni(indice, [new(7, 2, 2025, "AMPELOPATIE", 100, "", 1, "", DateTimeOffset.UtcNow)]);
        Assert.Contains(corretto.Righe, r => r.IdVigneto == 2 && r.IdParametro == "AMPELOPATIE");

        Assert.All(ControlloIndice.SenzaEstirpati(corretto, 2025).Righe, r => Assert.Equal(1, r.IdVigneto));
    }

    [Fact]
    public void ConCorrezioni_IlReportVedeLIndiceCorretto()
    {
        var righe = new List<RigaIndiceParametroDto>
        {
            Riga(1, "SFE", 2.4) with { Avg = 2.4 },
            Riga(1, "PRODUZIONE", 1.5) with { Avg = 1.5 },
            Riga(1, "SFEKg", 1.6) with { Avg = 1.6 },
            Riga(1, "AMPELOPATIE", 20) with { Max = 20 },
            Riga(1, "SFE", 2) with { IdSubVigneto = 9 },
            Riga(2, "SFE", 2) with { Anno = 2024 },
        };
        var indice = new IndiceBigotReportDto(true, DateTimeOffset.UtcNow, 7, "A", [], [], [], [], righe);
        var adesso = DateTimeOffset.UtcNow;

        var corretto = ControlloIndice.ConCorrezioni(indice,
        [
            new(7, 1, 2025, "AMPELOPATIE", 100, "", 1, "", adesso),
            new(7, 1, 2025, "PRODUZIONE", 1.8, "", 1, "", adesso),
            new(7, 1, 2025, "BIODIVERSITA", 3, "", 1, "", adesso),
        ]);

        var dellAnno = corretto.Righe.Where(r => r.Anno == 2025 && r.IdSubVigneto is null).ToList();
        Assert.Equal(5, dellAnno.Count);
        Assert.Equal(0, dellAnno.Single(r => r.IdParametro == "AMPELOPATIE").Max);
        Assert.Equal(2.4 / 1.8, dellAnno.Single(r => r.IdParametro == "SFEKg").Avg!.Value, 3);
        Assert.Contains(corretto.Righe, r => r.IdSubVigneto == 9);
        Assert.Contains(corretto.Righe, r => r.Anno == 2024);
        var finale = ControlloIndice.Vigneti(righe, 2025, [], new Dictionary<int, string>()).Single(v => v.IdVigneto == 1);
        Assert.True(CalcoloIndiceBigot.Indici(dellAnno).Single().Punteggio > finale.IndiceDb);
    }

    [Fact]
    public void Vigneti_CorrezioneTolta_ValeIlDatoDelDatabase()
    {
        var righe = new List<RigaIndiceParametroDto> { Riga(1, "SFE", 2.5) };
        var tolta = new CorrezioneIndiceDto(7, 1, 2025, "SFE", null, "", 2, "consulente", DateTimeOffset.UtcNow);

        var v = ControlloIndice.Vigneti(righe, 2025, [tolta], new Dictionary<int, string>()).Single();

        Assert.Equal(v.IndiceDb, v.IndiceFinale);
    }

    [Theory]
    [InlineData("SFE", 2.5, "Motivo", null)]
    [InlineData("SFE", 2.5, "", "Scrivi perché")]
    [InlineData("ETA VIGNETO", 5.0, "x", "Il valore deve stare fra 1 e 4")]
    [InlineData("INDICE", 50.0, "x", "Parametro non valido")]
    [InlineData("SFE", null, "", null)]
    public void Controlla_RegoleDellaCorrezione(string parametro, double? valore, string motivo, string? errore)
    {
        var esito = CorrezioniIndice.Controlla(new SalvaCorrezioneIndiceDto(7, 1, 2025, parametro, valore, motivo, "io"));
        if (errore is null)
            Assert.Null(esito);
        else
            Assert.StartsWith(errore, esito);
    }

    [Fact]
    public async Task Archivio_VersioniEAnnoPrima()
    {
        var file = Path.Combine(Path.GetTempPath(), $"correzioni-{Guid.NewGuid():N}.db");
        try
        {
            var archivio = new ArchivioReportistica(Options.Create(new ReportisticaOptions { Database = file }));
            Assert.Empty((await archivio.CorrezioniAsync(7, 2025, CancellationToken.None)).Correzioni);
            var adesso = DateTimeOffset.UtcNow;
            await archivio.SalvaCorrezioneAsync(new(7, 1, 2024, "SFE", 2, "vecchia", "io"), "io", adesso, CancellationToken.None);
            await archivio.SalvaCorrezioneAsync(new(7, 1, 2025, "SFE", 2.5, "prima", "io"), "io", adesso, CancellationToken.None);
            await archivio.SalvaCorrezioneAsync(new(7, 1, 2025, "SFE", 3, "seconda", "io"), "io", adesso, CancellationToken.None);
            await archivio.SalvaCorrezioneAsync(new(8, 1, 2025, "SFE", 4, "altra azienda", "io"), "io", adesso, CancellationToken.None);

            var dto = await archivio.CorrezioniAsync(7, 2025, CancellationToken.None);
            Assert.Equal(2, dto.Correzioni.Count);
            Assert.Equal(3, dto.Correzioni.Single(c => c.Anno == 2025).Valore);
            Assert.Equal(2, dto.Correzioni.Single(c => c.Anno == 2025).Versione);
            Assert.Equal(2, (await archivio.StoricoCorrezioneAsync(7, 1, 2025, "SFE", CancellationToken.None)).Count);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(file);
        }
    }

    /// <summary>
    /// Il doppio calcolo su tutto lo snapshot vero: l'equazione di Mappe deve ridare il Punteggio di <c>VistaIndicePerParametro</c>.
    /// Solo con MAPPE_INDICE_SNAPSHOT; racconta per parametro quante righe non tornano.
    /// </summary>
    [Fact]
    public void DoppioCalcolo_SuiDatiVeri()
    {
        // Come il settimanale: la variabile, altrimenti la copia per l'anteprima se c'è.
        var percorso = Environment.GetEnvironmentVariable("MAPPE_INDICE_SNAPSHOT") is { Length: > 0 } p0 ? p0 : "/srv/mappe-indice/indice-bigot.db";
        if (!File.Exists(percorso))
            return;
        using var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = percorso, Mode = SqliteOpenMode.ReadOnly }.ToString());
        c.Open();
        using var q = c.CreateCommand();
        q.CommandText = """
            SELECT anno, id_vigneto, id_parametro, CASE WHEN upper(id_parametro) IN ('SFE', 'PRODUZIONE', 'SFEKG') THEN COALESCE(avg, valore) ELSE valore END,
                   score, punteggio
            FROM riga WHERE id_sottovigneto IS NULL
            """;
        using var l = q.ExecuteReader();
        var conti = new Dictionary<string, (int Righe, int Diverse, int SenzaValore, string? Esempio)>();
        while (l.Read())
        {
            var p = l.GetString(2).ToUpperInvariant();
            var (righe, diverse, senza, esempio) = conti.GetValueOrDefault(p);
            righe++;
            if (l.IsDBNull(3) || l.IsDBNull(5))
                senza++;
            else if (ControlloIndice.Equazione(p) is { } eq)
            {
                var ricalcolo = eq.Punteggio(l.GetDouble(3));
                if (Math.Abs(ricalcolo - l.GetDouble(5)) > ControlloIndice.Tolleranza)
                {
                    diverse++;
                    esempio ??= $"{l.GetInt32(0)}/{l.GetInt32(1)} valore {l.GetDouble(3)} score {(l.IsDBNull(4) ? "-" : l.GetDouble(4))} punteggio {l.GetDouble(5):0.####} ricalcolo {ricalcolo:0.####} (score {eq.Score(l.GetDouble(3)):0.####})";
                }
            }
            conti[p] = (righe, diverse, senza, esempio);
        }
        foreach (var (p, (righe, diverse, senza, esempio)) in conti.OrderBy(k => k.Key))
            uscita.WriteLine($"{p}: {righe} righe, {diverse} diverse, {senza} senza valore. {esempio}");
        Assert.All(conti.Values, v => Assert.True(v.Diverse == 0, $"{v.Diverse} su {v.Righe}: {v.Esempio}"));
    }
}
