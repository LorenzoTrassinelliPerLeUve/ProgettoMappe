using ProgettoMappe.Contracts;

namespace ProgettoMappe.Infrastructure.Reportistica;

/// <summary>
/// Le foto del consulente nei report (report fine stagione 2.0, opzione B del proprietario, tappa B2), nello stesso SQLite delle
/// scelte e dei commenti. Come il resto dell'archivio ogni salvataggio è una versione nuova; una versione senza dati toglie la foto.
/// </summary>
public sealed partial class ArchivioReportistica
{
    private const string TabellaFoto = "foto";

    /// <summary>L'ultima versione di ogni foto dell'edizione, senza quelle tolte; con <paramref name="conDati"/> anche il file.</summary>
    public async Task<IReadOnlyList<FotoReportDto>> FotoAsync(string report, int idEnte, string edizione, bool conDati, CancellationToken ct)
    {
        await using var c = await ApriAsync(sola: true, ct, TabellaFoto);
        if (c is null)
            return [];
        var risultato = new List<FotoReportDto>();
        await using var q = c.CreateCommand();
        q.CommandText = """
            SELECT posto, versione, tipo, length(dati), autore, creato_il, CASE WHEN $d = 1 THEN dati END FROM foto f
            WHERE report = $r AND id_ente = $e AND edizione = $ed AND length(dati) > 0
              AND versione = (SELECT MAX(versione) FROM foto u WHERE u.report = f.report AND u.id_ente = f.id_ente
                              AND u.edizione = f.edizione AND u.posto = f.posto)
            ORDER BY posto
            """;
        q.Parameters.AddWithValue("$r", report);
        q.Parameters.AddWithValue("$e", idEnte);
        q.Parameters.AddWithValue("$ed", edizione);
        q.Parameters.AddWithValue("$d", conDati ? 1 : 0);
        await using var l = await q.ExecuteReaderAsync(ct);
        while (await l.ReadAsync(ct))
            risultato.Add(new FotoReportDto(l.GetString(0), l.GetInt32(1), l.GetString(2), l.GetInt32(3), l.GetString(4), Data(l.GetString(5)),
                l.IsDBNull(6) ? null : Convert.ToBase64String((byte[])l.GetValue(6))));
        return risultato;
    }

    /// <summary>Una versione nuova della foto (già controllata); <paramref name="dati"/> vuoto = foto tolta.</summary>
    public Task SalvaFotoAsync(string report, int idEnte, string edizione, string posto, string tipo, byte[] dati, string autore,
        DateTimeOffset adesso, CancellationToken ct) =>
        ScriviAsync(async (c, t) =>
        {
            await using var q = c.CreateCommand();
            q.Transaction = t;
            q.CommandText = """
                INSERT INTO foto (report, id_ente, edizione, posto, versione, tipo, dati, autore, creato_il)
                SELECT $r, $e, $ed, $p, COALESCE(MAX(versione), 0) + 1, $t, $dati, $a, $il FROM foto
                WHERE report = $r AND id_ente = $e AND edizione = $ed AND posto = $p
                """;
            q.Parameters.AddWithValue("$r", report);
            q.Parameters.AddWithValue("$e", idEnte);
            q.Parameters.AddWithValue("$ed", edizione);
            q.Parameters.AddWithValue("$p", posto);
            q.Parameters.AddWithValue("$t", tipo);
            q.Parameters.AddWithValue("$dati", dati);
            Autore(q, autore, adesso);
            await q.ExecuteNonQueryAsync(ct);
        }, ct);
}
