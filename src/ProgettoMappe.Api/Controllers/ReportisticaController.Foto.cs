using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using ProgettoMappe.Contracts;

namespace ProgettoMappe.Api.Controllers;

/// <summary>
/// Le foto del consulente (report fine stagione 2.0, opzione B, tappa B2): il Web le rimpicciolisce nel browser e le manda qui in
/// base64; l'Api controlla posto, tipo (dai primi byte, non da quello dichiarato) e grandezza, e le tiene nell'archivio.
/// </summary>
public partial class ReportisticaController
{
    /// <summary>La foto più grande che si accetta (byte): il browser la manda già ridotta a 2400 px.</summary>
    public const int FotoMassima = 4 * 1024 * 1024;

    [HttpGet("foto")]
    public async Task<ActionResult<IReadOnlyList<FotoReportDto>>> Foto(string report, int aziendaId, string edizione, bool dati,
        CancellationToken ct)
    {
        if (await ControllaAsync(report, aziendaId, edizione, ct) is { } errore)
            return errore;
        return Ok(await archivio.FotoAsync(report, aziendaId, edizione, dati, ct));
    }

    [HttpPut("foto")]
    [RequestSizeLimit(8 * 1024 * 1024)]
    public async Task<ActionResult<IReadOnlyList<FotoReportDto>>> SalvaFoto(string report, int aziendaId, string edizione,
        SalvaFotoReportDto richiesta, CancellationToken ct)
    {
        if (await ControllaAsync(report, aziendaId, edizione, ct, richiesta.Autore) is { } errore)
            return errore;
        if (!PostoValido(richiesta.Posto))
            return BadRequest("Posto della foto non valido.");
        byte[] dati;
        try
        {
            dati = Convert.FromBase64String(richiesta.DatiBase64 ?? "");
        }
        catch (FormatException)
        {
            return BadRequest("La foto non è leggibile.");
        }
        if (dati.Length > FotoMassima)
            return BadRequest($"La foto è troppo grande: al massimo {FotoMassima / 1024 / 1024} MB.");
        var tipo = dati.Length == 0 ? "" : TipoFoto(dati);
        if (tipo is null)
            return BadRequest("Si accettano solo foto JPEG, PNG o WebP.");
        await archivio.SalvaFotoAsync(report, aziendaId, edizione, richiesta.Posto, tipo, dati, richiesta.Autore!.Trim(), Adesso, ct);
        return Ok(await archivio.FotoAsync(report, aziendaId, edizione, false, ct));
    }

    /// <summary>«12.0» (primo riquadro della slide 12), «57#2.1» (slide ripetuta), «1.sfondo».</summary>
    public static bool PostoValido(string? posto) => posto is { Length: <= 20 } && FormaPosto().IsMatch(posto);

    /// <summary>Il tipo dai primi byte del file; null se non è JPEG, PNG o WebP.</summary>
    public static string? TipoFoto(byte[] dati) => dati switch
    {
        [0xFF, 0xD8, 0xFF, ..] => "image/jpeg",
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, ..] => "image/png",
        [0x52, 0x49, 0x46, 0x46, _, _, _, _, 0x57, 0x45, 0x42, 0x50, ..] => "image/webp",
        _ => null,
    };

    [GeneratedRegex(@"^\d{1,2}(#\d{1,2})?\.(\d{1,2}|sfondo)$")]
    private static partial Regex FormaPosto();
}
