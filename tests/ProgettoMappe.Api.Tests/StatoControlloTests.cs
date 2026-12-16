using ProgettoMappe.Contracts;
using ProgettoMappe.Web.IndiceBigot;
using Xunit;

namespace ProgettoMappe.Api.Tests;

/// <summary>Task #505: stato dei vigneti nella pagina «Analisi e controllo dell'indice» (gravità, riquadri, avvisi sistemati, passi).</summary>
public class StatoControlloTests
{
    private static readonly DateTimeOffset Adesso = DateTimeOffset.UtcNow;

    private static RigaIndiceParametroDto Riga(int vigneto, string parametro, double valore, double? punteggio = null) =>
        new(2025, vigneto, null, parametro, null, null, null, valore, null,
            punteggio ?? ControlloIndice.Equazione(parametro)!.Punteggio(valore));

    /// <summary>I 9 parametri con valori plausibili, salvo quelli in <paramref name="senza"/>.</summary>
    private static IEnumerable<RigaIndiceParametroDto> Completo(int vigneto, params string[] senza)
    {
        var valori = new Dictionary<string, double>
        {
            ["VIGORIA"] = 5, ["MORFOLOGIA"] = 3, ["SFE"] = 2, ["PRODUZIONE"] = 1.5, ["SFEKg"] = 1.4,
            ["REGIME IDRICO"] = 2, ["AMPELOPATIE"] = 10, ["BIODIVERSITA"] = 4, ["ETA VIGNETO"] = 2,
        };
        return valori.Where(kv => !senza.Contains(kv.Key)).Select(kv => Riga(vigneto, kv.Key, kv.Value));
    }

    private static CorrezioneIndiceDto Correzione(int vigneto, string parametro, double? valore, int anno = 2025, int versione = 1) =>
        new(7, vigneto, anno, parametro, valore, "motivo", versione, "consulente", Adesso);

    private static IReadOnlyList<StatoVignetoControllo> Stati(IEnumerable<RigaIndiceParametroDto> righe, IReadOnlyList<AvvisoQualita> avvisi,
        params CorrezioneIndiceDto[] correzioni)
    {
        var nomi = new Dictionary<int, string> { [1] = "Alfa", [2] = "Beta", [3] = "Gamma", [4] = "Delta" };
        return StatoControllo.Vigneti(ControlloIndice.Vigneti(righe.ToList(), 2025, correzioni, nomi), avvisi);
    }

    private static AvvisoQualita Avviso(int vigneto, TipoAvvisoQualita tipo) =>
        new(vigneto, tipo, "dettaglio", tipo == TipoAvvisoQualita.StressIdrico ? ["REGIME IDRICO"] : ["PRODUZIONE", "SFEKg"]);

    [Fact]
    public void Vigneti_OrdinatiPerGravita_RossoGialloVerde()
    {
        var righe = Completo(1).Concat(Completo(2, "REGIME IDRICO", "BIODIVERSITA")).Concat(Completo(3)).Concat(Completo(4, "MORFOLOGIA"));
        var stati = Stati(righe, [Avviso(3, TipoAvvisoQualita.Produzione)]);

        // Prima i dati mancanti (i più incompleti in cima), poi da guardare, poi ok.
        Assert.Equal(["Beta", "Delta", "Gamma", "Alfa"], stati.Select(s => s.Vigneto.Nome));
        Assert.Equal([GravitaControllo.Mancano, GravitaControllo.Mancano, GravitaControllo.DaGuardare, GravitaControllo.Ok],
            stati.Select(s => s.Gravita));
        Assert.Equal(2, stati[0].ParametriMancanti);
    }

    [Fact]
    public void Riquadri_FiltranoComeDetto()
    {
        var righe = Completo(1).Concat(Completo(2, "BIODIVERSITA")).Concat(Completo(3)).Concat(Completo(4));
        var stati = Stati(righe,
            [Avviso(3, TipoAvvisoQualita.Produzione), Avviso(4, TipoAvvisoQualita.StressIdrico)],
            Correzione(1, "AMPELOPATIE", 100));

        string[] Nel(FiltroControllo f) => stati.Where(s => StatoControllo.Nel(s, f)).Select(s => s.Vigneto.Nome).Order().ToArray();
        Assert.Equal(["Alfa", "Beta", "Delta", "Gamma"], Nel(FiltroControllo.Tutti));
        Assert.Equal(["Alfa"], Nel(FiltroControllo.TuttoOk));
        Assert.Equal(["Beta", "Delta"], Nel(FiltroControllo.Incompleti));
        Assert.Equal(["Gamma"], Nel(FiltroControllo.Stimati));
        Assert.Equal(["Alfa"], Nel(FiltroControllo.Corretti));
        Assert.Empty(Nel(FiltroControllo.Differenze));
    }

