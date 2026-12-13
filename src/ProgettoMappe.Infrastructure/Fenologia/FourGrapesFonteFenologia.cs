using System.Data;
using Microsoft.Data.SqlClient;
using ProgettoMappe.Infrastructure.Repositories.FourGrapes;

namespace ProgettoMappe.Infrastructure.Fenologia;

/// <summary>Un vigneto per la previsione: anagrafica che serve ai modelli e posizione (gradi WGS84).</summary>
public sealed record VignetoFenologia(int IdVigneto, int IdEnte, string? Vitigno, double? Latitudine, double? Longitudine,
    double? QuotaSlm, int? AnnoImpianto, bool ElaboraMeteo);

/// <summary>Quello che la previsione legge da 4Grapes per un giorno.</summary>
/// <param name="Vigneti">I vigneti delle aziende chieste (non estirpati).</param>
/// <param name="Punti">I punti meteo possibili: vigneti con <c>ElaboraMeteo = 1</c> (di qualsiasi azienda).</param>
/// <param name="Rilievi">Rilievi BBCH per vigneto, dal 1° gennaio dell'anno prima a ieri.</param>
/// <param name="Meteo">Meteo osservato per punto, dal 1° settembre dell'anno prima a ieri, un giorno una volta sola.</param>
/// <param name="Avvisi">Letture non riuscite ma non bloccanti (per esempio lo storico meteo), da scrivere nel log.</param>
public sealed record DatiFenologia(IReadOnlyList<VignetoFenologia> Vigneti, IReadOnlyList<VignetoFenologia> Punti,
    IReadOnlyDictionary<int, List<BbchRilevato>> Rilievi, IReadOnlyDictionary<int, List<GiornoMeteo>> Meteo,
    IReadOnlyList<string>? Avvisi = null);

public interface IFonteFenologia
{
    Task<DatiFenologia> LeggiAsync(IReadOnlyCollection<int> aziende, DateOnly oggi, CancellationToken ct = default);
}

/// <summary>
/// Le letture della previsione delle fasi (task #487), con le stesse regole delle query del dba in
/// <c>docs/specifiche/fenologia/dati/*.sql</c> ma solo sull'anno in corso e quello prima (lo storico è nel pacchetto):
/// <list type="bullet">
/// <item>vigneti: <c>Vigneto</c> (tutte le colonne concesse) + nome del <c>Vitigno</c>; posizione = Latitudine/Longitudine,
/// altrimenti il centro del rettangolo del poligono;</item>
/// <item>punti meteo: vigneti con <c>ElaboraMeteo = 1</c>, meteo da <c>dbo.MeteoGiornaliero</c> con <c>Previsione = 0</c>
/// (colonne concesse: Data, IdVigneto, Previsione, Precipitazione, TemperaturaMin/Med/Max; solo l'anno in corso) e, per i
/// giorni prima del 1° gennaio, da <c>[4g_Storico].dbo.MeteoGiornaliero_Storico</c> (eccezione del proprietario del 13/12,
/// task #489: solo quelle colonne, nome a tre parti; lettura non bloccante). Un giorno nelle due tabelle vale quello
/// corrente; un giorno con Tmin = Tmax = 0 è mancante (dba, passo 1);</item>
/// <item>rilievi: <c>dbo.VistaRilievoBBCH</c> (per il BBCH 89 la data di vendemmia, come la query del dba).</item>
/// </list>
/// </summary>
public sealed class FourGrapesFonteFenologia(string connessione) : IFonteFenologia
{
    private const string SelectVigneti = """
        SELECT v.IdVigneto, vg.Ente_IdEnte AS IdEnte, vt.Vitigno, v.Latitudine, v.Longitudine, CAST(v.QuotaSLM AS float) AS QuotaSLM,
               CAST(v.AnnoImpianto AS int) AS AnnoImpianto,
               CAST(v.ElaboraMeteo AS int) AS ElaboraMeteo,
               CASE WHEN g.Centro IS NULL THEN NULL ELSE g.Centro.STY END AS LatPoligono,
               CASE WHEN g.Centro IS NULL THEN NULL ELSE g.Centro.STX END AS LonPoligono
        FROM dbo.Vigneto v
        JOIN dbo.Vigna vg ON vg.IdVigna = v.Vigna_IdVigna
        LEFT JOIN dbo.Vitigno vt ON vt.idVitigno = v.Vitigno_idVitigno
        CROSS APPLY (SELECT CASE WHEN v.Poligono IS NULL OR (v.Latitudine IS NOT NULL AND v.Longitudine IS NOT NULL) THEN NULL
                            ELSE v.Poligono.MakeValid().STEnvelope().STCentroid() END AS Centro) g
        WHERE v.IdVigneto > 0 AND vg.Ente_IdEnte > 0 AND v.Estirpo = 0
          AND (v.ElaboraMeteo = 1 OR vg.Ente_IdEnte IN (SELECT CAST(value AS int) FROM STRING_SPLIT(@Enti, ',')))
        """;

