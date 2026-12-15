using System.Text.Json;
using System.Text.RegularExpressions;
using ProgettoMappe.Contracts;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>
/// Le foto del consulente nel report 2.0 (opzione B del proprietario, 15/12, tappa B2). Il kit dice di sostituire a mano i riquadri
/// tratteggiati <c>&lt;figure class="foto segnaposto"&gt;</c> con <c>&lt;figure class="foto"&gt;&lt;img …&gt;</c>; in Mappe lo fa il
/// server, con le foto salvate nella reportistica (report <c>rfs2</c>, edizione = annata). Ogni foto ha un posto:
/// <list type="bullet">
/// <item>«{slide}.{i}» = l'i-esimo riquadro <c>figure.foto</c> della slide (da 0), «#2» per le slide ripetute come nelle correzioni;</item>
/// <item>«{slide}.sfondo» = la foto di sfondo delle slide «con foto» (la copertina, 68, 79).</item>
/// </list>
/// Le foto entrano nella pagina come <c>data:</c>: così valgono anche nel file scaricato, nel PDF e (tappa B3) nella pubblicazione.
/// In modalità E (tasto del kit) uno script aggiunge su ogni posto «Metti una foto» / «Togli»: il browser rimpicciolisce la foto
/// (lato lungo 2400 px, JPEG) e la manda al Web, che la passa all'Api.
/// </summary>
public static partial class FotoReport2
{
    /// <summary>Quello che manda il browser: il posto e la foto in base64 (JPEG già rimpicciolito; vuoto = togli).</summary>
    public sealed record Inviata(string Posto, string? Dati);

    /// <summary>Il lato lungo massimo della foto rimpicciolita nel browser (le slide sono 1600 × 900).</summary>
    public const int LatoMassimo = 2400;

    /// <summary>Il report con le foto salvate al loro posto; i posti senza foto restano come sono.</summary>
    public static string Applica(string html, IReadOnlyList<FotoReportDto> foto)
    {
        var perPosto = foto.Where(f => !string.IsNullOrEmpty(f.DatiBase64)).ToDictionary(f => f.Posto);
        if (perPosto.Count == 0)
            return html;
        var conta = new Dictionary<string, int>();
        return Sezione().Replace(html, m =>
        {
            var numero = m.Groups[1].Value;
            conta[numero] = conta.GetValueOrDefault(numero) + 1;
            var chiave = numero + (conta[numero] > 1 ? "#" + conta[numero] : "");
            var i = 0;
            var sezione = Figura().Replace(m.Value, f =>
                perPosto.TryGetValue($"{chiave}.{i++}", out var d)
                    ? $"<figure class=\"foto\"{f.Groups[2].Value} data-mappe-foto>{Immagine(d)}"
                    : f.Value);
            return Sfondo().Replace(sezione, s =>
                perPosto.TryGetValue($"{chiave}.sfondo", out var d) ? $"<div class=\"sfondo\"{s.Groups[1].Value}>{Immagine(d)}</div>" : s.Value,
                1);
        });
    }

    private static string Immagine(FotoReportDto foto) => $"<img src=\"data:{foto.Tipo};base64,{foto.DatiBase64}\" alt=\"\">";

    /// <summary>Lo script dei tasti delle foto (solo per chi può salvare): da mettere dopo quello delle correzioni, che numera le slide.</summary>
    public static string Script(string salva) =>
        "<script>\n/* Mappe (task #444): foto del consulente salvate in Mappe. */\nwindow.MAPPE_RFS2_FOTO = " +
        JsonSerializer.Serialize(new { salva, lato = LatoMassimo }) + ";\n" + CodiceScript + "\n</script>\n";

