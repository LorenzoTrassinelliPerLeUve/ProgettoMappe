using Microsoft.Extensions.Configuration;
using ProgettoMappe.Web.Esperienze;

namespace ProgettoMappe.Web.Report;

/// <summary>
/// Quali report si vedono nei menù (task #502): <c>Report:VociVisibili</c> del Web, un elenco di indirizzi. Una voce senza «?»
/// vale per la pagina e le sue sotto-pagine (<c>/indice-bigot</c> → anche <c>/indice-bigot/obiettivi</c>), una con «?» per
/// gli indirizzi che cominciano così (<c>/report/prepara?report=ib</c>). Elenco vuoto o con «*» = tutto visibile.
/// Nasconde soltanto: le pagine, i file (PDF/PPTX) e <c>/api-boss</c> restano raggiungibili dal loro indirizzo.
/// Vale nella tendina e nella pagina «Report» (tutte le voci, anche i dati) e nei menù delle esperienze (solo le pagine dei
/// report: <c>/report…</c> e <c>/indice-bigot…</c>). La pagina <c>/report</c> resta sempre.
/// </summary>
public sealed class VisibilitaReport
{
    public const string Chiave = "Report:VociVisibili";

    private readonly IReadOnlyList<string> _visibili;

    public VisibilitaReport(IEnumerable<string>? visibili)
    {
        var elenco = (visibili ?? []).Select(v => v.Trim()).Where(v => v.Length > 0).ToList();
        _visibili = elenco.Contains("*") ? [] : elenco;
    }

    public static VisibilitaReport Da(IConfiguration configurazione) =>
        new(configurazione.GetSection(Chiave).Get<string[]>());

    /// <summary>Tutto visibile: nessun filtro.</summary>
    public static VisibilitaReport Tutti { get; } = new(null);

    public bool Filtra => _visibili.Count > 0;

    /// <summary>Vero se l'indirizzo è nell'elenco (o non c'è filtro). <c>/report</c> è sempre visibile.</summary>
    public bool Visibile(string indirizzo)
    {
        if (!Filtra) return true;
        var percorso = indirizzo.Split('?', '#')[0].TrimEnd('/');
        if (percorso.Equals(MenuReport.Percorso, StringComparison.OrdinalIgnoreCase)) return true;
        return _visibili.Any(v => v.Contains('?')
            ? indirizzo.StartsWith(v, StringComparison.OrdinalIgnoreCase)
            : percorso.Equals(v.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)
              || percorso.StartsWith(v.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Una voce delle esperienze: nascosta solo se è la pagina di un report fuori dall'elenco.</summary>
    public bool Visibile(VoceEsperienza voce) =>
        voce.Fuori is not { } fuori || !PaginaDiReport(fuori) || Visibile(fuori);

    /// <summary>I gruppi del menù Report con le sole voci visibili (le «in arrivo» spariscono se c'è un filtro); i gruppi vuoti spariscono.</summary>
    public IReadOnlyList<GruppoReport> Gruppi(IEnumerable<GruppoReport> gruppi) =>
        gruppi.Select(g => g with { Voci = g.Voci.Where(v => v.Pronta ? Visibile(v.Indirizzo!) : !Filtra).ToList() })
            .Where(g => g.Voci.Count > 0)
            .ToList();

    private static bool PaginaDiReport(string indirizzo) =>
        indirizzo.StartsWith("/report", StringComparison.OrdinalIgnoreCase)
        || indirizzo.StartsWith("/indice-bigot", StringComparison.OrdinalIgnoreCase);
}