    private const string SelectMeteo = """
        SELECT m.IdVigneto, CAST(m.[Data] AS date) AS [Data], m.TemperaturaMin, m.TemperaturaMed, m.TemperaturaMax, m.Precipitazione
        FROM dbo.MeteoGiornaliero m
        WHERE m.IdVigneto IN (SELECT CAST(value AS int) FROM STRING_SPLIT(@Punti, ',')) AND m.Previsione = 0
          AND m.[Data] >= @Da AND m.[Data] < @Oggi
        """;

    private const string SelectMeteoStorico = """
        SELECT m.IdVigneto, CAST(m.[Data] AS date) AS [Data], m.TemperaturaMin, m.TemperaturaMed, m.TemperaturaMax, m.Precipitazione
        FROM [4g_Storico].dbo.MeteoGiornaliero_Storico m
        WHERE m.IdVigneto IN (SELECT CAST(value AS int) FROM STRING_SPLIT(@Punti, ',')) AND m.Previsione = 0
          AND m.[Data] >= @Da AND m.[Data] < @InizioAnno
        """;

    private const string SelectRilievi = """
        SELECT r.IdVigneto, CAST(r.[Data] AS date) AS [Data], r.BBCH
        FROM dbo.VistaRilievoBBCH r
        WHERE r.[Data] >= @Da AND r.[Data] < @Oggi AND r.BBCH > 0
        """;

    public async Task<DatiFenologia> LeggiAsync(IReadOnlyCollection<int> aziende, DateOnly oggi, CancellationToken ct = default)
    {
        await using var conn = new SqlConnection(connessione);
        await conn.OpenAsync(ct);
        var enti = aziende.ToHashSet();

        var tutti = new List<VignetoFenologia>();
        await using (var c = Comando(conn, SelectVigneti))
        {
            c.Parameters.Add(new SqlParameter("@Enti", string.Join(',', enti.Order())));
            await using var r = await c.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                if (LeggiVigneto(r) is { } v) tutti.Add(v);
        }
        var vigneti = tutti.Where(v => enti.Contains(v.IdEnte)).ToList();
        var punti = tutti.Where(v => v.ElaboraMeteo && v.Latitudine is not null).ToList();

        var elencoPunti = string.Join(',', punti.Select(p => p.IdVigneto).Order());
        var da = new DateOnly(oggi.Year - 1, 9, 1);
        var correnti = new Dictionary<(int, DateOnly), GiornoMeteo>();
        await using (var c = Comando(conn, SelectMeteo))
        {
            c.Parameters.Add(new SqlParameter("@Punti", elencoPunti));
            Date(c, "@Da", da);
            Date(c, "@Oggi", oggi);
            await LeggiMeteoAsync(c, correnti, ct);
        }
        var storici = new Dictionary<(int, DateOnly), GiornoMeteo>();
        var avvisi = new List<string>();
        try
        {
            await using var c = Comando(conn, SelectMeteoStorico);
            c.Parameters.Add(new SqlParameter("@Punti", elencoPunti));
            Date(c, "@Da", da);
            Date(c, "@InizioAnno", new DateOnly(oggi.Year, 1, 1));
            await LeggiMeteoAsync(c, storici, ct);
        }
        catch (SqlException ex)
        {
            avvisi.Add($"meteo storico (4g_Storico) non letto, i giorni prima del 1/1 usano la climatologia: {ex.Message}");
        }
        var meteo = UnisciMeteo(correnti, storici);

        var perimetro = vigneti.Select(v => v.IdVigneto).ToHashSet();
        var rilievi = new Dictionary<int, List<BbchRilevato>>();
        await using (var c = Comando(conn, SelectRilievi))
        {
            Date(c, "@Da", new DateOnly(oggi.Year - 1, 1, 1));
            Date(c, "@Oggi", oggi);
            await using var r = await c.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                if (r.Intero("IdVigneto") is { } id && perimetro.Contains(id) && r.Data("Data") is { } d && r.Intero("BBCH") is { } b)
                {
                    if (!rilievi.TryGetValue(id, out var lista)) rilievi[id] = lista = [];
                    lista.Add(new BbchRilevato(d, b));
                }
        }
        return new DatiFenologia(vigneti, punti, rilievi, meteo, avvisi);
    }

