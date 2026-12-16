using System.Text.RegularExpressions;
using ProgettoMappe.Contracts;
using ProgettoMappe.Web.ReportFineStagione;
using ProgettoMappe.Web.ReportFineStagione2;
using Xunit;

namespace ProgettoMappe.Api.Tests;

/// <summary>Report fine stagione 2.0 (task #444): il modello del kit di Marco riempito da Mappe.</summary>
public class ReportFineStagione2Tests
{
    private static readonly DateTimeOffset Adesso = new(2026, 12, 3, 20, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Catalogo_CopreTutteLeSlideDelModello()
    {
        var nelModello = ModelloKit.Kit.Slide.Select(s => s.Numero).ToHashSet();
        Assert.Equal(Enumerable.Range(1, 83), nelModello.Order());
        Assert.Equal(Enumerable.Range(1, 83), CatalogoSlide2.Voci.Select(v => v.Numero));
        Assert.Equal(5, ModelloKit.Kit.Di(57).Count);
    }

    [Fact]
    public void Pdf_ChromiumTrovatoConAsterisco_VinceLaVersionePiuNuova()
    {
        var casa = Directory.CreateTempSubdirectory("rfs2-chromium-").FullName;
        try
        {
            foreach (var versione in new[] { "chromium-1200", "chromium-1243" })
            {
                Directory.CreateDirectory(Path.Combine(casa, ".cache/ms-playwright", versione, "chrome-linux64"));
                File.WriteAllText(Path.Combine(casa, ".cache/ms-playwright", versione, "chrome-linux64/chrome"), "");
            }
            Directory.CreateDirectory(Path.Combine(casa, ".cache/ms-playwright/chromium-1300"));

            Assert.Equal(Path.Combine(casa, ".cache/ms-playwright/chromium-1243/chrome-linux64/chrome"),
                ProgettoMappe.Web.Report.ConvertitorePdf.TrovaProgramma("~/.cache/ms-playwright/chromium-*/chrome-linux64/chrome", casa));
            Assert.Null(ProgettoMappe.Web.Report.ConvertitorePdf.TrovaProgramma("~/.cache/altro-*/chrome", casa));
            Assert.Equal("chromium", ProgettoMappe.Web.Report.ConvertitorePdf.TrovaProgramma("chromium", casa));
        }
        finally
        {
            Directory.Delete(casa, recursive: true);
        }
    }

    [Fact]
    public async Task Pdf_PaginaStampataDaChromium_ConStampaEFileDelKit()
    {
        var cartella = Directory.CreateTempSubdirectory("rfs2-pdf-").FullName;
        try
        {
            // «Chromium» finto: scrive nel PDF l'indirizzo aperto e se accanto alla pagina ci sono i caratteri del kit.
            var finto = Path.Combine(cartella, "chrome");
            File.WriteAllText(finto, "#!/bin/sh\nfor a; do case $a in --print-to-pdf=*) out=${a#--print-to-pdf=};; esac; u=$a; done\n" +
                                     "d=${u#file://}; d=${d%/report.html*}; f=no; [ -f \"$d/font/Montserrat-Bold.ttf\" ] && f=si\n" +
                                     "printf '%s %s %s' \"$1\" \"${u##*/}\" \"$f\" > \"$out\"\n");
            File.SetUnixFileMode(finto, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var registro = Microsoft.Extensions.Logging.Abstractions.NullLogger<ProgettoMappe.Web.Report.ConvertitorePdf>.Instance;
            var convertitore = new ProgettoMappe.Web.Report.ConvertitorePdf("", cartella, TimeSpan.FromSeconds(30), registro,
                chromium: finto + " --no-sandbox");

            var pdf = await convertitore.DaHtmlAsync(new ProgettoMappe.Web.Report.PaginaHtml("<p>prova</p>", ModelloKit.FileAccanto()));

            Assert.Equal("--no-sandbox report.html?stampa si", System.Text.Encoding.UTF8.GetString(pdf!));
            Assert.Contains(ModelloKit.FileAccanto(), f => f.Percorso == "img/logo-perleuve-marchio.png");
            // Senza Chromium (o non trovato) il PDF è spento; il PDF del PowerPoint no.
            var senza = new ProgettoMappe.Web.Report.ConvertitorePdf("soffice", cartella, TimeSpan.FromSeconds(5), registro,
                chromium: "/non/esiste/chrome");
            Assert.False(senza.AccesoHtml);
            Assert.True(senza.Acceso);
            Assert.Equal(ProgettoMappe.Web.Report.StatoPdf.Spento, senza.RichiediHtml("x", () => throw new InvalidOperationException()).Stato);
        }
        finally
        {
            Directory.Delete(cartella, recursive: true);
        }
    }

    /// <summary>
    /// Il PDF vero del report 2.0 (richiesta del proprietario, 15/12): la pagina stampata dal Chromium di Playwright della macchina
    /// (lo stesso dell'anteprima, <c>Report:Chromium</c> di appsettings.json, o <c>MAPPE_CHROMIUM</c>). Senza Chromium non fa niente.
    /// Con il Chromium completo (non la headless shell) la stampa resta appesa: il 15/12 nel recinto, dopo 2 minuti, nessun PDF.
    /// </summary>
    [Fact]
    public async Task Pdf_Vero_ConIlChromiumDellAnteprima()
    {
        var comando = Environment.GetEnvironmentVariable("MAPPE_CHROMIUM") is { Length: > 0 } c ? c
            : "~/.cache/ms-playwright/chromium_headless_shell-*/chrome-headless-shell-linux64/chrome-headless-shell --no-sandbox";
        if (ProgettoMappe.Web.Report.ConvertitorePdf.TrovaProgramma(comando.Split(' ')[0]) is null)
            return;
        var cartella = Directory.CreateTempSubdirectory("rfs2-pdf-vero-").FullName;
        try
        {
            var registro = new RegistroPdf();
            var convertitore = new ProgettoMappe.Web.Report.ConvertitorePdf("", cartella, TimeSpan.FromSeconds(40), registro, chromium: comando);
            // Con il meteo d'esempio anche le slide del clima (la 11 a bolle aveva l'asse sulla fonte, 16/12).
            var slide = new[] { 1, 5, 8, 9, 10, 11, 12, 81 };
            var html = ReportFineStagione2.Crea(new DatiFineStagione("Prova", 2026, Meteo(2010, 2026), null, null), slide, "", Adesso, null);
            html = CorrezioniTesti.Inserisci(html, CorrezioniTesti.Script(null, new Dictionary<string, string>()));

            var pdf = await convertitore.DaHtmlAsync(new ProgettoMappe.Web.Report.PaginaHtml(html, ModelloKit.FileAccanto()));

            Assert.True(pdf is not null, string.Join("\n", registro.Messaggi));
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf!, 0, 4));
            // Una slide per pagina (@page 1600 x 900 del kit).
            var pagine = Regex.Matches(System.Text.Encoding.Latin1.GetString(pdf!), @"/Type\s*/Page[^s]").Count;
            Assert.Equal(html.Split("<section class=\"slide").Length - 1, pagine);
            // L'ultimo PDF resta nella cartella temporanea, per guardarlo.
            await File.WriteAllBytesAsync(Path.Combine(Path.GetTempPath(), "report-fine-stagione-2-prova.pdf"), pdf!);
        }
        finally
        {
            Directory.Delete(cartella, recursive: true);
        }
    }

