namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>Da dove vengono i dati di una slide del catalogo di Marco (dettaglio in docs/specifiche/report-fine-stagione-2/mappatura.md).</summary>
public enum FonteSlide
{
    /// <summary>Mappe la riempie da sola dai dati (4Grapes, snapshot): il consulente la sceglie e corregge i testi.</summary>
    Automatica,
    /// <summary>Testo fisso del kit (Chi è Perleuve, passaggi di sezione, glossario).</summary>
    Fissa,
    /// <summary>I dati sono nel 4Grapes ma il calcolo in Mappe non c'è ancora (tappa successiva).</summary>
    Parziale,
    /// <summary>Solo il consulente la può riempire (obiettivi, visite, prove, piano, foto).</summary>
    Consulente,
}

/// <summary>Una voce del catalogo: numero, titolo, B (base) o O (opzionale), fonte dei dati in Mappe.</summary>
public sealed record VoceCatalogo2(int Numero, string Titolo, bool Base, FonteSlide Fonte);

/// <summary>
/// Le 83 slide del catalogo di Marco Broggi (kit «report-fine-stagione», versione 03/12/2026), nell'ordine del filo logico.
/// Il numero è quello di <c>data-scheda</c> nel modello. Il mal dell'esca (49-52) va subito dopo le fallanze (37), come
/// chiede il catalogo: lo fa <see cref="Ordine"/>.
/// </summary>
public static class CatalogoSlide2
{
    private const FonteSlide A = FonteSlide.Automatica, F = FonteSlide.Fissa, P = FonteSlide.Parziale, C = FonteSlide.Consulente;

    public static readonly IReadOnlyList<VoceCatalogo2> Voci =
    [
        new(1, "Copertina", true, A), new(2, "Chi è Perleuve", false, F), new(3, "Perché l'azienda ci ha chiamato", true, C),
        new(4, "Gli obiettivi concordati", true, C), new(5, "L'azienda in sintesi", true, A), new(6, "Zone omogenee: suoli e NDVI", false, P),
        new(7, "Le tappe della consulenza", true, C), new(8, "I rilievi della stagione", true, A),
        new(9, "Passaggio: l'annata", true, A), new(10, "L'annata in numeri", true, A),
        new(11, "La stagione a confronto con le annate precedenti", true, A), new(12, "Gradi giorno per annata e massime mensili", true, A),
        new(13, "Temperature e piogge mese per mese", false, A), new(14, "Andamento giornaliero contro un'annata di riferimento", true, A),
        new(15, "Andamento giornaliero con piogge e trattamenti", false, P), new(16, "Giornate calde e notti calde per mese", false, A),
        new(17, "Eventi estremi", false, A), new(18, "Fenologia", false, A), new(19, "Bilancio idrico e irrigazione", false, P),
        new(20, "Passaggio: il vigneto", true, F), new(21, "Vigoria visiva per vigneto", false, A), // fuori dalla proposta: «mi dice poco» (Giovanni, 17/12)
        new(22, "Legno di potatura per vigneto e zona", false, P), new(23, "Vigoria negli anni", false, A),
        new(24, "I vigneti che sono ripartiti", false, A), new(25, "Equilibrio vegeto-produttivo", true, A),
        new(26, "SFE e produzione per varietà", false, A), new(27, "Stato idrico nella stagione", true, A),
        new(28, "Stato idrico contro le annate precedenti", false, A), new(29, "Stima di produzione contro vendemmia", false, A),
        new(30, "Produzione per ettaro", false, A), new(31, "Indice Bigot: i vigneti migliori", true, A),
        new(32, "Indice Bigot: le componenti", false, A), new(33, "Maturazione in numeri", false, A),
        new(34, "Curve di maturazione", false, C), new(35, "Analisi della linfa e stato nutrizionale", false, C),
        new(36, "Suolo e legami con i rilievi", false, P), new(37, "Fallanze e piante in allevamento", false, A),
        new(38, "Passaggio: la sanità", true, F), new(39, "Quadro sanitario della stagione", true, A),
        new(40, "Peronospora", false, A), new(41, "Oidio", false, A), new(42, "Botrite e marciume acido", false, P),
        new(43, "Sanità dei grappoli alla vendemmia", true, A), new(44, "Disseccamento del rachide", false, P),
        new(45, "Scottature e appassimento", false, A), new(46, "Tignole", false, A), new(47, "Scaphoideus e flavescenza dorata", false, P),
        new(48, "Altri parassiti", false, P), new(49, "Mal dell'esca: serie storica", true, A), new(50, "Esca: i vigneti più colpiti", false, A),
        new(51, "Esca: sintomi per tipo", false, A), new(52, "Esca per corpo o zona negli anni", false, A),
        new(53, "Passaggio: difesa e input", false, F), new(54, "La strategia di difesa", true, A),
        new(55, "Rame metallo per ettaro negli anni", true, A), new(56, "Rame: bollettini regionali e limite di legge", false, C),
        new(57, "Bilancio dei fitosanitari", true, A), new(58, "Concimazioni eseguite", false, P), new(59, "Gestione del suolo eseguita", false, C),
        new(60, "Ore e costi delle operazioni", false, C), new(61, "Passaggio: le prove", true, C), new(62, "Quadro delle prove", true, C),
        new(63, "Scheda di una prova", true, C), new(64, "Prova come diagnosi, ipotesi, risultato", false, C),
        new(65, "Gli obiettivi concordati: raggiunti?", true, C), new(66, "Le conclusioni della stagione", true, C),
        new(67, "Punti di forza e cose da migliorare", false, C), new(68, "Passaggio con foto: il piano", true, C),
        new(69, "Potatura", false, C), new(70, "Rimpiazzi e fallanze", false, C), new(71, "Difesa", true, C),
        new(72, "Concimazione e nutrizione", true, C), new(73, "Suolo e sostanza organica", false, C), new(74, "Gestione della chioma", false, C),
        new(75, "Nuova prova", false, C), new(76, "Monitoraggio", false, C), new(77, "Strutture e investimenti", false, C),
        new(78, "Calendario delle operazioni", true, C), new(79, "Le priorità", true, C), new(80, "Prossime visite e collaborazione", false, C),
        new(81, "Fonti dei dati", true, A), new(82, "Glossario", false, F), new(83, "Come sono stati fatti i rilievi", false, C),
    ];

