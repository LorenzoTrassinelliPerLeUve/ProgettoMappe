using System.Text.Json;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>
/// Il pallino di ogni slide nella lettura a sfoglio (task #513, REPORT-COME-GIOVANNI.md punti 2 e 6): verde = dati solidi, giallo =
/// dati ricostruiti, corretti o presi da altri vigneti, rosso = dati mancanti o testo ancora d'esempio. Le slide con dati ricostruiti o
/// corretti lo dicono anche nella fonte, quindi nel PDF e nella versione al cliente.
/// </summary>
public static class StatoSlide2
{
    public const string Verde = "verde", Giallo = "giallo", Rosso = "rosso";

    /// <summary>Le slide che usano l'Indice Bigot (con le correzioni dell'archivio, quando ci sono).</summary>
    public static readonly IReadOnlySet<int> SlideIndice = new HashSet<int> { 31, 32 };

    public const string TestoRicostruiti = "dati in parte corretti o ricostruiti da Perleuve, da confermare con l'azienda";

    public sealed record Stato(int Numero, string Titolo, string Colore, string Motivo, bool Ricostruiti);

    /// <param name="correzioniIndice">Quante correzioni dell'indice (archivio provvisorio) valgono per l'annata.</param>
    public static Stato Di(VoceCatalogo2 voce, SlidePronta? slide, bool esempio, bool corretta, int correzioniIndice)
    {
        var cose = CoseStrane2.Di(voce, slide, esempio, corretta);
        var ricostruiti = SlideIndice.Contains(voce.Numero) && correzioniIndice > 0;
        var meteoAltrove = cose.Any(c => c.Contains("altri vigneti", StringComparison.Ordinal));
        var colore = voce.Fonte switch
        {
            FonteSlide.Automatica when slide is null => Rosso,
            FonteSlide.Parziale => Rosso,
            FonteSlide.Consulente when esempio && !corretta => Rosso,
            _ when ricostruiti || meteoAltrove || cose.Count > 0 => Giallo,
            _ => Verde,
        };
        var motivi = cose.ToList();
        if (ricostruiti)
            motivi.Add($"{correzioniIndice} {(correzioniIndice == 1 ? "valore dell'indice corretto o ricostruito" : "valori dell'indice corretti o ricostruiti")} (archivio di Mappe): da confermare con l'azienda.");
        return new(voce.Numero, voce.Titolo, colore, motivi.Count > 0 ? string.Join(" ", motivi) : "Dati solidi.", ricostruiti);
    }

    /// <summary>
    /// Lo script della lettura a sfoglio. Sempre: la nota «dati in parte ricostruiti» nella fonte delle slide che li usano (anche in
    /// stampa e nella versione al cliente). Solo per chi prepara il report (<paramref name="pannello"/>): il pannello con un pallino per
    /// slide, il filtro «solo le slide da guardare» e il clic che porta alla slide.
    /// </summary>
    public static string Script(IEnumerable<Stato> stati, bool pannello)
    {
        var dati = JsonSerializer.Serialize(stati.Select(s => new { n = s.Numero, t = s.Titolo, c = s.Colore, m = s.Motivo, r = s.Ricostruiti }))
            .Replace("</", "<\\/", StringComparison.Ordinal);
        return Codice.Replace("__STATI__", dati, StringComparison.Ordinal).Replace("__PANNELLO__", pannello ? "true" : "false", StringComparison.Ordinal)
            .Replace("__RICOSTRUITI__", TestoRicostruiti, StringComparison.Ordinal);
    }