    internal sealed class RegistroPdf : Microsoft.Extensions.Logging.ILogger<ProgettoMappe.Web.Report.ConvertitorePdf>
    {
        public List<string> Messaggi { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter) => Messaggi.Add(formatter(state, exception));
    }

    [Fact]
    public void Ordine_EscaDopoLeFallanze()
    {
        int[] scelte = [52, 38, 49, 37, 36, 50];
        Assert.Equal([36, 37, 49, 50, 52, 38], scelte.OrderBy(CatalogoSlide2.Ordine));
    }

    [Fact]
    public void SenzaDati_SoloSlideDelConsulente_EDatiVuoti()
    {
        var html = ReportFineStagione2.Crea(new DatiFineStagione("Azienda <prova>", 2026, null, null, null), null, "", Adesso);
        var numeri = Regex.Matches(html, "data-scheda=\"(\\d+)").Select(m => int.Parse(m.Groups[1].Value)).ToList();
        Assert.Contains(1, numeri);
        Assert.Contains(9, numeri);
        Assert.Contains(81, numeri);
        Assert.DoesNotContain(10, numeri);
        Assert.DoesNotContain(5, numeri);
        Assert.Contains(66, numeri); // base del consulente: resta col contenuto d'esempio
        Assert.Contains("var DATI = {};", html);
        Assert.Contains("\"azienda\":\"Azienda \\u003Cprova\\u003E\"", html);
        Assert.DoesNotContain("[Azienda]", html);
    }

    [Fact]
    public void ConMeteoEAnagrafica_SlideAutomaticheRiempite_SenzaDatiDiEsempio()
    {
        var dati = new DatiFineStagione("Cantina Prova", 2026, Meteo(2015, 2026), Campo(), null);
        var html = ReportFineStagione2.Crea(dati, null, "", Adesso);
        foreach (var n in new[] { 5, 8, 10, 11, 12, 13, 16 })
            Assert.Matches($"<section class=\"slide\" data-scheda=\"{n}\">", html);

        // DATI ha solo i grafici di Mappe, nessun numero dei report d'esempio.
        var dati_ = html[html.IndexOf("var DATI = ", StringComparison.Ordinal)..];
        dati_ = dati_[..dati_.IndexOf("</script>", StringComparison.Ordinal)];
        Assert.DoesNotContain("Soldera", dati_);
        Assert.DoesNotContain("Zam", dati_);
        Assert.Contains("\"gradiGiorno\":{\"tipo\":\"barre\"", dati_);
        Assert.Contains("\"rilieviTipo\":", dati_);

        // Le slide automatiche rispettano le regole di scrittura del kit: niente trattini lunghi o medi.
        foreach (var slide in ReportFineStagione2.Automatiche(dati).Values)
        {
            Assert.DoesNotContain("—", slide.Html);
            Assert.DoesNotContain("–", slide.Html);
            Assert.DoesNotContain("data-esempio", slide.Html);
        }
    }

    [Fact]
    public void Clima_GradiGiornoEGiornateCalde()
    {
        // Ogni giorno: minima 21, media 25, massima 36 -> 15 gradi giorno, tutte giornate e notti calde.
        var giorni = ClimaReport2.Giorni(Meteo(2020, 2026), out var vigneti);
        Assert.Equal(1, vigneti);
        var annate = ClimaReport2.Annate(giorni);
        Assert.Equal(Enumerable.Range(2020, 7), annate.Select(a => a.Anno));
        var a = annate[^1];
        Assert.Equal(15 * 152, a.GradiGiorno, 6);
        // Luglio e agosto dentro il periodo, che finisce il 30 agosto: 31 + 30 giorni.
        Assert.Equal(61, a.Giorni35LugAgo);
        Assert.Equal(61, a.Notti20LugAgo);
        Assert.Equal(152 * 1.0, a.Pioggia, 6);
    }

    [Fact]
    public void Clima_Slide12AlMassimo15AnnateEMedieChiare()
    {
        // Task #513: con lo storico lungo gli anni dell'asse erano illeggibili; le etichette dicono di quali temperature è la media.
        var clima = SlideAutomatiche2.LeggiClima(Meteo(2000, 2026), 2026)!;
        var s12 = SlideAutomatiche2.GradiGiorno(clima);
        var gradi = Json(s12.Dati["gradiGiorno"]);
        Assert.Contains("\"categorie\":[\"2012\",", gradi);
        Assert.Contains("media delle annate 2000-2025", gradi);
        Assert.Contains("Media delle temperature massime giornaliere", s12.Html);
        Assert.Contains("Media delle T medie giornaliere", Json(SlideAutomatiche2.AnnateABolle(clima).Dati["bolleAnnate"]));
        Assert.Contains("media delle temperature massime di agosto", SlideAutomatiche2.AnnataInNumeri(clima).Html);
    }

    [Fact]
    public void Clima_AnnataIncompletaFuoriDaiConfronti()
    {
        var meteo = Meteo(2018, 2026);
        var bucata = meteo with { Giorni = meteo.Giorni.Where(g => !(g.Data.Year == 2019 && g.Data.Month == 6)).ToList() };
        var annate = ClimaReport2.Annate(ClimaReport2.Giorni(bucata, out _));
        Assert.DoesNotContain(annate, x => x.Anno == 2019);
        // Meno di cinque annate precedenti: niente slide del clima.
        Assert.Null(SlideAutomatiche2.LeggiClima(Meteo(2023, 2026), 2026));
    }

    [Fact]
    public void Scelte_SoloQuelleChieste()
    {
        var dati = new DatiFineStagione("Cantina Prova", 2026, Meteo(2015, 2026), Campo(), null);
        // 57 è automatica: senza trattamenti non c'è anche se scelta; 66 è del consulente (dal modello).
        var html = ReportFineStagione2.Crea(dati, [12, 1, 57, 66], "", Adesso);
        var numeri = Regex.Matches(html, "data-scheda=\"(\\d+)").Select(m => int.Parse(m.Groups[1].Value)).ToList();
        Assert.Equal([1, 12, 66], numeri);
    }

