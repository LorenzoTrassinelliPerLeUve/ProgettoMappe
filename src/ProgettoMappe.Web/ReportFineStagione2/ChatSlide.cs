using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>
/// «Modificare la slide parlando» (task #513, pezzo C; Giovanni 16/12: «in questa slide fai così»): il consulente scrive una richiesta,
/// Claude propone i testi nuovi della slide, il consulente li tiene o no. Solo i testi: i numeri dei dati non si cambiano qui (si
/// correggono nel controllo dell'indice o nelle matrici). La chiave dell'API sta in un file (<c>ReportFineStagione2:Chat:FileChiave</c>,
/// per esempio <c>~/segreti/anthropic.txt</c>, lo scrive il proprietario): vuoto o file assente = chat spenta. Mai nel codice né nei log.
/// </summary>
public sealed class ChatSlide(HttpClient http, IConfiguration configurazione, ILogger<ChatSlide> logger)
{
    public const string ModelloPredefinito = "claude-sonnet-5";
    public const int MassimoTesti = 80, MassimoRichiesta = 1000, MassimoTesto = 1500;

    public sealed record Modifica(int I, string Testo);
    public sealed record Risposta(string Messaggio, IReadOnlyList<Modifica> Modifiche);

    /// <summary>La chiave letta dal file a ogni richiesta (così si cambia senza riavviare); null = chat spenta.</summary>
    private string? Chiave()
    {
        var file = configurazione["ReportFineStagione2:Chat:FileChiave"];
        if (string.IsNullOrWhiteSpace(file))
            return null;
        if (file.StartsWith("~/", StringComparison.Ordinal))
            file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), file[2..]);
        try
        {
            return File.Exists(file) && File.ReadAllText(file).Trim() is { Length: > 0 } k ? k : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Chat della slide: file della chiave non leggibile ({Tipo})", ex.GetType().Name);
            return null;
        }
    }

    public bool Accesa => Chiave() is not null;

    public const string Istruzioni = """
        Sei l'assistente di un consulente agronomo di Perleuve che sta rifinendo una slide del report di fine stagione per un'azienda
        vitivinicola. Ricevi i testi della slide, numerati, e una richiesta del consulente. Proponi i testi da cambiare.
        Regole:
        - Cambia solo i testi che servono alla richiesta; lascia uguali gli altri.
        - Non inventare e non cambiare numeri o dati: se la richiesta chiede di correggere un dato, non toccarlo e spiega che si corregge
          nel controllo dell'indice o nelle matrici di Mappe.
        - Italiano semplice, frasi corte, nessun trattino lungo o medio, niente maiuscolo per enfasi.
        - Rispondi SOLO con un oggetto JSON: {"risposta": "una o due frasi per il consulente", "modifiche": [{"i": numero, "testo": "testo nuovo"}]}.
        """;

    /// <summary>Il messaggio per Claude: numero della slide, testi numerati, richiesta.</summary>
    public static string Domanda(int slide, IReadOnlyList<string> testi, string richiesta)
    {
        var sb = new StringBuilder();
        sb.Append("Slide ").Append(slide).AppendLine(". Testi:");
        for (var i = 0; i < testi.Count; i++)
            sb.Append('[').Append(i).Append("] ").AppendLine(testi[i].ReplaceLineEndings(" "));
        sb.AppendLine().Append("Richiesta del consulente: ").Append(richiesta.Trim());
        return sb.ToString();
    }

    /// <summary>La risposta di Claude letta dal suo JSON; modifiche fuori dall'elenco dei testi scartate. Null se non si capisce.</summary>
    public static Risposta? Leggi(string testo, int quantiTesti)
    {
        var inizio = testo.IndexOf('{');
        var fine = testo.LastIndexOf('}');
        if (inizio < 0 || fine <= inizio)
            return null;
        try
        {
            if (JsonNode.Parse(testo[inizio..(fine + 1)]) is not JsonObject o)
                return null;
            var modifiche = (o["modifiche"] as JsonArray ?? [])
                .Select(m => m is JsonObject mo && mo["i"] is JsonValue vi && vi.TryGetValue<int>(out var i) && mo["testo"] is JsonValue vt
                    && vt.TryGetValue<string>(out var t) ? new Modifica(i, t.Trim()) : null)
                .OfType<Modifica>().Where(m => m.I >= 0 && m.I < quantiTesti && m.Testo.Length is > 0 and <= MassimoTesto)
                .GroupBy(m => m.I).Select(g => g.Last()).ToList();
            var messaggio = o["risposta"] is JsonValue r && r.TryGetValue<string>(out var s) ? s.Trim() : "";
            return new Risposta(messaggio.Length > 0 ? messaggio : modifiche.Count > 0 ? "Ecco la proposta." : "Nessuna modifica proposta.", modifiche);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Chiede a Claude; null = chat spenta (manca la chiave). Eccezioni di rete all'uscita.</summary>
    public async Task<Risposta?> ChiediAsync(int slide, IReadOnlyList<string> testi, string richiesta, CancellationToken ct)
    {
        if (Chiave() is not { } chiave)
            return null;
        var corpo = new JsonObject
        {
            ["model"] = configurazione["ReportFineStagione2:Chat:Modello"] is { Length: > 0 } m ? m : ModelloPredefinito,
            ["max_tokens"] = 2000,
            ["system"] = Istruzioni,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = Domanda(slide, testi, richiesta) }),
        };
        using var richiestaHttp = new HttpRequestMessage(HttpMethod.Post, "https://api.anthropic.com/v1/messages")
        {
            Content = new StringContent(corpo.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        richiestaHttp.Headers.Add("x-api-key", chiave);
        richiestaHttp.Headers.Add("anthropic-version", "2023-06-01");
        richiestaHttp.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var risposta = await http.SendAsync(richiestaHttp, ct);
        if (!risposta.IsSuccessStatusCode)
        {
            logger.LogWarning("Chat della slide: Claude ha risposto {Stato}", (int)risposta.StatusCode);
            return new Risposta("Claude non risponde adesso: riprova fra poco.", []);
        }
        using var doc = JsonDocument.Parse(await risposta.Content.ReadAsStringAsync(ct));
        var testo = string.Concat(doc.RootElement.GetProperty("content").EnumerateArray()
            .Where(c => c.TryGetProperty("type", out var t) && t.GetString() == "text").Select(c => c.GetProperty("text").GetString()));
        return Leggi(testo, testi.Count) ?? new Risposta("Non ho capito la risposta di Claude: riprova con altre parole.", []);
    }

    /// <summary>Lo script della chat nella pagina del report (solo per chi può salvare): pannello, invio, «Tieni» che salva come il tasto E.</summary>
    public static string Script(string indirizzo) => """
        <script>
        /* Mappe (task #513): modificare la slide parlando con Claude. Le modifiche tenute si salvano come quelle del tasto E. */
        (function(){
          if (/[?&]stampa/.test(location.search) || location.protocol === "file:") return; // mai nel PDF né nel file scaricato
          var URL = "__URL__";
          var SEL = "__SEL__";
          var b = document.createElement("button"); b.type = "button"; b.textContent = "Parla con la slide";
          b.style.cssText = "position:fixed;left:14px;bottom:14px;z-index:98;font:600 15px Montserrat,Arial,sans-serif;background:#3c3950;color:#fff;border:0;border-radius:8px;padding:9px 14px;cursor:pointer";
          var p = document.createElement("div"); p.hidden = true;
          p.style.cssText = "position:fixed;left:14px;bottom:60px;z-index:98;width:min(420px,92vw);max-height:70vh;overflow:auto;background:#fff;border:1px solid #ccc;border-radius:10px;box-shadow:0 8px 30px rgba(0,0,0,.2);padding:12px;font:15px 'Source Sans 3',Arial,sans-serif;color:#1A1A1A";
          p.innerHTML = '<b>Questa slide, parlando</b><div class="m" style="margin:8px 0;display:flex;flex-direction:column;gap:6px"></div>' +
            '<textarea rows="3" style="width:100%;box-sizing:border-box;font:inherit" placeholder="In questa slide fai così… (per esempio: scrivi che è la media delle medie)"></textarea>' +
            '<div style="display:flex;gap:8px;margin-top:6px"><button type="button" class="i" style="font:inherit;background:#5E9130;color:#fff;border:0;border-radius:6px;padding:6px 12px;cursor:pointer">Invia</button>' +
            '<span class="s" style="color:#6B6B6B;font-size:13px;align-self:center"></span></div>';
          document.body.appendChild(b); document.body.appendChild(p);
          var msgs = p.querySelector(".m"), area = p.querySelector("textarea"), invia = p.querySelector(".i"), stato = p.querySelector(".s");
          b.addEventListener("click", function(e){ e.stopPropagation(); p.hidden = !p.hidden; if (!p.hidden) area.focus(); });
          p.addEventListener("click", function(e){ e.stopPropagation(); });
          p.addEventListener("keydown", function(e){ e.stopPropagation(); });
          function riga(testo, mio){ var d = document.createElement("div"); d.textContent = testo;
            d.style.cssText = "padding:6px 8px;border-radius:8px;background:" + (mio ? "#e3f1d6;align-self:flex-end" : "#f1f1f1"); msgs.appendChild(d); return d; }
          function elementiSlide(){ var s = document.querySelector(".slide.active"); if (!s) return { s: null, el: [] };
            return { s: s, el: [].filter.call(s.querySelectorAll(SEL.split(",").map(function(x){ return x.replace(".slide", ""); }).join(",")), function(el){ return !el.closest("[data-grafico], #gantt, svg"); }) }; }
          function applica(el, modifiche){
            var dentro = document.body.classList.contains("editing");
            if (!dentro) document.dispatchEvent(new KeyboardEvent("keydown", { key: "e" }));
            modifiche.forEach(function(m){ if (el[m.i]) el[m.i].textContent = m.testo; });
            document.dispatchEvent(new Event("input"));
            if (!dentro) document.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape" }));
          }
          invia.addEventListener("click", function(){
            var richiesta = area.value.trim(); if (!richiesta) return;
            var x = elementiSlide(); if (!x.s) { stato.textContent = "Nessuna slide aperta."; return; }
            var n = parseInt(x.s.getAttribute("data-scheda"), 10) || 0;
            riga(richiesta, true); area.value = ""; stato.textContent = "Claude ci pensa…"; invia.disabled = true;
            fetch(URL, { method: "POST", headers: { "Content-Type": "application/json" }, credentials: "same-origin",
                body: JSON.stringify({ slide: n, testi: x.el.map(function(e){ return e.textContent.trim(); }), richiesta: richiesta }) })
              .then(function(r){ return r.json().then(function(j){ if (!r.ok) throw new Error(j.messaggio || ("errore " + r.status)); return j; }); })
              .then(function(j){
                var d = riga(j.messaggio, false);
                if (j.modifiche && j.modifiche.length) {
                  j.modifiche.forEach(function(m){ var q = document.createElement("div"); q.style.cssText = "font-size:13px;color:#3c3950;margin-top:4px"; q.textContent = "→ " + m.testo; d.appendChild(q); });
                  var t = document.createElement("button"); t.type = "button"; t.textContent = "Tieni";
                  t.style.cssText = "margin-top:6px;font:inherit;background:#5E9130;color:#fff;border:0;border-radius:6px;padding:4px 10px;cursor:pointer";
                  t.addEventListener("click", function(){ applica(x.el, j.modifiche); t.disabled = true; t.textContent = "Tenuta: si salva da sola"; });
                  d.appendChild(t);
                }
              })
              .catch(function(e){ riga("Non riesco: " + e.message, false); })
              .finally(function(){ stato.textContent = ""; invia.disabled = false; });
          });
        })();
        </script>

        """.Replace("__URL__", indirizzo, StringComparison.Ordinal).Replace("__SEL__", CorrezioniTesti.Selettore, StringComparison.Ordinal);
}
