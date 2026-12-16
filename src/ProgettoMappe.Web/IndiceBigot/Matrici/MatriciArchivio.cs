using System.Text.Json;
using System.Text.Json.Nodes;
using ProgettoMappe.Contracts;

namespace ProgettoMappe.Web.IndiceBigot.Matrici;

/// <summary>
/// Le scelte della pagina a matrici (task #513) fra la pagina e l'archivio provvisorio (#511). La pagina (versione 3 del prototipo
/// di Giovanni) salva tre raccolte di documenti: <c>correzioni</c> (una cella, chiave «vigneto_parametro_colonna»), <c>righe</c>
/// (produzione e sanità di un vigneto) e <c>conferme</c> (un parametro). Ogni documento diventa un dato dell'archivio con
/// parametro <c>matrice.…</c>, il documento com'è nel testo e, per le celle, il valore e il motivo nelle loro colonne.
/// </summary>
public static class MatriciArchivio
{
    public const string Correzioni = "correzioni", Righe = "righe", Conferme = "conferme";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Il dato da salvare per un documento della pagina (null = tolto); null se il documento non è valido.</summary>
    /// <remarks>
    /// I sotto-vigneti hanno nella pagina (versione 9 del prototipo) id = «IdVigneto-IdSubVigneto»: nell'archivio il dato va sul
    /// vigneto, se il sotto-vigneto è suo (<paramref name="padreDi"/>), con il parametro <c>matrice.s{IdSubVigneto}.…</c>.
    /// </remarks>
    public static SalvaMatriceDto? DaDocumento(int azienda, int anno, string? raccolta, string? id, JsonObject? doc, string autore,
        Func<int, int?>? padreDi = null)
    {
        if (string.IsNullOrWhiteSpace(id))
            return null;
        // Vigneto dell'archivio e prefisso del parametro per un id della pagina («vigneto» o «vigneto-sottovigneto»).
        (int Vigneto, string Prefisso)? Dove(string idPagina)
        {
            var p = idPagina.Split('-');
            if (p.Length == 1)
                return int.TryParse(p[0], out var v) && v > 0 ? (v, MatriciIndice.Prefisso) : null;
            return p.Length == 2 && int.TryParse(p[0], out var vg) && int.TryParse(p[1], out var sv) && sv > 0 && padreDi?.Invoke(sv) == vg
                ? (vg, $"{MatriciIndice.Prefisso}s{sv}.") : null;
        }
        switch (raccolta)
        {
            case Correzioni:
            {
                var parti = id.Split('_', 3);
                if (parti.Length != 3 || Dove(parti[0]) is not var (vigneto, prefisso))
                    return null;
                var parametro = $"{prefisso}c.{parti[1]}.{parti[2]}";
                if (doc is null)
                    return new(azienda, anno, vigneto, parametro, null, null, ArchivioDati.Forzato, "tolta dalla pagina a matrici", autore);
                var motivo = Taglia(Testo(doc["motivo"]), ArchivioDati.TestoMassimo);
                var tipo = Testo(doc["tipo"]) == "ia" ? ArchivioDati.Ricostruito : ArchivioDati.Forzato;
                var copia = Pulito(doc, "motivo", "quando");
                copia["par"] = parti[1];
                copia["col"] = parti[2];
                return new(azienda, anno, vigneto, parametro, Numero(doc["valore"]), Testo(copia), tipo, motivo, autore);
            }
            case Righe:
            {
                if (Dove(id) is not var (vigneto, prefisso))
                    return null;
                var parametro = prefisso + "riga";
                if (doc is null)
                    return new(azienda, anno, vigneto, parametro, null, null, ArchivioDati.Forzato, "", autore);
                var copia = Pulito(doc, "quando");
                return new(azienda, anno, vigneto, parametro, null, Testo(copia), ArchivioDati.Forzato, "", autore);
            }
            case Conferme:
            {
                var parametro = MatriciIndice.Prefisso + "conferma." + id;
                if (doc is null)
                    return new(azienda, anno, 0, parametro, null, null, ArchivioDati.Forzato, "", autore);
                var ok = doc["ok"] is JsonValue v && v.TryGetValue<bool>(out var b) && b;
                var copia = Pulito(doc, "quando");
                copia["par"] = id;
                return new(azienda, anno, 0, parametro, ok ? 1 : 0, Testo(copia), ArchivioDati.Forzato, "", autore);
            }
            default:
                return null;
        }
    }

    /// <summary>Le tre raccolte per la pagina, ricostruite dai dati attivi dell'archivio (i tolti non ci sono).</summary>
    public static Dictionary<string, Dictionary<string, JsonObject>> Iniziali(IEnumerable<DatoArchivioDto> dati)
    {
        var r = new Dictionary<string, Dictionary<string, JsonObject>> { [Correzioni] = [], [Righe] = [], [Conferme] = [] };
        foreach (var d in dati.Where(d => MatriciIndice.DiMatrice(d.Parametro) && !string.IsNullOrWhiteSpace(d.Testo)))
        {
            JsonObject? doc;
            try { doc = JsonNode.Parse(d.Testo!) as JsonObject; }
            catch (JsonException) { continue; }
            if (doc is null)
                continue;
            doc["quando"] = d.CreatoIl.ToString("O");
            var resto = d.Parametro[MatriciIndice.Prefisso.Length..];
            var idPagina = d.IdVigneto.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (resto.Length > 2 && resto[0] == 's' && resto.IndexOf('.') is var punto and > 1 && int.TryParse(resto[1..punto], out var idSub))
            {
                idPagina = $"{d.IdVigneto}-{idSub}";
                resto = resto[(punto + 1)..];
            }
            if (resto.StartsWith("c.", StringComparison.Ordinal))
            {
                if (!string.IsNullOrEmpty(d.Motivo))
                    doc["motivo"] = d.Motivo;
                r[Correzioni][$"{idPagina}_{Testo(doc["par"])}_{Testo(doc["col"])}"] = doc;
            }
            else if (resto == "riga")
                r[Righe][idPagina] = doc;
            else if (resto.StartsWith("conferma.", StringComparison.Ordinal))
                r[Conferme][resto["conferma.".Length..]] = doc;
        }
        return r;
    }

    private static JsonObject Pulito(JsonObject doc, params string[] via)
    {
        var copia = (JsonObject)doc.DeepClone();
        foreach (var k in via)
            copia.Remove(k);
        return copia;
    }

    private static string? Testo(JsonNode? n) => n switch
    {
        null => null,
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        JsonObject o => o.ToJsonString(Json),
        _ => n.ToJsonString(Json),
    };

    private static double? Numero(JsonNode? n) =>
        n is JsonValue v && double.TryParse(v.TryGetValue<string>(out var s) ? s : v.ToJsonString(),
            System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;

    private static string Taglia(string? s, int massimo) => s is null ? "" : s.Length <= massimo ? s : s[..massimo];
}