    [Fact]
    public void Esca_PercentualiPerAnnoEPerVigneto()
    {
        // Vigneto 1: 10 sintomatiche su 200 nel 2026, 20 su 200 nel 2025; vigneto 2: 2 su 100 nel 2026. Valore 0 = sano.
        var campo = Campo() with
        {
            Rilievi =
            [
                Rilievo(1, new DateTime(2026, 7, 14), SlideAutomatiche2.TipoEsca) with { NrOrgani = 200 },
                Rilievo(2, new DateTime(2026, 7, 14), SlideAutomatiche2.TipoEsca) with { NrOrgani = 100 },
                Rilievo(1, new DateTime(2025, 7, 14), SlideAutomatiche2.TipoEsca) with { NrOrgani = 200 },
            ],
            Collezione =
            [
                new CollezioneEscaDto(1, 2026, 100, 4), new CollezioneEscaDto(1, 2026, 50, 6), new CollezioneEscaDto(1, 2026, 0, 190),
                new CollezioneEscaDto(2, 2026, 50, 2), new CollezioneEscaDto(1, 2025, 50, 20),
            ],
        };
        var storico = SlideAutomatiche2.EscaStorico(campo, 2026)!;
        Assert.Contains("\"valori\":[10,4]", Json(storico.Dati["escaStorico"]));
        Assert.Contains("12 su 300 piante", storico.Html);
        var vigneti = SlideAutomatiche2.EscaVigneti(campo, 2026)!;
        Assert.Contains("\"etichette\":[\"Vigneto 1\",\"Vigneto 2\"],\"valori\":[5,2]", Json(vigneti.Dati["escaVigneti"]));
        Assert.Null(SlideAutomatiche2.EscaStorico(campo, 2027));
    }

    [Fact]
    public void IndiceBigot_SoloVignetiCompletiEMediaSemplice()
    {
        var parametri = ProgettoMappe.Web.IndiceBigot.CalcoloIndiceBigot.Parametri;
        IEnumerable<RigaIndiceParametroDto> Righe(int vigneto, double punti, int quanti) => parametri.Take(quanti)
            .Select(p => new RigaIndiceParametroDto(2026, vigneto, null, p.Id, null, null, null, null, null, punti / quanti));
        var indice = new IndiceBigotReportDto(true, Adesso, 1, "Cantina Prova", [], [],
            [new VignetoReportDto(1, "Alto", null, null, 30_000, 2000), new VignetoReportDto(2, "Basso", null, null, 10_000, 2000),
             new VignetoReportDto(3, "Incompleto", null, null, 10_000, 2000)],
            [], [.. Righe(1, 90, 9), .. Righe(2, 70, 9), .. Righe(3, 99, 8)]);
        var slide = SlideAutomatiche2.IndiceBigot(indice, 2026)!;
        var json = Json(slide.Dati["indiceBigot"]);
        Assert.Contains("\"etichette\":[\"Alto\",\"Basso\",\"Media aziendale (2 vigneti)\"]", json);
        Assert.Contains("\"valori\":[90,70,80]", json); // media semplice (task #513, come il prototipo di Giovanni), non pesata sugli ettari (85)
        Assert.Contains("media semplice dei 2 vigneti con tutti i 9 parametri, su 3 con almeno un parametro", slide.Html);
        Assert.Null(SlideAutomatiche2.IndiceBigot(indice, 2025));
    }

    [Fact]
    public void Fenologia_AnnataAnnoPrimaEMedia()
    {
        var fasi = new List<FaseFenologicaDto>();
        for (var anno = 2016; anno <= 2026; anno++)
            for (var fase = 1; fase <= 3; fase++)
                fasi.Add(new FaseFenologicaDto(1, anno, fase, 100 + 50 * fase + (anno == 2026 ? -10 : 0)));
        var campo = Campo() with { Sanita = new SanitaFineStagioneDto([], new Dictionary<int, string>(), new Dictionary<int, int>(), fasi) };
        var slide = SlideAutomatiche2.Fenologia(campo, 2026)!;
        var json = Json(slide.Dati["fenologia"]);
        Assert.Contains("\"fasi\":[\"Germogliamento\",\"Fioritura\",\"Invaiatura\"]", json);
        Assert.Contains("media dei 10 anni prima", json);
        Assert.Null(SlideAutomatiche2.Fenologia(Campo(), 2026));
    }

    [Theory]
    [InlineData("1/04-30/08", 4, 1, 8, 30)]
    [InlineData("01/03 - 30/09", 3, 1, 9, 30)]
    [InlineData("31/02-30/08", 0, 0, 0, 0)]
    [InlineData("1/08-10/08", 0, 0, 0, 0)]
    [InlineData("aprile", 0, 0, 0, 0)]
    public void Periodo_SiLeggeOppureNo(string testo, int meseDa, int giornoDa, int meseA, int giornoA)
    {
        var p = PeriodoClima.Leggi(testo);
        if (meseDa == 0)
            Assert.Null(p);
        else
            Assert.Equal(new PeriodoClima(meseDa, giornoDa, meseA, giornoA), p);
    }

    [Fact]
    public void Clima_SenzaIlVignetoStorico_GliAltriVigneti()
    {
        // Come Soldera: il vigneto storico (1) si ferma al 2025, il 2026 c'è solo sul vigneto 2.
        var storico = Meteo(2018, 2025);
        var altri = Meteo(2026, 2026).Giorni.Select(g => g with { IdVigneto = 2, TemperaturaMed = 27m }).ToList();
        var meteo = storico with
        {
            Vigneti = [.. storico.Vigneti, new VignetoMeteoReportDto(2, "Vigneto 2", 1, "Vigna", false)],
            Giorni = [.. storico.Giorni, .. altri],
        };
        var clima = SlideAutomatiche2.LeggiClima(meteo, 2026)!;
        Assert.Equal(17 * 152, clima.Corrente.GradiGiorno, 6);
        Assert.Equal(152, clima.Corrente.GiorniRipiego);
        Assert.Contains("per il 2026 in parte media degli altri vigneti", clima.Fonte);
        // Il periodo e la prima annata del consulente.
        var scelte = ImpostazioniReport2.Predefinite with { Periodo = new PeriodoClima(3, 1, 9, 30), PrimaAnnata = 2020, NomeStazione = "Case <Basse>" };
        var conScelte = SlideAutomatiche2.LeggiClima(meteo, 2026, scelte)!;
        Assert.Equal(2020, conScelte.Tutte[0].Anno);
        Assert.Contains("dal 1 marzo al 30 settembre", conScelte.Fonte);
        Assert.Contains("Stazione Case &lt;Basse&gt;", conScelte.Fonte);
    }

