using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Compression;
using System.Xml.Linq;

namespace ProgettoMappe.Web.Report;

/// <summary>Stato di un PDF chiesto a <see cref="ConvertitorePdf.Richiedi"/>.</summary>
public enum StatoPdf
{
    Pronto,
    InPreparazione,
    Spento,
}

/// <summary>Una pagina HTML da stampare: il testo e i file che cerca accanto a sé (percorso relativo, per esempio «font/x.ttf»).</summary>
public sealed record PaginaHtml(string Html, IReadOnlyList<(string Percorso, byte[] Contenuto)> File);

/// <summary>
/// PDF dei report (task #203): il PowerPoint convertito da LibreOffice senza finestra, così il PDF ha le stesse slide.
/// LibreOffice è lento sulle tabelle grandi e sul PowerPoint intero di Mirafiore supera i 2 GB di memoria (prove del boss,
/// 13/11), quindi
/// <list type="bullet">
/// <item>mai dentro la richiesta web: <see cref="Richiedi"/> mette il lavoro in una coda e risponde subito;</item>
/// <item>una conversione alla volta (coda da uno), al massimo <see cref="Limite"/> ciascuna;</item>
/// <item>a pezzi (task #204): il PowerPoint si divide in blocchi di <c>Report:SlidePerPezzo</c> slide (<see cref="Pezzi"/>),
///   LibreOffice ne converte uno alla volta e <c>Report:Pdfunite</c> (poppler-utils) unisce i PDF;</item>
/// <item>il PDF finito resta in <c>Report:CartellaPdf</c> (cache per chiave: azienda, annata, lingua e giorno dei dati);
///   una conversione non riuscita non si ritenta per <see cref="AttesaDopoErrore"/> (la pagina dice di scaricare il PowerPoint);</item>
/// <item><c>Report:Soffice</c> è la riga di comando intera, così si può limitare la memoria da configurazione, per esempio
///   <c>systemd-run --user --scope -q -p MemoryMax=1500M soffice</c>. Vuota = PDF spento.</item>
/// </list>
/// Ogni conversione usa una cartella temporanea sua (anche per il profilo di LibreOffice, comune ai pezzi) e la cancella alla fine.
/// <para>
/// Il report fine stagione 2.0 (task #444, tappa B4) è una pagina HTML del kit di Marco: il PDF lo stampa Chromium senza interfaccia
/// (<see cref="RichiediHtml"/>, stessa coda e stessa cache), come lo script stampa-pdf.ps1 del kit. <c>Report:Chromium</c> è la riga di
/// comando (vuota = spento); il programma può essere scritto con «~/» e con un «*» nei nomi (<see cref="TrovaProgramma"/>), così
/// sull'anteprima si usa il Chromium di Playwright (<c>~/.cache/ms-playwright/chromium-*/chrome-linux64/chrome</c>) senza scrivere la
/// versione. Nel contenitore è il Chromium dell'immagine.
/// </para>
/// </summary>
public sealed class ConvertitorePdf
{
    public const string TipoContenuto = "application/pdf";

    /// <summary>Tempo massimo di una conversione (tutti i pezzi insieme).</summary>
    public static readonly TimeSpan LimitePredefinito = TimeSpan.FromMinutes(10);

    /// <summary>Slide per pezzo: il boss ha misurato 2–14 s e poca memoria per blocchi di 30 slide di Mirafiore.</summary>
    public const int SlidePerPezzoPredefinite = 25;

    public static readonly TimeSpan AttesaDopoErrore = TimeSpan.FromMinutes(10);

    private static readonly XNamespace P = "http://schemas.openxmlformats.org/presentationml/2006/main";

    private readonly string[] _comando;
    private readonly string[] _chromium;
    private readonly string[] _unisci;
    private readonly int _slidePerPezzo;
    private readonly string _cartella;
    private readonly ILogger<ConvertitorePdf> _logger;
    private readonly SemaphoreSlim _uno = new(1, 1);
    private readonly ConcurrentDictionary<string, Task> _inCorso = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _falliti = new();

    public TimeSpan Limite { get; }

    public ConvertitorePdf(IConfiguration configurazione, ILogger<ConvertitorePdf> logger)
        : this(configurazione["Report:Soffice"] ?? "soffice",
            CartellaScrivibile(configurazione["Report:CartellaPdf"], logger),
            LimitePredefinito, logger,
            configurazione["Report:Pdfunite"] is { Length: > 0 } u ? u : "pdfunite",
            configurazione.GetValue("Report:SlidePerPezzo", SlidePerPezzoPredefinite),
            configurazione["Report:Chromium"] ?? "")
    {
    }

