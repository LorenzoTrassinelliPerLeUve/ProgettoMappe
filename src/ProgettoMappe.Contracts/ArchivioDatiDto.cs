using System.Globalization;
using System.Text.RegularExpressions;

namespace ProgettoMappe.Contracts;

/// <summary>
/// Un dato dell'archivio provvisorio di Mappe (task #511): la base di conoscenza dei dati che non stanno nel 4g (correzioni a
/// mano, ricostruzioni, vendemmie reali, uva sana, conferme, testi del consulente). Chiave = azienda, vigneto (0 = tutta
/// l'azienda), annata, parametro, periodo («» = l'annata, «S27» = settimana, «2026-07-15» = giorno). Mai cancellato: un dato nuovo
/// con la stessa chiave sostituisce il precedente, che resta nello storico con <see cref="Stato"/> «sostituito». Valore e testo
/// vuoti = dato tolto (vale di nuovo quello del database). <see cref="Id"/> 0 = correzione della pagina di controllo salvata
/// prima dell'archivio (tabella <c>correzioni_indice</c>).
/// </summary>
public sealed record DatoArchivioDto(long Id, int IdEnte, int IdVigneto, int Anno, string Parametro, string Periodo, double? Valore,
    string? Testo, string Tipo, string Fonte, string Motivo, string Autore, string Via, string Invio, DateTimeOffset CreatoIl, string Stato);

/// <summary>Un dato da scrivere. Tipo e fonte, se mancano, vengono dall'invio (<see cref="InvioArchivioDto"/>).</summary>
public sealed record NuovoDatoArchivioDto(int IdEnte, int? IdVigneto, int Anno, string? Parametro, string? Periodo, double? Valore,
    string? Testo, string? Tipo, string? Fonte, string? Motivo);

/// <summary>Import in blocco: idempotente (un dato uguale all'ultimo della sua chiave non si riscrive).</summary>
public sealed record InvioArchivioDto(IReadOnlyList<NuovoDatoArchivioDto>? Dati, string? Tipo = null, string? Fonte = null);

/// <summary>Esito di una riga: <c>entrato</c>, <c>invariato</c> (già uguale nell'archivio) o <c>scartato</c> (con il motivo).</summary>
public sealed record EsitoDatoArchivioDto(int Riga, string Esito, string? Motivo, long? Id);

public sealed record EsitoInvioArchivioDto(string Invio, bool Prova, int Entrati, int Invariati, int Scartati,
    IReadOnlyList<EsitoDatoArchivioDto> Righe);

public static partial class ArchivioDati
{
    public const string Rilevato = "rilevato";
    public const string Ricostruito = "ricostruito";
    public const string Forzato = "forzato";
    public const string DaConfermare = "da_confermare";

    public static readonly IReadOnlyList<string> Tipi = [Rilevato, Ricostruito, Forzato, DaConfermare];

    public const string FontePaginaMappe = "pagina_mappe";

    /// <summary>Le fonti ammesse, con il nome da mostrare.</summary>
    public static readonly IReadOnlyDictionary<string, string> Fonti = new Dictionary<string, string>
    {
        [FontePaginaMappe] = "pagina di Mappe",
        ["agente_giovanni"] = "agente di Giovanni",
        ["pagina_satta"] = "pagina Satta del boss",
        ["excel_azienda"] = "Excel dell'azienda",
    };

    public const string Attivo = "attivo";
    public const string Sostituito = "sostituito";

    public const int MassimoDati = 5000;
    public const int TestoMassimo = 500;
    public const int ParametroMassimo = 60;

    public const string Entrato = "entrato";
    public const string Invariato = "invariato";
    public const string Scartato = "scartato";

    public static string? NormalizzaTipo(string? tipo)
    {
        var t = (tipo ?? "").Trim().ToLowerInvariant().Replace(' ', '_');
        return Tipi.Contains(t) ? t : null;
    }

    public static string? NormalizzaFonte(string? fonte)
    {
        var f = (fonte ?? "").Trim().ToLowerInvariant().Replace(' ', '_');
        return Fonti.ContainsKey(f) ? f : null;
    }

    /// <summary>I nove parametri dell'indice col nome di 4Grapes; gli altri come sono scritti (senza spazi ai bordi).</summary>
    public static string NormalizzaParametro(string parametro) => CorrezioniIndice.Normalizza(parametro) ?? parametro.Trim();

