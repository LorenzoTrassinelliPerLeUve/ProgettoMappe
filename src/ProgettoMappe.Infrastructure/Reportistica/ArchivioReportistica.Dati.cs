using Microsoft.Data.Sqlite;
using ProgettoMappe.Contracts;

namespace ProgettoMappe.Infrastructure.Reportistica;

/// <summary>
/// Archivio provvisorio di Mappe (task #511, <see cref="DatoArchivioDto"/>): la base di conoscenza dei dati fuori dal 4g, nello
/// stesso SQLite della reportistica. Solo INSERT: lo stato (attivo/sostituito) si ricava dall'ordine dei dati della stessa chiave.
/// Le correzioni della pagina di controllo salvate prima (tabella <c>correzioni_indice</c>) fanno parte dello storico.
/// </summary>
public sealed partial class ArchivioReportistica
{
    private const string TabellaArchivio = "archivio_dati";

    private const string SchemaArchivio = """
        CREATE TABLE IF NOT EXISTS archivio_dati (
            id INTEGER PRIMARY KEY AUTOINCREMENT, id_ente INTEGER NOT NULL, id_vigneto INTEGER NOT NULL, anno INTEGER NOT NULL,
            parametro TEXT NOT NULL, periodo TEXT NOT NULL, valore REAL, testo TEXT, tipo TEXT NOT NULL, fonte TEXT NOT NULL,
            motivo TEXT NOT NULL, autore TEXT NOT NULL, via TEXT NOT NULL, invio TEXT NOT NULL, creato_il TEXT NOT NULL);
        CREATE INDEX IF NOT EXISTS ix_archivio_dati_ente ON archivio_dati (id_ente, anno);
        """;

    /// <summary>Tutti i dati dell'azienda, storico compreso, con lo stato; i più recenti prima.</summary>
    public async Task<IReadOnlyList<DatoArchivioDto>> DatiAsync(int idEnte, CancellationToken ct)
    {
        await using var c = await ApriAsync(sola: true, ct, TabellaCorrezioni);
        return c is null ? [] : await LeggiDatiAsync(c, null, idEnte, ct);
    }

    /// <summary>
    /// Scrive un invio già controllato (<paramref name="righe"/> = numero di riga e dato normalizzato): un dato uguale all'ultimo
    /// della sua chiave resta «invariato», una chiave ripetuta nello stesso invio si scarta. <paramref name="prova"/> = non scrive.
    /// </summary>
    public async Task<IReadOnlyList<EsitoDatoArchivioDto>> ImportaAsync(IReadOnlyList<(int Riga, NuovoDatoArchivioDto Dato)> righe,
        string autore, string via, string invio, bool prova, DateTimeOffset adesso, CancellationToken ct)
    {
        var esiti = new List<EsitoDatoArchivioDto>();

        async Task LavoroAsync(SqliteConnection? c, SqliteTransaction? t)
        {
            var ultimi = new Dictionary<int, Dictionary<(int, int, string, string), DatoArchivioDto>>();
            var visti = new Dictionary<(int, int, int, string, string), int>();
            foreach (var (riga, d) in righe)
            {
                var chiave = (d.IdVigneto ?? 0, d.Anno, d.Parametro!.ToUpperInvariant(), d.Periodo ?? "");
                if (visti.TryGetValue((d.IdEnte, chiave.Item1, chiave.Item2, chiave.Item3, chiave.Item4), out var prima))
                {
                    esiti.Add(new EsitoDatoArchivioDto(riga, ArchivioDati.Scartato, $"Stesso dato della riga {prima} in questo invio.", null));
                    continue;
                }
                visti[(d.IdEnte, chiave.Item1, chiave.Item2, chiave.Item3, chiave.Item4)] = riga;

                if (!ultimi.TryGetValue(d.IdEnte, out var dellEnte))
                {
                    var dati = c is null ? [] : await LeggiDatiAsync(c, t, d.IdEnte, ct);
                    ultimi[d.IdEnte] = dellEnte = dati.Where(x => x.Stato == ArchivioDati.Attivo).ToDictionary(ArchivioDati.Chiave);
                }
                if (dellEnte.TryGetValue(chiave, out var ultimo) && ArchivioDati.Uguale(ultimo, d))
                {
                    esiti.Add(new EsitoDatoArchivioDto(riga, ArchivioDati.Invariato, "Già nell'archivio con lo stesso contenuto.", ultimo.Id));
                    continue;
                }
                long? id = null;
                if (!prova)
                    id = await InserisciDatoAsync(c!, t!, d, autore, via, invio, adesso, ct);
                esiti.Add(new EsitoDatoArchivioDto(riga, ArchivioDati.Entrato, ultimo is null ? null : "Sostituisce il dato di prima.", id));
            }
        }

        if (prova)
        {
            await using var c = await ApriAsync(sola: true, ct, TabellaCorrezioni);
            await LavoroAsync(c, null);
        }
        else
            await ScriviAsync((c, t) => LavoroAsync(c, t), ct);
        return esiti;
    }

