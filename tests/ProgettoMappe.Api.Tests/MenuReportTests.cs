using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using ProgettoMappe.Web.Portale;
using ProgettoMappe.Web.Report;
using Xunit;

namespace ProgettoMappe.Api.Tests;

// Menù «Report» unico (task #413, tappa R0 della Reportistica).
public class MenuReportTests
{
    private static readonly string[] VociTolteDallaBarra =
        ["indice-bigot", "report-fine-stagione", "report-settimanale", "report-settimanale-laore", "report-analisi-suolo", "nutrizione"];

    private static IReadOnlyList<string> Pagine()
    {
        var cartella = Path.Combine(ConfigurazioneMappaTests.TrovaCartellaWeb(), "Components", "Pages");
        return Directory.GetFiles(cartella, "*.razor", SearchOption.AllDirectories)
            .SelectMany(File.ReadLines).Where(r => r.StartsWith("@page \"", StringComparison.Ordinal))
            .Select(r => r.Split('"')[1]).ToList();
    }

    [Fact]
    public void OgniVocePronta_ApreUnaPaginaCheEsiste()
    {
        var pagine = Pagine();
        var voci = MenuReport.Gruppi.SelectMany(g => g.Voci).Where(v => v.Pronta).ToList();

        Assert.NotEmpty(voci);
        Assert.All(voci, v =>
        {
            var indirizzo = v.Indirizzo!.Split('?')[0];
            if (indirizzo.StartsWith("/nutrizione/", StringComparison.Ordinal))
            {
                Assert.Contains(MenuNutrizione.Voci, n => "/nutrizione/" + n.Chiave == indirizzo);
            }
            else
            {
                Assert.Contains(indirizzo, pagine);
            }
        });
        Assert.Contains(MenuReport.Percorso, pagine);
    }

    /// <summary>Task #501: «Analisi e controllo dell'indice» nel gruppo Indice Bigot, solo per gli interni, anche con i report nascosti.</summary>
    [Fact]
    public void AnalisiEControllo_SoloPerGliInterni()
    {
        static bool HaControllo(IEnumerable<GruppoReport> gruppi) =>
            gruppi.Single(g => g.Titolo == "Indice Bigot").Voci.Any(v => v.Indirizzo == "/indice-bigot/controllo");

        Assert.True(HaControllo(MenuReport.Per(interno: true)));
        Assert.False(HaControllo(MenuReport.Per(interno: false)));
        var filtro = new VisibilitaReport(["/indice-bigot", "/report-fine-stagione-2"]);
        Assert.True(HaControllo(filtro.Gruppi(MenuReport.Per(interno: true))));
    }

    [Fact]
    public void LeVociInArrivo_HannoLaLoroTappa_ELeAltreNo()
    {
        var voci = MenuReport.Gruppi.SelectMany(g => g.Voci).ToList();
        Assert.All(voci, v => Assert.Equal(v.Pronta, v.Tappa is null));
        Assert.All(voci.Where(v => !v.Pronta), v => Assert.Matches("^R[0-9]+$", v.Tappa!));
    }

    [Fact]
    public void LaBarraAlta_HaReportAlPostoDelleSeiVoci()
    {
        var layout = File.ReadAllText(Path.Combine(ConfigurazioneMappaTests.TrovaCartellaWeb(), "Components", "Layout", "MainLayout.razor"));

        Assert.Contains("<TendinaReport />", layout);
        Assert.Contains("href=\"report\"", layout);
        Assert.All(VociTolteDallaBarra, v => Assert.DoesNotContain($"href=\"{v}\"", layout));
        // Tutte le voci tolte restano raggiungibili dal menù Report.
        Assert.All(VociTolteDallaBarra, v => Assert.Contains("/" + v, MenuReport.Indirizzi));
    }

    [Theory]
    [InlineData("report", true)]
    [InlineData("/report-settimanale?azienda=425", true)]
    [InlineData("indice-bigot/parita", true)]
    [InlineData("nutrizione/analisi-uve", true)]
    [InlineData("", false)]
    [InlineData("bilancio-idrico", false)]
    [InlineData("reportistica", false)]
    [InlineData("portale", false)]
    public void Contiene_RiconosceLePagineDelMenu(string percorso, bool atteso) =>
        Assert.Equal(atteso, MenuReport.Contiene(percorso));

