using ProgettoMappe.Infrastructure.BilancioIdrico;
using ProgettoMappe.Infrastructure.Fenologia;
using Xunit;

namespace ProgettoMappe.BilancioIdrico.Tests;

/// <summary>
/// Task #500: il bilancio prende le fasi future dalla previsione di Mappe (#487) e ripiega sulla vista IA del 4g per i vigneti
/// che non l'hanno; i rilievi veri restano come prima.
/// </summary>
public class FasiPrevisteBilancioTests
{
    private static readonly DateOnly Da = new(2026, 1, 1);
    private static readonly DateOnly A = new(2026, 7, 10);
    private static readonly DateOnly UltimoRilievo = new(2026, 7, 1);

    private static PrevisioneFase Raggiunta(string fase, int bbch, DateOnly data) => new(fase, fase, bbch, "raggiunta", data, null, null, null, null, null);

    private static PrevisioneFase Prevista(string fase, int bbch, DateOnly data) => new(fase, fase, bbch, "prevista", null, data, 7, "ML", "A", 10);

    private static readonly PrevisioneFase[] FasiDel10 =
    [
        Raggiunta("G09", 9, new DateOnly(2026, 4, 5)), Raggiunta("F65", 65, new DateOnly(2026, 6, 3)),
        Prevista("I81", 81, new DateOnly(2026, 7, 5)), Prevista("M85", 85, new DateOnly(2026, 8, 4)), Prevista("V89", 89, new DateOnly(2026, 9, 10)),
    ];

    private static List<FenologiaGiorno> Storico(int idVigneto) =>
        [.. Enumerable.Range(1, 7).Select(m => new FenologiaGiorno(idVigneto, new DateOnly(2026, m, 1), m switch { < 4 => 0, 4 => 9, 5 => 57, 6 => 71, _ => 77 }))];

    private static RigaPrevisioneFenologia Riga(int idVigneto, PrevisioneFase fase) =>
        new(new DateOnly(2026, 7, 2), 5, new PrevisioneVigneto(idVigneto, 2026, new DateOnly(2026, 7, 2), "X", 1, 0, null, []), fase);

    [Fact]
    public void Giorni_LineaDallUltimoRilievoAllaFasePrevista_PoiDaFaseAFase_PoiSiTiene()
    {
        var giorni = FasiPrevisteBilancio.Giorni(10, (UltimoRilievo, 77), FasiDel10, Da, new DateOnly(2026, 9, 20))
            .ToDictionary(g => g.Data, g => g.Bbch);

        Assert.DoesNotContain(UltimoRilievo, giorni.Keys); // il giorno del rilievo resta al rilievo
        Assert.Equal(new DateOnly(2026, 7, 2), giorni.Keys.Min());
        Assert.All(giorni.Keys, d => Assert.Equal(FonteFenologia.Previsione,
            FasiPrevisteBilancio.Giorni(10, (UltimoRilievo, 77), FasiDel10, d, d).Single().Fonte));
        // Le fasi raggiunte prima dell'ultimo rilievo non contano: 77 il 1/7 → 81 il 5/7.
        Assert.Equal(78, giorni[new DateOnly(2026, 7, 2)]);
        Assert.Equal(79, giorni[new DateOnly(2026, 7, 3)]);
        Assert.Equal(81, giorni[new DateOnly(2026, 7, 5)]);
        Assert.Equal(83, giorni[new DateOnly(2026, 7, 20)]);
        Assert.Equal(85, giorni[new DateOnly(2026, 8, 4)]);
        Assert.Equal(89, giorni[new DateOnly(2026, 9, 10)]);
        Assert.Equal(89, giorni[new DateOnly(2026, 9, 20)]);
        // Mai all'indietro.
        var ordinati = giorni.OrderBy(g => g.Key).Select(g => g.Value).ToList();
        Assert.True(ordinati.Zip(ordinati.Skip(1)).All(c => c.First <= c.Second));
    }

