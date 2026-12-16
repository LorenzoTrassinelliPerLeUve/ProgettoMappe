namespace ProgettoMappe.Contracts;

/// <summary>
/// Una vendemmia reale caricata in Mappe (task #501, punto 3 delle richieste di Giovanni Bigot): archivio provvisorio di Mappe, non
/// il 4g. Produzione totale del vigneto in kg, data di vendemmia, peso medio del grappolo in g (facoltativo). Tutto vuoto = tolta.
/// Ogni salvataggio è una versione nuova; <see cref="Fonte"/> dice da dove viene (file Excel, a mano).
/// </summary>
public sealed record VendemmiaCaricataDto(int IdEnte, int IdVigneto, int Anno, double? ProduzioneKg, DateOnly? Data, double? PesoGrappoloG,
    string Note, string Fonte, int Versione, string Autore, DateTimeOffset CreatoIl)
{
    public bool Vuota => ProduzioneKg is null && Data is null && PesoGrappoloG is null;
}

/// <summary>Una riga da caricare (da un file o scritta a mano).</summary>
public sealed record RigaVendemmiaDto(int IdVigneto, double? ProduzioneKg, DateOnly? Data, double? PesoGrappoloG, string? Note);

/// <summary>Richiesta di caricamento: tutte le righe vanno o nessuna. <see cref="Autore"/> lo mette il Web dall'utente entrato.</summary>
public sealed record SalvaVendemmieDto(int IdEnte, int Anno, string Fonte, IReadOnlyList<RigaVendemmiaDto> Righe, string? Autore);

/// <summary>Le vendemmie caricate di un'azienda nell'annata (ultime versioni, anche le tolte).</summary>
public sealed record VendemmieCaricateDto(int IdEnte, int Anno, IReadOnlyList<VendemmiaCaricataDto> Vendemmie);

public static class VendemmieCaricate
{
    public const double ProduzioneMassimaKg = 10_000_000, PesoGrappoloMassimoG = 2_000;
    public const int RigheMassime = 2_000;

    /// <summary>Il motivo per cui le righe non si possono salvare; null se vanno bene.</summary>
    public static string? Controlla(SalvaVendemmieDto r)
    {
        if (r.Anno is < ObiettiviBigot.AnnoDa or > ObiettiviBigot.AnnoA)
            return "Annata non valida.";
        if (r.IdEnte <= 0)
            return "Serve un'azienda.";
        if (r.Righe.Count is 0 or > RigheMassime)
            return $"Servono da 1 a {RigheMassime} righe.";
        if (r.Righe.GroupBy(x => x.IdVigneto).FirstOrDefault(g => g.Count() > 1) is { } doppio)
            return $"Il vigneto {doppio.Key} compare più volte.";
        foreach (var x in r.Righe)
        {
            if (Riga(x, r.Anno) is { } errore)
                return $"Vigneto {x.IdVigneto}: {errore}";
        }
        return null;
    }

    /// <summary>Il problema di una riga; null se va bene.</summary>
    public static string? Riga(RigaVendemmiaDto x, int anno)
    {
        if (x.IdVigneto <= 0)
            return "manca il vigneto.";
        if (x.ProduzioneKg is { } kg && (double.IsNaN(kg) || kg < 0 || kg > ProduzioneMassimaKg))
            return "la produzione deve essere in kg, fra 0 e 10.000.000.";
        if (x.PesoGrappoloG is { } g && (double.IsNaN(g) || g <= 0 || g > PesoGrappoloMassimoG))
            return "il peso del grappolo deve essere in grammi, fra 1 e 2.000.";
        if (x.Data is { } d && (d.Year != anno || d.Month < 6))
            return $"la data di vendemmia deve stare fra il 01/06/{anno} e il 31/12/{anno}.";
        if ((x.Note ?? "").Length > 500)
            return "la nota è troppo lunga (massimo 500 caratteri).";
        return null;
    }
}
