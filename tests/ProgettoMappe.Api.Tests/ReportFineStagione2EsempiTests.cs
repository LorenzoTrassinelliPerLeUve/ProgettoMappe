using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ProgettoMappe.Contracts;
using ProgettoMappe.Infrastructure.Repositories.ReportFineStagione;
using ProgettoMappe.Web.ReportFineStagione;
using ProgettoMappe.Web.ReportFineStagione2;
using Xunit;
using Xunit.Abstractions;

namespace ProgettoMappe.Api.Tests;

/// <summary>
/// Tappa 4 della #444: le slide automatiche di Mappe accanto ai report veri di Marco (Soldera Case Basse 2026, Le Vigne di
/// Zamò 2026). Gira solo sulla macchina con i dati veri: <c>MAPPE_RFS_SNAPSHOT=/srv/mappe-indice/rfs.sqlite</c> e i report
/// del kit in <c>MAPPE_KIT_ESEMPI</c> (predefinito: la cartella del lavoro). I report sono dati dei clienti: non si copiano
/// nel repository, il test li legge dove sono e stampa i numeri affiancati; le differenze si descrivono a parole in
/// docs/specifiche/report-fine-stagione-2/prova-esempi.md.
/// </summary>
public class ReportFineStagione2EsempiTests(ITestOutputHelper uscita)
{
    private const string EsempiPredefiniti =
        "/home/agente/progetti/lavori/2026-12-03-report-fine-stagione-2/kit-marco/skills/report-fine-stagione/06 - Esempi";