    [Fact]
    public void EventiEstremi_DaiDati()
    {
        // Task #513, pezzo E: gelata dopo il germogliamento, pioggia intensa, ondata di calore, siccità, grandine dai rilievi.
        var meteo = Meteo(2015, 2026);
        var giorni = meteo.Giorni.Select(g => g.Data.Year != 2026 ? g
            : g.Data == new DateOnly(2026, 4, 20) ? g with { TemperaturaMin = -2m }
            : g.Data == new DateOnly(2026, 6, 10) ? g with { Precipitazione = 55m }
            : g).ToList();
        var clima = SlideAutomatiche2.LeggiClima(meteo with { Giorni = giorni }, 2026)!;
        var campo = Campo() with
        {
            Rilievi = [Rilievo(1, new DateTime(2026, 6, 14), 77) with { PercDiffusione = 30, PercIntensita = 50 }],
            Sanita = new SanitaFineStagioneDto([], new Dictionary<int, string> { [77] = "DANNI DA GRANDINE" }, new Dictionary<int, int>(), []),
        };
        var eventi = SlideAutomatiche2.EventiEstremi(clima, campo, 2026);
        Assert.Contains(eventi, e => e.Tipo == "Gelata" && e.Quando == "20/04");
        Assert.Contains(eventi, e => e.Tipo == "Pioggia intensa" && e.Testo.StartsWith("55"));
        Assert.Contains(eventi, e => e.Tipo == "Ondata di calore"); // nei dati di prova la massima è 36 °C ogni giorno
        Assert.Contains(eventi, e => e.Tipo == "Grandine" && e.Testo.Contains("15,0%"));
        Assert.DoesNotContain(eventi, e => e.Tipo == "Siccità"); // piove 1 mm ogni giorno
        var slide = SlideAutomatiche2.EventiEstremiSlide(clima, campo, 2026)!;
        Assert.Equal(17, slide.Numero);
        Assert.Contains("Gli eventi estremi del 2026", slide.Html);
        Assert.Contains("foto segnaposto", slide.Html);
        Assert.Null(SlideAutomatiche2.EventiEstremiSlide(null, Campo(), 2026));
    }

    [Fact]
    public void Clima_DuePeriodi_AnnataInNumeriDueVolte()
    {
        // Task #513 (Giovanni 16/12): due periodi di confronto, es. bianchi al 30/08 e rossi al 30/09.
        var dati = new DatiFineStagione("Cantina Prova", 2026, Meteo(2015, 2026), null, null);
        var due = ImpostazioniReport2.Predefinite with { Periodo2 = new PeriodoClima(4, 1, 9, 30) };
        var html = ReportFineStagione2.Crea(dati, [10], "", Adesso, null, due);
        Assert.Contains("in numeri, dal 1 aprile al 30 agosto", html);
        Assert.Contains("in numeri, dal 1 aprile al 30 settembre", html);
        Assert.True(html.IndexOf("al 30 agosto</h1>", StringComparison.Ordinal) < html.IndexOf("al 30 settembre</h1>", StringComparison.Ordinal));
        // Un periodo solo: titolo di prima, una slide.
        var uno = ReportFineStagione2.Crea(dati, [10], "", Adesso, null, ImpostazioniReport2.Predefinite);
        Assert.Contains("<h1>L'annata 2026 in numeri</h1>", uno);
        Assert.DoesNotContain("30 settembre", uno);
        // Il secondo periodo si legge dai commenti dell'azienda.
        var azienda = new EdizioneReportDto("rfs2", 1, "tutti", "bozza", null, null, [],
            [new CommentoReportDto(ImpostazioniReport2.IdPeriodo2, "it", "1/04-30/09", 1, "m", Adesso)], [], false);
        Assert.Equal(new PeriodoClima(4, 1, 9, 30), ImpostazioniReport2.Da(azienda, null).Periodo2);
        Assert.Null(ImpostazioniReport2.Da(null, null).Periodo2);
    }

    [Fact]
    public void Impostazioni_DalleScelteEDaiCommenti()
    {
        var ora = Adesso;
        var azienda = new EdizioneReportDto("rfs2", 1, "tutti", "bozza", null, null, [],
            [new CommentoReportDto(ImpostazioniReport2.IdPeriodo, "it", "1/03-30/09", 1, "m", ora),
             new CommentoReportDto(ImpostazioniReport2.IdPrimaAnnata, "it", "2007", 1, "m", ora),
             new CommentoReportDto(ImpostazioniReport2.IdVignetoMeteo, "it", "", 1, "m", ora)], [], false);
        var annata = new EdizioneReportDto("rfs2", 1, "2026", "bozza", null, null,
            [new SceltaReportDto(ImpostazioniReport2.IdSlide(66), false, true, 1, "m", ora),
             new SceltaReportDto(ImpostazioniReport2.IdSlide(17), true, true, 1, "m", ora),
             new SceltaReportDto(ImpostazioniReport2.IdSlide(17), false, false, 2, "m", ora)], [], [], false);
        var imp = ImpostazioniReport2.Da(azienda, annata);
        Assert.Equal(new PeriodoClima(3, 1, 9, 30), imp.Periodo);
        Assert.Equal(2007, imp.PrimaAnnata);
        Assert.Null(imp.VignetoMeteo);
        // 66 nascosta per tutte le annate; 17 mostrata per tutte ma nascosta in quest'annata: vince l'annata.
        var elenco = imp.Elenco([1, 66, 81]);
        Assert.Equal([1, 81], elenco);
        Assert.Equal(ImpostazioniReport2.Predefinite.Periodo, ImpostazioniReport2.Da(null, null).Periodo);
    }

    [Fact]
    public void Rilievi_TuttiITipiDaiConteggi()
    {
        var campo = Campo() with
        {
            Sanita = new SanitaFineStagioneDto(
                [new ConteggioRilieviDto(2026, 147, 30, 0, 1), new ConteggioRilieviDto(2026, 999, 5, 0, 2), new ConteggioRilieviDto(2025, 147, 7, 0, 1)],
                new Dictionary<int, string> { [147] = "PERONOSPORA - Plasmopara viticola", [999] = "PERONOSPORA - Plasmopara viticola, grappolo" },
                new Dictionary<int, int>(), []),
        };
        var slide = SlideAutomatiche2.Rilievi(campo, 2026)!;
        Assert.Contains("<div class=\"n\">35</div>", slide.Html);
        var json = Json(slide.Dati["rilieviTipo"]);
        // Due tipi con lo stesso nome corto restano distinti nel grafico.
        Assert.True(json.Contains("\"Peronospora - plasmopara viticola\""), json);
        Assert.Contains("\"Peronospora - plasmopara viticola, grappolo\"", json);
    }

    [Fact]
    public void Esca_AnnoSenzaCollezioneFuori()
    {
        var campo = Campo() with
        {
            Rilievi =
            [
                Rilievo(1, new DateTime(2026, 7, 14), SlideAutomatiche2.TipoEsca) with { NrOrgani = 100 },
                Rilievo(1, new DateTime(2019, 7, 14), SlideAutomatiche2.TipoEsca) with { NrOrgani = 100 },
            ],
            Collezione = [new CollezioneEscaDto(1, 2026, 50, 3)],
        };
        Assert.Contains("\"categorie\":[\"2026\"]", Json(SlideAutomatiche2.EscaStorico(campo, 2026)!.Dati["escaStorico"]));
    }

