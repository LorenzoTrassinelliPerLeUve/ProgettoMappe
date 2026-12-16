using ProgettoMappe.Web.ReportFineStagione2;
using Xunit;

namespace ProgettoMappe.Api.Tests;

/// <summary>Prepara del report 2.0 a capitoli (task #513, pezzo B).</summary>
public class PreparaCapitoliTests
{
    [Fact]
    public void Capitoli_OgniSlideInUnoSolo()
    {
        var tutte = CatalogoSlide2.Capitoli.SelectMany(c => c.Slide).ToList();
        Assert.Equal(tutte.Count, tutte.Distinct().Count());
        Assert.Equal(CatalogoSlide2.Voci.Select(v => v.Numero).Order(), tutte.Order());
        Assert.Equal("Meteo", CatalogoSlide2.CapitoloDi(11));
        Assert.Equal("Sanità", CatalogoSlide2.CapitoloDi(49));
        Assert.Null(CatalogoSlide2.CapitoloDi(99));
    }

    [Fact]
    public void CoseStrane_SoloQuelleDaGuardare()
    {
        var automatica = CatalogoSlide2.Voce(12)!;
        Assert.Contains("non bastano", Assert.Single(CoseStrane2.Di(automatica, null, false, false)));
        var piena = new SlidePronta(12, "<section></section>", new Dictionary<string, object>(), "Meteo 4Grapes");
        Assert.Empty(CoseStrane2.Di(automatica, piena, false, false));
        var ripiego = piena with { Fonte = "Meteo 4Grapes; per il 2019 in parte media degli altri vigneti dell'azienda, che hanno i dati" };
        Assert.Contains("altri vigneti", Assert.Single(CoseStrane2.Di(automatica, ripiego, false, false)));

        var consulente = CatalogoSlide2.Voce(3)!;
        Assert.Contains("esempio", Assert.Single(CoseStrane2.Di(consulente, null, true, false)));
        Assert.Empty(CoseStrane2.Di(consulente, null, true, true)); // già corretta dal consulente
        Assert.Contains("a mano", Assert.Single(CoseStrane2.Di(CatalogoSlide2.Voce(6)!, null, false, false)));
    }
}
