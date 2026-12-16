namespace ProgettoMappe.Contracts;

/// <summary>
/// Una scelta della pagina a matrici del controllo dell'indice (task #513, versione 3 del prototipo di Giovanni) da salvare
/// nell'archivio provvisorio (#511): una cella corretta, una riga di produzione/sanità o la conferma di un parametro.
/// <see cref="Parametro"/> comincia sempre con <see cref="MatriciIndice.Prefisso"/>; <see cref="Testo"/> = la scelta com'è nella
/// pagina (JSON breve); valore e testo vuoti = scelta tolta. <see cref="IdVigneto"/> 0 = tutta l'azienda (le conferme).
/// L'autore lo mette il Web dall'utente entrato.
/// </summary>
public sealed record SalvaMatriceDto(int IdEnte, int Anno, int IdVigneto, string Parametro, double? Valore, string? Testo, string? Tipo,
    string? Motivo, string? Autore);

public static class MatriciIndice
{
    /// <summary>I parametri della pagina a matrici nell'archivio: non sono i nove dell'indice, quindi non lo cambiano da soli.</summary>
    public const string Prefisso = "matrice.";

    public static bool DiMatrice(string? parametro) =>
        parametro is not null && parametro.StartsWith(Prefisso, StringComparison.Ordinal) && parametro.Length > Prefisso.Length;
}
