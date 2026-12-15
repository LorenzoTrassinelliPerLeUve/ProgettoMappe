using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using ProgettoMappe.Contracts;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>
/// Le correzioni dei testi fatte con il tasto E del kit, salvate in Mappe (opzione B del proprietario, 15/12). Il kit le tiene nel
/// browser (localStorage, chiave «correzioni:» + percorso, una voce per elemento di testo con il testo di prima «o» e quello nuovo
/// «n») e le rimette solo se il testo di prima è ancora quello. Mappe non tocca il kit: aggiunge uno script che
/// <list type="bullet">
/// <item>all'apertura mette nel localStorage le correzioni salvate in Mappe (quelle ancora nel browser vincono: sono più nuove);</item>
/// <item>dopo ogni modifica (1,5 s di pausa) manda al server le correzioni, raggruppate per slide.</item>
/// </list>
/// Per slide, non per posizione nel report: la chiave è il numero del catalogo (con «#2», «#3» per le slide ripetute, come la 57) e
/// l'indice dell'elemento dentro la slide, così una slide aggiunta o tolta non sposta le correzioni delle altre. In Mappe sono
/// commenti della reportistica (report <c>rfs2</c>, edizione = annata, lingua it, id <c>rfs2.testi.57-2</c>), uno per slide.
/// </summary>
public static partial class CorrezioniTesti
{
    public const string Prefisso = "rfs2.testi.";

    /// <summary>Al massimo tante slide corrette per invio (il catalogo ne ha 83, alcune ripetute).</summary>
    public const int MassimoSlide = 200;

    /// <summary>«57#2» → «rfs2.testi.57-2»; null se la chiave non è di una slide.</summary>
    public static string? IdSezione(string chiave) =>
        FormaChiave().Match(chiave) is { Success: true } m
            ? Prefisso + m.Groups[1].Value + (m.Groups[2].Success ? "-" + m.Groups[2].Value : "")
            : null;

    /// <summary>«rfs2.testi.57-2» → «57#2»; null se l'id non è di una correzione.</summary>
    public static string? Chiave(string idSezione) =>
        idSezione.StartsWith(Prefisso, StringComparison.Ordinal) && FormaId().Match(idSezione[Prefisso.Length..]) is { Success: true } m
            ? m.Groups[1].Value + (m.Groups[2].Success ? "#" + m.Groups[2].Value : "")
            : null;