    [Fact]
    public void Esca_CensimentoDiLuglio()
    {
        // Luglio: 100 piante, 2 sintomatiche (una riga per pianta); il rilievo di settembre non conta.
        var lettura = new RilieviSettimanaDto(
            [new RilievoSettimanaDto(1, new DateTime(2026, 7, 14), 9, null, NrOrgani: 100, IdRilievo: "a"),
             new RilievoSettimanaDto(2, new DateTime(2026, 7, 15), 9, null, NrOrgani: 50, IdRilievo: "b"),
             new RilievoSettimanaDto(1, new DateTime(2026, 9, 1), 9, null, NrOrgani: 300, IdRilievo: "c")],
            new Dictionary<int, string>(), "snapshot", null)
        {
            Esca = [new EscaSettimanaDto("a", 100), new EscaSettimanaDto("a", 50), new EscaSettimanaDto("a", 0), new EscaSettimanaDto("c", 50)],
        };
        var censimenti = CensimentiEsca.DaSettimanale([lettura]);
        Assert.Equal(2, censimenti.Count);
        Assert.Equal((100.0, 2.0), (censimenti[0].Piante, censimenti[0].Sintomi));
        var slide = SlideAutomatiche2.EscaStorico(Campo(), 2026, censimenti)!;
        Assert.Contains("\"valori\":[1.33]", Json(slide.Dati["escaStorico"]));
        Assert.Contains("censimento di luglio", slide.Html);
        Assert.Contains("14-15 luglio", slide.Fonte);
    }

    [Fact]
    public void Vigneto_VigoriaSfeStatoIdrico()
    {
        var campo = Campo() with
        {
            Vigoria =
            [
                new VigoriaDto(1, 2026, null, null, null, null, 2.0), new VigoriaDto(2, 2026, null, null, null, null, 5.0),
                new VigoriaDto(1, 2025, null, null, null, null, 5.0), new VigoriaDto(2, 2025, null, null, null, null, 5.0),
            ],
            Parametri =
            [
                new ParametroIndiceFineStagioneDto(1, 2026, "SFE", 2.0), new ParametroIndiceFineStagioneDto(1, 2026, "PRODUZIONE", 1.5),
                new ParametroIndiceFineStagioneDto(2, 2026, "SFE", 1.0), new ParametroIndiceFineStagioneDto(2, 2026, "PRODUZIONE", 2.5),
            ],
            Rilievi =
            [
                Rilievo(1, new DateTime(2026, 7, 6), 146) with { StatoIdrico = 1 }, Rilievo(1, new DateTime(2026, 7, 20), 146) with { StatoIdrico = 3 },
                Rilievo(2, new DateTime(2026, 7, 21), 146) with { StatoIdrico = 2 },
            ],
        };
        var vigoria = SlideAutomatiche2.VigoriaClassi(campo, 2026)!;
        Assert.Contains("vigneti a vigoria bassa o molto bassa", vigoria.Html);
        // 2,0 = molto bassa (≥ 1, < 2,3), 5,0 = media (≥ 4,9): classi di Qlik.
        Assert.Contains("\"valori\":[1,0,0,1,0,0,0,0]", Json(vigoria.Dati["vigoriaClassi"]));
        // Slide 23 (task #513): colonna impilata per classi e anni, in % dei vigneti valutati quell'anno.
        var anni = Json(SlideAutomatiche2.VigoriaAnni(campo, 2026)!.Dati["vigoriaClassiAnni"]);
        Assert.Contains("\"tipo\":\"barreImpilate\"", anni);
        Assert.Contains("\"valori\":[[0,0,0,100,0,0,0,0],[50,0,0,50,0,0,0,0]]", anni);
        Assert.Equal([34, 33, 33], SlideAutomatiche2.Percentuali([1, 1, 1]));
        var sfe = SlideAutomatiche2.EquilibrioSfe(campo, 2026)!;
        Assert.Contains("<div class=\"n\">1</div><div class=\"l\">vigneti con troppa uva", sfe.Html);
        var idrico = Json(SlideAutomatiche2.StatoIdrico(campo, 2026)!.Dati["statoIdricoVigneti"]);
        Assert.Contains("\"categorie\":[\"6/07\",\"20/07\"]", idrico);
        Assert.Contains("\"valori\":[1,2.5]", idrico); // una vigna sola: media delle due del 20/07 (3 e 2)
    }

    [Fact]
    public void Sanita_QuadroMalattieGrappoliScottature()
    {
        var campo = Campo() with
        {
            Rilievi =
            [
                Rilievo(1, new DateTime(2026, 6, 8), SlideAutomatiche2.Peronospora) with { Organo = 1, PercDiffusione = 4, PercIntensita = 1 },
                Rilievo(2, new DateTime(2026, 6, 9), SlideAutomatiche2.Peronospora) with { Organo = 1, PercDiffusione = 0 },
                Rilievo(1, new DateTime(2026, 6, 16), SlideAutomatiche2.Peronospora) with { Organo = 2, PercDiffusione = 2 },
                Rilievo(1, new DateTime(2026, 8, 30), SlideAutomatiche2.Oidio) with { Organo = 2, PercDiffusione = 1, PercIntensita = 0.5 },
                Rilievo(2, new DateTime(2026, 8, 30), SlideAutomatiche2.Oidio) with { Organo = 2, PercDiffusione = 3, PercIntensita = 0.5 },
            ],
            ScottatureRilievi = [new ScottaturaDto(1, 2026, 2, 1, 4.2), new ScottaturaDto(2, 2026, 2, 0, 0)],
        };
        var quadro = SlideAutomatiche2.QuadroSanitario(campo, 2026)!;
        Assert.Contains("<td class=\"n\">3</td><td class=\"n\"><span class=\"pill\">2</span></td><td>8 giugno</td>", quadro.Html);
        var pero = Json(SlideAutomatiche2.Malattia(campo, 2026, SlideAutomatiche2.Peronospora)!.Dati["peronospora"]);
        Assert.Contains("\"categorie\":[\"8/06\",\"15/06\"]", pero);
        Assert.Contains("{\"nome\":\"foglie\",\"valori\":[2,null]", pero); // media dei due vigneti: 4 e 0
        var grappoli = SlideAutomatiche2.SanitaGrappoli(campo, 2026)!;
        Assert.Contains("<div class=\"n\">2,0<small>%</small></div>", grappoli.Html); // oidio: media di 1 e 3
        Assert.Contains("\"valori\":[4.2,0]", Json(SlideAutomatiche2.Scottature(campo, 2026)!.Dati["scottature"]));
        Assert.Null(SlideAutomatiche2.Malattia(Campo(), 2026, SlideAutomatiche2.Oidio));
    }

    [Fact]
    public void Produzione_StatoIdricoAnniStimaEttariFallanze()
    {
        var campo = Campo() with
        {
            Rilievi =
            [
                Rilievo(1, new DateTime(2025, 7, 6), 146) with { StatoIdrico = 1 }, Rilievo(1, new DateTime(2026, 7, 6), 146) with { StatoIdrico = 3 },
                Rilievo(2, new DateTime(2026, 8, 6), 146) with { StatoIdrico = 2 },
            ],
            Produzione =
            [
                new ProduzioneDto(1, 2026, true, null, 12_000, 10, 5), new ProduzioneDto(1, 2026, false, 20_000, 10_000, null, null),
                new ProduzioneDto(2, 2026, true, null, 9_000, 20, null), new ProduzioneDto(2, 2026, false, 9_000, 9_000, null, null),
                new ProduzioneDto(1, 2025, false, 16_000, 8_000, null, null),
            ],
        };
        Assert.Contains("\"valori\":[1,2.5]", Json(SlideAutomatiche2.StatoIdricoAnni(campo, 2026)!.Dati["statoIdricoAnni"]));
        var stima = SlideAutomatiche2.StimaVendemmia(campo, 2026)!;
        Assert.Contains("\"valori\":[120,90]", Json(stima.Dati["stimaProduzione"]));
        Assert.Contains("+10", stima.Html); // (+20% e 0%) / 2
        // Serie 2025: vigneto 1 = 80 q/ha, vigneto 2 senza vendemmia registrata.
        Assert.Contains("{\"titolo\":\"2025\",\"sottotitolo\":\"q/ha\",\"valori\":[80,null]", Json(SlideAutomatiche2.ProduzioneEttaro(campo, 2026)!.Dati["produzioneEttaro"]));
        var fallanze = SlideAutomatiche2.Fallanze(campo, 2026)!;
        Assert.Contains("<b>Vigneto 2</b>", fallanze.Html);
        Assert.Contains("0,4<small>ha</small>", fallanze.Html); // 10% di 2 ha + 20% di 1 ha
    }

