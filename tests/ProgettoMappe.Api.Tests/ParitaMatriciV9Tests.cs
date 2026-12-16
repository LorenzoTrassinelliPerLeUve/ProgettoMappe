using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ProgettoMappe.Contracts;
using ProgettoMappe.Infrastructure.Repositories.ReportFineStagione;
using ProgettoMappe.Web.IndiceBigot.Matrici;
using Xunit;
using Xunit.Abstractions;

namespace ProgettoMappe.Api.Tests;

/// <summary>
/// Parità delle matrici con la versione 9 del prototipo di Giovanni sui dati veri di Satta 2026 (task #513). Gira solo dove ci sono lo
/// snapshot (<c>MAPPE_RFS_SNAPSHOT</c>) e i dati del prototipo (<c>MAPPE_MATRICI_PROTOTIPO</c> o la cartella della specifica; sono dati
/// del cliente: non nel repository). Confronta sanità (somma delle cause dell'indice), stress idrico e pesate dei sotto-vigneti.
/// </summary>
public class ParitaMatriciV9Tests(ITestOutputHelper uscita)
{
    private const string PrototipoPredefinito = "docs/specifiche/linee-guida-giovanni-2026-12-16/prototipo-dati-satta.json";

    [Fact]
    public async Task Satta2026_ComeIlPrototipo()
    {
        var percorso = Environment.GetEnvironmentVariable("MAPPE_RFS_SNAPSHOT");
        var radice = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../.."));
        var prototipo = Environment.GetEnvironmentVariable("MAPPE_MATRICI_PROTOTIPO") ?? Path.Combine(radice, PrototipoPredefinito);
        if (string.IsNullOrEmpty(percorso) || !File.Exists(percorso) || !File.Exists(prototipo))
            return;
        var p = JsonNode.Parse(File.ReadAllText(prototipo))!.AsObject();
        var ente = int.Parse(p["ente"]!.ToString());
        var anno = int.Parse(p["anno"]!.ToString());

        var snapshot = new SnapshotReportFineStagione(Options.Create(new ReportFineStagioneOptions { Snapshot = percorso }),
            NullLogger<SnapshotReportFineStagione>.Instance);
        var campo = ProgettoMappe.Api.Controllers.ReportFineStagioneController.Dto((await snapshot.LeggiCampoAsync(ente))!);
        var vignetiP = p["vigneti"]!.AsArray().OfType<JsonObject>().ToList();
        var indice = new IndiceBigotReportDto(true, null, ente, p["azienda"]!.ToString(), [], [],
            vignetiP.Select(v => new VignetoReportDto(v["id"]!.GetValue<int>(), v["nome"]!.ToString(), null, null, v["sup"]?.GetValue<double>(), null)).ToList(),
            vignetiP.SelectMany(v => (v["sub"]?.AsArray() ?? []).OfType<JsonObject>().Where(s => s["resto"] is null)
                .Select(s => new SottovignetoReportDto(s["id"]!.GetValue<int>(), s["nome"]!.ToString(), v["id"]!.GetValue<int>()))).ToList(), []);
        var sup = vignetiP.SelectMany(v => (v["sub"]?.AsArray() ?? []).OfType<JsonObject>().Where(s => s["resto"] is null && s["sup"] is not null)
            .Select(s => new SottovignetoDto(s["id"]!.GetValue<int>(), v["id"]!.GetValue<int>(), s["nome"]!.ToString(), (decimal)(s["sup"]!.GetValue<double>() / 10000), true))).ToList();
        var nostri = DatiMatrici.Crea(indice, anno, campo, null, null, null, null, sup)["vigneti"]!.AsArray().OfType<JsonObject>()
            .ToDictionary(v => v["id"]!.GetValue<int>());

        var causeIndice = p["causeIndice"]!.AsArray().Select(c => c!.ToString()).ToHashSet();
        double Sanita(JsonObject v) => Math.Min(100, (v["cause"]?.AsObject() ?? []).SelectMany(g => g.Value!.AsObject())
            .Where(c => causeIndice.Contains(c.Key)).GroupBy(c => c.Key).Sum(g => g.Max(c => c.Value!.AsArray()[0]!.GetValue<double>())));

        int confronti = 0, diversi = 0;
        void Confronta(string cosa, object? loro, object? nostro)
        {
            confronti++;
            if (Equals(loro?.ToString(), nostro?.ToString()))
                return;
            diversi++;
            uscita.WriteLine($"DIVERSO {cosa}: prototipo {loro} · Mappe {nostro}");
        }
        foreach (var v in vignetiP)
        {
            var id = v["id"]!.GetValue<int>();
            if (!nostri.TryGetValue(id, out var n))
            {
                uscita.WriteLine($"MANCA in Mappe il vigneto {id} {v["nome"]}");
                diversi++;
                continue;
            }
            Confronta($"{v["nome"]} sanità (danno indice)", Math.Round(Sanita(v), 2), Math.Round(Sanita(n), 2));
            Confronta($"{v["nome"]} stress", v["stress"]?.ToJsonString(), n["stress"]?.ToJsonString());
            foreach (var s in (v["sub"]?.AsArray() ?? []).OfType<JsonObject>())
            {
                var mio = (n["sub"]?.AsArray() ?? []).OfType<JsonObject>().FirstOrDefault(x => s["resto"] is not null ? x["resto"] is not null : x["id"]!.GetValue<int>() == s["id"]!.GetValue<int>());
                Confronta($"{v["nome"]} / {s["nome"]} kg/vite ({s["vend"]?["fonte"]})", s["vend"]?["kgVite"]?.GetValue<double>() is { } k1 ? Math.Round(k1, 2) : null,
                    mio?["vend"]?["kgVite"]?.GetValue<double>() is { } k2 ? Math.Round(k2, 2) : null);
            }
            Confronta($"{v["nome"]} avviso pesata", v["avvisoPesata"] is not null, n["avvisoPesata"] is not null);
        }
        uscita.WriteLine($"{confronti} confronti, {diversi} diversi");
    }
}
