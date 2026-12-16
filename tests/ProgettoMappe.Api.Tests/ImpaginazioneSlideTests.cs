using ProgettoMappe.Web.ReportFineStagione2;
using Xunit;

namespace ProgettoMappe.Api.Tests;

/// <summary>
/// Scritte che non si sovrappongono nel PDF (task #513, PDF di Satta del 16/12): rimedi fissi nei dati e nello stile, non adattivi.
/// </summary>
public class ImpaginazioneSlideTests
{
    [Fact]
    public void NomiRuotati_SpazioASinistraESottoPerIlNomePiuLungo()
    {
        // Dieci vigneti con nomi lunghi in 900 di larghezza: il kit li ruota, il primo uscirebbe a sinistra.
        string[] nomi = ["Sangiovese lato viognier vigna nova", "Cabernet sauvignon Giovane I castagni", "Cerreta", "Merlot MAP",
            "Sangiovese i castagni Pali alti", "Syrah i castagni", "Teroldego Vigna Nova", "Merlot_Botro", "Syrah_Torre", "Sauvignon Moretti"];
        var stile = SlideAutomatiche2.StileNomiRuotati(nomi, 900);
        Assert.StartsWith("padding-left:", stile);
        Assert.Contains("padding-bottom:", stile);
        // Nomi corti che stanno dritti: nessuno spazio in più.
        Assert.Equal("", SlideAutomatiche2.StileNomiRuotati(["2024", "2025", "2026"], 900));
    }

    [Fact]
    public void Pannelli_NomiInteriEStessaScala()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(SlideAutomatiche2.PannelliVigneti(["Sangiovese lato  viognier vigna nova", "Cerreta"], "q/ha", 0,
            [("2025", new double?[] { 40, null }, "#BBBBBB"), ("2026", new double?[] { 132, 75 }, "#5E9130")]));
        Assert.Contains("\"tipo\":\"pannelliH\"", json);
        Assert.Contains("\"Sangiovese lato viognier vigna nova\"", json); // intero, spazi doppi tolti
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(json, "\"max\":150").Count); // stessa scala per i due anni
    }

    [Fact]
    public void Dispersione_EtichetteChe_NonSiCoprono()
    {
        // Il caso di Satta: varietà vicine fra 1,2 e 1,8 kg e fra 1,5 e 2,1 m².
        var punti = new List<(double, double, double, string)>
        {
            (1.2, 1.95, 2, "Sangiovese"), (1.42, 2.02, 1, "Syrah"), (1.38, 1.86, 1, "Teroldego"), (1.38, 1.72, 1, "Sauvignon"),
            (1.15, 1.6, 2, "Cabernet Sauvignon"), (0.48, 1.68, 1, "Cabernet Franc"), (1.65, 2.33, 0.3, "Grenache"),
            (1.75, 1.52, 1, "Viognier"), (2.9, 1.66, 1, "Vermentino"),
        };
        var pos = SlideVarieta2Prova(punti, 3.5);
        var rett = punti.Select((p, i) =>
        {
            var o = (object[])pos[i];
            double dx = (double)o[0], dy = (double)o[1];
            var a = (string)o[2];
            double x = 84 + 792 * p.Item1 / 3.5 + dx, y = 14 + 514 * (3.5 - p.Item2) / 3.5 + dy, w = p.Item4.Length * 18 * 0.62 + 4;
            var x0 = a == "end" ? x - w : a == "middle" ? x - w / 2 : x;
            return (x0, y - 17, x0 + w, y + 6);
        }).ToList();
        for (var i = 0; i < rett.Count; i++)
            for (var j = i + 1; j < rett.Count; j++)
                Assert.False(rett[i].Item1 < rett[j].Item3 && rett[j].Item1 < rett[i].Item3 && rett[i].Item2 < rett[j].Item4 && rett[j].Item2 < rett[i].Item4,
                    $"{punti[i].Item4} copre {punti[j].Item4}");
    }

    private static object[] SlideVarieta2Prova(List<(double, double, double, string)> punti, double massimo) =>
        SlideAutomatiche2.PosizioniEtichette(punti, massimo, [massimo * 0.74, massimo * 0.64]);

    [Fact]
    public void Fonti_ElaborazioneUnaVoltaENienteSegnaposto()
    {
        var fonti = SlideAutomatiche2.Fonti("Satta", 2026, ["Meteo 4Grapes, 2026. Elaborazione Perleuve con Mappe",
            "Meteo 4Grapes, 2026. Elaborazione Perleuve con Mappe; rilievi di grandine 4Grapes. Elaborazione Perleuve con Mappe", "Meteo 4Grapes, 2026"]).Html;
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(fonti, "Perleuve con Mappe").Count);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(fonti, "<p>Meteo 4Grapes").Count); // la terza era uguale alla prima
        Assert.DoesNotContain("[", fonti);
        Assert.Contains("fonti-lista compatta", fonti);
    }

    [Fact]
    public void Copertina_SenzaSegnapostoNellaFonte() =>
        Assert.DoesNotContain("[", System.Text.RegularExpressions.Regex.Match(SlideAutomatiche2.Copertina(2026).Html, "<span class=\"fonte\">[^<]*</span>").Value);

    [Fact]
    public void Stile_PiedeNelFlussoEGraficiCheSiStringono()
    {
        // Rimedio fisso in CSS: vale anche nel PDF dal server, dove il rimpicciolimento in JavaScript non agiva.
        Assert.Contains(".slide:has(> .corpo) > .piede{position:relative", AdattaTesti.Script);
        Assert.Contains($"margin-top:auto;padding-top:{AdattaTesti.MargineSopraPiede}px", AdattaTesti.Script);
        Assert.Contains(".grafico > .g > svg{flex:1 1 0;min-height:0;height:auto}", AdattaTesti.Script);
        Assert.DoesNotContain("zoom", AdattaTesti.Script);
    }
}