    [Fact]
    public void Giornaliero_ControLAnnataPiuCalda()
    {
        // 2022 più caldo (massima 40) delle altre annate (36): è il riferimento predefinito.
        var meteo = Meteo(2015, 2026);
        meteo = meteo with { Giorni = meteo.Giorni.Select(g => g.Data.Year == 2022 ? g with { TemperaturaMed = 30m, TemperaturaMax = 40m } : g).ToList() };
        var clima = SlideAutomatiche2.LeggiClima(meteo, 2026)!;
        Assert.Equal(2022, SlideAutomatiche2.AnnataRiferimento(clima));
        var slide = SlideAutomatiche2.Giornaliero(clima, Campo())!;
        Assert.Contains("a confronto con il 2022", slide.Html);
        var json = Json(slide.Dati["giornalieroRiferimento"]);
        Assert.Contains("\"inizio\":\"2026-03-15\"", json);
        Assert.Contains("\"nome\":\"massima 2022\",\"valori\":[40,", json);
        Assert.Contains("<span class=\"forte\">169 nel 2026</span>, 169 nel 2022", slide.Html); // dal 15/03 al 30/08: 169 giorni
    }

    [Fact]
    public void Varieta_EMaturazione()
    {
        var campo = Campo() with
        {
            Parametri =
            [
                new ParametroIndiceFineStagioneDto(1, 2026, "SFE", 2.0), new ParametroIndiceFineStagioneDto(1, 2026, "PRODUZIONE", 1.5),
                new ParametroIndiceFineStagioneDto(2, 2026, "SFE", 1.0), new ParametroIndiceFineStagioneDto(2, 2026, "PRODUZIONE", 2.5),
            ],
            Sanita = new SanitaFineStagioneDto([], new Dictionary<int, string>(), new Dictionary<int, int>(),
                [new FaseFenologicaDto(1, 2026, 3, 210), new FaseFenologicaDto(1, 2025, 3, 215), new FaseFenologicaDto(1, 2026, 4, 250)]),
        };
        var varieta = SlideAutomatiche2.SfeVarieta(campo, 2026)!;
        Assert.Contains("Friulano", varieta.Html); // troppa uva: SFE 1,0 sotto 2,5 kg
        var maturazione = SlideAutomatiche2.MaturazioneNumeri(campo, 2026)!;
        Assert.Contains("5 giorni prima della media dei 10 anni", maturazione.Html);
        // Task #513: mai segnaposto fra quadre in una slide automatica (vanno al cliente così).
        Assert.Contains("analisi delle uve non ancora nei dati di Mappe", maturazione.Html);
        Assert.DoesNotContain("[", maturazione.Html);

        // Con le analisi delle uve (tipo 110, colonne copiate dallo snapshot): l'ultimo giorno, media per vigneto.
        RilievoFineStagioneDto Uva(int vigneto, DateTime data, double acidita, double? ph) =>
            Rilievo(vigneto, data, 110) with { AciditaTotale = acidita, Ph = ph };
        var conAnalisi = campo with
        {
            Rilievi = [.. campo.Rilievi, Uva(1, new DateTime(2026, 9, 3), 9, 3.1), Uva(1, new DateTime(2026, 9, 17), 6, 3.4),
                Uva(2, new DateTime(2026, 9, 17), 7, 3.6), Uva(2, new DateTime(2026, 9, 17), 8, null)],
        };
        var conUve = SlideAutomatiche2.MaturazioneNumeri(conAnalisi, 2026)!;
        Assert.Contains("6,8<small>g/l</small>", conUve.Html); // vigneto 1: 6; vigneto 2: (7 + 8) / 2 = 7,5; media 6,75
        Assert.Contains("3,50", conUve.Html); // pH: 3,4 e 3,6 (il rilievo senza pH non conta)
        Assert.Contains("17/09, media di 2 vigneti", conUve.Html);
        Assert.Contains("analisi delle uve 4Grapes del 17/09/2026", conUve.Fonte);
    }

    [Fact]
    public void Ripartiti_EEscaPerTipo()
    {
        var campo = Campo() with
        {
            Vigoria =
            [
                new VigoriaDto(1, 2024, null, null, null, null, 2.0), new VigoriaDto(1, 2026, null, null, null, null, 4.5),
                new VigoriaDto(2, 2024, null, null, null, null, 5.0), new VigoriaDto(2, 2026, null, null, null, null, 5.2),
            ],
            Rilievi = [Rilievo(1, new DateTime(2026, 7, 14), SlideAutomatiche2.TipoEsca) with { NrOrgani = 200 }],
            Collezione = [new CollezioneEscaDto(1, 2026, 100, 4), new CollezioneEscaDto(1, 2026, 50, 6), new CollezioneEscaDto(1, 2026, 0, 190)],
        };
        var ripartiti = Json(SlideAutomatiche2.VignetiRipartiti(campo, 2026)!.Dati["vigoriaVigneti"]);
        Assert.Contains("\"nome\":\"Vigneto 1\",\"valori\":[2,4.5]", ripartiti);
        Assert.DoesNotContain("Vigneto 2", ripartiti); // cresciuto meno di un punto
        var esca = SlideAutomatiche2.EscaSintomi(campo, 2026)!;
        var json = Json(esca.Dati["escaSintomi"]);
        Assert.Contains("\"base\":[200]", json);
        Assert.Contains("\"valori\":[[4,6]]", json);
        Assert.Contains("Colpo apoplettico", json);
    }

    private static DifesaReportFineStagioneDto Difesa() => new(
        [
            // Stesso trattamento, stesso prodotto ripetuto per due avversità: conta una volta.
            new TrattamentoFineStagioneDto(1, new DateOnly(2026, 5, 10), 2026, 1, false, 12, "R1", 3),
            new TrattamentoFineStagioneDto(1, new DateOnly(2026, 5, 10), 2026, 1, false, 11, "R1", 3),
            new TrattamentoFineStagioneDto(2, new DateOnly(2026, 5, 10), 2026, 2, false, 12, "S1", 5),
            new TrattamentoFineStagioneDto(3, new DateOnly(2025, 6, 1), 2025, 1, true, 12, "R1", 2),
        ],
        [new ProdottoFineStagioneDto("R1", "Rame Uno", "kg", true, 20, ["RAME"]), new ProdottoFineStagioneDto("S1", "Zolfo Due", "kg", true, null, ["ZOLFO"])],
        [new RameVignetoAnnoDto(2026, 1, 0.6, 0, 1, 2), new RameVignetoAnnoDto(2025, 1, 0.4, 0.4, 1, 0)],
        Adesso);

