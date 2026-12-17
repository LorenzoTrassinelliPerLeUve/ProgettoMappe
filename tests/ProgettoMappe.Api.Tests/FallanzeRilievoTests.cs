using ProgettoMappe.Contracts;
using ProgettoMappe.Web.ReportFineStagione;
using ProgettoMappe.Web.ReportFineStagione2;
using Xunit;

namespace ProgettoMappe.Api.Tests;

/// <summary>Fallanze con livello, anno e attendibilità (regola del proprietario del 17/12, prototipo v12, task #513).</summary>
public class FallanzeRilievoTests
{
    private static RilievoFineStagioneDto Rilievo(int vigneto, DateTime data, double organi, int? sub = null) => new(vigneto, sub, data, data.Year,
        FallanzeRilievo.TipoRilievo, null, null, organi, null, null, null, null, null, null, null, null, null, null, null, null, null);

    private static CampoReportFineStagioneDto Campo() => new(new Dictionary<int, double?>(), [], [], [], [],
        [
            new VignetoFineStagioneDto(1, "Contato", "Vigna", "Merlot", 2000, 20_000, NumeroPianteContate: 400, NumeroPiante: 5000),
            new VignetoFineStagioneDto(2, "Senza contate", "Vigna", "Syrah", 2000, 10_000, NumeroPiante: 1000),
            new VignetoFineStagioneDto(3, "Senza rilievo", "Vigna", "Syrah", 2000, 10_000),
        ],
        [
            new ProduzioneDto(1, 2026, true, null, null, 2.5, 0), new ProduzioneDto(1, 2026, false, null, null, 2.0, 0),
            new ProduzioneDto(2, 2025, true, null, null, 8, 0),
        ],
        [Rilievo(1, new DateTime(2026, 6, 10), 50), Rilievo(1, new DateTime(2026, 7, 1), 150), Rilievo(2, new DateTime(2025, 6, 5), 120),
         Rilievo(2, new DateTime(2025, 6, 6), 900, sub: 7)]);

    [Fact]
    public void Ultimo_Rilievo_ConCopertura()
    {
        var uno = FallanzeRilievo.Di(Campo(), 1, 2026)!;
        Assert.Equal((2026, 2.0, 150.0, 400.0, 37.5), (uno.Anno, uno.Perc!.Value, uno.Contate!.Value, uno.Totali!.Value, uno.Copertura!.Value));
        Assert.Equal(new DateTime(2026, 7, 1), uno.Data); // l'ultimo rilievo; prima la vendemmia (2,0) della stima (2,5)
        Assert.Equal("***", FallanzeRilievo.Stelle(uno.Copertura));

        var due = FallanzeRilievo.Di(Campo(), 2, 2026)!; // rilievo dell'anno prima, totale da NumeroPiante, il sotto-vigneto non conta
        Assert.Equal((2025, 12.0), (due.Anno, due.Copertura!.Value));
        Assert.Equal("***", FallanzeRilievo.Stelle(due.Copertura)); // 12%: dal 10% è il massimo (Giovanni, 17/12)
        Assert.Equal("bad", FallanzeRilievo.Livello(due.Perc));

        Assert.Null(FallanzeRilievo.Di(Campo(), 3, 2026));
        Assert.Equal(("**", "*", ""), (FallanzeRilievo.Stelle(5), FallanzeRilievo.Stelle(1), FallanzeRilievo.Stelle(0.9)));
        Assert.Equal(("ok", "w", "ia"), (FallanzeRilievo.Livello(2.9), FallanzeRilievo.Livello(3), FallanzeRilievo.Livello(null)));
    }

    [Fact]
    public void Slide_AnnoEAsterischiAccantoAllaPercentuale()
    {
        var html = SlideAutomatiche2.Attendibilita(new RilievoFallanze(2025, null, 8, 120, 1000, 12), 2026);
        Assert.Contains("color:#6B6B6B\">2025</span>", html); // anno prima: grigio
        Assert.Contains(">***</span>", html); // 12% dei ceppi
        Assert.Contains("120 ceppi controllati su 1.000", html);
        Assert.Contains("color:#1A1A1A\">2026</span>", SlideAutomatiche2.Attendibilita(new RilievoFallanze(2026, null, 2, null, null, null), 2026));
    }

    [Fact]
    public void Pagina_RiceveFallanzeRil()
    {
        var blocco = FallanzeRilievo.PerPagina(FallanzeRilievo.Di(Campo(), 1, 2026))!;
        Assert.Equal("2026-07-01", blocco["data"]!.GetValue<string>());
        Assert.Equal(37.5, blocco["copertura"]!.GetValue<double>());
    }
}
