using System.Globalization;
using ProgettoMappe.Contracts;
using ProgettoMappe.Web.ReportFineStagione;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>
/// Slide 17 «Eventi estremi» precaricata dai dati (task #513, pezzo E; Giovanni 16/12: «grandine dai rilievi, gelate dagli
/// abbassamenti termici, piogge intense dal meteo; il consulente completa»). Le soglie sono una proposta da decidere con Giovanni.
/// </summary>
public static partial class SlideAutomatiche2
{
    /// <summary>Gelata: minima a questa temperatura o sotto, dal germogliamento al 31 maggio.</summary>
    public const double SogliaGelata = -1;
    /// <summary>Pioggia intensa: almeno questi mm in un giorno, da aprile a ottobre.</summary>
    public const double SogliaPioggiaIntensa = 40;
    /// <summary>Ondata di calore: almeno questi giorni di fila con massima di 35 °C o più.</summary>
    public const int GiorniOndataCalore = 3;
    /// <summary>Siccità: almeno questi giorni di fila senza pioggia (meno di 1 mm) fra giugno e agosto.</summary>
    public const int GiorniSiccita = 20;

    /// <summary>Un evento trovato nei dati: titolo breve, quando e il racconto.</summary>
    public sealed record EventoEstremo(DateOnly Data, string Tipo, string Quando, string Testo);

    /// <summary>Gli eventi della stagione dal meteo giornaliero (clima) e dai rilievi di grandine, in ordine di data.</summary>
    public static IReadOnlyList<EventoEstremo> EventiEstremi(Clima? c, CampoReportFineStagioneDto? campo, int annata)
    {
        var eventi = new List<EventoEstremo>();
        var giorni = (c?.Giorni ?? []).Where(g => g.Data.Year == annata).OrderBy(g => g.Data).ToList();
        string D(DateOnly d) => d.ToString("d/MM", It);

        // Gelate dopo il germogliamento (giorno medio della fase 1 dei vigneti, altrimenti 1 aprile).
        var germ = (campo?.Sanita?.Fasi ?? []).Where(f => f.Anno == annata && f.Fase == 1).Select(f => f.Giorno).DefaultIfEmpty(0).Average();
        var daGerm = germ is >= 1 and <= 366 ? new DateOnly(annata, 1, 1).AddDays((int)Math.Round(germ) - 1) : new DateOnly(annata, 4, 1);
        foreach (var g in giorni.Where(g => g.Data >= daGerm && g.Data <= new DateOnly(annata, 5, 31) && g.TMin <= SogliaGelata))
            eventi.Add(new(g.Data, "Gelata", D(g.Data), $"Minima di {N(g.TMin!.Value, 1)}&nbsp;°C dopo il germogliamento ({D(daGerm)})."));

        // Piogge intense, con il posto fra tutti i giorni della serie.
        var tutteLePiogge = (c?.Giorni ?? []).Select(g => g.Pioggia).OfType<double>().ToList();
        foreach (var g in giorni.Where(g => g.Data.Month is >= 4 and <= 10 && g.Pioggia >= SogliaPioggiaIntensa))
        {
            var posto = tutteLePiogge.Count(p => p > g.Pioggia) + 1;
            eventi.Add(new(g.Data, "Pioggia intensa", D(g.Data),
                $"{N(g.Pioggia!.Value)}&nbsp;mm in un giorno{(posto <= 10 ? $", il {posto}° valore più alto dal {c!.Tutte[0].Anno}" : "")}."));
        }

        // Ondate di calore e siccità: sequenze di giorni.
        foreach (var (da, a) in Sequenze(giorni.Where(g => g.Data.Month is >= 6 and <= 9).ToList(), g => g.TMax >= 35).Where(s => s.A.DayNumber - s.Da.DayNumber + 1 >= GiorniOndataCalore))
            eventi.Add(new(da, "Ondata di calore", $"dal {D(da)} al {D(a)}", $"{a.DayNumber - da.DayNumber + 1} giorni di fila con massima di almeno 35&nbsp;°C."));
        if (Sequenze(giorni.Where(g => g.Data.Month is >= 6 and <= 8).ToList(), g => (g.Pioggia ?? 0) < 1)
                .Where(s => s.A.DayNumber - s.Da.DayNumber + 1 >= GiorniSiccita).OrderByDescending(s => s.A.DayNumber - s.Da.DayNumber).FirstOrDefault() is { Da: var sd, A: var sa } && sa != default)
            eventi.Add(new(sd, "Siccità", $"dal {D(sd)} al {D(sa)}", $"{sa.DayNumber - sd.DayNumber + 1} giorni di fila senza pioggia."));

        // Grandine dai rilievi (tipo che si chiama «grandine»): vigneti colpiti e danno più alto (diffusione × intensità).
        var tipiGrandine = (campo?.Sanita?.NomiTipi ?? new Dictionary<int, string>())
            .Where(t => t.Value.Contains("GRANDIN", StringComparison.OrdinalIgnoreCase)).Select(t => t.Key).ToHashSet();
        foreach (var giorno in (campo?.Rilievi ?? []).Where(r => r.Anno == annata && tipiGrandine.Contains(r.TipoRilievo))
                     .GroupBy(r => DateOnly.FromDateTime(r.Data)).OrderBy(g => g.Key))
        {
            var vigneti = giorno.Select(r => r.IdVigneto).Distinct().Count();
            var danno = giorno.Where(r => r.PercDiffusione is not null && r.PercIntensita is not null)
                .Select(r => r.PercDiffusione!.Value * r.PercIntensita!.Value / 100).DefaultIfEmpty(-1).Max();
            eventi.Add(new(giorno.Key, "Grandine", D(giorno.Key),
                $"Rilevata in {vigneti} {(vigneti == 1 ? "vigneto" : "vigneti")}{(danno >= 0 ? $", danno sul grappolo fino al {N(danno, 1)}% (diffusione × intensità)" : "")}."));
        }
        return eventi.OrderBy(e => e.Data).ToList();
    }