    [Fact]
    public void Difesa_RameStrategiaQuantita()
    {
        // Superfici: vigneto 1 = 2 ha, vigneto 2 = 1 ha, azienda 3 ha.
        var rame = SlideAutomatiche2.RameAnni(Difesa(), Campo(), 2026)!;
        var json = Json(rame.Dati["rameAnni"]);
        Assert.Contains("\"categorie\":[\"2025\",\"2026*\"]", json); // il 2026 solo suggerito
        Assert.Contains("\"valori\":[0.27,0.4]", json); // 0,4×2/3 e 0,6×2/3
        Assert.Contains("+50", rame.Html);
        var strategia = SlideAutomatiche2.StrategiaDifesa(Difesa(), Campo(), 2026)!;
        Assert.Contains("<td>10/05*</td><td class=\"n\">2</td><td>Rame Uno, Zolfo Due</td><td class=\"n\">sì</td>", strategia.Html);
        var quantita = Json(SlideAutomatiche2.QuantitaProdotti(Difesa(), Campo(), 2026)!.Dati["fitoQuantita"]);
        // Rame Uno: 3 kg/ha × 2 ha = 6 kg su 3 ha = 2 kg/ha (una volta sola); Zolfo Due: 5 × 1 / 3.
        Assert.Contains("\"nome\":\"Rame Uno\",\"unita\":\"kg/ha\",\"decimali\":1,\"valori\":[0,1.33,2]", quantita);
        Assert.Contains("\"6 kg\"", quantita);
        Assert.Null(SlideAutomatiche2.RameAnni(Difesa(), Campo(), 2024));
    }

