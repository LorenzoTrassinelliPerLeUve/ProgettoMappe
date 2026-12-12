using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace ProgettoMappe.Api.Tests;

/// <summary>
/// Task #428: le immagini si costruiscono solo su Coolify, non qui. Un progetto nuovo (il bilancio idrico) o un file
/// esterno incluso nell'assembly (i CSV del settimanale) dimenticati nel Dockerfile si scoprirebbero solo alla build
/// vera: questi test lo vedono prima.
/// </summary>
public class ContenitoriTests
{
    private static readonly string Radice = TrovaRadice();

    [Theory]
    [InlineData("Dockerfile.api", "src/ProgettoMappe.Api/ProgettoMappe.Api.csproj")]
    [InlineData("Dockerfile.web", "src/ProgettoMappe.Web/ProgettoMappe.Web.csproj")]
    public void Dockerfile_copia_tutti_i_progetti_e_i_file_esterni(string dockerfile, string progetto)
    {
        var testo = File.ReadAllText(Path.Combine(Radice, dockerfile));
        var mancanti = new List<string>();
        foreach (var csproj in ProgettiCollegati(Path.Combine(Radice, progetto)))
        {
            var cartella = Relativo(Path.GetDirectoryName(csproj)!) + "/";
            var file = cartella + Path.GetFileName(csproj);
            if (!testo.Contains($"COPY {file} {cartella}"))
                mancanti.Add($"COPY {file} {cartella} (restore)");
            if (!testo.Contains($"COPY {cartella} {cartella}"))
                mancanti.Add($"COPY {cartella} {cartella}");

            foreach (var esterno in FileFuoriDalProgetto(csproj))
                if (!Regex.IsMatch(testo, $@"(?m)^COPY .*\b{Regex.Escape(esterno)}\b"))
                    mancanti.Add($"COPY {esterno}");
        }
        Assert.True(mancanti.Count == 0, $"{dockerfile}: manca {string.Join(", ", mancanti)}");
    }

    [Fact]
    public void Compose_ha_salute_volume_dati_e_nessun_valore_vero()
    {
        var compose = File.ReadAllText(Path.Combine(Radice, "docker-compose.yml"));
        Assert.Contains("/dati", compose);
        Assert.Equal(2, Regex.Matches(compose, "/salute").Count);
        // Segreti solo come ${VARIABILE}: mai una password o una stringa di connessione scritta nel file.
        Assert.DoesNotMatch(@"(?i)password\s*=", compose);
        Assert.DoesNotMatch(@"(?i)Server=", compose);
    }

    /// <summary>Task #430: Coolify non sostituisce le variabili nei volumi, quindi il suo compose ha la cartella per esteso.</summary>
    [Fact]
    public void Compose_di_Coolify_uguale_al_normale_con_la_cartella_dei_dati_per_esteso()
    {
        static string Servizi(string file) => File.ReadAllText(Path.Combine(Radice, file)).Split("\nservices:", 2)[1]
            .Split("\nvolumes:\n  dati:", 2)[0].TrimEnd();
        var coolify = Servizi("docker-compose.coolify.yml");
        Assert.Equal(2, Regex.Matches(coolify, @"- /home/agente/mappe-dati:/dati\n").Count);
        Assert.DoesNotContain("MAPPE_DATI", coolify);
        var atteso = Servizi("docker-compose.yml")
            .Replace("${MAPPE_DATI:-dati}:/dati", "/home/agente/mappe-dati:/dati")
            .Replace("${MAPPE_UTENTE:-1654}", "${MAPPE_UTENTE:-1000}");
        Assert.Equal(atteso, coolify);
    }

    /// <summary>Task #436: con gli archivi Ubuntu irraggiungibili la build usa il mirror (APT_MIRROR) prima di ogni apt-get.</summary>
    [Theory]
    [InlineData("Dockerfile.api")]
    [InlineData("Dockerfile.web")]
    public void Dockerfile_puo_usare_un_mirror_apt_prima_di_apt_get(string dockerfile)
    {
        var testo = File.ReadAllText(Path.Combine(Radice, dockerfile));
        var esecuzione = testo[testo.LastIndexOf("\nFROM ", StringComparison.Ordinal)..];
        var arg = esecuzione.IndexOf("ARG APT_MIRROR=", StringComparison.Ordinal);
        Assert.True(arg > 0 && arg < esecuzione.IndexOf("apt-get update", StringComparison.Ordinal));
        Assert.Contains("/etc/apt/sources.list.d/ubuntu.sources", esecuzione);
        foreach (var compose in new[] { "docker-compose.yml", "docker-compose.coolify.yml" })
            Assert.Equal(2, Regex.Matches(File.ReadAllText(Path.Combine(Radice, compose)),
                @"args:\n\s+APT_MIRROR: \$\{MAPPE_APT_MIRROR:-\}").Count);
    }

