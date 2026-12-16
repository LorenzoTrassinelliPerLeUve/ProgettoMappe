using Microsoft.Data.Sqlite;
using ProgettoMappe.Contracts;

namespace ProgettoMappe.Infrastructure.Reportistica;

/// <summary>
/// «Correzioni post-elaborazione» dell'Indice Bigot (task #501): i valori forzati a mano dal consulente, nello stesso SQLite delle
/// scelte dei report ma in una tabella loro, mai nel 4g. Ogni salvataggio è una versione nuova; valore vuoto = correzione tolta.
/// </summary>
public sealed partial class ArchivioReportistica
{
    private const string TabellaCorrezioni = "correzioni_indice";

    private const string ColonneCorrezione = "id_ente, id_vigneto, anno, parametro, valore, motivo, versione, autore, creato_il";

    /// <summary>L'ultima versione di ogni correzione dell'azienda nell'annata e in quella prima (le tolte comprese).</summary>
    public async Task<CorrezioniIndiceDto> CorrezioniAsync(int idEnte, int anno, CancellationToken ct)
    {
        await using var c = await ApriAsync(sola: true, ct, TabellaCorrezioni);
        if (c is null)
            return new CorrezioniIndiceDto(idEnte, anno, []);
        var risultato = new List<CorrezioneIndiceDto>();
        await using var q = c.CreateCommand();
        q.CommandText = $"""
            SELECT {ColonneCorrezione} FROM correzioni_indice o
            WHERE id_ente = $e AND anno IN ($anno, $anno - 1)
              AND versione = (SELECT MAX(versione) FROM correzioni_indice u WHERE u.id_ente = o.id_ente AND u.id_vigneto = o.id_vigneto
                              AND u.anno = o.anno AND u.parametro = o.parametro)
            ORDER BY anno DESC, id_vigneto, parametro
            """;
        q.Parameters.AddWithValue("$e", idEnte);
        q.Parameters.AddWithValue("$anno", anno);
        await using var l = await q.ExecuteReaderAsync(ct);
        while (await l.ReadAsync(ct))
            risultato.Add(Correzione(l));
        return new CorrezioniIndiceDto(idEnte, anno, risultato);
    }

    /// <summary>L'ultima versione di ogni correzione dell'azienda, tutte le annate, solo quelle con un valore (per i report).</summary>
    public async Task<IReadOnlyList<CorrezioneIndiceDto>> CorrezioniValideAsync(int idEnte, CancellationToken ct)
    {
        await using var c = await ApriAsync(sola: true, ct, TabellaCorrezioni);
        if (c is null)
            return [];
        var risultato = new List<CorrezioneIndiceDto>();
        await using var q = c.CreateCommand();
        q.CommandText = $"""
            SELECT {ColonneCorrezione} FROM correzioni_indice o
            WHERE id_ente = $e
              AND versione = (SELECT MAX(versione) FROM correzioni_indice u WHERE u.id_ente = o.id_ente AND u.id_vigneto = o.id_vigneto
                              AND u.anno = o.anno AND u.parametro = o.parametro)
              AND valore IS NOT NULL
            ORDER BY anno, id_vigneto, parametro
            """;
        q.Parameters.AddWithValue("$e", idEnte);
        await using var l = await q.ExecuteReaderAsync(ct);
        while (await l.ReadAsync(ct))
            risultato.Add(Correzione(l));
        return risultato;
    }

    /// <summary>Tutte le versioni di una correzione, dalla più recente.</summary>
    public async Task<IReadOnlyList<CorrezioneIndiceDto>> StoricoCorrezioneAsync(int idEnte, int idVigneto, int anno, string parametro, CancellationToken ct)
    {
        await using var c = await ApriAsync(sola: true, ct, TabellaCorrezioni);
        if (c is null)
            return [];
        var risultato = new List<CorrezioneIndiceDto>();
        await using var q = c.CreateCommand();
        q.CommandText = $"""
            SELECT {ColonneCorrezione} FROM correzioni_indice
            WHERE id_ente = $e AND id_vigneto = $v AND anno = $anno AND parametro = $p ORDER BY versione DESC
            """;
        q.Parameters.AddWithValue("$e", idEnte);
        q.Parameters.AddWithValue("$v", idVigneto);
        q.Parameters.AddWithValue("$anno", anno);
        q.Parameters.AddWithValue("$p", parametro);
        await using var l = await q.ExecuteReaderAsync(ct);
        while (await l.ReadAsync(ct))
            risultato.Add(Correzione(l));
        return risultato;
    }

    /// <summary>Una versione nuova della correzione (già controllata, parametro normalizzato).</summary>
    public Task SalvaCorrezioneAsync(SalvaCorrezioneIndiceDto r, string autore, DateTimeOffset adesso, CancellationToken ct) =>
        ScriviAsync(async (c, t) =>
        {
            await using var q = c.CreateCommand();
            q.Transaction = t;
            q.CommandText = """
                INSERT INTO correzioni_indice (id_ente, id_vigneto, anno, parametro, versione, valore, motivo, autore, creato_il)
                SELECT $e, $v, $anno, $p, COALESCE(MAX(versione), 0) + 1, $val, $m, $a, $il FROM correzioni_indice
                WHERE id_ente = $e AND id_vigneto = $v AND anno = $anno AND parametro = $p
                """;
            q.Parameters.AddWithValue("$e", r.IdEnte);
            q.Parameters.AddWithValue("$v", r.IdVigneto);
            q.Parameters.AddWithValue("$anno", r.Anno);
            q.Parameters.AddWithValue("$p", r.Parametro);
            q.Parameters.AddWithValue("$val", (object?)r.Valore ?? DBNull.Value);
            q.Parameters.AddWithValue("$m", (r.Motivo ?? "").Trim());
            Autore(q, autore, adesso);
            await q.ExecuteNonQueryAsync(ct);
        }, ct);

    private static CorrezioneIndiceDto Correzione(SqliteDataReader l) =>
        new(l.GetInt32(0), l.GetInt32(1), l.GetInt32(2), l.GetString(3), l.IsDBNull(4) ? null : l.GetDouble(4), l.GetString(5),
            l.GetInt32(6), l.GetString(7), Data(l.GetString(8)));
}
