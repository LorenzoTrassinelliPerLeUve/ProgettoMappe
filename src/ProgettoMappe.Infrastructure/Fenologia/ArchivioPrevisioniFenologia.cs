using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using ProgettoMappe.Infrastructure.BilancioIdrico;
using ProgettoMappe.Infrastructure.Repositories.Ndvi;

namespace ProgettoMappe.Infrastructure.Fenologia;

/// <summary>Sezione <c>Fenologia</c> dell'Api (task #487).</summary>
public sealed class FenologiaOptions
{
    public const string Sezione = "Fenologia";

    /// <summary>Il pacchetto del modello (<c>modello-fenologia.json</c>); vuoto o assente = nessuna previsione.</summary>
    public string Modello { get; set; } = "";

    /// <summary>SQLite delle previsioni (una per giorno, si tengono tutte: servono a misurare l'errore a fine stagione).</summary>
    public string Database { get; set; } = "~/progetti/mappe/dati/fenologia.db";

    /// <summary>Dove scrivere se la cartella di <see cref="Database"/> non è scrivibile (anteprima).</summary>
    public string DatabaseRipiego { get; set; } = "~/.local/share/mappe/fenologia.db";

    /// <summary>Ora italiana del calcolo notturno (dopo il meteo della notte).</summary>
    public int OraNotturna { get; set; } = 5;

    public bool CalcoloNotturno { get; set; } = true;

    public string PercorsoScelto()
    {
        var principale = LettoreNdvi.Espandi(Database);
        return BilancioIdricoOptions.CartellaScrivibile(principale) || string.IsNullOrWhiteSpace(DatabaseRipiego)
            ? principale : LettoreNdvi.Espandi(DatabaseRipiego);
    }
}

/// <summary>Un calcolo di un giorno: quando, con quale pacchetto, quanti vigneti, o l'errore.</summary>
public sealed record CalcoloFenologiaSalvato(DateOnly Giorno, DateTime CalcolatoIlUtc, string? Pacchetto, int Vigneti, string? Errore);

/// <summary>Una previsione salvata (una riga per giorno, vigneto e fase).</summary>
public sealed record RigaPrevisioneFenologia(DateOnly Giorno, int IdEnte, PrevisioneVigneto Vigneto, PrevisioneFase Fase);

/// <summary>
/// Le previsioni delle fasi in un SQLite di Mappe (task #487): tabella <c>calcoli</c> (un giro per giorno) e
/// <c>previsioni</c> (giorno, vigneto, fase). Un nuovo calcolo dello stesso giorno sostituisce quello di prima; i giorni
/// passati restano (storia della previsione nella scheda, verifica a fine stagione).
/// </summary>
public sealed class ArchivioPrevisioniFenologia
{
    private readonly string _percorso;

    public ArchivioPrevisioniFenologia(IOptions<FenologiaOptions> opzioni) : this(opzioni.Value.PercorsoScelto()) { }

    public ArchivioPrevisioniFenologia(string percorso) => _percorso = percorso;

    public string Percorso => _percorso;

    private const string Schema = """
        CREATE TABLE IF NOT EXISTS calcoli (giorno TEXT PRIMARY KEY, calcolato_il TEXT NOT NULL, pacchetto TEXT,
            vigneti INTEGER NOT NULL, errore TEXT);
        CREATE TABLE IF NOT EXISTS previsioni (giorno TEXT NOT NULL, id_ente INTEGER NOT NULL, id_vigneto INTEGER NOT NULL,
            fase TEXT NOT NULL, nome TEXT NOT NULL, bbch INTEGER NOT NULL, stato TEXT NOT NULL, data_raggiunta TEXT,
            data_prevista TEXT, forbice INTEGER, metodo TEXT, situazione TEXT, giorni_mancano INTEGER, vitigno TEXT,
            punto INTEGER, km REAL, avviso TEXT, PRIMARY KEY (giorno, id_vigneto, fase));
        CREATE INDEX IF NOT EXISTS ix_previsioni_ente ON previsioni (id_ente, giorno);
        """;