    [Fact]
    public void Giorni_FaseFuoriOrdineOGiaSuperataDalRilievo_NonEntra()
    {
        PrevisioneFase[] fasi = [Prevista("I81", 81, new DateOnly(2026, 6, 20)), Prevista("M85", 85, new DateOnly(2026, 7, 31)),
            Prevista("V89", 89, new DateOnly(2026, 7, 20))];

        var giorni = FasiPrevisteBilancio.Giorni(10, (UltimoRilievo, 79), fasi, Da, new DateOnly(2026, 8, 10)).ToDictionary(g => g.Data, g => g.Bbch);

        // L'invaiatura prevista il 20/6 è già passata: si va dal 79 del rilievo a 85 il 31/7; la vendemmia prima di 85 si scarta.
        Assert.Equal(79, giorni[new DateOnly(2026, 7, 2)]);
        Assert.Equal(85, giorni[new DateOnly(2026, 7, 31)]);
        Assert.Equal(85, giorni[new DateOnly(2026, 8, 10)]);
    }

    [Fact]
    public void Ripiego_PerVigneto_SoloDoveManca_LaPrevisioneDiMappe()
    {
        var storico = Storico(10).Concat(Storico(20)).Concat(Storico(30)).ToList();
        var nuove = FasiDel10.Select(f => Riga(10, f))
            // Vigneto 20: solo fasi raggiunte, niente prevista (punto meteo senza climatologia) → ripiego.
            .Concat([Riga(20, Raggiunta("G09", 9, new DateOnly(2026, 4, 3)))])
            .ToList();
        var vecchia = new[] { 10, 20 }.SelectMany(v => Enumerable.Range(2, 9).Select(g => new FenologiaGiorno(v, new DateOnly(2026, 7, g), 75, FonteFenologia.Previsione))).ToList();

        var daMappe = FasiPrevisteBilancio.DaMappe(storico, nuove, Da, A);
        var (giorni, fonti) = FasiPrevisteBilancio.Unisci([10, 20, 30, 40], storico, daMappe, new DateOnly(2026, 7, 2), vecchia);

        Assert.Equal([10], daMappe.Keys);
        Assert.Equal(new FasiPrevisteVigneto(10, FasiPrevisteBilancio.Mappe, new DateOnly(2026, 7, 2), UltimoRilievo), fonti[0]);
        Assert.Equal(new FasiPrevisteVigneto(20, FasiPrevisteBilancio.FourGrapes, null, UltimoRilievo), fonti[1]);
        Assert.Equal(new FasiPrevisteVigneto(30, FasiPrevisteBilancio.Nessuna, null, UltimoRilievo), fonti[2]);
        Assert.Equal(new FasiPrevisteVigneto(40, FasiPrevisteBilancio.Nessuna, null, null), fonti[3]);
        // Il vecchio modello non entra mai dove c'è la previsione di Mappe.
        Assert.DoesNotContain(giorni, g => g.IdVigneto == 10 && g.Bbch == 75);
        Assert.Equal(78, giorni.Single(g => g.IdVigneto == 10 && g.Data == new DateOnly(2026, 7, 2)).Bbch);
        Assert.All(giorni.Where(g => g.IdVigneto == 20), g => Assert.Equal(75, g.Bbch));
        Assert.DoesNotContain(giorni, g => g.IdVigneto is 30 or 40);
    }

    [Fact]
    public void Utilizzabile_StagioneFinita_ConTutteLeFasiRaggiunte()
    {
        Assert.True(FasiPrevisteBilancio.Utilizzabile([Raggiunta("G09", 9, Da), Raggiunta("V89", 89, A)]));
        Assert.False(FasiPrevisteBilancio.Utilizzabile([]));
        Assert.False(FasiPrevisteBilancio.Utilizzabile([Raggiunta("G09", 9, Da), new PrevisioneFase("F65", "F65", 65, "nessuna", null, null, null, null, null, null)]));
    }

