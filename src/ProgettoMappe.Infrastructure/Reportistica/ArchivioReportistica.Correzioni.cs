using Microsoft.Data.Sqlite;
using ProgettoMappe.Contracts;

namespace ProgettoMappe.Infrastructure.Reportistica;

/// <summary>
/// «Correzioni post-elaborazione» dell'Indice Bigot (task #501): i valori forzati a mano dal consulente, mai nel 4g. Dal task #511
/// stanno nell'archivio provvisorio (<see cref="ArchivioDati"/>, insieme a quelle del boss e di Giovanni); la tabella
/// <c>correzioni_indice</c> resta per lo storico di prima e non riceve più righe. Ogni salvataggio è una versione nuova; valore
/// vuoto = correzione tolta.
/// </summary>
public sealed partial class ArchivioReportistica
{
    private const string TabellaCorrezioni = "correzioni_indice";

    private const string ColonneCorrezione = "id_ente, id_vigneto, anno, parametro, valore, motivo, versione, autore, creato_il";

    /// <summary>L'ultima versione di ogni correzione dell'azienda nell'annata e in quella prima (le tolte comprese).</summary>
    public async Task<CorrezioniIndiceDto> CorrezioniAsync(int idEnte, int anno, CancellationToken ct)
    {
        var tutte = await CorrezioniDaArchivioAsync(idEnte, ct);
        return new CorrezioniIndiceDto(idEnte, anno, Ultime(tutte).Where(c => c.Anno == anno || c.Anno == anno - 1)
            .OrderByDescending(c => c.Anno).ThenBy(c => c.IdVigneto).ThenBy(c => c.Parametro, StringComparer.Ordinal).ToList());
    }

    /// <summary>L'ultima versione di ogni correzione dell'azienda, tutte le annate, solo quelle con un valore (per i report).</summary>
    public async Task<IReadOnlyList<CorrezioneIndiceDto>> CorrezioniValideAsync(int idEnte, CancellationToken ct)
    {
        var tutte = await CorrezioniDaArchivioAsync(idEnte, ct);
        return Ultime(tutte).Where(c => c.Valore is not null)
            .OrderBy(c => c.Anno).ThenBy(c => c.IdVigneto).ThenBy(c => c.Parametro, StringComparer.Ordinal).ToList();
    }

    /// <summary>Tutte le versioni di una correzione, dalla più recente.</summary>
    public async Task<IReadOnlyList<CorrezioneIndiceDto>> StoricoCorrezioneAsync(int idEnte, int idVigneto, int anno, string parametro, CancellationToken ct)
    {
        var tutte = await CorrezioniDaArchivioAsync(idEnte, ct);
        return tutte.Where(c => c.IdVigneto == idVigneto && c.Anno == anno && c.Parametro == parametro)
            .OrderByDescending(c => c.Versione).ToList();
    }

    /// <summary>
    /// Una versione nuova della correzione (già controllata, parametro normalizzato): va nell'archivio provvisorio, fonte «pagina di
    /// Mappe», tipo forzato (o ricostruito, se il motivo è quello di una ricostruzione confermata).
    /// </summary>
    public async Task SalvaCorrezioneAsync(SalvaCorrezioneIndiceDto r, string autore, DateTimeOffset adesso, CancellationToken ct)
    {
        var motivo = (r.Motivo ?? "").Trim();
        var dato = new NuovoDatoArchivioDto(r.IdEnte, r.IdVigneto, r.Anno, r.Parametro, "", r.Valore, null, TipoDiPagina(motivo),
            ArchivioDati.FontePaginaMappe, motivo);
        await ImportaAsync([(1, dato)], autore, "", "pagina-" + Guid.NewGuid().ToString("N")[..12], prova: false, adesso, ct);
    }

    /// <summary>Le correzioni dell'indice dell'azienda dall'archivio (pagina, boss, Giovanni…), tutte le versioni.</summary>
    private async Task<IReadOnlyList<CorrezioneIndiceDto>> CorrezioniDaArchivioAsync(int idEnte, CancellationToken ct) =>
        ArchivioDati.ComeCorrezioni(await DatiAsync(idEnte, ct)).ToList();

    private static IEnumerable<CorrezioneIndiceDto> Ultime(IEnumerable<CorrezioneIndiceDto> tutte) =>
        tutte.GroupBy(c => (c.IdVigneto, c.Anno, c.Parametro)).Select(g => g.MaxBy(c => c.Versione)!);

    private static CorrezioneIndiceDto Correzione(SqliteDataReader l) =>
        new(l.GetInt32(0), l.GetInt32(1), l.GetInt32(2), l.GetString(3), l.IsDBNull(4) ? null : l.GetDouble(4), l.GetString(5),
            l.GetInt32(6), l.GetString(7), Data(l.GetString(8)));
}
