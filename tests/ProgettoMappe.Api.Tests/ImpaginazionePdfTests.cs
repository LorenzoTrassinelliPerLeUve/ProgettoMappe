using System.Text.RegularExpressions;
using ProgettoMappe.Web.ReportFineStagione2;
using Xunit;

namespace ProgettoMappe.Api.Tests;

/// <summary>
/// Il PDF vero (task #513): le slide con i grafici che nel PDF di Satta del 16/12 avevano scritte sovrapposte, rifatte con le stesse
/// forme (16 vigneti con nomi lunghi, fonti su due righe, riquadri accanto) e stampate dal Chromium dell'anteprima. Senza Chromium il
/// test non fa niente. Il PDF resta in «report-fine-stagione-2-impaginazione.pdf» della cartella temporanea, da guardare a occhio.
/// </summary>
public class ImpaginazionePdfTests
{
    private static readonly string[] Vigneti =
    [
        "Cabernet Franc Poderini", "Cabernet Sau La Torre", "Cabernet Sau_Poderini", "Cabernet sauvignon Giovane I castagni",
        "Cabernet Sauvignon MAP", "Cabernet Sauvignon Vecchio", "Cerreta", "Merlot MAP", "Merlot_Botro", "Sangiovese Botro",
        "Sangiovese i castagni medio", "Sangiovese i castagni Pali alti", "Sangiovese i castagni Pigola", "Sangiovese lato viognier vigna nova",
        "Sangiovese_Vigna Nuova", "Sauvignon Moretti",
    ];

    private const string FonteLunga = "Rilievi 4Grapes sui grappoli da agosto 2026: massimo di ogni vigneto, media dei vigneti rilevati (14 nel grafico). " +
        "Elaborazione Perleuve con Mappe · dati in parte corretti o ricostruiti da Perleuve, da confermare con l'azienda";

    private static string Slide(int n, string titolo, string corpo, string fonte) =>
        $"<section class=\"slide\" data-scheda=\"{n}\">\n  <div class=\"sezione\">Osservare · prova</div>\n  <h1>{titolo}</h1>\n{corpo}\n" +
        $"  <div class=\"piede\"><span class=\"fonte\">{fonte}</span><span class=\"num\"></span></div>\n  <div class=\"nota\"></div>\n</section>";

    private static string Grafico(string chiave, string titolo, string stile = "flex:1") =>
        $"    <div class=\"grafico\" style=\"{stile}\"><h3>{titolo}</h3><div class=\"g\" data-grafico=\"{chiave}\"></div></div>\n";

    private static string Kpi(string n, string l) =>
        $"      <div class=\"kpi\"><div class=\"n\">{n}</div><div class=\"l\">{l}</div><div class=\"c\">commento</div></div>";