    private static async Task LeggiMeteoAsync(SqlCommand c, Dictionary<(int, DateOnly), GiornoMeteo> giorni, CancellationToken ct)
    {
        await using var r = await c.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            if (r.Intero("IdVigneto") is { } id && LeggiMeteo(r) is { } g)
                giorni.TryAdd((id, g.Data), g);
    }

    /// <summary>Meteo per punto, in ordine di data: un giorno una volta sola, quello di <c>MeteoGiornaliero</c> se c'è in tutte e due.</summary>
    public static Dictionary<int, List<GiornoMeteo>> UnisciMeteo(IReadOnlyDictionary<(int, DateOnly), GiornoMeteo> correnti,
        IReadOnlyDictionary<(int, DateOnly), GiornoMeteo> storici)
    {
        var meteo = new Dictionary<int, List<GiornoMeteo>>();
        foreach (var (chiave, g) in correnti.Concat(storici.Where(s => !correnti.ContainsKey(s.Key))))
        {
            if (!meteo.TryGetValue(chiave.Item1, out var lista)) meteo[chiave.Item1] = lista = [];
            lista.Add(g);
        }
        foreach (var lista in meteo.Values) lista.Sort((a, b) => a.Data.CompareTo(b.Data));
        return meteo;
    }

    /// <summary>Una riga di vigneto; null senza Id o azienda. Posizione: coordinate, altrimenti centro del poligono.</summary>
    public static VignetoFenologia? LeggiVigneto(IDataRecord r)
    {
        if (r.Intero("IdVigneto") is not { } id || r.Intero("IdEnte") is not { } ente) return null;
        var (lat, lon) = (r.Reale("Latitudine"), r.Reale("Longitudine"));
        if (!Valida(lat, lon)) (lat, lon) = (r.Reale("LatPoligono"), r.Reale("LonPoligono"));
        if (!Valida(lat, lon)) (lat, lon) = (null, null);
        return new VignetoFenologia(id, ente, r.Testo("Vitigno")?.Trim(), lat, lon, r.Reale("QuotaSLM"), r.Intero("AnnoImpianto"),
            r.Intero("ElaboraMeteo") == 1);
    }

    /// <summary>Un giorno di meteo: Tmin = Tmax = 0 vale mancante; Tmed mancante = media di Tmin e Tmax.</summary>
    public static GiornoMeteo? LeggiMeteo(IDataRecord r)
    {
        if (r.Data("Data") is not { } d) return null;
        var (min, med, max) = (r.Reale("TemperaturaMin"), r.Reale("TemperaturaMed"), r.Reale("TemperaturaMax"));
        if (min == 0 && max == 0) (min, med, max) = (null, null, null);
        return new GiornoMeteo(d, med ?? (min + max) / 2, r.Reale("Precipitazione"));
    }

    private static bool Valida(double? lat, double? lon) =>
        lat is >= -90 and <= 90 && lon is >= -180 and <= 180 && !(lat == 0 && lon == 0);

    private static SqlCommand Comando(SqlConnection conn, string sql)
    {
        var c = conn.CreateCommand();
        c.CommandText = sql;
        c.CommandTimeout = 300;
        return c;
    }

    private static void Date(SqlCommand c, string nome, DateOnly giorno) =>
        c.Parameters.Add(new SqlParameter(nome, SqlDbType.Date) { Value = giorno.ToDateTime(TimeOnly.MinValue) });
}
