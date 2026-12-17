using ProgettoMappe.Contracts;
using ProgettoMappe.Web.ReportFineStagione;
using ProgettoMappe.Web.ReportFineStagione2;
using Xunit;

namespace ProgettoMappe.Api.Tests;

/// <summary>Vigneti esclusi dal report dal consulente (task #513, prototipo v15): regola dell'archivio e filtro dei dati del report.</summary>
public class EsclusiReportTests
{
    private static DatoArchivioDto Dato(long id, int vigneto, int anno, string parametro, double? valore, string tipo = ArchivioDati.Forzato) =>
        new(id, 1173, vigneto, anno, parametro, "", valore, null, tipo, ArchivioDati.FontePaginaMappe, "escluso dal consulente nella pagina di controllo",
            "boss", "boss", "invio", new DateTimeOffset(2026, 12, 17, 10, 0, 0, TimeSpan.Zero).AddMinutes(id), ArchivioDati.Attivo);

    [Fact]
    public void Archivio_UltimoDatoVale()
    {
        DatoArchivioDto[] dati =
        [
            Dato(1, 10, 2026, "ESCLUSO_REPORT", 1),
            Dato(2, 11, 2026, "ESCLUSO REPORT", 1),
            Dato(3, 11, 2026, "ESCLUSO_REPORT", 0), // rimesso
            Dato(4, 12, 2026, "escluso_report", 1, ArchivioDati.DaConfermare), // non confermato: non conta
            Dato(5, 13, 2025, "ESCLUSO_REPORT", 1), // altra annata
            Dato(6, 14, 2026, "SANITA", 1),
        ];
        Assert.Equal([10], ArchivioDati.Esclusi(dati, 2026));

        // La spunta della pagina a matrici (riga del vigneto con «escluso»): conta anche quella, l'ultima versione.
        DatoArchivioDto[] pagina =
        [
            Dato(7, 20, 2026, "matrice.riga", null) with { Testo = "{\"escluso\":true}" },
            Dato(8, 21, 2026, "matrice.riga", null) with { Testo = "{\"escluso\":true}" },
            Dato(9, 21, 2026, "matrice.riga", null) with { Testo = "{\"escluso\":false,\"note\":\"rimesso\"}" },
            Dato(10, 22, 2026, "matrice.s5.riga", null) with { Testo = "{\"escluso\":true}" }, // sotto-vigneto: non esclude il vigneto
        ];
        Assert.Equal([10, 20], ArchivioDati.Esclusi([.. dati, .. pagina], 2026));
    }

    [Fact]
    public void Report_VignetoEsclusoFuoriDaTutto()
    {
        var campo = new CampoReportFineStagioneDto(
            new Dictionary<int, double?> { [1] = 20_000, [2] = 10_000 }, [], [],
            [new ScottaturaDto(1, 2026, 2, 1, 10), new ScottaturaDto(2, 2026, 2, 5, 30)],
            [], [new VignetoFineStagioneDto(1, "Vigneto 1", "Vigna", "Merlot", 2000, 20_000), new VignetoFineStagioneDto(2, "Escluso", "Vigna", "Syrah", 2000, 10_000)],
            [new ProduzioneDto(2, 2026, false, 1000, 100, 5, 0)]);
        var indice = new IndiceBigotReportDto(true, null, 1173, "Prova", [], [],
            [new VignetoReportDto(1, "Vigneto 1", null, null, 20_000, 2000), new VignetoReportDto(2, "Escluso", null, null, 10_000, 2000)],
            [], [new RigaIndiceParametroDto(2026, 2, null, "SFE", null, null, null, null, null, 10)]);
        var difesa = new DifesaReportFineStagioneDto([new TrattamentoFineStagioneDto(1, new DateOnly(2026, 5, 1), 2026, 2, true, 12, "R1", 2)], [],
            [new RameVignetoAnnoDto(2026, 2, 1, 1, 1, 0)], DateTimeOffset.UtcNow);
        var dati = new ReportFineStagione2.DatiCaricati(new DatiFineStagione("Prova", 2026, null, campo, indice), ImpostazioniReport2.Predefinite,
            [new CensimentoEsca(2026, 2, 100, 5, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 2))], difesa);

        var senza = EsclusiReport2.Togli(dati, [2]);

        Assert.Equal([1], senza.Dati.Campo!.Vigneti.Select(v => v.IdVigneto));
        Assert.Equal([1], senza.Dati.Campo.Superfici.Keys);
        Assert.Single(senza.Dati.Campo.ScottatureRilievi);
        Assert.Empty(senza.Dati.Campo.Produzione);
        Assert.Equal([1], senza.Dati.Indice!.Vigneti.Select(v => v.Id));
        Assert.Empty(senza.Dati.Indice.Righe);
        Assert.Empty(senza.Difesa!.Trattamenti);
        Assert.Empty(senza.Difesa.Rame);
        Assert.Empty(senza.Censimenti!);
        Assert.Same(dati, EsclusiReport2.Togli(dati, [])); // nessuno escluso: niente cambia
    }
}
