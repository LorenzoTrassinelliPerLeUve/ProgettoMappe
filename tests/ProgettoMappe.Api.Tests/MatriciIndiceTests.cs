using System.Text.Json.Nodes;
using ProgettoMappe.Contracts;
using ProgettoMappe.Web.IndiceBigot.Matrici;
using Xunit;

namespace ProgettoMappe.Api.Tests;

/// <summary>Pagina a matrici del controllo dell'indice (task #513): dati, salvataggio nell'archivio e pagina.</summary>
public class MatriciIndiceTests
{
    private static IndiceBigotReportDto Indice() => new(true, new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero), 1173, "Azienda <Prova>",
        [new VignaReportDto(5, "Costa")], [new VitignoReportDto(7, "Merlot")],
        [new VignetoReportDto(10, "Merlot Botro", 5, 7, 10000, 2001), new VignetoReportDto(11, "Vecchio", 5, 7, 5000, 1990, true, 2025)],
        [new SottovignetoReportDto(77, "Botro alta vigoria", 10), new SottovignetoReportDto(78, "Botro senza rilievi", 10)],
        [
            new RigaIndiceParametroDto(2026, 10, 77, "SFE", null, null, 2.1, 2.1, null, 30),
            new RigaIndiceParametroDto(2025, 10, null, "VIGORIA", null, null, 6, 6, null, 20),
            new RigaIndiceParametroDto(2026, 10, null, "VIGORIA", null, null, 3, 3, null, 10),
            new RigaIndiceParametroDto(2026, 10, null, "SFE", null, null, 1.234, 1.2, null, 25.5),
        ]);

    private static CampoReportFineStagioneDto Campo() => new(new Dictionary<int, double?>(), [], [], [],
        [new VigoriaDto(10, 2025, 800, null, null, null, 6)],
        [new VignetoFineStagioneDto(10, "Merlot Botro", "Costa", "Merlot", 2001, 10000, NumeroPianteContate: 4000)],
        [new ProduzioneDto(10, 2026, false, 2000, null, 4, null)],
        Rilievi:
        [
            new RilievoFineStagioneDto(10, null, new DateTime(2026, 7, 6), 2026, 146, null, null, null, null, null, null, null, null, 2, null, null, null, null, null, null, null),
            new RilievoFineStagioneDto(10, 77, new DateTime(2026, 7, 8), 2026, 146, null, null, null, null, null, null, null, null, 3, null, null, null, null, null, null, null),
            new RilievoFineStagioneDto(10, null, new DateTime(2026, 7, 20), 2026, 12, 2, null, null, 50, 20, null, null, null, null, null, null, null, null, null, null, null),
        ],
        Sanita: new SanitaFineStagioneDto([], new Dictionary<int, string> { [12] = "PERONOSPORA - Plasmopara viticola" }, new Dictionary<int, int>(),
            [new FaseFenologicaDto(10, 2026, 4, 271)]));

    [Fact]
    public void Dati_NellaFormaDelPrototipo()
    {
        var d = DatiMatrici.Crea(Indice(), 2026, Campo(), null, null, null, null, [new SottovignetoDto(77, 10, "Botro alta vigoria", 0.25m, true)]);
        var vigneti = d["vigneti"]!.AsArray();
        Assert.Single(vigneti); // l'estirpato nel 2025 resta fuori nel 2026
        var v = vigneti[0]!;
        Assert.Equal("Costa", v["vigna"]!.GetValue<string>());
        Assert.Equal(3, v["anni"]!["2026"]!["VIGORIA"]!.GetValue<double>());
        Assert.Equal(1.23, v["anni"]!["2026"]!["SFE"]!.GetValue<double>());
        Assert.Equal(35.5, v["anni"]!["2026"]!["INDICE"]!.GetValue<double>());
        Assert.True(v["anni"]!["2025"]!["legno"]!.GetValue<bool>());
        Assert.False(v["anni"]!["2026"]!["legno"]!.GetValue<bool>());
        Assert.Equal("[[\"2026-07-06\",2]]", v["stress"]!.ToJsonString());
        // Sanità come il 4g: [intensità, diffusione] per causa sul grappolo; la peronospora non entra nel danno dell'indice.
        Assert.Equal("[20,50]", v["cause"]!["2026-07-20"]!["Peronospora"]!.ToJsonString());
        Assert.Equal("[[\"2026-07-20\",0]]", v["danno"]!.ToJsonString());
        Assert.Contains("Muffa grigia o botrite", d["causeIndice"]!.ToJsonString());
        Assert.Equal(0.5, v["vend"]!["kgVite"]!.GetValue<double>());
        Assert.Equal("2026-09-28", v["vend"]!["data"]!.GetValue<string>());
        // Sotto-vigneti (v9): tutti, anche senza rilievi; superficie in m²; produzione del vigneto segnata «vigneto».
        var subs = v["sub"]!.AsArray();
        Assert.Equal(2, subs.Count);
        var sub = subs.First(s => s!["id"]!.GetValue<int>() == 77)!;
        Assert.Equal(10, sub["vid"]!.GetValue<int>());
        Assert.Equal(2500, sub["sup"]!.GetValue<double>());
        Assert.Equal(30, sub["anni"]!["2026"]!["INDICE"]!.GetValue<double>());
        Assert.Equal("[[\"2026-07-08\",3]]", sub["stress"]!.ToJsonString());
        Assert.Equal("vigneto", sub["vend"]!["fonte"]!.GetValue<string>());
        Assert.Equal("2026-09-28", sub["vend"]!["data"]!.GetValue<string>());
        Assert.Equal("[[\"2026-07-06\",2]]", v["stress"]!.ToJsonString()); // il rilievo del sotto-vigneto non va sul vigneto
    }

    [Fact]
    public void MeteoFasi_ComeIlCommentoMeteo()
    {
        // Ogni giorno 2024-2026: minima 12, massima 32 (media 22), pioggia 3 mm il lunedì, niente gli altri giorni.
        var giorni = new List<GiornoMeteoReportDto>();
        for (var d = new DateOnly(2023, 11, 1); d <= new DateOnly(2026, 10, 31); d = d.AddDays(1))
            giorni.Add(new GiornoMeteoReportDto(1, d, false, d.DayOfWeek == DayOfWeek.Monday ? 3m : 0m, 12m, null, 32m));
        var meteo = new MeteoReportFineStagioneDto([new VignetoMeteoReportDto(1, "V", 5, "Costa", true)], giorni, true);
        var fasi = DatiMatrici.MeteoFasi(meteo, 2026, (8, 30), (9, 30));
        Assert.Equal(["inverno", "germ-fior", "fior-inv", "inv-vend-b", "inv-vend-r"], fasi.Select(f => f!["k"]!.GetValue<string>()));
        var fior = fasi[2]!;
        var r2026 = fior["anni"]![0]!.AsArray();
        Assert.Equal(2026, r2026[0]!.GetValue<int>());
        Assert.Equal(22, r2026[2]!.GetValue<double>());          // T med
        Assert.Equal(12 * 61, r2026[5]!.GetValue<double>());     // sommatoria termica giugno-luglio: (22 − 10) × 61 giorni
        Assert.Equal(61, r2026[9]!.GetValue<int>());             // tutti i giorni con massima > 30
        Assert.Equal(6, r2026[11]!.GetValue<int>());             // al massimo 6 giorni di fila senza pioggia (pioggia il lunedì)
        Assert.Equal(3, fior["anni"]!.AsArray().Count);         // 2026, 2025, 2024
    }

    [Fact]
    public void SottoVigneti_PesataPropriaERestoDelVigneto()
    {
        // Vigneto 10.000 m², 4.000 kg a 1 kg/vite (4.000 viti produttive); sotto-vigneto di 2.500 m² con pesata propria di 1.500 kg.
        JsonArray Sub() => [new JsonObject { ["id"] = 77, ["sup"] = 2500.0, ["vend"] = new JsonObject() }, new JsonObject { ["id"] = 78, ["sup"] = 2500.0, ["vend"] = new JsonObject() }];
        var sub = Sub();
        var (resto, avviso) = DatiMatrici.Resto(10000, 4000, 1.0, sub, new Dictionary<int, double> { [77] = 1500 })!.Value;
        Assert.Null(avviso);
        Assert.Equal(1.5, sub[0]!["vend"]!["kgVite"]!.GetValue<double>());   // 1.500 kg / (25% di 4.000 viti)
        Assert.Equal("propria", sub[0]!["vend"]!["fonte"]!.GetValue<string>());
        Assert.Equal(5000, resto!["sup"]!.GetValue<double>());                // 10.000 − 5.000 m²
        Assert.Equal(2500, resto["vend"]!["kg"]!.GetValue<double>());
        Assert.Equal(1.25, resto["vend"]!["kgVite"]!.GetValue<double>());     // 2.500 kg / 2.000 viti
        // Pesata che non torna (sotto-vigneto più grande del vigneto): niente resto, avviso.
        var (nessuno, nonTorna) = DatiMatrici.Resto(10000, 4000, 1.0, Sub(), new Dictionary<int, double> { [77] = 4500 })!.Value;
        Assert.Null(nessuno);
        Assert.Contains("non torna", nonTorna);
        Assert.Null(DatiMatrici.Resto(10000, 4000, 1.0, Sub(), new Dictionary<int, double>()));
    }

    [Fact]
    public void Archivio_SottoVignetoSulVigneto()
    {
        // Versione 9: il sotto-vigneto è «vigneto-sottovigneto»; vale solo se il sotto-vigneto è davvero di quel vigneto.
        var cella = new JsonObject { ["vid"] = 10, ["sub"] = 77, ["key"] = "10-77", ["par"] = "sfe", ["col"] = "stagione", ["valore"] = 2.4, ["tipo"] = "man" };
        Assert.Null(MatriciArchivio.DaDocumento(1173, 2026, MatriciArchivio.Correzioni, "10-77_sfe_stagione", cella, "m.rossi")); // senza il padre
        Assert.Null(MatriciArchivio.DaDocumento(1173, 2026, MatriciArchivio.Correzioni, "11-77_sfe_stagione", cella, "m.rossi", s => s == 77 ? 10 : null));
        var dato = MatriciArchivio.DaDocumento(1173, 2026, MatriciArchivio.Correzioni, "10-77_sfe_stagione", cella, "m.rossi", s => s == 77 ? 10 : null)!;
        Assert.Equal(10, dato.IdVigneto);
        Assert.Equal("matrice.s77.c.sfe.stagione", dato.Parametro);
        var salvato = new DatoArchivioDto(1, 1173, 10, 2026, dato.Parametro, "", dato.Valore, dato.Testo, dato.Tipo!, ArchivioDati.FontePaginaMappe,
            "", "m.rossi", "", "", DateTimeOffset.UtcNow, ArchivioDati.Attivo);
        Assert.Equal(2.4, MatriciArchivio.Iniziali([salvato])[MatriciArchivio.Correzioni]["10-77_sfe_stagione"]["valore"]!.GetValue<double>());
        // «Nascondi» un sotto-vigneto = riga con nascosto, sullo stesso vigneto.
        var nascondi = MatriciArchivio.DaDocumento(1173, 2026, MatriciArchivio.Righe, "10-77", new JsonObject { ["nascosto"] = true }, "m.rossi", s => s == 77 ? 10 : null)!;
        Assert.Equal("matrice.s77.riga", nascondi.Parametro);
        var riga = new DatoArchivioDto(2, 1173, 10, 2026, nascondi.Parametro, "", null, nascondi.Testo, nascondi.Tipo!, ArchivioDati.FontePaginaMappe,
            "", "m.rossi", "", "", DateTimeOffset.UtcNow, ArchivioDati.Attivo);
        Assert.True(MatriciArchivio.Iniziali([riga])[MatriciArchivio.Righe]["10-77"]["nascosto"]!.GetValue<bool>());
    }

    [Fact]
    public void Archivio_AndataERitorno()
    {
        var cella = new JsonObject { ["vid"] = 10, ["par"] = "stress", ["col"] = "30", ["valore"] = 3, ["tipo"] = "ia", ["motivo"] = "mediana della vigna", ["quando"] = "x" };
        var dato = MatriciArchivio.DaDocumento(1173, 2026, MatriciArchivio.Correzioni, "10_stress_30", cella, "m.rossi")!;
        Assert.Equal("matrice.c.stress.30", dato.Parametro);
        Assert.Equal(3, dato.Valore);
        Assert.Equal(ArchivioDati.Ricostruito, dato.Tipo);
        Assert.Equal("mediana della vigna", dato.Motivo);
        Assert.Null(ArchivioDati.Controlla(new NuovoDatoArchivioDto(dato.IdEnte, dato.IdVigneto, dato.Anno, dato.Parametro, "", dato.Valore,
            dato.Testo, dato.Tipo, ArchivioDati.FontePaginaMappe, dato.Motivo), null, null).Errore);
        var conferma = MatriciArchivio.DaDocumento(1173, 2026, MatriciArchivio.Conferme, "stress", new JsonObject { ["par"] = "stress", ["ok"] = true }, "m.rossi")!;
        Assert.Equal(0, conferma.IdVigneto);
        Assert.Equal(1, conferma.Valore);
        Assert.Null(MatriciArchivio.DaDocumento(1173, 2026, "altro", "x", null, "m.rossi"));

        DatoArchivioDto Salvato(SalvaMatriceDto s) => new(1, s.IdEnte, s.IdVigneto, s.Anno, s.Parametro, "", s.Valore, s.Testo, s.Tipo ?? "",
            ArchivioDati.FontePaginaMappe, s.Motivo ?? "", "m.rossi", "", "", DateTimeOffset.UtcNow, ArchivioDati.Attivo);
        var iniziali = MatriciArchivio.Iniziali([Salvato(dato), Salvato(conferma)]);
        Assert.Equal(3, iniziali[MatriciArchivio.Correzioni]["10_stress_30"]["valore"]!.GetValue<int>());
        Assert.Equal("mediana della vigna", iniziali[MatriciArchivio.Correzioni]["10_stress_30"]["motivo"]!.GetValue<string>());
        Assert.True(iniziali[MatriciArchivio.Conferme]["stress"]["ok"]!.GetValue<bool>());
        // Tolta = senza testo: non torna nella pagina.
        var tolta = MatriciArchivio.DaDocumento(1173, 2026, MatriciArchivio.Correzioni, "10_stress_30", null, "m.rossi")!;
        Assert.Empty(MatriciArchivio.Iniziali([Salvato(tolta)])[MatriciArchivio.Correzioni]);
    }

    [Fact]
    public void Pagina_ConDatiEAdattatore()
    {
        var html = PaginaMatrici.Crea(DatiMatrici.Crea(Indice(), 2026, Campo(), null, null, null),
            MatriciArchivio.Iniziali([]), "/indice-bigot/matrici/salva?azienda=1173&anno=2026", "/indice-bigot/controllo?azienda=1173");
        Assert.DoesNotContain("__DATI__", html);
        Assert.DoesNotContain("__TITOLO__", html);
        Assert.DoesNotContain("fonts.googleapis", html);
        Assert.Contains("Azienda &lt;Prova&gt; · controllo dati 2026", html);
        Assert.Contains("window.claude = { use:", html);
        Assert.Contains("const ANNI = Array.from", html);
        Assert.DoesNotContain("'2026'", html[html.IndexOf("const ANNI", StringComparison.Ordinal)..]);
        Assert.True(html.IndexOf("window.MAPPE_MATRICI", StringComparison.Ordinal) < html.IndexOf("<script id=\"dati\"", StringComparison.Ordinal));
        // Versione 16 del prototipo (17/12): schede Età vigneto e Biodiversità, esclusione per vigneto, niente nomi fissi di Satta.
        Assert.Contains("['eta', 'Età vigneto'], ['biodiv', 'Biodiversità']", html);
        Assert.Contains("escluso", html);
        Assert.DoesNotContain("'satta-", html);
        Assert.DoesNotContain("Il meteo di Satta", html);
        Assert.DoesNotContain("'Satta 2026", html);
    }
}