    [Fact]
    public async Task Difesa_LettaDalloSnapshot()
    {
        var file = Path.Combine(Path.GetTempPath(), $"rfs-difesa-{Guid.NewGuid():N}.sqlite");
        try
        {
            using (var c = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={file};Pooling=False"))
            {
                c.Open();
                using var cmd = c.CreateCommand();
                cmd.CommandText = """
                    CREATE TABLE _snapshot (costruito_il TEXT); INSERT INTO _snapshot VALUES ('2026-12-15T03:10:00');
                    CREATE TABLE Trattamento (IdTrattamento INT, Data TEXT, Anno INT, IdVigneto INT, IdEnte INT, Effettivo INT, Visibile INT,
                      IdAvversitaDaTrattare INT, NumReg TEXT, DosePerEttaro REAL);
                    INSERT INTO Trattamento VALUES (1, '2026-05-10', 2026, 1, 7, 1, 1, 12, '12345', 2.5), (2, '2026-05-11', 2026, 1, 7, 0, 0, 12, '12345', 2.5),
                      (3, '2026-05-12', 2026, 9, 8, 1, 1, 12, '12345', 1);
                    CREATE TABLE ProdottoFitosanitario (NumReg TEXT, NomeCommerciale TEXT, UnitaFormulato TEXT, Bio INT, PercRame REAL);
                    INSERT INTO ProdottoFitosanitario VALUES ('12345', 'Cuprico', 'l', 1, 25);
                    CREATE TABLE ProdottoSostanzaAttiva (NumReg TEXT, SostanzaAttiva TEXT); INSERT INTO ProdottoSostanzaAttiva VALUES ('12345', 'RAME');
                    CREATE TABLE RameVignetoAnno (Anno INT, IdVigneto INT, IdEnte INT, RameKgHa REAL, RameKgHaSoloEffettivi REAL, TrattamentiConRame INT,
                      RigheSuggerite INT);
                    INSERT INTO RameVignetoAnno VALUES (2026, 1, 7, 0.625, 0.625, 1, 0);
                    """;
                cmd.ExecuteNonQuery();
            }
            var snapshot = new ProgettoMappe.Infrastructure.Repositories.ReportFineStagione.SnapshotReportFineStagione(
                Microsoft.Extensions.Options.Options.Create(new ProgettoMappe.Infrastructure.Repositories.ReportFineStagione.ReportFineStagioneOptions { Snapshot = file }),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<ProgettoMappe.Infrastructure.Repositories.ReportFineStagione.SnapshotReportFineStagione>.Instance);
            var difesa = (await snapshot.LeggiDifesaAsync(7))!;
            var t = Assert.Single(difesa.Trattamenti); // il suggerito nascosto e l'altra azienda no
            Assert.Equal((new DateOnly(2026, 5, 10), "12345", 2.5), (t.Data, t.NumReg, t.DosePerEttaro));
            var p = Assert.Single(difesa.Prodotti);
            Assert.Equal(("Cuprico", "l", 25.0, "RAME"), (p.Nome, p.UnitaFormulato, p.PercRame, p.Sostanze[0]));
            Assert.Equal(0.625, Assert.Single(difesa.Rame).RameKgHa);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void Correzioni_StessoSelettoreDelKit()
    {
        var modello = ModelloKit.LeggiRisorsa(ModelloKit.Risorsa);
        Assert.Contains($"var SEL=\"{CorrezioniTesti.Selettore}\";", modello);
        Assert.Contains("var CHIAVE=\"correzioni:\"+decodeURIComponent(location.pathname)", modello);
    }

    [Fact]
    public void Correzioni_ChiaviLetturaEScript()
    {
        Assert.Equal("rfs2.testi.57-2", CorrezioniTesti.IdSezione("57#2"));
        Assert.Equal("rfs2.testi.66", CorrezioniTesti.IdSezione("66"));
        Assert.Null(CorrezioniTesti.IdSezione("x"));
        Assert.Equal("57#2", CorrezioniTesti.Chiave("rfs2.testi.57-2"));
        Assert.Null(CorrezioniTesti.Chiave("rfs2.slide.57"));

        using var corpo = System.Text.Json.JsonDocument.Parse("""{"66":{"0":{"o":"a","n":"b"}},"57#2":{},"cattivo":{"0":1},"10":"no"}""");
        var lette = CorrezioniTesti.Leggi(corpo.RootElement)!;
        Assert.Equal(["57#2", "66"], lette.Keys.Order());
        Assert.Equal("", lette["57#2"]); // correzioni tolte: si salva vuoto
        Assert.Contains("\"o\":\"a\"", lette["66"]);

        var ora = Adesso;
        var edizione = new EdizioneReportDto("rfs2", 1, "2026", "bozza", null, null, [],
            [new CommentoReportDto("rfs2.testi.66", "it", "{\"0\":{\"o\":\"a\",\"n\":\"b\"}}", 1, "m", ora),
             new CommentoReportDto("rfs2.testi.66", "it", "{\"0\":{\"o\":\"a\",\"n\":\"c\"}}", 2, "m", ora),
             new CommentoReportDto("rfs2.testi.57", "it", "", 1, "m", ora),
             new CommentoReportDto("rfs2.impostazioni.periodo", "it", "1/04-30/08", 1, "m", ora)], [], false);
        var salvate = CorrezioniTesti.Da(edizione);
        Assert.Equal("66", Assert.Single(salvate).Key);
        Assert.Contains("\"n\":\"c\"", salvate["66"]); // l'ultima versione

        var html = ReportFineStagione2.Crea(new DatiFineStagione("Cantina", 2026, null, null, null), [66], "", Adesso);
        var conScript = CorrezioniTesti.Inserisci(html, CorrezioniTesti.Script("/salva", salvate));
        var posizione = conScript.IndexOf("window.MAPPE_RFS2", StringComparison.Ordinal);
        Assert.True(posizione > conScript.IndexOf("var DATI = ", StringComparison.Ordinal)); // dopo i dati
        Assert.True(posizione < conScript.IndexOf("3. FUNZIONI GRAFICHE", StringComparison.Ordinal)); // prima delle funzioni del kit
        Assert.Contains("\"salva\":\"/salva\"", conScript);
        Assert.DoesNotContain("__SEL__", conScript);
    }

    private static string Json(object o) => System.Text.Json.JsonSerializer.Serialize(o);

    [Theory]
    [InlineData("font", "Montserrat-Bold.ttf", true)]
    [InlineData("img", "logo-perleuve-marchio.png", true)]
    [InlineData("img", "..%2Fsegreti", false)]
    [InlineData("img", "../modello-report.html", false)]
    [InlineData("altro", "Montserrat-Bold.ttf", false)]
    public void FileKit_SoloNomiNoti(string cartella, string nome, bool trovato) =>
        Assert.Equal(trovato, ModelloKit.FileKit(cartella, nome) is not null);

    [Fact]
    public void NomeFile_RegolaPerleuve() =>
        Assert.Equal("20261203 - Cantina Prova - Report fine stagione 2026.html", ReportFineStagione2.NomeFile("Cantina/Prova", 2026, Adesso));

    [Fact]
    public void DatiDietroLaSlide_TabelleStatoEExcel()
    {
        var caricati = new ReportFineStagione2.DatiCaricati(new DatiFineStagione("Prova", 2026, Meteo(2010, 2026), Campo(), null),
            ImpostazioniReport2.Predefinite, null, Difesa());
        var conDati = ReportFineStagione2.Automatiche(caricati.Dati, caricati.Impostazioni, null, caricati.Difesa).Keys.ToHashSet();
        var nessuna = new Dictionary<string, string>();

        // Clima: annate e giorni calcolati, poi il meteo grezzo per vigneto con il nome del vigneto accanto all'Id.
        var clima = DatiSlide2.Di(11, caricati, conDati, nessuna, []);
        Assert.StartsWith("Automatica: Mappe la riempie", clima.Stato);
        var grezzo = Assert.Single(clima.Tabelle, t => t.Titolo.StartsWith("Meteo giornaliero", StringComparison.Ordinal));
        Assert.Equal(["IdVigneto", "Vigneto", "Data", "Previsione", "Precipitazione", "TemperaturaMin", "TemperaturaMed", "TemperaturaMax"], grezzo.Colonne);
        Assert.Equal(["1", "Vigneto 1", "01/03/2010", "no", "1", "21", "25", "36"], grezzo.Righe[0]);
        Assert.Contains(clima.Tabelle, t => t.Titolo.StartsWith("Annate calcolate", StringComparison.Ordinal) && t.Righe.Count == 17);

        // Rilievi del 2026: solo l'annata, con il nome del vigneto.
        var rilievi = DatiSlide2.Di(8, caricati, conDati, nessuna, []);
        Assert.Equal(3, Assert.Single(rilievi.Tabelle, t => t.Titolo.Contains("in dettaglio", StringComparison.Ordinal)).Righe.Count);

        // Slide del consulente: niente dati di Mappe, ancora l'esempio; con una correzione salvata lo dice.
        var consulente = DatiSlide2.Di(77, caricati, conDati, nessuna, []);
        Assert.Empty(consulente.Tabelle);
        Assert.Contains("ancora il testo d'esempio", consulente.Stato);
        Assert.Contains("con le sue correzioni", DatiSlide2.Di(77, caricati, conDati, new Dictionary<string, string> { ["77"] = "{}" }, []).Stato);

        // Excel: un foglio di presentazione e uno per tabella, i numeri come numeri.
        using var libro = new ClosedXML.Excel.XLWorkbook(new MemoryStream(DatiSlide2.Excel(clima, "Prova", 2026)));
        Assert.Equal(clima.Tabelle.Count + 1, libro.Worksheets.Count);
        var foglio = libro.Worksheets.First(f => f.Cell(1, 1).GetString().StartsWith("Meteo giornaliero", StringComparison.Ordinal));
        Assert.Equal(21d, foglio.Cell(5, 6).GetDouble());
        Assert.Equal("01/03/2010", foglio.Cell(5, 3).GetString());
    }

    [Theory]
    [InlineData(2.5, "2,5")]
    [InlineData(true, "sì")]
    [InlineData(null, "")]
    public void DatiDietroLaSlide_TestoAllItaliana(object? valore, string atteso) => Assert.Equal(atteso, DatiSlide2.Testo(valore));

    private static MeteoReportFineStagioneDto Meteo(int da, int a)
    {
        var giorni = new List<GiornoMeteoReportDto>();
        for (var anno = da; anno <= a; anno++)
            for (var d = new DateOnly(anno, 3, 1); d <= new DateOnly(anno, 9, 30); d = d.AddDays(1))
                giorni.Add(new GiornoMeteoReportDto(1, d, false, 1m, 21m, 25m, 36m));
        return new MeteoReportFineStagioneDto([new VignetoMeteoReportDto(1, "Vigneto 1", 1, "Vigna", true)], giorni, true, Adesso);
    }

    private static CampoReportFineStagioneDto Campo() => new(
        Superfici: new Dictionary<int, double?>(), Suolo: [], ScottatureVista: [], ScottatureRilievi: [], Vigoria: [],
        Vigneti:
        [
            new VignetoFineStagioneDto(1, "Vigneto 1", "Vigna", "Merlot", 2000, 20_000),
            new VignetoFineStagioneDto(2, "Vigneto 2", "Vigna", "Friulano", 2020, 10_000),
        ],
        Produzione: [],
        Rilievi:
        [
            Rilievo(1, new DateTime(2026, 5, 10), 147), Rilievo(1, new DateTime(2026, 5, 10), 147),
            Rilievo(2, new DateTime(2026, 7, 2), 22), Rilievo(1, new DateTime(2025, 7, 2), 22),
        ]);

    private static RilievoFineStagioneDto Rilievo(int vigneto, DateTime data, int tipo) => new(vigneto, null, data, data.Year, tipo,
        null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null);
}
