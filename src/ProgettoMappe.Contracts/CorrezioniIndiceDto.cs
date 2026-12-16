namespace ProgettoMappe.Contracts;

/// <summary>
/// Una correzione a mano di un parametro dell'Indice Bigot (task #501, «correzioni post-elaborazione» di Giovanni Bigot): il
/// consulente forza il valore di un parametro di un vigneto in un'annata e l'indice si ricalcola. Sta nel SQLite di Mappe, mai
/// nel 4g. <see cref="Valore"/> è nella scala della pagina (sanità in %, vigoria 1–10, età in classe 1–4…); null = correzione
/// tolta (vale di nuovo il dato del database). Ogni salvataggio è una versione nuova.
/// </summary>
public sealed record CorrezioneIndiceDto(int IdEnte, int IdVigneto, int Anno, string Parametro, double? Valore, string Motivo,
    int Versione, string Autore, DateTimeOffset CreatoIl);

/// <summary>Richiesta di correzione; <see cref="Autore"/> lo mette il Web dall'utente entrato.</summary>
public sealed record SalvaCorrezioneIndiceDto(int IdEnte, int IdVigneto, int Anno, string Parametro, double? Valore, string Motivo, string? Autore);

/// <summary>Le correzioni di un'azienda nell'annata e in quella prima (ultime versioni).</summary>
public sealed record CorrezioniIndiceDto(int IdEnte, int Anno, IReadOnlyList<CorrezioneIndiceDto> Correzioni);

public static class CorrezioniIndice
{
    /// <summary>I parametri correggibili: i nove dell'indice, con gli Id di 4Grapes.</summary>
    public static readonly IReadOnlyList<string> Parametri =
        ["VIGORIA", "MORFOLOGIA", "SFE", "PRODUZIONE", "SFEKg", "REGIME IDRICO", "AMPELOPATIE", "BIODIVERSITA", "ETA VIGNETO"];

    public static string? Normalizza(string? id) =>
        Parametri.FirstOrDefault(p => string.Equals(p, id?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>La scala del parametro nella pagina (sanità in %, età in classe).</summary>
    public static (double Da, double A) Scala(string parametro) => parametro.ToUpperInvariant() switch
    {
        "ETA VIGNETO" => (1, 4),
        "AMPELOPATIE" => (0, 100),
        "BIODIVERSITA" => (0, 9),
        _ => ObiettiviBigot.Scala(parametro),
    };

    public const int MotivoMassimo = 500;

    /// <summary>Il motivo per cui una correzione non si può salvare; null se va bene.</summary>
    public static string? Controlla(SalvaCorrezioneIndiceDto c)
    {
        if (Normalizza(c.Parametro) is not { } parametro)
            return "Parametro non valido.";
        if (c.Anno is < ObiettiviBigot.AnnoDa or > ObiettiviBigot.AnnoA)
            return "Annata non valida.";
        if (c.IdEnte <= 0 || c.IdVigneto <= 0)
            return "Serve un vigneto di un'azienda.";
        if (c.Valore is { } v)
        {
            var (da, a) = Scala(parametro);
            if (double.IsNaN(v) || v < da || v > a)
                return $"Il valore deve stare fra {da:0.##} e {a:0.##}.";
            if (string.IsNullOrWhiteSpace(c.Motivo))
                return "Scrivi perché correggi il valore: resta nello storico.";
        }
        if ((c.Motivo ?? "").Length > MotivoMassimo)
            return $"Il motivo è troppo lungo (massimo {MotivoMassimo} caratteri).";
        return null;
    }
}