    private static async Task<long> InserisciDatoAsync(SqliteConnection c, SqliteTransaction t, NuovoDatoArchivioDto d, string autore,
        string via, string invio, DateTimeOffset adesso, CancellationToken ct)
    {
        await using var q = c.CreateCommand();
        q.Transaction = t;
        q.CommandText = """
            INSERT INTO archivio_dati (id_ente, id_vigneto, anno, parametro, periodo, valore, testo, tipo, fonte, motivo, autore, via, invio, creato_il)
            VALUES ($e, $v, $anno, $p, $per, $val, $t, $tipo, $f, $m, $a, $via, $inv, $il);
            SELECT last_insert_rowid();
            """;
        q.Parameters.AddWithValue("$e", d.IdEnte);
        q.Parameters.AddWithValue("$v", d.IdVigneto ?? 0);
        q.Parameters.AddWithValue("$anno", d.Anno);
        q.Parameters.AddWithValue("$p", d.Parametro);
        q.Parameters.AddWithValue("$per", d.Periodo ?? "");
        q.Parameters.AddWithValue("$val", (object?)d.Valore ?? DBNull.Value);
        q.Parameters.AddWithValue("$t", (object?)d.Testo ?? DBNull.Value);
        q.Parameters.AddWithValue("$tipo", d.Tipo);
        q.Parameters.AddWithValue("$f", d.Fonte);
        q.Parameters.AddWithValue("$m", d.Motivo ?? "");
        q.Parameters.AddWithValue("$via", via);
        q.Parameters.AddWithValue("$inv", invio);
        Autore(q, autore, adesso);
        return (long)(await q.ExecuteScalarAsync(ct))!;
    }

    /// <summary>Le correzioni di prima (Id 0, pagina di Mappe) e i dati dell'archivio dell'azienda, con lo stato calcolato.</summary>
    private static async Task<IReadOnlyList<DatoArchivioDto>> LeggiDatiAsync(SqliteConnection c, SqliteTransaction? t, int idEnte,
        CancellationToken ct)
    {
        var dati = new List<DatoArchivioDto>();
        if (await EsisteAsync(c, t, TabellaCorrezioni, ct))
        {
            await using var q = c.CreateCommand();
            q.Transaction = t;
            q.CommandText = $"SELECT {ColonneCorrezione} FROM correzioni_indice WHERE id_ente = $e";
            q.Parameters.AddWithValue("$e", idEnte);
            await using var l = await q.ExecuteReaderAsync(ct);
            while (await l.ReadAsync(ct))
            {
                var r = Correzione(l);
                dati.Add(new DatoArchivioDto(0, r.IdEnte, r.IdVigneto, r.Anno, r.Parametro, "", r.Valore, null, TipoDiPagina(r.Motivo),
                    ArchivioDati.FontePaginaMappe, r.Motivo, r.Autore, "", "correzioni_indice", r.CreatoIl, ""));
            }
        }
        if (await EsisteAsync(c, t, TabellaArchivio, ct))
        {
            await using var q = c.CreateCommand();
            q.Transaction = t;
            q.CommandText = """
                SELECT id, id_ente, id_vigneto, anno, parametro, periodo, valore, testo, tipo, fonte, motivo, autore, via, invio, creato_il
                FROM archivio_dati WHERE id_ente = $e
                """;
            q.Parameters.AddWithValue("$e", idEnte);
            await using var l = await q.ExecuteReaderAsync(ct);
            while (await l.ReadAsync(ct))
                dati.Add(new DatoArchivioDto(l.GetInt64(0), l.GetInt32(1), l.GetInt32(2), l.GetInt32(3), l.GetString(4), l.GetString(5),
                    l.IsDBNull(6) ? null : l.GetDouble(6), l.IsDBNull(7) ? null : l.GetString(7), l.GetString(8), l.GetString(9),
                    l.GetString(10), l.GetString(11), l.GetString(12), l.GetString(13), Data(l.GetString(14)), ""));
        }

        return dati.GroupBy(ArchivioDati.Chiave)
            .SelectMany(g =>
            {
                var ordinati = g.OrderByDescending(d => d.CreatoIl).ThenByDescending(d => d.Id).ToList();
                return ordinati.Select((d, i) => d with { Stato = i == 0 ? ArchivioDati.Attivo : ArchivioDati.Sostituito });
            })
            .OrderByDescending(d => d.CreatoIl).ThenByDescending(d => d.Id)
            .ToList();
    }

    /// <summary>Le correzioni della pagina: «Ricostruita: …» viene da una ricostruzione confermata, le altre sono forzate.</summary>
    public static string TipoDiPagina(string motivo) =>
        motivo.StartsWith("Ricostruit", StringComparison.OrdinalIgnoreCase) ? ArchivioDati.Ricostruito : ArchivioDati.Forzato;

    private static async Task<bool> EsisteAsync(SqliteConnection c, SqliteTransaction? t, string tabella, CancellationToken ct)
    {
        await using var q = c.CreateCommand();
        q.Transaction = t;
        q.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = $t";
        q.Parameters.AddWithValue("$t", tabella);
        return await q.ExecuteScalarAsync(ct) is not null;
    }
}
