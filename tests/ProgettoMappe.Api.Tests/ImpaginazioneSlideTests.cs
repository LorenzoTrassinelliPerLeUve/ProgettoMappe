using ProgettoMappe.Web.ReportFineStagione2;
using Xunit;

namespace ProgettoMappe.Api.Tests;

/// <summary>
/// Scritte che non si sovrappongono nel PDF (task #513, PDF di Satta del 16/12): rimedi fissi nei dati e nello stile, non adattivi.
/// </summary>
public class ImpaginazioneSlideTests
{
    [Theory]
    [InlineData("Cerreta", "Cerreta")]
    [InlineData("Cabernet Sauvignon Vecchio", "Cab. Sau. Vecchio")]
    [InlineData("Sangiovese i castagni Pigola", "San. i cas. Pigola")]
    [InlineData("Sangiovese_Vigna Nuova", "San. Vigna Nuova")]
    public void EtichettaAsse_AccorciaLeParoleLunghe(string nome, string atteso) =>
        Assert.Equal(atteso, SlideAutomatiche2.EtichettaAsse(nome));

    [Theory]
    [InlineData("Sangiovese lato viognier vigna nova")]
    [InlineData("Cabernet sauvignon Giovane I castagni")]
    [InlineData("Unaparolalunghissimasenzaspazi")]
    public void EtichettaAsse_MaiOltreIlMassimo(string nome) =>
        Assert.True(SlideAutomatiche2.EtichettaAsse(nome).Length <= SlideAutomatiche2.MassimoEtichettaAsse);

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
    public void Stile_PiedeNelFlussoEGraficiCheSiStringono()
    {
        // Rimedio fisso in CSS: vale anche nel PDF dal server, dove il rimpicciolimento in JavaScript non agiva.
        Assert.Contains(".slide:has(.grafico) > .piede{position:relative", AdattaTesti.Script);
        Assert.Contains($"margin-top:{AdattaTesti.MargineSopraPiede}px", AdattaTesti.Script);
        Assert.Contains(".grafico > .g > svg{flex:1 1 0;min-height:0;height:auto}", AdattaTesti.Script);
        Assert.DoesNotContain("zoom", AdattaTesti.Script);
    }
}
