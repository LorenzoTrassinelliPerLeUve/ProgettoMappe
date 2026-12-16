using System.Text.Json;
using System.Text.Json.Nodes;

namespace ProgettoMappe.Web.IndiceBigot.Matrici;

/// <summary>
/// La pagina a matrici del controllo dell'indice (task #513): l'HTML della versione 3 del prototipo di Giovanni
/// (<c>matrici.html</c>, risorsa dell'assembly) con i dati di <see cref="DatiMatrici"/> e, al posto del salvataggio di claude.ai
/// (<c>window.claude.use('db')</c>), un piccolo adattatore che legge le scelte già salvate e manda le nuove a Mappe, che le scrive
/// nell'archivio provvisorio (<see cref="MatriciArchivio"/>).
/// </summary>
public static class PaginaMatrici
{
    private static readonly Lazy<string> Modello = new(() =>
    {
        using var flusso = typeof(PaginaMatrici).Assembly.GetManifestResourceStream("ProgettoMappe.Web.matrici.html")
            ?? throw new InvalidOperationException("Manca la risorsa matrici.html");
        using var lettore = new StreamReader(flusso);
        var html = lettore.ReadToEnd();
        // Il prototipo è scritto per il 2026: gli anni seguono l'annata scelta.
        html = html.Replace("const ANNI = ['2018','2019','2020','2021','2022','2023','2024','2025','2026'];",
            "const ANNI = Array.from({length: 9}, (_, i) => String(D.anno - 8 + i));", StringComparison.Ordinal);
        var inizio = html.IndexOf("const ANNI = Array.from", StringComparison.Ordinal);
        return inizio < 0 ? html : html[..inizio] + html[inizio..].Replace("'2026'", "String(D.anno)", StringComparison.Ordinal);
    });

    public static string Crea(JsonObject dati, Dictionary<string, Dictionary<string, JsonObject>> iniziali, string salva, string indietro)
    {
        var azienda = dati["azienda"]?.GetValue<string>() ?? "";
        var anno = dati["anno"]?.GetValue<int>() ?? 0;
        // Dentro <script type="application/json">: «</» non deve chiudere lo script.
        var json = dati.ToJsonString().Replace("</", "<\\/", StringComparison.Ordinal);
        var adattatore = "<script>\n/* Mappe (task #513): le correzioni nell'archivio provvisorio di Mappe al posto del salvataggio di claude.ai. */\n"
            + "window.MAPPE_MATRICI = " + JsonSerializer.Serialize(new { salva, iniziali }).Replace("</", "<\\/", StringComparison.Ordinal) + ";\n"
            + Adattatore + "\n</script>\n";
        var html = Modello.Value
            .Replace("__TITOLO__", Html($"{azienda} · controllo dati {anno}"), StringComparison.Ordinal)
            .Replace("__AZIENDA__", Html(azienda), StringComparison.Ordinal)
            .Replace("__INDIETRO__", Html(indietro), StringComparison.Ordinal)
            .Replace("<title>Matrici di controllo</title>", $"<title>{Html($"Matrici {azienda} {anno}")}</title>", StringComparison.Ordinal)
            .Replace("__DATI__", json, StringComparison.Ordinal);
        var dove = html.IndexOf("<script id=\"dati\"", StringComparison.Ordinal);
        return dove < 0 ? html : html[..dove] + adattatore + html[dove..];
    }

    /// <summary>Solo &amp; &lt; &gt; " (WebUtility.HtmlEncode codificherebbe anche «·» e le lettere accentate).</summary>
    private static string Html(string s) =>
        s.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal);

    private const string Adattatore = """
        (function(){
          var M = window.MAPPE_MATRICI;
          function invia(coll, id, doc){
            return fetch(M.salva, { method: "POST", headers: { "Content-Type": "application/json" }, credentials: "same-origin",
                body: JSON.stringify({ coll: coll, id: id, doc: doc }) })
              .then(function(r){ if (r.ok) return; return r.text().then(function(t){ throw new Error(t || ("errore " + r.status)); }); });
          }
          var db = {
            collection: function(coll){ return { onSnapshot: function(ok){
              var o = (M.iniziali && M.iniziali[coll]) || {};
              setTimeout(function(){ ok({ docs: Object.keys(o).map(function(id){ return { id: id, data: function(){ return o[id]; } }; }) }); }, 0);
              return function(){}; } }; },
            doc: function(percorso){ var i = percorso.indexOf("/"), coll = percorso.slice(0, i), id = percorso.slice(i + 1);
              return { set: function(d){ return invia(coll, id, d); }, delete: function(){ return invia(coll, id, null); } }; }
          };
          window.claude = { use: function(){ return Promise.resolve(db); } };
        })();
        """;
}