    private static IEnumerable<(DateOnly Da, DateOnly A)> Sequenze(IReadOnlyList<GiornoClima> giorni, Func<GiornoClima, bool> vale)
    {
        // Una sequenza si chiude a un giorno che non vale o a un buco nei dati.
        DateOnly? da = null, ultimo = null;
        foreach (var g in giorni)
        {
            var contiguo = ultimo is { } u && g.Data.DayNumber == u.DayNumber + 1;
            if (da is { } d && (!contiguo || !vale(g)))
            {
                yield return (d, ultimo!.Value);
                da = null;
            }
            if (vale(g) && da is null)
                da = g.Data;
            ultimo = g.Data;
        }
        if (da is { } fine)
            yield return (fine, ultimo!.Value);
    }

    /// <summary>Slide 17: gli eventi estremi trovati nei dati (al massimo 4, i primi in ordine di data), la foto la mette il consulente.</summary>
    public static SlidePronta? EventiEstremiSlide(Clima? c, CampoReportFineStagioneDto? campo, int annata)
    {
        var eventi = EventiEstremi(c, campo, annata);
        if (eventi.Count == 0)
            return null;
        var mostrati = eventi.Take(4).ToList();
        var riquadri = string.Join("\n", mostrati.Select(e =>
            $"      <div class=\"riquadro\"><div class=\"etichetta\">{H(e.Tipo)} · {e.Quando}</div><p>{e.Testo}</p></div>"));
        var altri = eventi.Count > mostrati.Count ? $"<p class=\"minore\">Altri {eventi.Count - mostrati.Count} eventi nei dati: vedi le note.</p>" : "";
        var corpo = "  <div class=\"sezione\">Osservare · eventi estremi</div>\n" + $"  <h1>Gli eventi estremi del {annata}</h1>\n" +
            "  <div class=\"corpo\" style=\"gap:36px\">\n" +
            "    <figure class=\"foto segnaposto\" style=\"flex:1\"><figcaption>[Foto del danno, data e vigneto]</figcaption></figure>\n" +
            "    <div class=\"riquadri\" style=\"flex:1.3;grid-template-columns:1fr;gap:16px;align-content:center\">\n" + riquadri + "\n" + altri + "\n    </div>\n  </div>";
        var fonte = SenzaElaborazione(c?.Fonte ?? "Meteo 4Grapes") + "; rilievi di grandine 4Grapes. Elaborazione Perleuve con Mappe";
        var nota = "Eventi trovati da Mappe nei dati: gelate (minima ≤ " + N(SogliaGelata) + " °C dopo il germogliamento), piogge di almeno " +
                   N(SogliaPioggiaIntensa) + " mm in un giorno, almeno " + GiorniOndataCalore + " giorni di fila con massima ≥ 35 °C, almeno " +
                   GiorniSiccita + " giorni senza pioggia fra giugno e agosto, rilievi di grandine. Soglie da decidere con Giovanni. Il consulente " +
                   "completa con quello che i dati non vedono, il danno e gli interventi." +
                   (eventi.Count > mostrati.Count ? " Tutti gli eventi: " + string.Join("; ", eventi.Select(e => $"{e.Tipo} {e.Quando}")) + "." : "");
        return new(17, Sezione(17, "slide", corpo, fonte, nota), new Dictionary<string, object>(), fonte);
    }
}