    /// <summary>«» (l'annata), «S1»…«S53» (settimana, scritta «S07») o un giorno «AAAA-MM-GG»; null se non valido.</summary>
    public static string? NormalizzaPeriodo(string? periodo)
    {
        var p = (periodo ?? "").Trim();
        if (p.Length == 0)
            return "";
        if (Settimana().Match(p) is { Success: true } s && int.Parse(s.Groups[1].Value, CultureInfo.InvariantCulture) is >= 1 and <= 53 and var n)
            return "S" + n.ToString("00", CultureInfo.InvariantCulture);
        return DateOnly.TryParseExact(p, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : null;
    }

    /// <summary>Chiave di un dato: due dati con la stessa chiave sono versioni dello stesso dato.</summary>
    public static (int IdVigneto, int Anno, string Parametro, string Periodo) Chiave(DatoArchivioDto d) =>
        (d.IdVigneto, d.Anno, d.Parametro.ToUpperInvariant(), d.Periodo);

    /// <summary>
    /// Controlla e normalizza un dato (tipo e fonte dell'invio se mancano). Null + il motivo se non va. Per i nove parametri
    /// dell'indice sull'annata valgono le regole della pagina di controllo: vigneto, scala della pagina, motivo se c'è un valore.
    /// </summary>
    public static (NuovoDatoArchivioDto? Dato, string? Errore) Controlla(NuovoDatoArchivioDto d, string? tipoInvio, string? fonteInvio)
    {
        if (d.IdEnte <= 0)
            return (null, "Manca l'azienda (idEnte).");
        if (d.IdVigneto is < 0)
            return (null, "idVigneto non valido (0 o assente = tutta l'azienda).");
        if (d.Anno is < ObiettiviBigot.AnnoDa or > ObiettiviBigot.AnnoA)
            return (null, $"Annata non valida (fra {ObiettiviBigot.AnnoDa} e {ObiettiviBigot.AnnoA}).");
        var parametro = (d.Parametro ?? "").Trim();
        if (parametro.Length == 0 || parametro.Length > ParametroMassimo || !NomeParametro().IsMatch(parametro))
            return (null, $"Parametro non valido (lettere, cifre, spazi e _-./%, massimo {ParametroMassimo} caratteri).");
        if (NormalizzaPeriodo(d.Periodo) is not { } periodo)
            return (null, "Periodo non valido: vuoto (l'annata), «S27» (settimana) o «AAAA-MM-GG» (giorno).");
        if (NormalizzaTipo(d.Tipo ?? tipoInvio) is not { } tipo)
            return (null, $"Tipo non valido: {string.Join(", ", Tipi)}.");
        if (NormalizzaFonte(d.Fonte ?? fonteInvio) is not { } fonte)
            return (null, $"Fonte non valida: {string.Join(", ", Fonti.Keys)}.");
        if (d.Valore is { } v && !double.IsFinite(v))
            return (null, "Valore non valido.");
        var testo = string.IsNullOrWhiteSpace(d.Testo) ? null : d.Testo.Trim();
        if (testo?.Length > TestoMassimo)
            return (null, $"Testo troppo lungo (massimo {TestoMassimo} caratteri).");
        var motivo = (d.Motivo ?? "").Trim();
        if (motivo.Length > CorrezioniIndice.MotivoMassimo)
            return (null, $"Motivo troppo lungo (massimo {CorrezioniIndice.MotivoMassimo} caratteri).");
        var conValore = d.Valore is not null || testo is not null;
        if (conValore && tipo is Ricostruito or Forzato && motivo.Length == 0)
            return (null, "Un dato ricostruito o forzato vuole il motivo: resta nello storico.");

        if (CorrezioniIndice.Normalizza(parametro) is { } indice && periodo.Length == 0)
        {
            parametro = indice;
            if ((d.IdVigneto ?? 0) == 0)
                return (null, "Un parametro dell'indice vuole il vigneto.");
            if (d.Valore is { } valore)
            {
                var (da, a) = CorrezioniIndice.Scala(indice);
                if (valore < da || valore > a)
                    return (null, $"{indice}: il valore deve stare fra {da:0.##} e {a:0.##} (scala della pagina di controllo).");
            }
            else if (testo is not null)
                return (null, $"{indice}: serve un valore numerico, non un testo.");
        }

        return (new NuovoDatoArchivioDto(d.IdEnte, d.IdVigneto ?? 0, d.Anno, parametro, periodo, d.Valore, testo, tipo, fonte, motivo), null);
    }

    /// <summary>Lo stesso contenuto dell'ultimo dato della chiave: l'import non lo riscrive.</summary>
    public static bool Uguale(DatoArchivioDto ultimo, NuovoDatoArchivioDto nuovo) =>
        ultimo.Valore == nuovo.Valore && ultimo.Testo == nuovo.Testo && ultimo.Tipo == nuovo.Tipo && ultimo.Fonte == nuovo.Fonte
        && ultimo.Motivo == (nuovo.Motivo ?? "");

    /// <summary>
    /// Le correzioni dell'indice che vengono dall'archivio: i nove parametri sull'annata, tranne i dati «da confermare»; versioni
    /// numerate per chiave in ordine di data (1, 2, …). Il motivo dice la fonte se non è la pagina di Mappe.
    /// </summary>
    public static IEnumerable<CorrezioneIndiceDto> ComeCorrezioni(IEnumerable<DatoArchivioDto> dati) =>
        dati.Where(d => d.Periodo.Length == 0 && d.Tipo != DaConfermare && CorrezioniIndice.Normalizza(d.Parametro) is not null)
            .GroupBy(Chiave)
            .SelectMany(g => g.OrderBy(d => d.CreatoIl).ThenBy(d => d.Id).Select((d, i) => new CorrezioneIndiceDto(d.IdEnte, d.IdVigneto,
                d.Anno, CorrezioniIndice.Normalizza(d.Parametro)!, d.Valore, MotivoConFonte(d), i + 1, d.Autore, d.CreatoIl)));

    /// <summary>Parametro dell'esclusione di un vigneto dal report dell'annata (pagina di controllo, prototipo v15 di Giovanni).</summary>
    public const string EsclusoReport = "ESCLUSO_REPORT";

    /// <summary>
    /// I vigneti esclusi dal report dell'<paramref name="anno"/>: per vigneto vale l'ultimo dato del parametro <see cref="EsclusoReport"/>
    /// (anche scritto con lo spazio), escluso se vale 1 e non è «da confermare»; un dato successivo a 0 lo rimette.
    /// </summary>
    public static IReadOnlyList<int> Esclusi(IEnumerable<DatoArchivioDto> dati, int anno)
    {
        var lista = dati.Where(d => d.Anno == anno && d.Periodo.Length == 0 && d.IdVigneto > 0).ToList();
        IEnumerable<DatoArchivioDto> Ultimi(Func<DatoArchivioDto, bool> filtro) =>
            lista.Where(filtro).GroupBy(d => d.IdVigneto).Select(g => g.OrderBy(d => d.CreatoIl).ThenBy(d => d.Id).Last());
        var daParametro = Ultimi(d => string.Equals(d.Parametro.Replace(' ', '_'), EsclusoReport, StringComparison.OrdinalIgnoreCase))
            .Where(d => d.Tipo != DaConfermare && d.Valore == 1).Select(d => d.IdVigneto);
        // Anche la spunta della pagina a matrici (scheda Conferma, v15): «escluso» nella riga del vigneto salvata dalla pagina.
        var daPagina = Ultimi(d => d.Parametro == MatriceRiga).Where(d => RigaEsclusa(d.Testo)).Select(d => d.IdVigneto);
        return daParametro.Concat(daPagina).Distinct().Order().ToList();
    }

    /// <summary>Il parametro della riga di un vigneto salvata dalla pagina a matrici (vedi MatriciArchivio nel Web).</summary>
    public const string MatriceRiga = "matrice.riga";

    private static bool RigaEsclusa(string? testo)
    {
        if (string.IsNullOrWhiteSpace(testo))
            return false;
        try
        {
            return System.Text.Json.Nodes.JsonNode.Parse(testo) is System.Text.Json.Nodes.JsonObject o
                && o["escluso"] is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<bool>(out var b) && b;
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }

    private static string MotivoConFonte(DatoArchivioDto d) =>
        d.Fonte == FontePaginaMappe || d.Valore is null
            ? d.Motivo
            : $"{d.Motivo} ({(d.Tipo == Rilevato ? "rilevato" : d.Tipo)}, fonte: {Fonti.GetValueOrDefault(d.Fonte, d.Fonte)})".TrimStart();

    [GeneratedRegex(@"^[Ss](\d{1,2})$")]
    private static partial Regex Settimana();

    [GeneratedRegex(@"^[\p{L}\p{N} _\-./%]+$")]
    private static partial Regex NomeParametro();
}
