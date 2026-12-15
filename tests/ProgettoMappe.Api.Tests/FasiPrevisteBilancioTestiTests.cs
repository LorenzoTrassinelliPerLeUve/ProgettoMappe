using ProgettoMappe.Contracts;
using ProgettoMappe.Web.BilancioIdrico;
using Xunit;

namespace ProgettoMappe.Api.Tests;

/// <summary>Task #500: nella pagina del bilancio si dice da dove viene la fase.</summary>
public class FasiPrevisteBilancioTestiTests
{
    private static readonly DateOnly Rilievo = new(2026, 7, 1);

    [Fact]
    public void Testi_RilievoPoiPrevisione_ConLaFonte()
    {
        var mappe = new FasiPrevisteBilancioDto("mappe", new DateOnly(2026, 7, 14), Rilievo);
        var vecchia = new FasiPrevisteBilancioDto("4grapes", null, Rilievo);

        Assert.Equal("Fase dai rilievi fino al 1/7; dopo, dalla previsione di Mappe del 14/7.", TestiBilancio.FasiPreviste(mappe));
        Assert.Equal("Fase dai rilievi fino al 1/7; dopo, dal vecchio modello IA di 4Grapes (manca la previsione di Mappe).",
            TestiBilancio.FasiPreviste(vecchia));
        Assert.Equal("Nessun rilievo della fase; nessuna previsione della fase.", TestiBilancio.FasiPreviste(new("nessuna", null, null)));

        Assert.Equal("rilievo", TestiBilancio.OrigineFase(mappe, Rilievo));
        Assert.Equal("previsione di Mappe del 14/7", TestiBilancio.OrigineFase(mappe, Rilievo.AddDays(1)));
        Assert.Null(TestiBilancio.OrigineFase(null, Rilievo));
    }
}
