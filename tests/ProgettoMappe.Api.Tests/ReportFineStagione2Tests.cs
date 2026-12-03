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
        var html = ReportFineStagione2.Crea(dati, [12, 1, 57], "", Adesso);
        var numeri = Regex.Matches(html, "data-scheda=\"(\\d+)").Select(m => int.Parse(m.Groups[1].Value)).ToList();
        Assert.Equal([1, 12, 57, 57, 57, 57, 57], numeri);
    }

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