    private static readonly Dictionary<int, VoceCatalogo2> PerNumero = Voci.ToDictionary(v => v.Numero);

    public static VoceCatalogo2? Voce(int numero) => PerNumero.GetValueOrDefault(numero);

    /// <summary>Posizione nel report: l'ordine del catalogo, con 49-52 (esca) subito dopo la 37 (Marco, 20/11/2026).</summary>
    public static double Ordine(int numero) => numero is >= 49 and <= 52 ? 37 + (numero - 48) / 10.0 : numero;

    /// <summary>
    /// I capitoli del Prepara (task #513, Giovanni 16/12: «sotto-tab per sezione, metti o togli un capitolo intero»), nell'ordine del
    /// report. Ogni slide sta in un capitolo solo: l'esca (49-52) nel report viene dopo le fallanze, qui sta con la sanità.
    /// </summary>
    public static readonly IReadOnlyList<(string Nome, int[] Slide)> Capitoli =
    [
        ("Apertura", [1, 2, 3, 4, 5, 6, 7, 8]),
        ("Meteo", [9, 10, 11, 12, 13, 14, 15, 16, 17]),
        ("Fenologia", [18]),
        ("Vigoria", [20, 21, 22, 23, 24, 25, 26]),
        ("Stato idrico", [19, 27, 28]),
        ("Produzione", [29, 30, 33, 34, 35, 36, 37]),
        ("Indice Bigot", [31, 32]),
        ("Sanità", [38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48, 49, 50, 51, 52]),
        ("Difesa e input", [53, 54, 55, 56, 57, 58, 59, 60]),
        ("Prove", [61, 62, 63, 64]),
        ("Conclusioni e piano", [65, 66, 67, 68, 69, 70, 71, 72, 73, 74, 75, 76, 77, 78, 79, 80]),
        ("Appendice", [81, 82, 83]),
    ];

    /// <summary>Il capitolo di una slide (null se il numero non è del catalogo).</summary>
    public static string? CapitoloDi(int numero) => Capitoli.FirstOrDefault(c => c.Slide.Contains(numero)).Nome;

    /// <summary>
    /// La scaletta proposta prima che il consulente scelga: le base, tranne quelle automatiche senza dati; delle opzionali
    /// solo le automatiche con i dati. Le slide del consulente restano col contenuto d'esempio del kit (etichetta ESEMPIO,
    /// in stampa «DATI DI ESEMPIO DA SOSTITUIRE») finché il consulente non le riempie.
    /// </summary>
    public static IReadOnlyList<int> Proposta(ISet<int> automaticheConDati) =>
        Voci.Where(v => v.Fonte == FonteSlide.Automatica ? automaticheConDati.Contains(v.Numero) : v.Base)
            .Select(v => v.Numero).OrderBy(Ordine).ToList();
}
