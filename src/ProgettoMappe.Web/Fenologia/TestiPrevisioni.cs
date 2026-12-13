using System.Globalization;
using ProgettoMappe.Contracts;

namespace ProgettoMappe.Web.Fenologia;

/// <summary>Testi della pagina delle previsioni delle fasi (task #487).</summary>
public static class TestiPrevisioni
{
    private static readonly CultureInfo It = CultureInfo.GetCultureInfo("it-IT");

    /// <summary>Le fasi mostrate in pagina (la vendemmia è una decisione dell'azienda: resta nei dati, non nella tabella).</summary>
    public static readonly string[] FasiInPagina = ["G09", "F65", "I81", "M85"];

    public static string Data(DateOnly d) => d.ToString("d MMM", It);

    /// <summary>«12 apr ± 5 gg», «raggiunta il 6 mag», «—» se non prevedibile.</summary>
    public static string Cella(PrevisioneFaseDto? f) => f switch
    {
        null => "—",
        { Stato: "raggiunta", DataRaggiunta: { } d } => $"raggiunta il {Data(d)}",
        { Stato: "prevista", DataPrevista: { } d, Forbice: { } fb } => $"{Data(d)} ± {fb} gg",
        { Stato: "prevista", DataPrevista: { } d } => Data(d),
        _ => "—",
    };

    /// <summary>Classe CSS della cella: raggiunta, vicina (entro 14 giorni), prevista, non prevedibile.</summary>
    public static string Classe(PrevisioneFaseDto? f) => f switch
    {
        { Stato: "raggiunta" } => "fp-raggiunta",
        { Stato: "prevista", GiorniMancano: <= 14 } => "fp-vicina",
        { Stato: "prevista" } => "fp-prevista",
        _ => "fp-nessuna",
    };

    /// <summary>Come è stata fatta la previsione, in parole semplici (per il title della cella).</summary>
    public static string? Metodo(PrevisioneFaseDto? f) => f?.Metodo switch
    {
        "ML in stagione" => "Modello in stagione: meteo, rilievi dell'anno e storico degli altri anni",
        "GDD+ML" => "Somma termica del vitigno con la media degli altri anni (troppo presto per il modello in stagione)",
        "RILIEVO" => "Dall'ultimo rilievo BBCH, con la somma termica che manca",
        "PRECEDENTE" => "Dalla fase precedente già raggiunta, con la somma termica che manca",
        "rilievi" => "Data stimata fra il rilievo prima e quello dopo la soglia",
        "primo rilievo oltre la soglia" => "Già raggiunta al primo rilievo: la data esatta non si conosce",
        _ => null,
    };

    /// <summary>La prossima fase non ancora raggiunta del vigneto (per ordinare: chi arriva prima sta in cima).</summary>
    public static PrevisioneFaseDto? Prossima(PrevisioneVignetoDto v) =>
        v.Fasi.FirstOrDefault(f => f.Stato == "prevista" && FasiInPagina.Contains(f.Fase));

    /// <summary>La storia di una fase: un punto per giorno, solo i giorni in cui la data prevista o la forbice cambia.</summary>
    public static IReadOnlyList<StoriaPrevisioneDto> Cambi(IEnumerable<StoriaPrevisioneDto> storia, string fase)
    {
        var cambi = new List<StoriaPrevisioneDto>();
        foreach (var s in storia.Where(s => s.Fase == fase).OrderBy(s => s.Giorno))
            if (cambi.Count == 0 || cambi[^1].DataPrevista != s.DataPrevista || cambi[^1].Forbice != s.Forbice
                || cambi[^1].Stato != s.Stato)
                cambi.Add(s);
        return cambi;
    }

    public static string Giorno(DateOnly d) => d.ToString("ddd d MMMM yyyy", It);
}