    public async Task SalvaAsync(DateOnly giorno, string? pacchetto, IReadOnlyList<CalcoloFenologia.Riga> righe, CancellationToken ct)
    {
        await using var conn = await ApriAsync(ct);
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);
        await EseguiAsync(conn, tx, "DELETE FROM previsioni WHERE giorno = $g", ct, ("$g", Testo(giorno)));
        await using (var c = conn.CreateCommand())
        {
            c.Transaction = tx;
            c.CommandText = """
                INSERT INTO previsioni VALUES ($g, $ente, $v, $fase, $nome, $bbch, $stato, $raggiunta, $prevista, $forbice,
                    $metodo, $situazione, $mancano, $vitigno, $punto, $km, $avviso)
                """;
            var p = new[] { "$g", "$ente", "$v", "$fase", "$nome", "$bbch", "$stato", "$raggiunta", "$prevista", "$forbice",
                    "$metodo", "$situazione", "$mancano", "$vitigno", "$punto", "$km", "$avviso" }
                .Select(n => c.Parameters.Add(new SqliteParameter { ParameterName = n })).ToArray();
            await c.PrepareAsync(ct);
            foreach (var r in righe)
                foreach (var f in r.Previsione.Fasi)
                {
                    object?[] valori = [Testo(giorno), r.IdEnte, r.Previsione.IdVigneto, f.Fase, f.Nome, f.Bbch, f.Stato,
                        Testo(f.DataRaggiunta), Testo(f.DataPrevista), f.Forbice, f.Metodo, f.Situazione, f.GiorniMancano,
                        r.Previsione.VitignoModello, r.Previsione.IdPuntoMeteo, r.Previsione.DistanzaKm, r.Previsione.Avviso];
                    for (var i = 0; i < p.Length; i++) p[i].Value = valori[i] ?? DBNull.Value;
                    await c.ExecuteNonQueryAsync(ct);
                }
        }
        await EseguiAsync(conn, tx, "INSERT OR REPLACE INTO calcoli VALUES ($g, $il, $pac, $n, NULL)", ct,
            ("$g", Testo(giorno)), ("$il", DateTime.UtcNow.ToString("O")), ("$pac", pacchetto), ("$n", righe.Count));
        await tx.CommitAsync(ct);
    }

    /// <summary>Annota un giro non riuscito; le previsioni già salvate di quel giorno restano.</summary>
    public async Task SalvaErroreAsync(DateOnly giorno, string? pacchetto, string errore, CancellationToken ct)
    {
        await using var conn = await ApriAsync(ct);
        await EseguiAsync(conn, null, """
            INSERT INTO calcoli VALUES ($g, $il, $pac, 0, $err)
            ON CONFLICT(giorno) DO UPDATE SET calcolato_il = $il, errore = $err
            """, ct, ("$g", Testo(giorno)), ("$il", DateTime.UtcNow.ToString("O")), ("$pac", pacchetto), ("$err", errore));
    }

    /// <summary>L'ultimo giro (riuscito o no) e l'ultimo giorno con previsioni salvate.</summary>
    public async Task<(CalcoloFenologiaSalvato? Ultimo, CalcoloFenologiaSalvato? UltimoRiuscito)> StatoAsync(CancellationToken ct)
    {
        if (!File.Exists(_percorso)) return (null, null);
        await using var conn = await ApriAsync(ct);
        var tutti = new List<CalcoloFenologiaSalvato>();
        await using var c = conn.CreateCommand();
        c.CommandText = "SELECT giorno, calcolato_il, pacchetto, vigneti, errore FROM calcoli ORDER BY calcolato_il DESC LIMIT 60";
        await using var r = await c.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            tutti.Add(new CalcoloFenologiaSalvato(DateOnly.Parse(r.GetString(0), CultureInfo.InvariantCulture),
                DateTime.Parse(r.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                r.IsDBNull(2) ? null : r.GetString(2), r.GetInt32(3), r.IsDBNull(4) ? null : r.GetString(4)));
        return (tutti.FirstOrDefault(), tutti.Where(x => x.Vigneti > 0).MaxBy(x => x.Giorno));
    }

    /// <summary>Le previsioni di un'azienda nel giorno indicato.</summary>
    public Task<IReadOnlyList<RigaPrevisioneFenologia>> AziendaAsync(int idEnte, DateOnly giorno, CancellationToken ct) =>
        LeggiAsync("WHERE id_ente = $ente AND giorno = $g ORDER BY id_vigneto", ct, ("$ente", idEnte), ("$g", Testo(giorno)));

    /// <summary>
    /// Task #500: l'ultimo giorno con previsioni salvate per l'azienda fra <paramref name="da"/> e <paramref name="a"/> (il dato del
    /// bilancio idrico); null se non ce n'è nessuno o il file non esiste.
    /// </summary>
    public async Task<DateOnly?> UltimoGiornoAsync(int idEnte, DateOnly da, DateOnly a, CancellationToken ct)
    {
        if (!File.Exists(_percorso)) return null;
        await using var conn = await ApriAsync(ct);
        await using var c = conn.CreateCommand();
        c.CommandText = "SELECT MAX(giorno) FROM previsioni WHERE id_ente = $ente AND giorno >= $da AND giorno <= $a";
        c.Parameters.AddWithValue("$ente", idEnte);
        c.Parameters.AddWithValue("$da", Testo(da));
        c.Parameters.AddWithValue("$a", Testo(a));
        return await c.ExecuteScalarAsync(ct) is string g ? DateOnly.Parse(g, CultureInfo.InvariantCulture) : null;
    }

    /// <summary>Tutte le previsioni di un vigneto in un anno, giorno per giorno (la storia della previsione).</summary>
    public Task<IReadOnlyList<RigaPrevisioneFenologia>> StoriaVignetoAsync(int idEnte, int idVigneto, int anno, CancellationToken ct) =>
        LeggiAsync("WHERE id_ente = $ente AND id_vigneto = $v AND giorno >= $da AND giorno < $a ORDER BY giorno", ct,
            ("$ente", idEnte), ("$v", idVigneto), ("$da", $"{anno:D4}-01-01"), ("$a", $"{anno + 1:D4}-01-01"));

    private async Task<IReadOnlyList<RigaPrevisioneFenologia>> LeggiAsync(string dove, CancellationToken ct,
        params (string, object?)[] parametri)
    {
        if (!File.Exists(_percorso)) return [];
        await using var conn = await ApriAsync(ct);
        await using var c = conn.CreateCommand();
        c.CommandText = "SELECT * FROM previsioni " + dove;
        foreach (var (n, v) in parametri) c.Parameters.AddWithValue(n, v ?? DBNull.Value);
        var righe = new List<RigaPrevisioneFenologia>();
        await using var r = await c.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            string? S(string col) => r.IsDBNull(r.GetOrdinal(col)) ? null : r.GetString(r.GetOrdinal(col));
            int? I(string col) => r.IsDBNull(r.GetOrdinal(col)) ? null : r.GetInt32(r.GetOrdinal(col));
            DateOnly? D(string col) => S(col) is { } t ? DateOnly.Parse(t, CultureInfo.InvariantCulture) : null;
            var giorno = D("giorno")!.Value;
            var fase = new PrevisioneFase(S("fase")!, S("nome")!, I("bbch")!.Value, S("stato")!, D("data_raggiunta"), D("data_prevista"),
                I("forbice"), S("metodo"), S("situazione"), I("giorni_mancano"));
            var vigneto = new PrevisioneVigneto(I("id_vigneto")!.Value, giorno.Year, giorno, S("vitigno"), I("punto"),
                r.IsDBNull(r.GetOrdinal("km")) ? null : r.GetDouble(r.GetOrdinal("km")), S("avviso"), []);
            righe.Add(new RigaPrevisioneFenologia(giorno, I("id_ente")!.Value, vigneto, fase));
        }
        return righe;
    }

    private async Task<SqliteConnection> ApriAsync(CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_percorso))!);
        var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _percorso, Pooling = false }.ToString());
        await conn.OpenAsync(ct);
        await EseguiAsync(conn, null, Schema, ct);
        return conn;
    }

    private static async Task EseguiAsync(SqliteConnection conn, SqliteTransaction? tx, string sql, CancellationToken ct,
        params (string, object?)[] parametri)
    {
        await using var c = conn.CreateCommand();
        c.Transaction = tx;
        c.CommandText = sql;
        foreach (var (n, v) in parametri) c.Parameters.AddWithValue(n, v ?? DBNull.Value);
        await c.ExecuteNonQueryAsync(ct);
    }

    private static string? Testo(DateOnly? d) => d?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
