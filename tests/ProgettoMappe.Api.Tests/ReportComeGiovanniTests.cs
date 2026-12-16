using System.Text.Json.Nodes;
using ProgettoMappe.Contracts;
using ProgettoMappe.Web.ReportFineStagione2;
using Xunit;

namespace ProgettoMappe.Api.Tests;

/// <summary>Il report fine stagione 2.0 «alla Giovanni» (task #513, REPORT-COME-GIOVANNI.md): pallini, ricostruiti, grafici parlando.</summary>
public class ReportComeGiovanniTests
{
    private static SlidePronta Slide(int n, string? fonte = "Meteo 4Grapes") => new(n, "<section></section>", new Dictionary<string, object>(), fonte);

    [Fact]
    public void Pallini_VerdeGialloRosso()
    {
        Assert.Equal(StatoSlide2.Verde, StatoSlide2.Di(CatalogoSlide2.Voce(12)!, Slide(12), false, false, 0).Colore);
        Assert.Equal(StatoSlide2.Rosso, StatoSlide2.Di(CatalogoSlide2.Voce(12)!, null, false, false, 0).Colore);
        Assert.Equal(StatoSlide2.Giallo, StatoSlide2.Di(CatalogoSlide2.Voce(12)!, Slide(12, "in parte media degli altri vigneti"), false, false, 0).Colore);
        Assert.Equal(StatoSlide2.Rosso, StatoSlide2.Di(CatalogoSlide2.Voce(3)!, null, true, false, 0).Colore);   // testo d'esempio
        Assert.Equal(StatoSlide2.Verde, StatoSlide2.Di(CatalogoSlide2.Voce(3)!, null, true, true, 0).Colore);    // già scritto dal consulente
        var indice = StatoSlide2.Di(CatalogoSlide2.Voce(31)!, Slide(31), false, false, 3);
        Assert.Equal(StatoSlide2.Giallo, indice.Colore);
        Assert.True(indice.Ricostruiti);
        Assert.Contains("3 valori dell'indice", indice.Motivo);
        Assert.False(StatoSlide2.Di(CatalogoSlide2.Voce(12)!, Slide(12), false, false, 3).Ricostruiti); // solo le slide dell'indice
    }

    [Fact]
    public void Ricostruiti_SegnatiAncheNelPdf_PannelloSoloPerChiPrepara()
    {
        var stati = new[] { new StatoSlide2.Stato(31, "Indice", StatoSlide2.Giallo, "x", true) };
        var cliente = StatoSlide2.Script(stati, false);
        Assert.Contains(StatoSlide2.TestoRicostruiti, cliente);
        Assert.Contains("PANNELLO = false", cliente);
        Assert.Contains("PANNELLO = true", StatoSlide2.Script(stati, true));
    }

    [Fact]
    public void Grafici_SoloProprietaAmmesse()
    {
        var r = ChatSlide.Leggi("""{"risposta":"ok","grafici":[{"chiave":"gradiGiorno","proprieta":{"dimCategorie":20,"togli":["2019"],"valori":[1,2],"w":99999}},{"chiave":"x y","proprieta":{"max":3}}]}""", 1)!;
        var g = Assert.Single(r.Grafici!);
        Assert.Equal("gradiGiorno", g.Chiave);
        Assert.Equal(["dimCategorie", "togli"], g.Proprieta.Keys.Order());
        var pulito = GraficiSlide2.Pulito(JsonNode.Parse("""{"gradiGiorno":{"dimCategorie":18,"valori":[9]},"<x>":{"max":1}}""")!.AsObject());
        Assert.Equal("""{"gradiGiorno":{"dimCategorie":18}}""", pulito.ToJsonString());
        var edizione = new EdizioneReportDto("rfs2", 1, "2026", "bozza", null, null, [],
        [
            new CommentoReportDto(GraficiSlide2.IdSlide(12), "it", """{"gradiGiorno":{"dimCategorie":16}}""", 1, "m", DateTimeOffset.UtcNow),
            new CommentoReportDto(GraficiSlide2.IdSlide(12), "it", """{"gradiGiorno":{"dimCategorie":20}}""", 2, "m", DateTimeOffset.UtcNow),
            new CommentoReportDto(GraficiSlide2.IdSlide(11), "it", "", 1, "m", DateTimeOffset.UtcNow),
        ], [], false);
        var scelte = GraficiSlide2.Da(edizione);
        Assert.Equal(20, Assert.Single(scelte).Value["gradiGiorno"]!["dimCategorie"]!.GetValue<int>());
        Assert.Contains("window.MAPPE_GRAFICI = {\"12\":", GraficiSlide2.Script(scelte));
    }

    [Fact]
    public void ScriviTuttiITesti_DatiNellaDomanda()
    {
        var d = ChatSlide.Domanda(12, ["Titolo"], ChatSlide.RichiestaScriviTesti, """{"gradiGiorno":{"tipo":"barre"}}""");
        Assert.Contains("Dati dei grafici della slide", d);
        Assert.Contains("Non cambiare il titolo", d);
        Assert.Contains("[12,31]", ChatSlide.Script("/report-fine-stagione-2/1/2026/chat", [31, 12, 12]));
    }
}