    private const string CodiceScript = """
        (function(){
          var F = window.MAPPE_RFS2_FOTO; if (!F || location.protocol === "file:") return;
          var stile = document.createElement("style");
          stile.textContent = ".mappe-foto-tasti{display:none}body.editing .mappe-foto-tasti{display:flex;gap:8px;position:absolute;z-index:6;top:12px;left:12px}"
            + ".slide>.mappe-foto-tasti{left:auto;right:24px;top:24px}"
            + ".mappe-foto-tasti button{font:600 15px Montserrat,Arial,sans-serif;padding:8px 14px;border:0;border-radius:8px;background:#5E9130;color:#fff;cursor:pointer}"
            + ".mappe-foto-tasti button.togli{background:#1A1A1A}";
          document.head.appendChild(stile);
          function avviso(t, colore){ var b = document.createElement("div"); b.textContent = t; b.className = "avviso-ripristino";
            b.style.cssText = "position:fixed;left:50%;bottom:14px;transform:translateX(-50%);z-index:99;background:" + colore + ";color:#fff;font:600 15px Montserrat,Arial,sans-serif;padding:10px 18px;border-radius:8px";
            document.body.appendChild(b); setTimeout(function(){ b.remove(); }, 3500); }
          function riduci(file){ return new Promise(function(ok, ko){ var img = new Image(), u = URL.createObjectURL(file);
            img.onload = function(){ var s = Math.min(1, F.lato / Math.max(img.naturalWidth, img.naturalHeight)), c = document.createElement("canvas");
              c.width = Math.round(img.naturalWidth * s); c.height = Math.round(img.naturalHeight * s);
              c.getContext("2d").drawImage(img, 0, 0, c.width, c.height); URL.revokeObjectURL(u); ok(c.toDataURL("image/jpeg", 0.85)); };
            img.onerror = function(){ URL.revokeObjectURL(u); ko(); }; img.src = u; }); }
          function mostra(el, sfondo, dati){
            var img = el.querySelector(":scope > img");
            if (dati) { if (!img) { img = document.createElement("img"); img.alt = ""; el.insertBefore(img, el.firstChild); } img.src = dati; }
            else if (img) img.remove();
            if (!sfondo) el.classList.toggle("segnaposto", !dati);
          }
          function invia(posto, el, sfondo, dati){
            return fetch(F.salva, { method: "POST", headers: { "Content-Type": "application/json" }, credentials: "same-origin",
                body: JSON.stringify({ posto: posto, dati: dati ? dati.split(",")[1] : "" }) })
              .then(function(r){ if (!r.ok) return r.text().then(function(t){ throw new Error(t); }); mostra(el, sfondo, dati);
                avviso(dati ? "Foto salvata in Mappe" : "Foto tolta", "#5E9130"); })
              .catch(function(e){ avviso("Foto non salvata in Mappe" + (e && e.message && e.message.length < 200 ? ": " + e.message : ""), "#1A1A1A"); });
          }
          function tasti(posto, el, sfondo, dove){
            var t = document.createElement("div"); t.className = "mappe-foto-tasti";
            var metti = document.createElement("button"); metti.type = "button"; metti.textContent = sfondo ? "Foto di sfondo" : "Metti una foto";
            var togli = document.createElement("button"); togli.type = "button"; togli.className = "togli"; togli.textContent = "Togli";
            metti.onclick = function(e){ e.stopPropagation(); var scegli = document.createElement("input"); scegli.type = "file"; scegli.accept = "image/*";
              scegli.onchange = function(){ if (scegli.files[0]) riduci(scegli.files[0]).then(function(d){ return invia(posto, el, sfondo, d); },
                function(){ avviso("Questo file non è una foto leggibile", "#1A1A1A"); }); };
              scegli.click(); };
            togli.onclick = function(e){ e.stopPropagation(); invia(posto, el, sfondo, null); };
            t.appendChild(metti); t.appendChild(togli); dove.appendChild(t);
          }
          function aggiungi(){
            [].forEach.call(document.querySelectorAll(".slide[data-mappe-sez]"), function(s){ var k = s.getAttribute("data-mappe-sez");
              [].forEach.call(s.querySelectorAll("figure.foto"), function(f, i){ tasti(k + "." + i, f, false, f); });
              var sf = s.querySelector(":scope > .sfondo"); if (sf) tasti(k + ".sfondo", sf, true, s); });
          }
          aggiungi();
          // Ctrl+S del kit copia la pagina: senza i tasti, che nel file scaricato non salverebbero.
          window.addEventListener("keydown", function(e){
            if ((e.ctrlKey || e.metaKey) && (e.key === "s" || e.key === "S")) {
              [].forEach.call(document.querySelectorAll(".mappe-foto-tasti"), function(t){ t.remove(); });
              setTimeout(aggiungi, 0);
            }
          }, true);
        })();
        """;

    /// <summary>Le foto salvate per azienda e annata, con i file; non leggibili = nessuna (il report esce lo stesso).</summary>
    public static async Task<IReadOnlyList<FotoReportDto>> LeggiAsync(Services.ReportisticaApiClient reportistica, int azienda, int annata,
        CancellationToken ct)
    {
        try
        {
            return await reportistica.GetFotoAsync(ImpostazioniReport2.Report, azienda,
                annata.ToString(System.Globalization.CultureInfo.InvariantCulture), true, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException && !ct.IsCancellationRequested)
        {
            return [];
        }
    }

    [GeneratedRegex("""<section\b[^>]*\bdata-scheda="(\d+)"[^>]*>.*?</section>""", RegexOptions.Singleline)]
    private static partial Regex Sezione();

    [GeneratedRegex("""<figure class="foto( segnaposto)?"([^>]*)>""")]
    private static partial Regex Figura();

    [GeneratedRegex("""<div class="sfondo"([^>]*)>.*?</div>""", RegexOptions.Singleline)]
    private static partial Regex Sfondo();
}