    public ConvertitorePdf(string comando, string cartella, TimeSpan limite, ILogger<ConvertitorePdf> logger,
        string unisci = "pdfunite", int slidePerPezzo = SlidePerPezzoPredefinite, string chromium = "")
    {
        _comando = Dividi(comando);
        _chromium = Dividi(chromium);
        if (_chromium.Length > 0)
        {
            if (TrovaProgramma(_chromium[0]) is { } trovato)
            {
                _chromium[0] = trovato;
            }
            else
            {
                logger.LogWarning("Chromium per i PDF non trovato ({Programma}): PDF del report 2.0 spento", _chromium[0]);
                _chromium = [];
            }
        }
        _unisci = Dividi(unisci);
        _slidePerPezzo = slidePerPezzo > 0 ? slidePerPezzo : SlidePerPezzoPredefinite;
        _cartella = cartella;
        Limite = limite;
        _logger = logger;
    }

    /// <summary>
    /// La cartella della cache: quella configurata se si può scrivere (produzione: sotto /var/lib/mappe), altrimenti la
    /// cartella temporanea, con un Warning (l'anteprima gira come un altro utente).
    /// </summary>
    public static string CartellaScrivibile(string? configurata, ILogger logger)
    {
        var temporanea = Path.Combine(Path.GetTempPath(), "mappe-pdf");
        if (string.IsNullOrWhiteSpace(configurata))
        {
            return temporanea;
        }
        try
        {
            Directory.CreateDirectory(configurata);
            var prova = Path.Combine(configurata, $".prova-{Guid.NewGuid():N}");
            File.WriteAllBytes(prova, []);
            File.Delete(prova);
            return configurata;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Cartella dei PDF {Cartella} non scrivibile ({Messaggio}): uso {Temporanea}", configurata, ex.Message, temporanea);
            return temporanea;
        }
    }

    private static string[] Dividi(string comando) =>
        comando.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public bool Acceso => _comando.Length > 0;

    /// <summary>Chromium configurato e trovato: si possono stampare le pagine HTML (<see cref="RichiediHtml"/>).</summary>
    public bool AccesoHtml => _chromium.Length > 0;

