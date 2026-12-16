using System.Text.Json;
using System.Text.Json.Nodes;
using ProgettoMappe.Contracts;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>
/// L'aspetto dei grafici cambiato parlando con la slide (task #513, REPORT-COME-GIOVANNI.md punto 3): per slide un oggetto
/// {chiave del grafico: {proprietà ammesse da <see cref="ChatSlide.ProprietaGrafico"/>}} salvato come commento <c>rfs2.grafici.N</c>
/// dell'annata (versionato: ogni salvataggio è una versione, «Annulla» rimette quella di prima). Nella pagina uno script lo applica a
/// DATI prima che il kit disegni, così vale anche nel PDF e nella versione pubblicata.
/// </summary>
public static class GraficiSlide2
{
    public static string IdSlide(int numero) => $"rfs2.grafici.{numero}";

    /// <summary>Le scelte salvate per slide (ultima versione, vuota = niente), dall'edizione dell'annata.</summary>
    public static IReadOnlyDictionary<int, JsonObject> Da(EdizioneReportDto? edizione)
    {
        var r = new Dictionary<int, JsonObject>();
        foreach (var g in (edizione?.Commenti ?? []).Where(c => c.Lingua == "it" && c.IdSezione.StartsWith("rfs2.grafici.", StringComparison.Ordinal))
                     .GroupBy(c => c.IdSezione))
        {
            if (!int.TryParse(g.Key["rfs2.grafici.".Length..], out var n) || g.MaxBy(c => c.Versione)?.Testo is not { Length: > 0 } testo)
                continue;
            try
            {
                if (JsonNode.Parse(testo) is JsonObject o && Pulito(o) is { Count: > 0 } p)
                    r[n] = p;
            }
            catch (JsonException)
            {
            }
        }
        return r;
    }

    /// <summary>Solo chiavi valide e proprietà ammesse (quello che arriva dal browser non si prende com'è).</summary>
    public static JsonObject Pulito(JsonObject o)
    {
        var r = new JsonObject();
        foreach (var (chiave, props) in o)
        {
            if (props is not JsonObject po || chiave.Length is 0 or > 60 || !chiave.All(char.IsAsciiLetterOrDigit))
                continue;
            var buone = new JsonObject();
            foreach (var (k, v) in po)
                if (ChatSlide.ProprietaGrafico.Contains(k) && ChatSlide.Ammessa(k, v))
                    buone[k] = v?.DeepClone();
            if (buone.Count > 0)
                r[chiave] = buone;
        }
        return r;
    }

    /// <summary>Lo script che applica le scelte a DATI prima del disegno (va messo prima delle funzioni del kit).</summary>
    public static string Script(IReadOnlyDictionary<int, JsonObject> scelte) =>
        "<script>\n/* Mappe (task #513): aspetto dei grafici cambiato parlando con la slide. */\nwindow.MAPPE_GRAFICI = " +
        JsonSerializer.Serialize(scelte.ToDictionary(s => s.Key.ToString(System.Globalization.CultureInfo.InvariantCulture), s => s.Value))
            .Replace("</", "<\\/", StringComparison.Ordinal) + ";\n" + Codice + "\n</script>\n";

    private const string Codice = """
        window.mappeApplicaGrafico = function(d, props){
          if (!d || !props) return;
          Object.keys(props).forEach(function(k){
            if (k !== "togli") { d[k] = props[k]; return; }
            var via = (props.togli || []).map(String);
            if (d.categorie) {
              var tieni = d.categorie.map(function(c, i){ return via.indexOf(String(c)) < 0 ? i : -1; }).filter(function(i){ return i >= 0; });
              function filtra(a){ return Array.isArray(a) && a.length === d.categorie.length ? tieni.map(function(i){ return a[i]; }) : a; }
              (d.serie || []).forEach(function(s){ s.valori = filtra(s.valori); if (s.colori) s.colori = filtra(s.colori); });
              d.valori = filtra(d.valori); d.sottoCategorie = filtra(d.sottoCategorie); d.base = filtra(d.base);
              d.categorie = tieni.map(function(i){ return d.categorie[i]; });
            }
            if (d.punti) d.punti = d.punti.filter(function(p){ return via.indexOf(String(p.nome)) < 0; });
            if (d.etichette && d.valori && d.etichette.length === d.valori.length) {
              var t2 = d.etichette.map(function(c, i){ return via.indexOf(String(c)) < 0 ? i : -1; }).filter(function(i){ return i >= 0; });
              d.valori = t2.map(function(i){ return d.valori[i]; }); if (d.colori) d.colori = t2.map(function(i){ return d.colori[i]; });
              d.etichette = t2.map(function(i){ return d.etichette[i]; });
            }
          });
        };
        if (typeof DATI !== "undefined") Object.keys(window.MAPPE_GRAFICI || {}).forEach(function(n){
          var s = window.MAPPE_GRAFICI[n]; Object.keys(s).forEach(function(k){ window.mappeApplicaGrafico(DATI[k], s[k]); }); });
        """;
}
