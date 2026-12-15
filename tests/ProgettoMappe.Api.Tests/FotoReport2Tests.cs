using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using ProgettoMappe.Api.Controllers;
using ProgettoMappe.Api.Servizi;
using ProgettoMappe.Contracts;
using ProgettoMappe.Infrastructure.Reportistica;
using ProgettoMappe.Infrastructure.Repositories.InMemory;
using ProgettoMappe.Web.ReportFineStagione;
using ProgettoMappe.Web.ReportFineStagione2;
using Xunit;

namespace ProgettoMappe.Api.Tests;

/// <summary>Report fine stagione 2.0, tappa B2 (task #444): foto del consulente salvate in Mappe e messe al loro posto.</summary>
public sealed class FotoReport2Tests : IDisposable
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 9];

    private readonly string _cartella = Path.Combine(Path.GetTempPath(), "foto-rfs2-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_cartella))
            Directory.Delete(_cartella, true);
    }

    private ArchivioReportistica Archivio() =>
        new(Options.Create(new ReportisticaOptions { Database = Path.Combine(_cartella, "reportistica.db"), DatabaseRipiego = "" }));

    private static ReportisticaController Controller(ArchivioReportistica archivio) =>
        new(archivio, new PerimetroAziende(new InMemoryGruppiRepository(), Options.Create(new PerimetroOptions())));

    [Fact]
    public async Task Archivio_UltimaVersione_TogliereLaNasconde()
    {
        var archivio = Archivio();
        Assert.Empty(await archivio.FotoAsync("rfs2", 1, "2026", true, default));

        await archivio.SalvaFotoAsync("rfs2", 1, "2026", "12.0", "image/jpeg", Jpeg, "mario", DateTimeOffset.UtcNow, default);
        await archivio.SalvaFotoAsync("rfs2", 1, "2026", "12.0", "image/png", Png, "mario", DateTimeOffset.UtcNow, default);
        await archivio.SalvaFotoAsync("rfs2", 1, "2026", "1.sfondo", "image/jpeg", Jpeg, "mario", DateTimeOffset.UtcNow, default);
        await archivio.SalvaFotoAsync("rfs2", 1, "2025", "12.0", "image/jpeg", Jpeg, "mario", DateTimeOffset.UtcNow, default);

        var foto = await archivio.FotoAsync("rfs2", 1, "2026", true, default);
        Assert.Equal(["1.sfondo", "12.0"], foto.Select(f => f.Posto));
        Assert.Equal((2, "image/png", Convert.ToBase64String(Png)), (foto[1].Versione, foto[1].Tipo, foto[1].DatiBase64));
        Assert.Null((await archivio.FotoAsync("rfs2", 1, "2026", false, default))[0].DatiBase64);

        await archivio.SalvaFotoAsync("rfs2", 1, "2026", "12.0", "", [], "mario", DateTimeOffset.UtcNow, default);
        Assert.Equal(["1.sfondo"], (await archivio.FotoAsync("rfs2", 1, "2026", false, default)).Select(f => f.Posto));
    }

    [Fact]
    public async Task Api_ControllaPostoTipoEAutore()
    {
        var controller = Controller(Archivio());

        Assert.IsType<BadRequestObjectResult>((await controller.SalvaFoto("rfs2", 1, "2026",
            new SalvaFotoReportDto("12", "", Convert.ToBase64String(Jpeg), "mario"), default)).Result);
        Assert.IsType<BadRequestObjectResult>((await controller.SalvaFoto("rfs2", 1, "2026",
            new SalvaFotoReportDto("12.0", "image/jpeg", Convert.ToBase64String("<svg/>"u8.ToArray()), "mario"), default)).Result);
        Assert.IsType<ObjectResult>((await controller.SalvaFoto("rfs2", 1, "2026",
            new SalvaFotoReportDto("12.0", "", Convert.ToBase64String(Jpeg), null), default)).Result);

        // Il tipo lo decidono i primi byte, non quello dichiarato.
        var salvate = Assert.IsType<OkObjectResult>((await controller.SalvaFoto("rfs2", 1, "2026",
            new SalvaFotoReportDto("57#2.1", "image/jpeg", Convert.ToBase64String(Png), "mario"), default)).Result);
        Assert.Equal("image/png", Assert.Single((IReadOnlyList<FotoReportDto>)salvate.Value!).Tipo);
        Assert.True(ReportisticaController.PostoValido("1.sfondo"));
        Assert.False(ReportisticaController.PostoValido("1.sfondo/../x"));
    }

    [Fact]
    public void Pagina_FotoAlLoroPosto_PostiMancantiIgnorati()
    {
        var html = ReportFineStagione2.Crea(new DatiFineStagione("Prova", 2026, null, null, null), [1, 17, 77], "", Adesso, null);
        var dati = Convert.ToBase64String(Jpeg);
        var segnaposti = html.Split("<figure class=\"foto segnaposto\"").Length - 1;

        var conFoto = FotoReport2.Applica(html,
        [
            new FotoReportDto("1.sfondo", 1, "image/jpeg", 7, "mario", Adesso, dati),
            new FotoReportDto("77.1", 1, "image/jpeg", 7, "mario", Adesso, dati),
            new FotoReportDto("77.9", 1, "image/jpeg", 7, "mario", Adesso, dati),
        ]);

        Assert.Equal(segnaposti - 1, conFoto.Split("<figure class=\"foto segnaposto\"").Length - 1);
        Assert.Equal(2, conFoto.Split("data:image/jpeg;base64," + dati).Length - 1);
        Assert.Contains("<div class=\"sfondo\" style=\"background:#3B5C1E\"><img src=\"data:image/jpeg", conFoto);
        Assert.Equal(html, FotoReport2.Applica(html, []));
    }

    [Fact]
    public async Task Pubblicazione_PaginaSenzaPowerPoint_SoloPerIlReport2()
    {
        var controller = Controller(Archivio());
        foreach (var report in new[] { "rfs2", "rfs" })
            Assert.IsType<OkObjectResult>((await controller.Stato(report, 1, "2026", new CambiaStatoReportDto(StatiReport.Pronto, "mario"), default)).Result
                ?? new OkObjectResult(null));

        var pubblicata = await controller.Pubblica("rfs2", 1, "2026",
            new PubblicaReportDto("it", null, "prima", "20261215 - Prova - Report fine stagione 2026.html", "<html><head></head></html>", "", "mario"), default);
        Assert.Equal(1, pubblicata.Value?.Versione);
        Assert.IsType<BadRequestObjectResult>((await controller.Pubblica("rfs", 1, "2026",
            new PubblicaReportDto("it", null, null, "x.pptx", "{}", "", "mario"), default)).Result);

        var letta = Assert.IsType<ContenutoPubblicatoDto>((await controller.Pubblicata("rfs2", 1, "2026", "it", null, default)).Value);
        Assert.Equal("<html><head>\n<base href=\"/report-fine-stagione-2/1/2026/\"></head></html>", ReportFineStagione2.ConBase(letta.Contenuto, 1, 2026));
    }

    private static readonly DateTimeOffset Adesso = new(2026, 12, 15, 18, 0, 0, TimeSpan.Zero);
}
