namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>
/// Testi che non si sovrappongono (task #513, segnalato da Giovanni il 16/12): dopo che il kit ha disegnato una slide, se il corpo
/// non ci sta (testo che finisce sulla fonte o fuori dalla slide) Mappe lo rimpicciolisce a passi del 5% fino al 70%, e un numero
/// grande di un riquadro (KPI) più largo del suo riquadro scende di carattere. Il kit di Marco resta com'è: è uno script in più,
/// messo come quello delle correzioni prima delle funzioni del kit, che guarda quando una slide viene disegnata.
/// </summary>
public static class AdattaTesti
{
    public const string Script = """
        <script>
        /* Mappe (task #513): caratteri che si adattano quando il testo non ci sta; il kit di Marco resta com'è. */
        (function(){
          function adatta(sl){
            var corpo = sl.querySelector(".corpo"); if (!corpo) return;
            var figli = [].slice.call(corpo.children);
            figli.forEach(function(f){ f.style.zoom = ""; });
            function esce(){ return corpo.scrollHeight > corpo.clientHeight + 2 || corpo.scrollWidth > corpo.clientWidth + 2; }
            for (var z = 0.95; z >= 0.699 && esce(); z -= 0.05) figli.forEach(function(f){ f.style.zoom = z.toFixed(2); });
            [].forEach.call(sl.querySelectorAll(".kpi .n"), function(n){
              n.style.fontSize = "";
              for (var px = 60; px >= 36 && n.scrollWidth > n.clientWidth + 1; px -= 4) n.style.fontSize = px + "px";
            });
          }
          var attese = new Set(), giro = null;
          function segna(sl){ if (sl) attese.add(sl); if (giro) return;
            giro = setTimeout(function(){ giro = null; var l = Array.from(attese); attese.clear(); l.forEach(adatta); }, 30); }
          new MutationObserver(function(ms){ ms.forEach(function(m){
            var t = m.target.nodeType === 1 ? m.target : m.target.parentElement;
            if (t && t.closest) segna(t.closest(".slide"));
          }); }).observe(document.documentElement, { childList: true, subtree: true });
          window.addEventListener("load", function(){ [].forEach.call(document.querySelectorAll(".slide.active, body.stampa .slide"), segna); });
          window.addEventListener("beforeprint", function(){ [].forEach.call(document.querySelectorAll(".slide"), adatta); });
        })();
        </script>

        """;
}