    private const string Codice = """
        <script>
        /* Mappe (task #513): pallini per slide e dati ricostruiti segnati; il kit di Marco resta com'è. */
        (function(){
          var STATI = __STATI__, PANNELLO = __PANNELLO__;
          var perN = {}; STATI.forEach(function(s){ perN[s.n] = s; });
          var slide = [].slice.call(document.querySelectorAll(".slide[data-scheda]"));
          slide.forEach(function(sl){ var s = perN[parseInt(sl.getAttribute("data-scheda"), 10)]; if (!s || !s.r) return;
            var f = sl.querySelector(".piede .fonte"); if (f && f.textContent.indexOf("ricostruiti") < 0) f.appendChild(document.createTextNode(" · ⚠ __RICOSTRUITI__")); });
          if (!PANNELLO || /[?&]stampa/.test(location.search) || location.protocol === "file:") return;
          var COL = { verde: "#5E9130", giallo: "#E0A800", rosso: "#C2413A" };
          var b = document.createElement("button"); b.type = "button"; b.textContent = "Slide da guardare";
          b.style.cssText = "position:fixed;right:14px;bottom:14px;z-index:98;font:600 15px Montserrat,Arial,sans-serif;background:#3c3950;color:#fff;border:0;border-radius:8px;padding:9px 14px;cursor:pointer";
          var p = document.createElement("div"); p.hidden = true;
          p.style.cssText = "position:fixed;right:14px;bottom:60px;z-index:98;width:min(380px,92vw);max-height:72vh;overflow:auto;background:#fff;border:1px solid #ccc;border-radius:10px;box-shadow:0 8px 30px rgba(0,0,0,.2);padding:10px 12px;font:14px 'Source Sans 3',Arial,sans-serif;color:#1A1A1A";
          document.body.appendChild(b); document.body.appendChild(p);
          var solo = true;
          function vai(i){ document.dispatchEvent(new KeyboardEvent("keydown", { key: "Home" }));
            for (var k = 0; k < i; k++) document.dispatchEvent(new KeyboardEvent("keydown", { key: "ArrowRight" })); }
          function disegna(){
            var conta = { verde: 0, giallo: 0, rosso: 0 }; slide.forEach(function(sl){ var s = perN[parseInt(sl.getAttribute("data-scheda"), 10)]; if (s) conta[s.c]++; });
            p.textContent = "";
            var t = document.createElement("div"); t.style.cssText = "display:flex;justify-content:space-between;align-items:center;gap:8px;margin-bottom:6px";
            var h = document.createElement("b"); h.textContent = conta.rosso + " rosse · " + conta.giallo + " gialle · " + conta.verde + " verdi";
            var l = document.createElement("label"); l.style.cssText = "font-size:13px;cursor:pointer"; var c = document.createElement("input"); c.type = "checkbox"; c.checked = solo;
            c.addEventListener("change", function(){ solo = c.checked; disegna(); }); l.appendChild(c); l.appendChild(document.createTextNode(" solo da guardare"));
            t.appendChild(h); t.appendChild(l); p.appendChild(t);
            slide.forEach(function(sl, i){ var s = perN[parseInt(sl.getAttribute("data-scheda"), 10)]; if (!s || (solo && s.c === "verde")) return;
              var r = document.createElement("button"); r.type = "button";
              r.style.cssText = "display:flex;gap:8px;width:100%;text-align:left;background:none;border:0;border-top:1px solid #eee;padding:6px 2px;cursor:pointer;font:inherit;color:inherit";
              var d = document.createElement("span"); d.style.cssText = "flex:none;width:12px;height:12px;border-radius:50%;margin-top:4px;background:" + COL[s.c];
              var x = document.createElement("span"); var tt = document.createElement("b"); tt.textContent = (i + 1) + ". " + s.t;
              var m = document.createElement("div"); m.style.cssText = "color:#6B6B6B;font-size:13px"; m.textContent = s.m;
              x.appendChild(tt); x.appendChild(m); r.appendChild(d); r.appendChild(x);
              r.addEventListener("click", function(){ vai(i); }); p.appendChild(r); });
            if (solo && conta.rosso + conta.giallo === 0) { var ok = document.createElement("p"); ok.textContent = "Niente da guardare: tutte le slide hanno dati solidi."; p.appendChild(ok); }
          }
          b.addEventListener("click", function(e){ e.stopPropagation(); p.hidden = !p.hidden; if (!p.hidden) disegna(); });
          p.addEventListener("click", function(e){ e.stopPropagation(); });
        })();
        </script>

        """;
}