    [Fact]
    public async Task Pdf_SlideComeSatta_SenzaScritteSovrapposte()
    {
        var comando = Environment.GetEnvironmentVariable("MAPPE_CHROMIUM") is { Length: > 0 } c ? c
            : "~/.cache/ms-playwright/chromium_headless_shell-*/chrome-headless-shell-linux64/chrome-headless-shell --no-sandbox";
        if (ProgettoMappe.Web.Report.ConvertitorePdf.TrovaProgramma(comando.Split(' ')[0]) is null)
            return;
        var r = new Random(7);
        var kpiAccanto = "    <div class=\"kpi-griglia\" style=\"grid-template-columns:1fr;flex:.6;gap:16px\">\n" + Kpi("+62", "scarto medio") + "\n    </div>\n";
        var punti = new List<(double, double, double, string)>
        {
            (1.2, 1.95, 2, "Sangiovese"), (1.42, 2.02, 1, "Syrah"), (1.38, 1.86, 1, "Teroldego"), (1.38, 1.72, 1, "Sauvignon"),
            (1.15, 1.6, 2, "Cabernet Sauvignon"), (0.48, 1.68, 1, "Cabernet Franc"), (1.65, 2.33, 0.3, "Grenache"),
            (1.75, 1.52, 1, "Viognier"), (2.9, 1.66, 1, "Vermentino"), (2.0, 2.2, 1, "Merlot"),
        };
        var pos = SlideAutomatiche2.PosizioniEtichette(punti, 3.5, [3.5 * 0.74, 3.5 * 0.64]);
        var dati = new Dictionary<string, object>
        {
            ["vigoria"] = new
            {
                tipo = "barreImpilate", unita = "Vigneti (%)", w = 1300, h = 560, max = 100, passo = 25, suffisso = "",
                categorie = new[] { "2023|26 vign.", "2024|27 vign.", "2025|27 vign.", "2026|29 vign." },
                componenti = new[] { "molto bassa", "bassa", "medio bassa", "media", "medio alta", "alta", "molto alta", "eccessiva" }
                    .Select((n, i) => new { nome = n, colore = new[] { "#b35806", "#e08214", "#fdb863", "#fee0b6", "#d8daeb", "#b2abd2", "#8073ac", "#542788" }[i] }).ToArray(),
                valori = new[] { new[] { 4, 12, 8, 38, 23, 15, 0, 0 }, new[] { 0, 15, 15, 41, 26, 3, 0, 0 }, new[] { 0, 0, 11, 44, 26, 19, 0, 0 }, new[] { 0, 10, 4, 62, 24, 0, 0, 0 } },
            },
            ["stima"] = SlideAutomatiche2.PannelliVigneti(Vigneti, "q/ha", 0,
            [("Stima", Vigneti.Select(_ => (double?)r.Next(5, 190)).ToArray(), "#BBBBBB"), ("Vendemmia", Vigneti.Select(_ => (double?)r.Next(5, 120)).ToArray(), "#5E9130")], w: 1000),
            ["produzione"] = SlideAutomatiche2.PannelliVigneti(Vigneti, "q/ha", 0,
            [("2024", Vigneti.Select(_ => (double?)r.Next(30, 130)).ToArray(), "#BBBBBB"), ("2025", Vigneti.Select((_, i) => i % 5 == 0 ? null : (double?)r.Next(30, 80)).ToArray(), "#BBBBBB"),
             ("2026", Vigneti.Select(_ => (double?)r.Next(20, 211)).ToArray(), "#5E9130")], w: 1400),
            ["varieta"] = new
            {
                tipo = "dispersione", w = 900, h = 600, colora = "sotto",
                x = new { unita = "Produzione (kg per vite)", min = 0, max = 3.5, passo = 0.5 },
                y = new { unita = "SFE (m² per vite)", min = 0, max = 3.5, passo = 0.5 },
                retta = new { pendenza = 1, etichetta = "limite 1 m²/kg", zona = "troppa uva per la foglia", posEtichetta = new[] { 3.5 * 0.74, 3.5 * 0.64 } },
                punti = punti.Select((p, i) => new { nome = p.Item4, x = p.Item1, y = p.Item2, peso = p.Item3, pos = pos[i] }).ToArray(),
            },
            ["scottature"] = new
            {
                tipo = "barreH", unita = "Grappoli colpiti (%)", w = 860, altezzaRiga = 30, dimEtichette = 17, suffisso = "%", decimali = 1,
                etichette = Vigneti.Take(14).ToArray(), valori = Vigneti.Take(14).Select(_ => r.Next(18, 31)).ToArray(), evidenzia = 0, legenda = false,
            },
            ["sanita"] = SlideAutomatiche2.PannelliVigneti(Vigneti.Take(14).ToList(), "grappoli colpiti (%)", 0,
            [("SCOTTATURA", Vigneti.Take(14).Select(_ => (double?)r.Next(15, 30)).ToArray(), "#5E9130"), ("MARCIUME ACIDO", Vigneti.Take(14).Select(_ => (double?)r.Next(0, 10)).ToArray(), "#8CC63E"),
             ("TIGNOLE", Vigneti.Take(14).Select(_ => (double?)0).ToArray(), "#BBBBBB")], w: 1100, suffisso: "%"),
            ["componenti"] = new
            {
                tipo = "barreImpilate", unita = "Indice Bigot (punti)", w = 900, h = 480, decimali = 0, categorie = Vigneti.Skip(6).Take(10).ToArray(),
                componenti = Enumerable.Range(1, 9).Select(i => new { nome = $"parametro {i}", colore = i % 2 == 0 ? "#5E9130" : "#BBBBBB" }).ToArray(),
                valori = Enumerable.Range(0, 10).Select(_ => Enumerable.Range(0, 9).Select(_ => r.Next(5, 12)).ToArray()).ToArray(),
            },
            ["indice"] = new
            {
                tipo = "barreH", unita = "Indice Bigot (punti)", w = 900, altezzaRiga = 40, max = 100, decimali = 1,
                etichette = Vigneti.Take(12).Append("Media aziendale (29 vigneti)").ToArray(),
                valori = Enumerable.Range(0, 13).Select(i => 93.1 - i * 0.7).ToArray(),
                colori = Enumerable.Range(0, 13).Select(i => i < 12 ? "#5E9130" : "#BBBBBB").ToArray(),
                legenda = new[] { new[] { "i 12 vigneti migliori", "#5E9130" }, new[] { "media aziendale pesata sugli ettari", "#BBBBBB" } },
            },
            ["prodotti"] = new
            {
                tipo = "barreHVoci", titoloNota = "totale 2026",
                serie = new[] { new { nome = "2024", colore = "#DCDCDC" }, new { nome = "2025", colore = "#BBBBBB" }, new { nome = "2026", colore = "#5E9130" } },
                voci = new[] { "CHEMOL PLUS", "THIOPRON", "MICROTHIOL", "AIRONE PIU'", "CENTURY PRO" }
                    .Select(n => new { nome = n, unita = "l/ha", decimali = 1, valori = new[] { 0, 5.3, 14.9 }, note = new[] { "", "", "389 l" } }).ToArray(),
            },
        };
        var slide = new[]
        {
            Slide(23, "Vigoria dal 2023 al 2026", "  <div class=\"corpo\" style=\"margin-top:14px\">\n" + Grafico("vigoria", "Vigneti per classe di vigoria") + "  </div>",
                "Rilievi della vigoria 4Grapes (punteggio 1-10 della vigoria dell'Indice Bigot, media dei rilievi del vigneto), 2023-2026; classi del report di fine stagione. Elaborazione Perleuve con Mappe"),
            Slide(26, "SFE e produzione per varietà", "  <div class=\"corpo\" style=\"gap:36px;margin-top:14px\">\n" + Grafico("varieta", "SFE e produzione per vite", "flex:1.6") + kpiAccanto + "  </div>",
                "Parametri SFE e produzione dell'Indice Bigot 4Grapes, 2026: media semplice dei vigneti per varietà; grandezza del punto = ettari. Elaborazione Perleuve con Mappe"),
            Slide(29, "Stima di produzione e vendemmia 2026", "  <div class=\"corpo\" style=\"gap:36px;margin-top:14px\">\n" + Grafico("stima", "Quintali per ettaro", "flex:1.6") + kpiAccanto + "  </div>",
                "Stime di produzione (conta dei grappoli) e vendemmie in 4Grapes, 2026: kg per ettaro / 100. Elaborazione Perleuve con Mappe"),
            Slide(30, "Produzione per ettaro negli ultimi anni", "  <div class=\"corpo\" style=\"margin-top:14px\">\n" + Grafico("produzione", "Quintali per ettaro per vigneto, 2024-2026") + "  </div>",
                "Vendemmie registrate in 4Grapes, 2024-2026: kg per ettaro / 100 (n.r. = non registrata). Elaborazione Perleuve con Mappe"),
            Slide(32, "Le componenti dell'Indice Bigot", "  <div class=\"corpo\" style=\"margin-top:14px\">\n    <div class=\"grafico\" style=\"flex:1\"><h3>Punti di ogni parametro</h3><div class=\"g\" data-grafico=\"componenti\" style=\"" +
                SlideAutomatiche2.StileNomiRuotati(Vigneti.Skip(6).Take(10).ToArray(), 900) + "\"></div></div>\n  </div>",
                "Indice Bigot 4Grapes 2026 (VistaIndicePerParametro): punteggi dei 9 parametri. Elaborazione Perleuve con Mappe"),
            Slide(31, "L'Indice Bigot 2026", "  <div class=\"corpo\" style=\"gap:36px;margin-top:14px\">\n    <div class=\"kpi-griglia\" style=\"grid-template-columns:1fr;flex:.5\">\n" + Kpi("84,4", "punti") +
                "\n    </div>\n" + Grafico("indice", "I vigneti con l'indice più alto", "flex:1.5") + "  </div>", FonteLunga),
            Slide(43, "La sanità dei grappoli alla vendemmia", "  <div class=\"corpo\" style=\"gap:36px;margin-top:14px\">\n" + Grafico("sanita", "Grappoli colpiti per vigneto, da agosto 2026", "flex:1.7") +
                "    <div class=\"kpi-griglia\" style=\"grid-template-columns:1fr;flex:.5;gap:14px\">\n" + Kpi("18,2", "grappoli") + Kpi("3,4", "grappoli") + Kpi("0,0", "grappoli") + "\n    </div>\n  </div>", FonteLunga),
            Slide(45, "Scottature 2026", "  <div class=\"corpo\" style=\"gap:36px;margin-top:14px\">\n" + Grafico("scottature", "Grappoli con scottature per vigneto", "flex:1.6") + kpiAccanto + "  </div>",
                "Rilievi delle scottature 4Grapes, 2026: massimo della diffusione per vigneto. Elaborazione Perleuve con Mappe"),
            Slide(57, "Quanto prodotto si è usato, 2024-2026", "  <div class=\"corpo\" style=\"margin-top:14px\">\n" + Grafico("prodotti", "I 5 prodotti più usati nel 2026, per ettaro aziendale") + "  </div>",
                "Trattamenti registrati in 4Grapes (effettivi e suggeriti visibili; copia dei dati di Mappe del 16/12/2026), 2024-2026: dose per ettaro × ettari del vigneto trattato, diviso i 26,1 ha dell'azienda; kg o litri secondo il formulato. Elaborazione Perleuve con Mappe"),
            // Slide senza grafico del PDF di Satta delle 20:30: fallanze (tabella), eventi estremi (foto vuota), fonti dei dati.
            Slide(37, "Piante mancanti e in allevamento", "  <div class=\"corpo\" style=\"gap:44px;margin-top:20px\">\n    <div style=\"flex:1.3;display:flex;flex-direction:column;gap:18px\">\n" +
                "      <h3 style=\"font-size:23px;font-weight:700\">Fallanze e piante in allevamento, conteggi 2026</h3>\n      <table class=\"tab stretta fallanze\">\n" +
                "        <tr><th>Vigneto</th><th class=\"n\">Piante contate</th><th>Fallanze</th><th class=\"n\">In allevamento</th></tr>\n" +
                string.Join("\n", Vigneti.Take(7).Select((v, i) => $"        <tr><td><b>{v}</b></td><td class=\"n\">n.r.</td><td><span class=\"barretta\" style=\"--w:{40 - i * 3}\"></span><b>{40 - i * 3},0%</b>{SlideAutomatiche2.Attendibilita(new ProgettoMappe.Web.ReportFineStagione.RilievoFallanze(i % 3 == 0 ? 2025 : 2026, null, 40 - i * 3, 50 + i * 40, 1000, (50 + i * 40) / 10.0), 2026)}</td><td class=\"n\">0,0%</td></tr>")) +
                "\n        <tr class=\"vuota\"><td colspan=\"4\">Altri 19 vigneti contati, con meno fallanze; 3 vigneti non contati</td></tr>\n      </table>\n    </div>\n" +
                "    <div class=\"kpi-griglia\" style=\"grid-template-columns:1fr;flex:.7;gap:16px\">\n" + Kpi("2,9 ha", "senza piante") + Kpi("16.226", "piante mancanti") + "\n    </div>\n  </div>",
                "Stime di produzione 4Grapes 2026 (percentuale di fallanze e di piante in allevamento per vigneto); ettari = fallanze × superficie del vigneto. n.r.: non rilevato. Elaborazione Perleuve con Mappe"),
            Slide(17, "Gli eventi estremi del 2026", "  <div class=\"corpo\" style=\"gap:36px\">\n    <figure class=\"foto segnaposto\" style=\"flex:1\"><figcaption>[Foto del danno, data e vigneto]</figcaption></figure>\n" +
                "    <div class=\"riquadri\" style=\"flex:1.3;grid-template-columns:1fr;gap:16px;align-content:center\">\n" +
                string.Join("\n", new[] { "Siccità · dal 26/06 al 16/08", "Pioggia intensa · 9/09", "Pioggia intensa · 10/09", "Pioggia intensa · 20/10" }
                    .Select(e => $"      <div class=\"riquadro\"><div class=\"etichetta\">{e}</div><p>52 giorni di fila senza pioggia.</p></div>")) + "\n    </div>\n  </div>",
                FonteLunga + "; per il 2025 in parte media degli altri vigneti dell'azienda, che hanno i dati (dati al 16/12/2026)"),
            SlideAutomatiche2.Fonti("Michele Satta", 2026, Enumerable.Range(1, 26).Select(i =>
                $"Rilievi 4Grapes numero {i} dell'azienda, 2026: media dei vigneti, massimo della stagione per vigneto, valori medi del giorno dei rilievi (copia dei dati di Mappe). Elaborazione Perleuve con Mappe")).Html,
        };
        var html = ModelloKit.Kit.Componi(slide, new IntestazioneReport("Report fine stagione 2026", "Prova", "", "dicembre 2026"), dati);
        html = CorrezioniTesti.Inserisci(html, CorrezioniTesti.Script(null, new Dictionary<string, string>()) + AdattaTesti.Script);

        var cartella = Directory.CreateTempSubdirectory("rfs2-impaginazione-").FullName;
        try
        {
            var registro = new ReportFineStagione2Tests.RegistroPdf();
            var convertitore = new ProgettoMappe.Web.Report.ConvertitorePdf("", cartella, TimeSpan.FromSeconds(40), registro, chromium: comando);
            var pdf = await convertitore.DaHtmlAsync(new ProgettoMappe.Web.Report.PaginaHtml(html, ModelloKit.FileAccanto()));
            Assert.True(pdf is not null, string.Join("\n", registro.Messaggi));
            Assert.Equal(slide.Length, Regex.Matches(System.Text.Encoding.Latin1.GetString(pdf!), @"/Type\s*/Page[^s]").Count);
            await File.WriteAllBytesAsync(Path.Combine(Path.GetTempPath(), "report-fine-stagione-2-impaginazione.pdf"), pdf!);
        }
        finally
        {
            Directory.Delete(cartella, recursive: true);
        }
    }
}