    [Theory]
    [InlineData("Soldera Case Basse 2026", "%SOLDERA%")]
    [InlineData("Le Vigne di Zamo 2026", "%ZAM%")]
    public async Task Confronto_ConIlReportDiMarco(string cartella, string nome)
    {
        var percorso = Environment.GetEnvironmentVariable("MAPPE_RFS_SNAPSHOT");
        var esempi = Environment.GetEnvironmentVariable("MAPPE_KIT_ESEMPI") ?? EsempiPredefiniti;
        var dir = Path.Combine(esempi, cartella);
        if (string.IsNullOrEmpty(percorso) || !File.Exists(percorso) || !Directory.Exists(dir))
            return;
        var html = File.ReadAllText(Directory.GetFiles(dir, "*.html").Single());

        var aziende = new List<(int Id, string Nome)>();
        using (var c = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={percorso};Mode=ReadOnly;Pooling=False"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT IdEnte, RagioneSociale FROM Ente WHERE RagioneSociale LIKE $n";
            cmd.Parameters.AddWithValue("$n", nome);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                aziende.Add((r.GetInt32(0), r.GetString(1)));
        }
        uscita.WriteLine($"== {cartella}: aziende nello snapshot {string.Join("; ", aziende.Select(a => $"{a.Id} {a.Nome}"))}");

        uscita.WriteLine("-- Marco (KPI del report)");
        foreach (Match m in Regex.Matches(html, "<div class=\"kpi\"><div class=\"n\">(.*?)</div><div class=\"l\">(.*?)</div><div class=\"c\">(.*?)</div>"))
            uscita.WriteLine($"   {Testo(m.Groups[1].Value)} | {Testo(m.Groups[2].Value)} | {Testo(m.Groups[3].Value)}");
        foreach (var chiave in new[] { "gdd", "gradiGiorno", "tmaxMese", "tmedMese", "pioggiaMese", "giornateCalde", "rilieviTipo", "rilievi" })
            if (Regex.Match(html, $@"\b{chiave}\s*:\s*\{{.*?\}}\s*\]?\s*\}},?\s*\n", RegexOptions.Singleline) is { Success: true } d)
                uscita.WriteLine($"   DATI.{chiave}: {Regex.Replace(d.Value, @"\s+", " ")[..Math.Min(700, d.Value.Length)]}");

        var snapshot = new SnapshotReportFineStagione(Options.Create(new ReportFineStagioneOptions { Snapshot = percorso }),
            NullLogger<SnapshotReportFineStagione>.Instance);
        foreach (var (id, ragione) in aziende)
        {
            var letto = await snapshot.LeggiMeteoAsync(id);
            var meteo = letto is null ? null : new MeteoReportFineStagioneDto(
                letto.Vigneti.Select(v => new VignetoMeteoReportDto(v.IdVigneto, v.Nome, v.IdVigna, v.Vigna, v.DatiMeteoStorico)).ToList(),
                letto.Giorni.Select(g => new GiornoMeteoReportDto(g.IdVigneto, g.Data, g.Previsione, g.Precipitazione, g.TemperaturaMin,
                    g.TemperaturaMed, g.TemperaturaMax)).ToList(), true);
            var campoLetto = await snapshot.LeggiCampoAsync(id);
            var campo = campoLetto is null ? null : ProgettoMappe.Api.Controllers.ReportFineStagioneController.Dto(campoLetto);
            var dati = new DatiFineStagione(ragione, 2026, meteo, campo, null);
            uscita.WriteLine($"-- Mappe, {id} {ragione}: vigneti meteo {meteo?.Vigneti.Count(v => v.DatiMeteoStorico)} storici su {meteo?.Vigneti.Count}");
            if (meteo is not null)
            {
                var giorni = ClimaReport2.Giorni(meteo, out var n);
                foreach (var a in ClimaReport2.Annate(giorni).TakeLast(8))
                    uscita.WriteLine($"   {a.Anno}: GG {a.GradiGiorno:0} pioggia {a.Pioggia:0} Tmed {a.TMedia:0.00} >30 {a.Giorni30} >=35 lug-ago {a.Giorni35LugAgo} notti>=20 {a.Notti20LugAgo} TmaxAgo {a.TMaxAgosto:0.0} pioggia lug-ago {a.PioggiaLugAgo:0}");
                uscita.WriteLine($"   annate complete: {ClimaReport2.Annate(giorni).Count} (prima {ClimaReport2.Annate(giorni).FirstOrDefault()?.Anno}), vigneti usati {n}");
            }
            // Il censimento di luglio dell'esca dalle tabelle RS_ (come la rotta del report).
            var letture = new List<RilieviSettimanaDto>();
            for (var anno = 2016; anno <= 2026; anno++)
                if (await snapshot.LeggiRilieviAsync(id, new DateOnly(anno, 7, 1), new DateOnly(anno, 7, 31)) is { } l)
                    letture.Add(ProgettoMappe.Api.Controllers.ReportSettimanaleController.Dto(l));
            var censimenti = CensimentiEsca.DaSettimanale(letture);
            uscita.WriteLine($"   censimenti di luglio: {string.Join("; ", censimenti.GroupBy(c => c.Anno).Select(g => $"{g.Key}: {g.Count()} vigneti, {g.Sum(c => c.Sintomi)}/{g.Sum(c => c.Piante)} piante"))}");
            foreach (var s in ReportFineStagione2.Automatiche(dati, null, censimenti).Values.OrderBy(s => s.Numero))
            {
                foreach (Match m in Regex.Matches(s.Html, "<div class=\"kpi\"><div class=\"n\">(.*?)</div><div class=\"l\">(.*?)</div><div class=\"c\">(.*?)</div>"))
                    uscita.WriteLine($"   [{s.Numero}] {Testo(m.Groups[1].Value)} | {Testo(m.Groups[2].Value)} | {Testo(m.Groups[3].Value)}");
                foreach (var (k, v) in s.Dati)
                    uscita.WriteLine($"   [{s.Numero}] DATI.{k}: {System.Text.Json.JsonSerializer.Serialize(v)[..Math.Min(500, System.Text.Json.JsonSerializer.Serialize(v).Length)]}");
            }
        }
    }

    private static string Testo(string html) => System.Net.WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", " ")).Trim();
}