    /// <summary>
    /// Il programma da lanciare: un nome senza «/» resta com'è (lo cerca il sistema nel PATH); un percorso può cominciare con «~/» (la
    /// cartella di casa) e avere un «*» nei nomi delle cartelle o del file: vince l'ultimo in ordine di nome (la versione più nuova di
    /// Playwright). Null se il percorso non porta a un file.
    /// </summary>
    public static string? TrovaProgramma(string programma, string? casa = null)
    {
        if (!programma.Contains('/'))
        {
            return programma;
        }
        if (programma.StartsWith("~/", StringComparison.Ordinal))
        {
            programma = Path.Combine(casa ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), programma[2..]);
        }
        if (!programma.Contains('*'))
        {
            return File.Exists(programma) ? programma : null;
        }
        var pezzi = programma.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var trovati = new List<string> { programma.StartsWith('/') ? "/" : "." };
        for (var i = 0; i < pezzi.Length && trovati.Count > 0; i++)
        {
            var pezzo = pezzi[i];
            var ultimo = i == pezzi.Length - 1;
            trovati = trovati.SelectMany(cartella =>
            {
                try
                {
                    return pezzo.Contains('*')
                        ? (ultimo ? Directory.GetFiles(cartella, pezzo) : Directory.GetDirectories(cartella, pezzo))
                        : [Path.Combine(cartella, pezzo)];
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return [];
                }
            }).Where(p => ultimo ? File.Exists(p) : Directory.Exists(p)).ToList();
        }
        return trovati.Order(StringComparer.Ordinal).LastOrDefault();
    }

    /// <summary>Il file della cache per una chiave (lettere, cifre e trattini; il resto diventa «_»).</summary>
    private string File_(string chiave) =>
        Path.Combine(_cartella, string.Concat(chiave.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_')) + ".pdf");

    /// <summary>
    /// Il PDF della chiave se è già pronto; altrimenti mette in coda la conversione del PowerPoint (che si prepara solo
    /// se serve) e risponde <see cref="StatoPdf.InPreparazione"/>. Una chiave già in coda non si accoda di nuovo; una chiave
    /// la cui conversione è appena fallita risponde <see cref="StatoPdf.Spento"/> per <see cref="AttesaDopoErrore"/>.
    /// </summary>
    public (StatoPdf Stato, byte[]? Pdf) Richiedi(string chiave, Func<byte[]> pptx)
    {
        if (!Acceso)
        {
            return (StatoPdf.Spento, null);
        }
        var file = File_(chiave);
        if (File.Exists(file))
        {
            return (StatoPdf.Pronto, File.ReadAllBytes(file));
        }
        if (_inCorso.ContainsKey(chiave))
        {
            return (StatoPdf.InPreparazione, null);
        }
        if (_falliti.TryGetValue(chiave, out var quando) && DateTimeOffset.UtcNow - quando < AttesaDopoErrore)
        {
            return (StatoPdf.Spento, null);
        }
        var contenuto = pptx();
        return Accoda(chiave, file, () => DaPptxAsync(contenuto));
    }

    /// <summary>
    /// Come <see cref="Richiedi"/>, per una pagina HTML stampata da Chromium (<see cref="DaHtmlAsync"/>): spento senza
    /// <c>Report:Chromium</c>. La pagina si prepara solo se il PDF non è già nella cache.
    /// </summary>
    public (StatoPdf Stato, byte[]? Pdf) RichiediHtml(string chiave, Func<PaginaHtml> pagina)
    {
        if (!AccesoHtml)
        {
            return (StatoPdf.Spento, null);
        }
        var file = File_(chiave);
        if (File.Exists(file))
        {
            return (StatoPdf.Pronto, File.ReadAllBytes(file));
        }
        if (_inCorso.ContainsKey(chiave))
        {
            return (StatoPdf.InPreparazione, null);
        }
        if (_falliti.TryGetValue(chiave, out var quando) && DateTimeOffset.UtcNow - quando < AttesaDopoErrore)
        {
            return (StatoPdf.Spento, null);
        }
        var contenuto = pagina();
        return Accoda(chiave, file, () => DaHtmlAsync(contenuto));
    }

    /// <summary>Mette la conversione in coda (una alla volta) e salva il PDF nella cache; risponde subito.</summary>
    private (StatoPdf Stato, byte[]? Pdf) Accoda(string chiave, string file, Func<Task<byte[]?>> converti)
    {
        _inCorso.TryAdd(chiave, Task.Run(async () =>
        {
            try
            {
                await _uno.WaitAsync();
                try
                {
                    if (await converti() is { } pdf)
                    {
                        Directory.CreateDirectory(_cartella);
                        var temporaneo = file + ".tmp";
                        await File.WriteAllBytesAsync(temporaneo, pdf);
                        File.Move(temporaneo, file, overwrite: true);
                        _falliti.TryRemove(chiave, out _);
                        PulisciCache();
                    }
                    else
                    {
                        _falliti[chiave] = DateTimeOffset.UtcNow;
                    }
                }
                finally
                {
                    _uno.Release();
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning("PDF {Chiave} non salvato ({Tipo}: {Messaggio})", chiave, ex.GetType().Name, ex.Message);
                _falliti[chiave] = DateTimeOffset.UtcNow;
            }
            finally
            {
                _inCorso.TryRemove(chiave, out _);
            }
        }));
        return (StatoPdf.InPreparazione, null);
    }

    /// <summary>Quanto resta un PDF nella cache: la chiave cambia comunque ogni notte con i dati.</summary>
    public static readonly TimeSpan DurataCache = TimeSpan.FromDays(3);

    /// <summary>Toglie dalla cache i PDF più vecchi di <see cref="DurataCache"/>.</summary>
    public void PulisciCache()
    {
        foreach (var vecchio in Directory.EnumerateFiles(_cartella, "*.pdf")
                     .Where(f => DateTime.UtcNow - File.GetLastWriteTimeUtc(f) > DurataCache))
        {
            try
            {
                File.Delete(vecchio);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning("PDF vecchio {File} non cancellato ({Messaggio})", vecchio, ex.Message);
            }
        }
    }

    /// <summary>
    /// Il PowerPoint diviso in pezzi di al massimo <paramref name="slidePerPezzo"/> slide, nell'ordine: ogni pezzo è una
    /// copia del file con le altre slide tolte dall'elenco della presentazione (<c>p:sldIdLst</c>). Le parti delle slide
    /// tolte restano nel pacchetto ma nessuno le apre: LibreOffice legge solo le slide dell'elenco. Un file con al massimo
    /// <paramref name="slidePerPezzo"/> slide (o senza elenco leggibile) resta uno solo, così com'è.
    /// </summary>
    public static IReadOnlyList<byte[]> Pezzi(byte[] pptx, int slidePerPezzo)
    {
        XDocument presentazione;
        using (var zip = new ZipArchive(new MemoryStream(pptx), ZipArchiveMode.Read))
        {
            if (zip.GetEntry("ppt/presentation.xml") is not { } voce)
            {
                return [pptx];
            }
            using var flusso = voce.Open();
            presentazione = XDocument.Load(flusso);
        }
        var slide = presentazione.Root?.Element(P + "sldIdLst")?.Elements(P + "sldId").ToList() ?? [];
        if (slide.Count <= slidePerPezzo)
        {
            return [pptx];
        }

        var pezzi = new List<byte[]>();
        for (var da = 0; da < slide.Count; da += slidePerPezzo)
        {
            var copia = new XDocument(presentazione);
            var elenco = copia.Root!.Element(P + "sldIdLst")!;
            elenco.ReplaceNodes(slide.Skip(da).Take(slidePerPezzo).Select(s => new XElement(s)));

            var uscita = new MemoryStream();
            using (var origine = new ZipArchive(new MemoryStream(pptx), ZipArchiveMode.Read))
            using (var destinazione = new ZipArchive(uscita, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var voce in origine.Entries)
                {
                    var nuova = destinazione.CreateEntry(voce.FullName, CompressionLevel.Fastest);
                    using var scrivi = nuova.Open();
                    if (voce.FullName == "ppt/presentation.xml")
                    {
                        copia.Save(scrivi, SaveOptions.DisableFormatting);
                    }
                    else
                    {
                        using var leggi = voce.Open();
                        leggi.CopyTo(scrivi);
                    }
                }
            }
            pezzi.Add(uscita.ToArray());
        }
        return pezzi;
    }

    /// <summary>
    /// Il PDF del PowerPoint, convertito a pezzi (<see cref="Pezzi"/>) uno dopo l'altro e unito; null se LibreOffice o
    /// pdfunite mancano, non rispondono entro <see cref="Limite"/> (in tutto) o non producono il file.
    /// </summary>
    public async Task<byte[]?> DaPptxAsync(byte[] pptx, CancellationToken ct = default)
    {
        if (!Acceso)
        {
            return null;
        }
        var cartella = Directory.CreateTempSubdirectory("mappe-pdf-").FullName;
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(Limite);
        var inizio = Stopwatch.StartNew();
        try
        {
            var pezzi = Pezzi(pptx, _slidePerPezzo);
            var pdf = new List<string>();
            for (var i = 0; i < pezzi.Count; i++)
            {
                var ingresso = Path.Combine(cartella, $"pezzo-{i + 1:000}.pptx");
                await File.WriteAllBytesAsync(ingresso, pezzi[i], ct);
                var esito = await EseguiAsync(_comando,
                    [
                        "--headless", "--norestore", "--nolockcheck", $"-env:UserInstallation=file://{Path.Combine(cartella, "profilo")}",
                        "--convert-to", "pdf", "--outdir", cartella, ingresso,
                    ], cartella, limite.Token, ct);
                var uscita = Path.ChangeExtension(ingresso, ".pdf");
                if (esito is null)
                {
                    return null;
                }
                if (esito.Value.Codice != 0 || !File.Exists(uscita))
                {
                    _logger.LogWarning("Conversione in PDF non riuscita al pezzo {Pezzo} di {Pezzi} (codice {Codice}): {Errori}",
                        i + 1, pezzi.Count, esito.Value.Codice, esito.Value.Errori);
                    return null;
                }
                File.Delete(ingresso);
                pdf.Add(uscita);
            }

            var finale = pdf[0];
            if (pdf.Count > 1)
            {
                finale = Path.Combine(cartella, "report.pdf");
                var esito = await EseguiAsync(_unisci, [.. pdf, finale], cartella, limite.Token, ct);
                if (esito is null)
                {
                    return null;
                }
                if (esito.Value.Codice != 0 || !File.Exists(finale))
                {
                    _logger.LogWarning("Unione dei PDF non riuscita (codice {Codice}): {Errori}", esito.Value.Codice, esito.Value.Errori);
                    return null;
                }
            }
            _logger.LogInformation("PDF convertito in {Secondi:0} s ({Pezzi} pezzi)", inizio.Elapsed.TotalSeconds, pdf.Count);
            return await File.ReadAllBytesAsync(finale, ct);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException
                                       or InvalidDataException or System.Xml.XmlException)
        {
            _logger.LogWarning("Conversione in PDF non possibile ({Tipo}: {Messaggio})", ex.GetType().Name, ex.Message);
            return null;
        }
        finally
        {
            try
            {
                Directory.Delete(cartella, recursive: true);
            }
            catch (IOException)
            {
                // Una cartella temporanea rimasta non è un problema: la ripulisce il sistema.
            }
        }
    }

    /// <summary>Quanto Chromium lascia girare gli script della pagina prima di stampare (i grafici del kit si disegnano all'apertura).</summary>
    public const int AttesaPaginaMs = 20000;

    /// <summary>
    /// Il PDF di una pagina HTML: la pagina e i suoi file (caratteri, immagini) in una cartella temporanea, aperta da Chromium senza
    /// interfaccia con «?stampa» (il kit mette una slide per pagina, 1600 x 900) e stampata con le opzioni di stampa-pdf.ps1 del kit.
    /// Null se Chromium manca, non risponde entro <see cref="Limite"/> o non scrive il file.
    /// </summary>
    public async Task<byte[]?> DaHtmlAsync(PaginaHtml pagina, CancellationToken ct = default)
    {
        if (!AccesoHtml)
        {
            return null;
        }
        var cartella = Directory.CreateTempSubdirectory("mappe-pdf-").FullName;
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(Limite);
        var inizio = Stopwatch.StartNew();
        try
        {
            var html = Path.Combine(cartella, "report.html");
            await File.WriteAllTextAsync(html, pagina.Html, ct);
            foreach (var (percorso, contenuto) in pagina.File)
            {
                var destinazione = Path.GetFullPath(Path.Combine(cartella, percorso));
                if (!destinazione.StartsWith(cartella + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                {
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(destinazione)!);
                await File.WriteAllBytesAsync(destinazione, contenuto, ct);
            }
            var uscita = Path.Combine(cartella, "report.pdf");
            var esito = await EseguiAsync(_chromium,
                [
                    "--headless", "--disable-gpu", "--disable-dev-shm-usage", "--no-first-run", "--no-pdf-header-footer",
                    "--run-all-compositor-stages-before-draw", $"--virtual-time-budget={AttesaPaginaMs}",
                    $"--user-data-dir={Path.Combine(cartella, "profilo")}", $"--print-to-pdf={uscita}",
                    new Uri(html).AbsoluteUri + "?stampa",
                ], cartella, limite.Token, ct);
            if (esito is null)
            {
                return null;
            }
            if (esito.Value.Codice != 0 || !File.Exists(uscita))
            {
                _logger.LogWarning("Stampa in PDF di Chromium non riuscita (codice {Codice}): {Errori}", esito.Value.Codice,
                    esito.Value.Errori.Length > 2000 ? esito.Value.Errori[^2000..] : esito.Value.Errori);
                return null;
            }
            _logger.LogInformation("PDF stampato da Chromium in {Secondi:0} s", inizio.Elapsed.TotalSeconds);
            return await File.ReadAllBytesAsync(uscita, ct);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("Stampa in PDF non possibile ({Tipo}: {Messaggio})", ex.GetType().Name, ex.Message);
            return null;
        }
        finally
        {
            try
            {
                Directory.Delete(cartella, recursive: true);
            }
            catch (IOException)
            {
                // Come sopra: la ripulisce il sistema.
            }
        }
    }

    /// <summary>Lancia un programma e ne aspetta la fine; null (con il processo ucciso) se scade <paramref name="limite"/>.</summary>
    private async Task<(int Codice, string Errori)?> EseguiAsync(string[] comando, IEnumerable<string> argomenti, string cartella,
        CancellationToken limite, CancellationToken ct)
    {
        var avvio = new ProcessStartInfo(comando[0])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var a in comando.Skip(1).Concat(argomenti))
        {
            avvio.ArgumentList.Add(a);
        }
        avvio.Environment["HOME"] = cartella;
        avvio.Environment["TMPDIR"] = cartella;

        using var processo = Process.Start(avvio)!;
        var errori = processo.StandardError.ReadToEndAsync(ct);
        _ = processo.StandardOutput.ReadToEndAsync(ct);
        try
        {
            await processo.WaitForExitAsync(limite);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            processo.Kill(entireProcessTree: true);
            // Gli ultimi errori del programma dicono dove si è fermato (finiscono quando il processo è chiuso).
            var ultimi = await Task.WhenAny(errori, Task.Delay(TimeSpan.FromSeconds(5), ct)) == errori ? (await errori).Trim() : "";
            _logger.LogWarning("Conversione in PDF interrotta dopo {Secondi} s ({Programma}): {Errori}", Limite.TotalSeconds, comando[0],
                ultimi.Length > 2000 ? ultimi[^2000..] : ultimi);
            return null;
        }
        return (processo.ExitCode, (await errori).Trim());
    }
}
