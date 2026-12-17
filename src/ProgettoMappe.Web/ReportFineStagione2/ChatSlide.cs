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
    /// <summary>Un cambio dell'aspetto di un grafico della slide: chiave del grafico in DATI e proprietà ammesse (<see cref="ProprietaGrafico"/>).</summary>
    public sealed record ModificaGrafico(string Chiave, IReadOnlyDictionary<string, JsonNode?> Proprieta);
    public sealed record Risposta(string Messaggio, IReadOnlyList<Modifica> Modifiche, IReadOnlyList<ModificaGrafico>? Grafici = null);

    /// <summary>
    /// Le proprietà dei grafici del kit che la chat può cambiare: caratteri, asse, dimensioni, etichette ogni N, e «togli» = le categorie
    /// (per esempio un'annata) da non mostrare. Mai i valori.
    /// </summary>
    public static readonly IReadOnlySet<string> ProprietaGrafico = new HashSet<string>
        { "dimCategorie", "dimValori", "ogni", "min", "max", "passo", "tacche", "w", "h", "decimali", "larghezzaBarra", "togli" };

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
        - Se ricevi «Fonti dell'azienda», usale solo per i fatti che dicono davvero: dopo ogni frase che ne viene scrivi la fonte fra
          parentesi tonde così come è nell'elenco, per esempio (Bacca: Report visita.pdf, 25/08/2026). Mai numeri di telefono, email,
          indirizzi o altri recapiti, mai cose personali che non servono alla slide. Quello che le fonti non dicono non lo scrivi.
        - Puoi cambiare l'aspetto dei grafici (chiavi dei grafici nei dati) solo con queste proprietà: dimCategorie e dimValori (grandezza dei
          caratteri, 12-24), ogni (un'etichetta dell'asse ogni N), min, max, passo, tacche (asse), w, h (dimensioni del disegno),
          decimali, larghezzaBarra, togli (elenco delle categorie da non mostrare, per esempio ["2019"]). Mai i valori.
        - Rispondi SOLO con un oggetto JSON: {"risposta": "una o due frasi per il consulente", "modifiche": [{"i": numero, "testo": "testo nuovo"}],
          "grafici": [{"chiave": "nome del grafico", "proprieta": {"dimCategorie": 20}}]}.
        """;

    /// <summary>Il messaggio per Claude: numero della slide, testi numerati, richiesta.</summary>
    public static string Domanda(int slide, IReadOnlyList<string> testi, string richiesta, string? dati = null,
        IReadOnlyList<ProgettoMappe.Web.Conoscenza.EstrattoFonte>? fonti = null)
    {
        var sb = new StringBuilder();
        sb.Append("Slide ").Append(slide).AppendLine(". Testi:");
        for (var i = 0; i < testi.Count; i++)
            sb.Append('[').Append(i).Append("] ").AppendLine(testi[i].ReplaceLineEndings(" "));
        if (!string.IsNullOrWhiteSpace(dati))
            sb.AppendLine().Append("Dati dei grafici della slide (JSON di Mappe): ").AppendLine(dati.Trim());
        if (fonti is { Count: > 0 })
        {
            sb.AppendLine().AppendLine("Fonti dell'azienda (estratti dai documenti e dalle chat in Bacca; usa solo questi fatti e cita la fonte):");
            foreach (var f in fonti)
                sb.Append("- (").Append(f.Fonte).Append(") ").AppendLine(f.Testo);
        }
        sb.AppendLine().Append("Richiesta del consulente: ").Append(richiesta.Trim());
        return sb.ToString();
    }

    public const int MassimoDati = 8000;

    /// <summary>
    /// La richiesta per «scrivi tutti i testi» (REPORT-COME-GIOVANNI.md punto 1, il report esce già fatto): Claude scrive i commenti
    /// dai dati della slide, con le regole del kit di Marco; non tocca titoli, etichette dei numeri, fonte e nota per il consulente.
    /// </summary>
    public const string RichiestaScriviTesti =
        "Scrivi tu i testi di commento di questa slide (sottotitolo, paragrafi, testi dei riquadri) leggendo i dati dei grafici e i numeri " +
        "già nella slide, come un consulente Perleuve che spiega l'annata al cliente: cosa dicono i dati, cosa c'è di diverso dagli anni " +
        "prima. Non cambiare il titolo, i numeri grandi, le etichette, la fonte e la nota per il consulente (l'ultimo testo). Se i dati " +
        "non bastano per dire qualcosa, lascia il testo com'è.";

    /// <summary>
    /// La richiesta della bozza di una slide del consulente (pezzo F, task #513): Claude sostituisce i testi d'esempio del modello con
    /// quello che dicono le fonti di Bacca, citandole; la slide resta una bozza da confermare (non va nel PDF finché non si conferma).
    /// </summary>
    public const string RichiestaBozza =
        "Scrivi la bozza dei testi di questa slide del consulente usando solo le Fonti dell'azienda: al posto dei testi d'esempio del " +
        "modello (anche dei segnaposto fra parentesi quadre) metti quello che le fonti dicono di questa azienda e di questa annata, con la " +
        "fonte fra parentesi tonde dopo ogni frase. Non cambiare il titolo e la nota per il consulente (l'ultimo testo). Se per un testo " +
        "le fonti non dicono niente, scrivi «da completare:» e cosa manca, senza parentesi quadre.";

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
            var grafici = (o["grafici"] as JsonArray ?? [])
                .Select(g => g is JsonObject go && go["chiave"] is JsonValue vc && vc.TryGetValue<string>(out var chiave) && go["proprieta"] is JsonObject pr
                    ? new ModificaGrafico(chiave, pr.Where(p => ProprietaGrafico.Contains(p.Key) && Ammessa(p.Key, p.Value))
                        .ToDictionary(p => p.Key, p => p.Value?.DeepClone()))
                    : null)
                .OfType<ModificaGrafico>().Where(g => g.Proprieta.Count > 0 && FormaChiave(g.Chiave)).ToList();
            var qualcosa = modifiche.Count > 0 || grafici.Count > 0;
            return new Risposta(messaggio.Length > 0 ? messaggio : qualcosa ? "Ecco la proposta." : "Nessuna modifica proposta.", modifiche, grafici);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool FormaChiave(string chiave) => chiave.Length is > 0 and <= 60 && chiave.All(char.IsAsciiLetterOrDigit);

    /// <summary>Numeri in un intervallo sensato; «togli» = elenco di al massimo 30 testi brevi.</summary>
    internal static bool Ammessa(string proprieta, JsonNode? valore)
    {
        if (proprieta == "togli")
            return valore is JsonArray a && a.Count <= 30 && a.All(x => x is JsonValue v && (v.TryGetValue<string>(out var t) ? t.Length <= 40 : v.TryGetValue<double>(out _)));
        if (valore is not JsonValue n || !double.TryParse(n.ToJsonString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x))
            return false;
        return proprieta switch
        {
            "dimCategorie" or "dimValori" => x is >= 10 and <= 30,
            "ogni" or "tacche" or "decimali" => x is >= 0 and <= 20,
            "w" or "h" => x is >= 200 and <= 2000,
            "larghezzaBarra" => x is >= 5 and <= 200,
            _ => Math.Abs(x) <= 1e7,
        };
    }

    /// <summary>Chiede a Claude; null = chat spenta (manca la chiave). Eccezioni di rete all'uscita.</summary>
    public async Task<Risposta?> ChiediAsync(int slide, IReadOnlyList<string> testi, string richiesta, CancellationToken ct, string? dati = null,
        IReadOnlyList<ProgettoMappe.Web.Conoscenza.EstrattoFonte>? fonti = null)
    {
        if (Chiave() is not { } chiave)
            return null;
        var corpo = new JsonObject
        {
            ["model"] = configurazione["ReportFineStagione2:Chat:Modello"] is { Length: > 0 } m ? m : ModelloPredefinito,
            ["max_tokens"] = 2000,
            ["system"] = Istruzioni,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = Domanda(slide, testi, richiesta, dati, fonti) }),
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

    /// <summary>
    /// Lo script della chat nella pagina del report (solo per chi può salvare, mai in stampa): pannello, invio con i dati dei grafici
    /// della slide, «Tieni» (testi salvati come il tasto E, grafici salvati in <c>…/grafici</c>), «Annulla», e «Scrivi tutti i testi»
    /// che fa scrivere a Claude i commenti di tutte le slide automatiche (<paramref name="automatiche"/>) dai loro dati.
    /// </summary>
    public static string Script(string indirizzo, IEnumerable<int>? automatiche = null, IEnumerable<int>? consulente = null) => """
        <script>
        /* Mappe (task #513): modificare la slide parlando con Claude. Le modifiche tenute si salvano come quelle del tasto E. */
        (function(){
          if (/[?&]stampa/.test(location.search) || location.protocol === "file:") return; // mai nel PDF né nel file scaricato
          var URL = "__URL__", URL_GRAFICI = URL.replace(/\/chat$/, "/grafici"), URL_BOZZA = URL.replace(/\/chat$/, "/bozza"), AUTO = __AUTO__, CONS = __CONS__;
          var SEL = "__SEL__".split(",").map(function(x){ return x.replace(".slide", ""); }).join(",");
          var b = document.createElement("button"); b.type = "button"; b.textContent = "Parla con la slide";
          b.style.cssText = "position:fixed;left:14px;bottom:14px;z-index:98;font:600 15px Montserrat,Arial,sans-serif;background:#3c3950;color:#fff;border:0;border-radius:8px;padding:9px 14px;cursor:pointer";
          var p = document.createElement("div"); p.hidden = true;
          p.style.cssText = "position:fixed;left:14px;bottom:60px;z-index:98;width:min(440px,92vw);max-height:72vh;overflow:auto;background:#fff;border:1px solid #ccc;border-radius:10px;box-shadow:0 8px 30px rgba(0,0,0,.2);padding:12px;font:15px 'Source Sans 3',Arial,sans-serif;color:#1A1A1A";
          p.innerHTML = '<b>Questa slide, parlando</b><div class="m" style="margin:8px 0;display:flex;flex-direction:column;gap:6px"></div>' +
            '<textarea rows="3" style="width:100%;box-sizing:border-box;font:inherit" placeholder="In questa slide fai così… (testi, caratteri del grafico, togli un\'annata)"></textarea>' +
            '<div style="display:flex;flex-wrap:wrap;gap:8px;margin-top:6px"><button type="button" class="i" style="font:inherit;background:#5E9130;color:#fff;border:0;border-radius:6px;padding:6px 12px;cursor:pointer">Invia</button>' +
            '<button type="button" class="t" style="font:inherit;background:#fff;color:#3c3950;border:1px solid #3c3950;border-radius:6px;padding:6px 12px;cursor:pointer">Scrivi tutti i testi</button>' +
            '<button type="button" class="bz" style="font:inherit;background:#fff;color:#3c3950;border:1px solid #F2C94C;border-radius:6px;padding:6px 12px;cursor:pointer">Bozze da Bacca</button>' +
            '<button type="button" class="ok" hidden style="font:inherit;background:#F2C94C;color:#1A1A1A;border:0;border-radius:6px;padding:6px 12px;cursor:pointer">Confermo questa slide</button>' +
            '<span class="s" style="color:#6B6B6B;font-size:13px;align-self:center"></span></div>';
          document.body.appendChild(b); document.body.appendChild(p);
          var msgs = p.querySelector(".m"), area = p.querySelector("textarea"), invia = p.querySelector(".i"), tutti = p.querySelector(".t"), stato = p.querySelector(".s");
          var bozze = p.querySelector(".bz"), conferma = p.querySelector(".ok");
          function attiva(){ return document.querySelector(".slide.active"); }
          function aggiornaConferma(){ var s = attiva(); conferma.hidden = !(s && s.hasAttribute("data-mappe-bozza")); }
          setInterval(aggiornaConferma, 700);
          function segnaBozza(n, statoBozza){ return fetch(URL_BOZZA, { method: "POST", headers: { "Content-Type": "application/json" }, credentials: "same-origin",
              body: JSON.stringify({ slide: n, stato: statoBozza }) }).then(function(r){ if (!r.ok) throw new Error("stato della bozza non salvato"); }); }
          b.addEventListener("click", function(e){ e.stopPropagation(); p.hidden = !p.hidden; if (!p.hidden) area.focus(); });
          p.addEventListener("click", function(e){ e.stopPropagation(); });
          p.addEventListener("keydown", function(e){ e.stopPropagation(); });
          function riga(testo, mio){ var d = document.createElement("div"); d.textContent = testo;
            d.style.cssText = "padding:6px 8px;border-radius:8px;background:" + (mio ? "#e3f1d6;align-self:flex-end" : "#f1f1f1"); msgs.appendChild(d); return d; }
          function bottone(testo, colore){ var t = document.createElement("button"); t.type = "button"; t.textContent = testo;
            t.style.cssText = "margin:6px 6px 0 0;font:inherit;background:" + colore + ";color:#fff;border:0;border-radius:6px;padding:4px 10px;cursor:pointer"; return t; }
          function elementi(s){ return [].filter.call(s.querySelectorAll(SEL), function(el){ return !el.closest("[data-grafico], #gantt, svg"); }); }
          function datiDi(s){ var o = {}; [].forEach.call(s.querySelectorAll("[data-grafico]"), function(g){ var k = g.getAttribute("data-grafico");
              if (typeof DATI !== "undefined" && DATI[k]) o[k] = DATI[k]; });
            var j = JSON.stringify(o); return j.length > 8000 ? j.slice(0, 8000) : j; }
          function chiedi(s, corpo){ corpo.slide = parseInt(s.getAttribute("data-scheda"), 10) || 0; corpo.testi = elementi(s).map(function(e){ return e.textContent.trim(); });
            corpo.dati = datiDi(s);
            return fetch(URL, { method: "POST", headers: { "Content-Type": "application/json" }, credentials: "same-origin", body: JSON.stringify(corpo) })
              .then(function(r){ return r.json().then(function(j){ if (!r.ok) throw new Error(j.messaggio || ("errore " + r.status)); return j; }); }); }
          function conModifica(f){ var dentro = document.body.classList.contains("editing");
            if (!dentro) document.dispatchEvent(new KeyboardEvent("keydown", { key: "e" }));
            f(); document.dispatchEvent(new Event("input"));
            if (!dentro) document.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape" })); }
          function ridisegna(){ var tot = document.querySelectorAll(".slide").length, i = parseInt((location.hash || "#1").slice(1), 10) || 1;
            (i < tot ? ["ArrowRight", "ArrowLeft"] : ["ArrowLeft", "ArrowRight"]).forEach(function(k){ document.dispatchEvent(new KeyboardEvent("keydown", { key: k })); }); }
          function salvaGrafici(n, oggetto){ return fetch(URL_GRAFICI, { method: "POST", headers: { "Content-Type": "application/json" }, credentials: "same-origin",
              body: JSON.stringify({ slide: n, grafici: oggetto }) }).then(function(r){ if (!r.ok) throw new Error("grafico non salvato"); }); }
          function tieni(s, j, d){
            var el = elementi(s), n = parseInt(s.getAttribute("data-scheda"), 10) || 0;
            var prima = el.map(function(e){ return e.textContent; });
            var primaGrafici = JSON.parse(JSON.stringify((window.MAPPE_GRAFICI || {})[n] || {}));
            if (j.modifiche && j.modifiche.length) conModifica(function(){ j.modifiche.forEach(function(m){ if (el[m.i]) el[m.i].textContent = m.testo; }); });
            var salvataggio = Promise.resolve();
            if (j.grafici && j.grafici.length) {
              var nuovo = JSON.parse(JSON.stringify(primaGrafici));
              j.grafici.forEach(function(g){ nuovo[g.chiave] = Object.assign(nuovo[g.chiave] || {}, g.proprieta);
                if (typeof DATI !== "undefined") window.mappeApplicaGrafico(DATI[g.chiave], g.proprieta); });
              (window.MAPPE_GRAFICI = window.MAPPE_GRAFICI || {})[n] = nuovo; ridisegna(); salvataggio = salvaGrafici(n, nuovo);
            }
            salvataggio.catch(function(e){ riga("Non salvato: " + e.message, false); });
            var a = bottone("Annulla", "#6B6B6B");
            a.addEventListener("click", function(){
              conModifica(function(){ prima.forEach(function(t, i){ if (el[i]) el[i].textContent = t; }); });
              if (j.grafici && j.grafici.length) salvaGrafici(n, primaGrafici).then(function(){ location.reload(); });
              a.disabled = true; a.textContent = "Annullata"; });
            d.appendChild(a);
          }
          invia.addEventListener("click", function(){
            var richiesta = area.value.trim(); if (!richiesta) return;
            var s = document.querySelector(".slide.active"); if (!s) { stato.textContent = "Nessuna slide aperta."; return; }
            riga(richiesta, true); area.value = ""; stato.textContent = "Claude ci pensa…"; invia.disabled = true;
            chiedi(s, { richiesta: richiesta })
              .then(function(j){
                var d = riga(j.messaggio, false);
                (j.modifiche || []).forEach(function(m){ var q = document.createElement("div"); q.style.cssText = "font-size:13px;color:#3c3950;margin-top:4px"; q.textContent = "→ " + m.testo; d.appendChild(q); });
                (j.grafici || []).forEach(function(g){ var q = document.createElement("div"); q.style.cssText = "font-size:13px;color:#3c3950;margin-top:4px"; q.textContent = "→ grafico " + g.chiave + ": " + JSON.stringify(g.proprieta); d.appendChild(q); });
                if ((j.modifiche && j.modifiche.length) || (j.grafici && j.grafici.length)) {
                  var t = bottone("Tieni", "#5E9130");
                  t.addEventListener("click", function(){ t.disabled = true; t.textContent = "Tenuta: si salva da sola"; tieni(s, j, d); });
                  d.appendChild(t);
                }
              })
              .catch(function(e){ riga("Non riesco: " + e.message, false); })
              .finally(function(){ stato.textContent = ""; invia.disabled = false; });
          });
          tutti.addEventListener("click", function(){
            var lista = [].filter.call(document.querySelectorAll(".slide[data-scheda]"), function(s){ return AUTO.indexOf(parseInt(s.getAttribute("data-scheda"), 10)) >= 0; });
            if (!lista.length || !confirm("Claude scrive i testi di " + lista.length + " slide dai loro dati. I testi di adesso si possono rimettere con il tasto E. Vado?")) return;
            tutti.disabled = invia.disabled = true; var fatte = 0, errori = 0;
            var d = riga("Scrivo i testi di " + lista.length + " slide…", false);
            lista.reduce(function(catena, s){ return catena.then(function(){
                stato.textContent = (fatte + errori + 1) + " di " + lista.length + "…";
                return chiedi(s, { scrivi: true }).then(function(j){ var el = elementi(s);
                    if (j.modifiche && j.modifiche.length) conModifica(function(){ j.modifiche.forEach(function(m){ if (el[m.i]) el[m.i].textContent = m.testo; }); });
                    fatte++; })
                  .catch(function(e){ errori++; if (errori === 1) riga("Una slide non è riuscita: " + e.message, false); }); }); }, Promise.resolve())
              .then(function(){ d.textContent = "Testi scritti in " + fatte + " slide" + (errori ? ", " + errori + " non riuscite" : "") + ". Si salvano da soli: guardali slide per slide."; })
              .finally(function(){ stato.textContent = ""; tutti.disabled = invia.disabled = false; });
          });
          // Pezzo F (task #513): bozze delle slide del consulente dai documenti e dalle chat in Bacca, con la fonte dopo ogni frase. La slide
          // resta gialla «da confermare» e fuori dal PDF e dal cliente finché una persona non preme «Confermo questa slide».
          bozze.addEventListener("click", function(){
            var lista = [].filter.call(document.querySelectorAll(".slide[data-scheda]"), function(s){ return CONS.indexOf(parseInt(s.getAttribute("data-scheda"), 10)) >= 0
              && (s.hasAttribute("data-mappe-da-scrivere") || s.hasAttribute("data-mappe-bozza")); });
            if (!lista.length) { riga("Nessuna slide del consulente da scrivere in questo report.", false); return; }
            if (!confirm("Claude scrive la bozza di " + lista.length + " slide del consulente dai documenti e dalle chat dell'azienda in Bacca, con la fonte dopo ogni frase. Le bozze restano gialle e fuori dal PDF finché non le confermi. Vado?")) return;
            bozze.disabled = tutti.disabled = invia.disabled = true; var fatte = 0, senza = [];
            var d = riga("Scrivo le bozze di " + lista.length + " slide…", false);
            lista.reduce(function(catena, s){ return catena.then(function(){
                var n = parseInt(s.getAttribute("data-scheda"), 10) || 0;
                stato.textContent = "slide " + n + "…";
                return chiedi(s, { bozza: true }).then(function(j){ var el = elementi(s);
                    if (!(j.modifiche && j.modifiche.length)) { senza.push(n + ": " + j.messaggio); return; }
                    conModifica(function(){ j.modifiche.forEach(function(m){ if (el[m.i]) el[m.i].textContent = m.testo; }); });
                    s.setAttribute("data-mappe-bozza", ""); fatte++;
                    return segnaBozza(n, "da-confermare"); })
                  .catch(function(e){ senza.push(n + ": " + e.message); }); }); }, Promise.resolve())
              .then(function(){ d.textContent = "Bozze scritte in " + fatte + " slide: sono gialle, leggile e confermale una per una." +
                  (senza.length ? " Non scritte: " + senza.join("; ") : ""); aggiornaConferma(); })
              .finally(function(){ stato.textContent = ""; bozze.disabled = tutti.disabled = invia.disabled = false; });
          });
          conferma.addEventListener("click", function(){
            var s = attiva(); if (!s || !s.hasAttribute("data-mappe-bozza")) return;
            var n = parseInt(s.getAttribute("data-scheda"), 10) || 0;
            if (!confirm("Confermi i testi della slide " + n + "? Da adesso va nel PDF e al cliente (le fonti fra parentesi toglile col tasto E se non servono).")) return;
            segnaBozza(n, "confermata").then(function(){ s.removeAttribute("data-mappe-bozza"); s.removeAttribute("data-mappe-da-scrivere"); riga("Slide " + n + " confermata.", false); aggiornaConferma(); })
              .catch(function(e){ riga("Non confermata: " + e.message, false); });
          });
        })();
        </script>

        """.Replace("__URL__", indirizzo, StringComparison.Ordinal).Replace("__SEL__", CorrezioniTesti.Selettore, StringComparison.Ordinal)
        .Replace("__AUTO__", JsonSerializer.Serialize((automatiche ?? []).Distinct().Order()), StringComparison.Ordinal)
        .Replace("__CONS__", JsonSerializer.Serialize((consulente ?? []).Distinct().Order()), StringComparison.Ordinal);
}