    [Fact]
    public void Differenze_DoppioCalcoloCheNonTorna_DaGuardare()
    {
        var righe = Completo(1, "SFE").Append(Riga(1, "SFE", 2, punteggio: 1));
        var s = Assert.Single(Stati(righe, []));
        Assert.Equal(GravitaControllo.DaGuardare, s.Gravita);
        Assert.True(StatoControllo.Nel(s, FiltroControllo.Differenze));
    }

    [Fact]
    public void Avviso_SistematoDallaCorrezioneDelParametro_DiventaVerde()
    {
        var avvisi = new[] { Avviso(1, TipoAvvisoQualita.StressIdrico), Avviso(1, TipoAvvisoQualita.Produzione) };

        var prima = Assert.Single(Stati(Completo(1), avvisi));
        Assert.Equal(GravitaControllo.DaGuardare, prima.Gravita);
        Assert.Equal(1, StatoControllo.Passo([prima]));

        var dopo = Assert.Single(Stati(Completo(1), avvisi, Correzione(1, "REGIME IDRICO", 3), Correzione(1, "PRODUZIONE", 1.8)));
        Assert.Empty(dopo.Aperti);
        Assert.Equal(2, dopo.Sistemati.Count);
        Assert.Equal(GravitaControllo.Ok, dopo.Gravita);
        Assert.NotNull(dopo.Effetto);
        Assert.Equal(3, StatoControllo.Passo([dopo]));
    }

    [Fact]
    public void Correzione_Tolta_NonContaComeCorretto()
    {
        var s = Assert.Single(Stati(Completo(1), [], Correzione(1, "AMPELOPATIE", null, versione: 2)));
        Assert.False(s.Vigneto.Corretto);
        Assert.Null(s.Effetto);
        Assert.Equal(GravitaControllo.Ok, s.Gravita);
    }

    [Fact]
    public void ParametroRicostruito_TogliIlRosso()
    {
        var prima = Assert.Single(Stati(Completo(1, "BIODIVERSITA"), []));
        Assert.Equal(GravitaControllo.Mancano, prima.Gravita);
        var dopo = Assert.Single(Stati(Completo(1, "BIODIVERSITA"), [], Correzione(1, "BIODIVERSITA", 3)));
        Assert.Equal(GravitaControllo.Ok, dopo.Gravita);
        Assert.True(dopo.Effetto > 0);
        Assert.Equal(2, StatoControllo.Passo([dopo, prima]));
    }

    [Fact]
    public void CorrezioneDellAnnoPrima_DaConfermare()
    {
        var s = Assert.Single(Stati(Completo(1), [], Correzione(1, "AMPELOPATIE", 100, anno: 2024)));
        Assert.Equal(1, s.DaConfermare);
        Assert.Equal(GravitaControllo.DaGuardare, s.Gravita);
    }

    [Theory]
    [InlineData(null, FiltroControllo.Tutti)]
    [InlineData("stimati", FiltroControllo.Stimati)]
    [InlineData("TuttoOk", FiltroControllo.TuttoOk)]
    [InlineData("boh", FiltroControllo.Tutti)]
    [InlineData("99", FiltroControllo.Tutti)]
    public void Filtro_DallIndirizzo(string? testo, FiltroControllo atteso)
    {
        Assert.Equal(atteso, StatoControllo.Filtro(testo));
        Assert.Equal(atteso, StatoControllo.Filtro(StatoControllo.Chiave(atteso)));
    }

    [Fact]
    public void Avvisi_HannoSpiegazioneECosaFare_InParoleSemplici()
    {
        foreach (var tipo in Enum.GetValues<TipoAvvisoQualita>())
        {
            Assert.False(string.IsNullOrWhiteSpace(StatoControllo.Spiegazione(tipo)));
            Assert.False(string.IsNullOrWhiteSpace(StatoControllo.CosaFare(tipo)));
            // «Fino alla vendemmia» non si capiva (task #505).
            Assert.DoesNotContain("Fino alla", QualitaIndice.Nome(tipo));
        }
        Assert.Contains("BBCH 89", StatoControllo.Spiegazione(TipoAvvisoQualita.Vendemmia));
        Assert.Contains("vendemmie", StatoControllo.CosaFare(TipoAvvisoQualita.Vendemmia));
        // I punti massimi sommano a 100.
        Assert.Equal(100, CalcoloIndiceBigot.Parametri.Sum(StatoControllo.PuntiMassimi), 6);
    }
}
