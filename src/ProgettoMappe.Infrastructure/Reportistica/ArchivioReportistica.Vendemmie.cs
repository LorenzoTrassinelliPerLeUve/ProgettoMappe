using System.Globalization;
using Microsoft.Data.Sqlite;
using ProgettoMappe.Contracts;

namespace ProgettoMappe.Infrastructure.Reportistica;

/// <summary>
/// Vendemmie reali caricate in Mappe (task #501, punto 3): archivio provvisorio, mai il 4g. Ogni salvataggio è una versione nuova per
/// vigneto e annata; l'ultima vale, una versione tutta vuota toglie la vendemmia.
/// </summary>
public sealed partial class ArchivioReportistica
{
    private const string TabellaVendemmie = "vendemmie_caricate";

    /// <summary>L'ultima versione di ogni vendemmia caricata dell'azienda nell'annata (anche le tolte).</summary>
    public async Task<VendemmieCaricateDto> VendemmieAsync(int idEnte, int anno, CancellationToken ct)
    {
        await using var c = await ApriAsync(sola: true, ct, TabellaVendemmie);
        if (c is null)
            return new VendemmieCaricateDto(idEnte, anno, []);
        var risultato = new List<VendemmiaCaricataDto>();
        await using var q = c.CreateCommand();
        q.CommandText = """
            SELECT id_ente, id_vigneto, anno, produzione_kg, data_vendemmia, peso_grappolo_g, note, fonte, versione, autore, creato_il
            FROM vendemmie_caricate o
            WHERE id_ente = $e AND anno = $anno
              AND versione = (SELECT MAX(versione) FROM vendemmie_caricate u WHERE u.id_ente = o.id_ente AND u.id_vigneto = o.id_vigneto
                              AND u.anno = o.anno)
            ORDER BY id_vigneto
            """;
        q.Parameters.AddWithValue("$e", idEnte);
        q.Parameters.AddWithValue("$anno", anno);
        await using var l = await q.ExecuteReaderAsync(ct);
        while (await l.ReadAsync(ct))
            risultato.Add(new VendemmiaCaricataDto(l.GetInt32(0), l.GetInt32(1), l.GetInt32(2),
                l.IsDBNull(3) ? null : l.GetDouble(3),
                l.IsDBNull(4) ? null : DateOnly.ParseExact(l.GetString(4), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                l.IsDBNull(5) ? null : l.GetDouble(5),
                l.GetString(6), l.GetString(7), l.GetInt32(8), l.GetString(9), Data(l.GetString(10))));
        return new VendemmieCaricateDto(idEnte, anno, risultato);
    }

    /// <summary>Una versione nuova per ogni riga, tutte nella stessa transazione (già controllate).</summary>
    public Task SalvaVendemmieAsync(SalvaVendemmieDto r, string autore, DateTimeOffset adesso, CancellationToken ct) =>
        ScriviAsync(async (c, t) =>
        {
            foreach (var x in r.Righe)
            {
                await using var q = c.CreateCommand();
                q.Transaction = t;
                q.CommandText = """
                    INSERT INTO vendemmie_caricate (id_ente, id_vigneto, anno, versione, produzione_kg, data_vendemmia, peso_grappolo_g, note,
                                                    fonte, autore, creato_il)
                    SELECT $e, $v, $anno, COALESCE(MAX(versione), 0) + 1, $kg, $data, $peso, $note, $fonte, $a, $il FROM vendemmie_caricate
                    WHERE id_ente = $e AND id_vigneto = $v AND anno = $anno
                    """;
                q.Parameters.AddWithValue("$e", r.IdEnte);
                q.Parameters.AddWithValue("$v", x.IdVigneto);
                q.Parameters.AddWithValue("$anno", r.Anno);
                q.Parameters.AddWithValue("$kg", (object?)x.ProduzioneKg ?? DBNull.Value);
                q.Parameters.AddWithValue("$data", (object?)x.Data?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? DBNull.Value);
                q.Parameters.AddWithValue("$peso", (object?)x.PesoGrappoloG ?? DBNull.Value);
                q.Parameters.AddWithValue("$note", (x.Note ?? "").Trim());
                q.Parameters.AddWithValue("$fonte", (r.Fonte ?? "").Trim());
                Autore(q, autore, adesso);
                await q.ExecuteNonQueryAsync(ct);
            }
        }, ct);
}
