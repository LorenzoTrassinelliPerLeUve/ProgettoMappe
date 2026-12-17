using ProgettoMappe.Contracts;
using ProgettoMappe.Web.Conoscenza;
using ProgettoMappe.Web.ReportFineStagione2;
using Xunit;

namespace ProgettoMappe.Api.Tests;

/// <summary>
/// Bozze delle slide del consulente dalle fonti di Bacca (pezzo F della task #513): estratti scelti per argomento e senza recapiti,
/// fonte da citare, stato «da confermare» che tiene la slide fuori dal PDF e dal cliente finché una persona non conferma.
/// </summary>
public class BozzeBaccaTests
{
    private static readonly Dictionary<string, (string Nome, DateTimeOffset? Data)> Documenti = new()
    {
        ["f1"] = ("Report visita 25-08.pdf", new DateTimeOffset(2026, 8, 25, 0, 0, 0, TimeSpan.Zero)),
        ["f2"] = ("Programmazione 2026.docx", new DateTimeOffset(2026, 1, 15, 0, 0, 0, TimeSpan.Zero)),
    };

    [Fact]
    public void Estratti_PerArgomento_ConFonteESenzaRecapiti()
    {
        BloccoTestoBacca[] blocchi =
        [
            new("f2", 1, 1, "Obiettivi", null, "Obiettivo 2026: ridurre il rame sotto 3 kg/ha e migliorare l'equilibrio dei vigneti giovani.", null, null),
            new("f1", 4, 2, null, null, "Potatura al bruno fatta il 16/12/2026, chiamare Mario al 333 123 4567 o mario@cantina.it.", null, null),
            new("f1", 5, 2, null, null, "Vendemmia anticipata di una settimana.", null, null),
        ];
        MessaggioBacca[] messaggi =
        [
            new("e1", "whatsapp", new DateTimeOffset(2026, 6, 2, 9, 0, 0, TimeSpan.Zero), "Giovanni", "Per l'obiettivo del rame siamo a buon punto", ""),
        ];

        var obiettivi = FontiBacca.Scegli(4, Documenti, blocchi, messaggi);
        Assert.Equal(2, obiettivi.Count); // il blocco sugli obiettivi e il messaggio, non la potatura né la vendemmia
        Assert.Equal("Bacca: Programmazione 2026.docx, 15/01/2026", obiettivi[0].Fonte);
        Assert.Equal("Bacca: chat whatsapp del 02/06/2026", obiettivi[1].Fonte);

        var potatura = Assert.Single(FontiBacca.Scegli(69, Documenti, blocchi, messaggi));
        Assert.DoesNotContain("333", potatura.Testo);
        Assert.DoesNotContain("@", potatura.Testo);
        Assert.Contains("16/12/2026", potatura.Testo); // le date restano

        Assert.Empty(FontiBacca.Scegli(10, Documenti, blocchi, messaggi)); // slide automatica: niente fonti
    }

    [Fact]
    public void Estratti_NonOltreIlMassimo()
    {
        var blocchi = Enumerable.Range(0, 40).Select(i => new BloccoTestoBacca("f1", i, 1, null, null, new string('x', 300) + " potatura", null, null));
        var scelti = FontiBacca.Scegli(69, Documenti, blocchi, [], massimo: 1000);
        Assert.True(scelti.Sum(e => e.Testo.Length) <= 1000);
        Assert.Equal(3, scelti.Count);
    }

    [Fact]
    public void Domanda_ConLeFontiDaCitare()
    {
        var domanda = ChatSlide.Domanda(4, ["Gli obiettivi", "[Obiettivo 1]"], ChatSlide.RichiestaBozza, null,
            [new EstrattoFonte("Bacca: Programmazione 2026.docx, 15/01/2026", "Ridurre il rame.")]);
        Assert.Contains("Fonti dell'azienda", domanda);
        Assert.Contains("- (Bacca: Programmazione 2026.docx, 15/01/2026) Ridurre il rame.", domanda);
        Assert.Contains("parentesi tonde", ChatSlide.Istruzioni);
        Assert.Contains("Mai numeri di telefono", ChatSlide.Istruzioni);
    }

    private static EdizioneReportDto Edizione(params (int Slide, string Stato, int Versione)[] stati) => new("rfs2", 1173, "2026", "bozza", null, null, [],
        stati.Select(s => new CommentoReportDto(BozzeSlide2.IdSlide(s.Slide), "it", s.Stato, s.Versione, "giovanni", DateTimeOffset.UtcNow)).ToList(), [], false);

    [Fact]
    public void Bozze_DaConfermareFinoAllaConferma()
    {
        var bozze = BozzeSlide2.Da(Edizione((4, BozzeSlide2.DaConfermare, 1), (66, BozzeSlide2.DaConfermare, 1), (66, BozzeSlide2.Confermata, 2)));
        Assert.Equal([4], bozze); // la 66 è stata confermata dopo
    }

    [Fact]
    public void Bozze_MaiNelPdf_GialleSoloPerChiPrepara()
    {
        var html = "<html><head></head><body><section class=\"slide\" data-scheda=\"4\"><h1>Obiettivi</h1><p>Ridurre il rame (Bacca: x, 15/01/2026)</p></section>" +
                   "<section class=\"slide\" data-scheda=\"5\"><h1>Azienda</h1></section></body></html>";
        var bozze = new HashSet<int> { 4 };
        var pdf = BozzeSlide2.Togli(html, bozze);
        Assert.DoesNotContain("Obiettivi", pdf);
        Assert.Contains("data-scheda=\"5\"", pdf);
        var prepara = BozzeSlide2.Segna(html, bozze);
        Assert.Contains("<section data-mappe-bozza class=\"slide\" data-scheda=\"4\">", prepara);
        Assert.Contains("da confermare", prepara);
        Assert.Contains("@media print{ [data-mappe-bozza]{display:none !important} }", prepara);
    }

    [Fact]
    public void Script_ConLeBozzeELaConferma()
    {
        var script = ChatSlide.Script("/report-fine-stagione-2/1173/2026/chat", [10], [3, 4]);
        Assert.Contains("Bozze da Bacca", script);
        Assert.Contains("Confermo questa slide", script);
        Assert.Contains("CONS = [3,4]", script);
        Assert.DoesNotContain("__CONS__", script);
    }
}