    /// <summary>
    /// Task #462: immagini .NET con la versione intera (sdk:10.0.404, aspnet:10.0.15), mai «:10.0» che cambia da solo a ogni
    /// uscita (il 10/12 la 10.0.405 ha dato un Web senza blazor.web.js). Stessa coppia nei due Dockerfile.
    /// </summary>
    [Fact]
    public void Immagini_dotnet_con_versione_fissa_uguale_nei_due_dockerfile()
    {
        string Versioni(string dockerfile)
        {
            var testo = File.ReadAllText(Path.Combine(Radice, dockerfile));
            Assert.Matches(@"FROM mcr\.microsoft\.com/dotnet/sdk:\$\{DOTNET_SDK\} AS build", testo);
            Assert.Matches(@"FROM mcr\.microsoft\.com/dotnet/aspnet:\$\{DOTNET_RUNTIME\}\n", testo);
            Assert.DoesNotMatch(@"dotnet/(sdk|aspnet):10\.0\b(?!\.)", testo);
            // Il restore coi soli .csproj non porta i pacchetti impliciti (blazor.web.js): il publish rifà il restore.
            Assert.DoesNotMatch(@"dotnet publish[^\n]*--no-restore", testo);
            var sdk = Regex.Match(testo, @"ARG DOTNET_SDK=(10\.0\.\d+)\n").Groups[1].Value;
            var runtime = Regex.Match(testo, @"ARG DOTNET_RUNTIME=(10\.0\.\d+)\n").Groups[1].Value;
            Assert.NotEqual("", sdk);
            Assert.NotEqual("", runtime);
            return sdk + "/" + runtime;
        }

        Assert.Equal(Versioni("Dockerfile.api"), Versioni("Dockerfile.web"));
    }

    [Fact]
    public void Ogni_variabile_del_compose_e_documentata()
    {
        var compose = File.ReadAllText(Path.Combine(Radice, "docker-compose.yml"));
        var doc = File.ReadAllText(Path.Combine(Radice, "docs/mappe/contenitori.md"));
        var esempio = File.ReadAllText(Path.Combine(Radice, ".env.example"));
        var variabili = Regex.Matches(compose, @"\$\{(MAPPE_[A-Z0-9_]+)").Select(m => m.Groups[1].Value).Distinct().ToList();
        Assert.NotEmpty(variabili);
        Assert.All(variabili, v => Assert.Contains($"`{v}`", doc));
        Assert.All(variabili, v => Assert.Matches($"(?m)^#? ?{v}=", esempio));
    }

    private static IEnumerable<string> ProgettiCollegati(string csproj)
    {
        var visti = new HashSet<string>(StringComparer.Ordinal);
        var coda = new Queue<string>([Path.GetFullPath(csproj)]);
        while (coda.Count > 0)
        {
            var corrente = coda.Dequeue();
            if (!visti.Add(corrente))
                continue;
            yield return corrente;
            foreach (var riferimento in XDocument.Load(corrente).Descendants("ProjectReference"))
                coda.Enqueue(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(corrente)!,
                    riferimento.Attribute("Include")!.Value.Replace('\\', '/'))));
        }
    }

    /// <summary>File inclusi dal progetto che stanno fuori dalla sua cartella (es. <c>docs/mappe/guida.md</c>).</summary>
    private static IEnumerable<string> FileFuoriDalProgetto(string csproj)
    {
        var cartella = Path.GetDirectoryName(csproj)!;
        foreach (var voce in XDocument.Load(csproj).Descendants()
                     .Where(e => e.Name.LocalName is "EmbeddedResource" or "Content" or "None"))
        {
            var include = voce.Attribute("Include")?.Value;
            if (include is null || !include.StartsWith(".."))
                continue;
            yield return Relativo(Path.GetFullPath(Path.Combine(cartella, include.Replace('\\', '/'))));
        }
    }

    private static string Relativo(string percorso) => Path.GetRelativePath(Radice, percorso).Replace('\\', '/');

    private static string TrovaRadice()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "ProgettoMappe.sln")))
                return d.FullName;
        throw new InvalidOperationException("Radice del repository non trovata.");
    }
}