    [Fact]
    public async Task LaGuida_MostraLaTendinaReport()
    {
        await using var web = new WebApplicationFactory<ProgettoMappe.Web.Accesso.AccessoOptions>()
            .WithWebHostBuilder(b => b.UseSetting("Accesso:Abilitato", "false"));
        var client = web.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var risposta = await client.GetAsync("/guida");

        Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
        var html = await risposta.Content.ReadAsStringAsync();
        Assert.Contains("class=\"tendina-report", html);
        Assert.Contains("href=\"indice-bigot\"", html);
        Assert.Contains("href=\"report-fine-stagione-2/prepara\"", html);
        // Task #502: per ora gli altri report sono nascosti (Report:VociVisibili di appsettings.json).
        Assert.DoesNotContain("href=\"report-settimanale\"", html);
        Assert.DoesNotContain("href=\"report-fine-stagione\"", html);
        Assert.Contains("href=\"report\"", html);
        Assert.Contains("js/menu.js", html);
    }

    [Fact]
    public async Task ConLAsterisco_SiRivedonoTuttiIReport()
    {
        await using var web = new WebApplicationFactory<ProgettoMappe.Web.Accesso.AccessoOptions>()
            .WithWebHostBuilder(b => b.UseSetting("Accesso:Abilitato", "false").UseSetting("Report:VociVisibili:0", "*"));
        var html = await web.CreateClient().GetStringAsync("/guida");

        Assert.Contains("href=\"report-settimanale\"", html);
        Assert.Contains("href=\"report-analisi-suolo\"", html);
    }

    // Task #502: «Nascondere per ora i report tranne fine stagione 2.0 e Indice Bigot».
    private static readonly VisibilitaReport ComeOggi =
        new(["/indice-bigot", "/report/prepara?report=ib", "/report-fine-stagione-2"]);

    [Fact]
    public void VociVisibili_RestanoSoloFineStagione2EIndiceBigot()
    {
        var gruppi = ComeOggi.Gruppi(MenuReport.Gruppi);

        Assert.Equal(["Indice Bigot", "Report fine stagione"], gruppi.Select(g => g.Titolo));
        Assert.Equal(MenuReport.Gruppi.Single(g => g.Titolo == "Indice Bigot").Voci, gruppi[0].Voci);
        Assert.Equal(["/report-fine-stagione-2/prepara"], gruppi[1].Voci.Select(v => v.Indirizzo));
    }

    [Theory]
    [InlineData("/indice-bigot?azienda=425", true)]
    [InlineData("/indice-bigot/controllo", true)]
    [InlineData("/report/prepara?report=ib&azienda=1", true)]
    [InlineData("/report-fine-stagione-2/prepara", true)]
    [InlineData("/report", true)]
    [InlineData("/report/prepara?report=rfs", false)]
    [InlineData("/report-fine-stagione", false)]
    [InlineData("/report-settimanale/prepara", false)]
    [InlineData("/report-settimanale-laore", false)]
    [InlineData("/nutrizione", false)]
    public void Visibile_PerIndirizzo(string indirizzo, bool atteso) => Assert.Equal(atteso, ComeOggi.Visibile(indirizzo));

    [Fact]
    public void ElencoVuotoOAsterisco_TuttoVisibile()
    {
        Assert.Equal(MenuReport.Gruppi.Count, new VisibilitaReport([]).Gruppi(MenuReport.Gruppi).Count);
        Assert.True(new VisibilitaReport(["*", "/indice-bigot"]).Visibile("/report-settimanale"));
        Assert.Equal(MenuReport.Gruppi.SelectMany(g => g.Voci).Count(),
            VisibilitaReport.Tutti.Gruppi(MenuReport.Gruppi).SelectMany(g => g.Voci).Count());
    }

    [Fact]
    public void Esperienze_NascondonoSoloLePagineDeiReport()
    {
        var utente = new ProgettoMappe.Contracts.PortaleUtenteDto(1, true, null, [], [], []);
        var chiavi = ProgettoMappe.Web.Esperienze.MenuEsperienze.Visibili(ProgettoMappe.Web.Esperienze.MenuEsperienze.Interno, utente, ComeOggi)
            .SelectMany(g => g.Voci).Select(v => v.Chiave).ToList();

        Assert.Contains("report", chiavi);
        Assert.Contains("report-fine-stagione-2", chiavi);
        Assert.Contains("indice-bigot-controllo", chiavi);
        Assert.Contains("nutrizione", chiavi);
        Assert.Contains("mappa", chiavi);
        Assert.DoesNotContain("report-settimanale", chiavi);
        Assert.DoesNotContain("report-prepara", chiavi);
        Assert.DoesNotContain("report-meta-stagione", chiavi);
        Assert.DoesNotContain("report-fine-stagione", chiavi);
        Assert.DoesNotContain("report-laore", chiavi);
        Assert.DoesNotContain("report-suolo", chiavi);
    }
}