    /// <summary>
    /// Parità sul passato: fino all'ultimo rilievo il bilancio è identico con la previsione vecchia o con quella nuova (i rilievi
    /// restano come oggi); dopo cambia solo per la fase.
    /// </summary>
    [Fact]
    public void Parita_FinoAllUltimoRilievo_IlBilancioNonCambia()
    {
        var storico = Storico(10);
        var vecchia = Enumerable.Range(2, 9).Select(g => new FenologiaGiorno(10, new DateOnly(2026, 7, g), 75, FonteFenologia.Previsione)).ToList();
        var nuova = FasiPrevisteBilancio.DaMappe(storico, FasiDel10.Select(f => Riga(10, f)), Da, A)[10];

        var prima = Calcola(storico.Concat(vecchia).ToList());
        var dopo = Calcola(storico.Concat(nuova).ToList());

        Assert.Equal(prima.Count, dopo.Count);
        foreach (var (p, d) in prima.Zip(dopo).Where(c => c.First.Data <= UltimoRilievo))
            Assert.Equal(p with { Settori = [] }, d with { Settori = [] });
        Assert.Equal(75, prima.Single(r => r.Data == new DateOnly(2026, 7, 3)).Bbch);
        Assert.Equal(79, dopo.Single(r => r.Data == new DateOnly(2026, 7, 3)).Bbch);
    }

    private static List<RisultatoVignetoGiorno> Calcola(List<FenologiaGiorno> fenologia)
    {
        var giorni = Enumerable.Range(0, A.DayNumber - Da.DayNumber + 1).Select(Da.AddDays).ToList();
        var campo = new DatiCampoBilancio
        {
            IdEnte = 5,
            Vigneti = [new VignetoCampo(10, true, 2.5, 10_000)],
            Meteo = giorni.Select(d => new MeteoGiorno(d, d.Month >= 5 ? 6 : 1, d.Month >= 5 ? 0 : 3)).ToList(),
            Fenologia = fenologia,
            AnalisiSuolo = [new AnalisiSuolo(10, new DateOnly(2025, 3, 1), 150, 1, 10)],
            Radici = [new RilievoRadici(10, new DateOnly(2025, 3, 1), 1, 0.8)],
        };
        var conf = new ConfigurazioneAzienda { IdEnte = 5, Stili = [new StileVinoVigneto(10, 1, new DateOnly(2020, 1, 1), null)] };
        var ingressi = ComposizioneIngressi.Componi(campo, conf, Da, A);
        return MotoreBilancio.Calcola(ingressi, ComposizioneIngressi.Parametri(conf, Parametri.ComeMatteo)).Vigneti
            .OrderBy(r => r.Data).ToList();
    }

    [Fact]
    public async Task Archivio_UltimoGiornoDellAzienda_NellaStagione()
    {
        var file = Path.Combine(Path.GetTempPath(), $"fenologia-{Guid.NewGuid():N}.db");
        var archivio = new ArchivioPrevisioniFenologia(file);
        Assert.Null(await archivio.UltimoGiornoAsync(5, Da, A, default));

        foreach (var giorno in new[] { new DateOnly(2025, 12, 30), new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 2) })
            await archivio.SalvaAsync(giorno, "p", [new CalcoloFenologia.Riga(5, new PrevisioneVigneto(10, giorno.Year, giorno, "X", 1, 0, null, FasiDel10))],
                default);

        Assert.Equal(new DateOnly(2026, 7, 2), await archivio.UltimoGiornoAsync(5, Da, A, default));
        Assert.Equal(new DateOnly(2026, 7, 1), await archivio.UltimoGiornoAsync(5, Da, new DateOnly(2026, 7, 1), default));
        Assert.Equal(new DateOnly(2025, 12, 30), await archivio.UltimoGiornoAsync(5, new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31), default));
        Assert.Null(await archivio.UltimoGiornoAsync(6, Da, A, default));
        Assert.Equal(5, (await archivio.AziendaAsync(5, new DateOnly(2026, 7, 2), default)).Count);
        File.Delete(file);
    }
}