    /// <summary>Le correzioni salvate dell'edizione (l'ultima versione di ogni slide, vuota = nessuna), per chiave di slide.</summary>
    public static IReadOnlyDictionary<string, string> Da(EdizioneReportDto? edizione) =>
        (edizione?.Commenti ?? []).Where(c => c.Lingua == "it" && Chiave(c.IdSezione) is not null)
            .GroupBy(c => c.IdSezione).Select(g => g.MaxBy(c => c.Versione)!)
            .Where(c => !string.IsNullOrWhiteSpace(c.Testo) && c.Testo.Trim() != "{}")
            .ToDictionary(c => Chiave(c.IdSezione)!, c => c.Testo);

    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.Default };

    /// <summary>
    /// Le correzioni ricevute dal browser: per slide un oggetto {indice: {o, n}} (testo JSON compatto). Chiavi non valide o testi non
    /// oggetto si scartano; null se il corpo non è un oggetto.
    /// </summary>
    public static IReadOnlyDictionary<string, string>? Leggi(JsonElement corpo)
    {
        if (corpo.ValueKind != JsonValueKind.Object)
            return null;
        var risultato = new Dictionary<string, string>();
        foreach (var p in corpo.EnumerateObject().Take(MassimoSlide))
        {
            if (IdSezione(p.Name) is null || p.Value.ValueKind != JsonValueKind.Object)
                continue;
            risultato[p.Name] = p.Value.EnumerateObject().Any() ? JsonSerializer.Serialize(p.Value, Json) : "";
        }
        return risultato;
    }

    /// <summary>
    /// Lo script da mettere nel report prima delle funzioni del kit (quando le slide sono già nella pagina e il kit non ha ancora
    /// rimesso le correzioni). <paramref name="salva"/> = indirizzo POST delle correzioni; null = report da leggere soltanto.
    /// </summary>
    public static string Script(string? salva, IReadOnlyDictionary<string, string> correzioni)
    {
        var dati = JsonSerializer.Serialize(new
        {
            salva,
            correzioni = correzioni.ToDictionary(c => c.Key, c => JsonSerializer.Deserialize<JsonElement>(c.Value)),
        }, Json);
        return "<script>\n/* Mappe (task #444): correzioni dei testi salvate in Mappe; il kit di Marco resta com'è. */\nwindow.MAPPE_RFS2 = " + dati + ";\n"
            + CodiceScriptPronto + "\n</script>\n";
    }

    // Stesso selettore ed esclusioni di elementi() del kit (modello-report.html, «salvataggio automatico delle correzioni»): se Marco
    // lo cambia, va cambiato anche qui (lo controlla il test Correzioni_StessoSelettoreDelKit).
    public const string Selettore = ".slide h1, .slide h3, .slide .sotto, .slide .sottotitolo, .slide p, .slide li, .slide .n, .slide .l, .slide .c, .slide td, .slide th, .slide dt, .slide dd, .slide figcaption, .slide .fonte, .slide .sezione, .slide .etichetta, .slide .quando, .slide .cosa, .slide .chi, .slide .t, .slide .nota";

    private const string CodiceScript = """
        (function(){
          var M = window.MAPPE_RFS2; if (!M) return;
          if (location.protocol === "file:") M.salva = null; // file scaricato: rimette le correzioni, non salva
          var SEL = "__SEL__";
          var CH = "correzioni:" + decodeURIComponent(location.pathname);
          var conta = {}, perSez = {}, mappa = [];
          [].forEach.call(document.querySelectorAll(".slide"), function(s){ var n = s.getAttribute("data-scheda") || "x";
            conta[n] = (conta[n] || 0) + 1; s.setAttribute("data-mappe-sez", n + (conta[n] > 1 ? "#" + conta[n] : "")); });
          [].filter.call(document.querySelectorAll(SEL), function(el){ return !el.closest("[data-grafico], #gantt, svg"); })
            .forEach(function(el){ var s = el.closest(".slide"), k = s ? s.getAttribute("data-mappe-sez") : "x";
              perSez[k] = perSez[k] || 0; mappa.push([k, String(perSez[k]++)]); });
          try {
            var locale = JSON.parse(localStorage.getItem(CH) || "{}"), tutte = {};
            mappa.forEach(function(kj, i){ var s = M.correzioni[kj[0]]; if (s && s[kj[1]]) tutte[i] = s[kj[1]]; });
            Object.keys(locale).forEach(function(i){ tutte[i] = locale[i]; });
            if (Object.keys(tutte).length) localStorage.setItem(CH, JSON.stringify(tutte));
          } catch (e) {}
          if (!M.salva) return;
          var attesa = null, ultimo = JSON.stringify(M.correzioni);
          function avviso(t, colore){ var b = document.createElement("div"); b.textContent = t; b.className = "avviso-ripristino";
            b.style.cssText = "position:fixed;left:50%;bottom:14px;transform:translateX(-50%);z-index:99;background:" + colore + ";color:#fff;font:600 15px Montserrat,Arial,sans-serif;padding:10px 18px;border-radius:8px";
            document.body.appendChild(b); setTimeout(function(){ b.remove(); }, 3500); }
          function invia(){
            var locale = {}; try { locale = JSON.parse(localStorage.getItem(CH) || "{}"); } catch (e) {}
            var sez = {};
            Object.keys(locale).forEach(function(i){ var kj = mappa[i]; if (!kj) return; (sez[kj[0]] = sez[kj[0]] || {})[kj[1]] = locale[i]; });
            Object.keys(M.correzioni).forEach(function(k){ if (!sez[k]) sez[k] = {}; });
            var corpo = JSON.stringify(sez); if (corpo === ultimo) return;
            fetch(M.salva, { method: "POST", headers: { "Content-Type": "application/json" }, credentials: "same-origin", body: corpo })
              .then(function(r){ if (!r.ok) throw r; ultimo = corpo; M.correzioni = sez; avviso("Correzioni salvate in Mappe", "#5E9130"); })
              .catch(function(){ avviso("Correzioni non salvate in Mappe: restano in questo browser, riprova fra poco", "#1A1A1A"); });
          }
          document.addEventListener("input", function(){ clearTimeout(attesa); attesa = setTimeout(invia, 1500); });
        })();
        """;

    private static readonly string CodiceScriptPronto = CodiceScript.Replace("__SEL__", Selettore, StringComparison.Ordinal);

    /// <summary>Le correzioni salvate per azienda e annata; non leggibili = nessuna (il report esce lo stesso, senza correzioni).</summary>
    public static async Task<IReadOnlyDictionary<string, string>?> LeggiAsync(Services.ReportisticaApiClient reportistica, int azienda, int annata,
        CancellationToken ct)
    {
        try
        {
            return Da(await reportistica.GetEdizioneAsync(ImpostazioniReport2.Report, azienda,
                annata.ToString(System.Globalization.CultureInfo.InvariantCulture), ct));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>
    /// Salva le slide cambiate rispetto a quelle già salvate (una versione nuova per slide, vuota = correzioni tolte). Null se
    /// tutto è andato, altrimenti il primo errore dell'Api (per esempio il testo troppo lungo).
    /// </summary>
    public static async Task<string?> SalvaAsync(Services.ReportisticaApiClient reportistica, int azienda, int annata,
        IReadOnlyDictionary<string, string> nuove, string autore, int? idUtente, CancellationToken ct)
    {
        var edizione = annata.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var salvate = Da(await reportistica.GetEdizioneAsync(ImpostazioniReport2.Report, azienda, edizione, ct));
        foreach (var (chiave, testo) in nuove)
        {
            if (salvate.GetValueOrDefault(chiave, "") == testo)
                continue;
            var esito = await reportistica.SalvaCommentoAsync(ImpostazioniReport2.Report, azienda, edizione,
                new SalvaCommentoReportDto(IdSezione(chiave)!, "it", testo, autore), idUtente, ct);
            if (esito.Valore is null)
                return esito.Errore ?? "Correzione non salvata.";
        }
        return null;
    }

    /// <summary>Mette lo script prima del blocco delle funzioni del kit (l'ultimo &lt;script&gt; della pagina).</summary>
    public static string Inserisci(string html, string script)
    {
        var ultimo = html.LastIndexOf("<script>", StringComparison.Ordinal);
        return ultimo < 0 ? html : html[..ultimo] + script + html[ultimo..];
    }

    [GeneratedRegex(@"^(\d{1,2})(?:#(\d{1,2}))?$")]
    private static partial Regex FormaChiave();

    [GeneratedRegex(@"^(\d{1,2})(?:-(\d{1,2}))?$")]
    private static partial Regex FormaId();
}
