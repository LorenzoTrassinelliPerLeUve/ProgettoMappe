namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>
/// Testi e grafici che non si sovrappongono (task #513, segnalato da Giovanni il 16/12). Il primo rimedio (rimpicciolire con
/// JavaScript quello che sborda) a schermo funzionava ma nel PDF stampato dal server no: ora l'impaginazione è **fissa**, in CSS,
/// e vale uguale a schermo e in stampa. Nelle slide con un grafico il piè di pagina (fonte e numero) entra nel flusso della slide
/// sotto il corpo, con un margine fisso sopra: il corpo finisce sempre prima della fonte, qualunque sia la sua lunghezza. Il
/// disegno del grafico si stringe in altezza per stare nello spazio che resta (proporzioni mantenute, centrato), la legenda resta
/// sotto. Resta in JavaScript solo il numero grande di un riquadro (KPI) più largo del suo riquadro, che scende di carattere.
/// Il kit di Marco resta com'è: è uno stile e uno script in più, messi come quello delle correzioni prima delle funzioni del kit.
/// </summary>
public static class AdattaTesti
{
    /// <summary>Margine fisso fra il corpo della slide e la fonte, in px della slide (1600 × 900).</summary>
    public const int MargineSopraPiede = 30;

    public static readonly string Script = $$"""
        <style>
        /* Mappe (task #513): impaginazione fissa delle slide con un corpo, uguale a schermo e nel PDF: la fonte sta sempre in fondo,
           sotto il corpo, con un margine fisso sopra (anche quando il corpo è più corto della slide). */
        .slide:has(> .corpo){padding-bottom:26px}
        .slide:has(> .corpo) > .piede{position:relative;left:auto;right:auto;bottom:auto;flex:none;margin-top:auto;padding-top:{{MargineSopraPiede}}px}
        .slide:has(> .corpo) .corpo > .colonna{min-height:0}
        .slide:has(> .corpo) .corpo > *{min-height:0}
        /* Riquadri delle foto ancora vuoti: si vedono solo in Prepara, mai nel PDF né al cliente. */
        body.stampa .foto.segnaposto{display:none}
        @media print{ .foto.segnaposto{display:none} }
        /* Fonti dei dati in appendice: più compatte, così stanno in una pagina. */
        .fonti-lista.compatta p{font-size:15px;line-height:1.25;margin-bottom:4px}
        .fonti-lista.compatta h4{font-size:17px;margin-bottom:6px}
        .slide:has(.grafico) .grafico{min-height:0}
        .slide:has(.grafico) .grafico > .g{flex:1 1 0;min-height:0;display:flex;flex-direction:column}
        .slide:has(.grafico) .grafico > .g > svg{flex:1 1 0;min-height:0;height:auto}
        .slide:has(.grafico) .grafico > .g > .legenda{flex:none}
        </style>
        <script>
        /* Mappe (task #513): numeri dei riquadri che non escono dal riquadro; il kit di Marco resta com'è. */
        (function(){
          function adatta(sl){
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
          document.addEventListener("DOMContentLoaded", function(){ if (document.body.classList.contains("stampa")) [].forEach.call(document.querySelectorAll(".slide"), adatta); });
          window.addEventListener("load", function(){ [].forEach.call(document.querySelectorAll(".slide.active, body.stampa .slide"), segna); });
          window.addEventListener("beforeprint", function(){ [].forEach.call(document.querySelectorAll(".slide"), adatta); });
        })();
        </script>

        """;
}
