using System.Globalization;
using ClosedXML.Excel;
using ProgettoMappe.Contracts;

namespace ProgettoMappe.Web.IndiceBigot;

/// <summary>Il file letto: le righe buone, quelle scartate con il motivo, quelle di altri vigneti (non dell'azienda).</summary>
public sealed record LetturaVendemmie(IReadOnlyList<RigaVendemmiaDto> Righe, IReadOnlyList<string> Scartate, int AltreAziende, int Vuote);

/// <summary>
/// Vendemmie reali da caricare in Mappe (task #501, punto 3): lettura del file «Vendemmie AAAA da compilare» (lavoro Cusumano del
/// 15/12: colonne L produzione totale vera kg, M data di vendemmia, N peso medio del grappolo g, O note, P IdVigneto; intestazione in
/// riga 1, foglio con «ID» in P1) e produzione per vite da proporre come correzione dell'indice.
/// </summary>
public static class VendemmieExcel
{
    private const int ColonnaKg = 12, ColonnaData = 13, ColonnaPeso = 14, ColonnaNote = 15, ColonnaId = 16;

    /// <summary>
    /// Le righe del file per i vigneti dell'azienda (<paramref name="dellAzienda"/>). Una riga senza produzione, data e peso è vuota (non si carica);
    /// un numero o una data che non si capiscono scartano la riga, con il motivo.
    /// </summary>
    public static LetturaVendemmie Leggi(Stream file, int anno, Func<int, bool> dellAzienda)
    {
        using var libro = new XLWorkbook(file);
        var foglio = libro.Worksheets.FirstOrDefault(f => f.Cell(1, ColonnaId).GetString().Trim().StartsWith("ID", StringComparison.OrdinalIgnoreCase))
            ?? throw new FormatException("Nel file non trovo il foglio delle vendemmie (colonna P «ID (non toccare)»).");

        var righe = new List<RigaVendemmiaDto>();
        var scartate = new List<string>();
        int altre = 0, vuote = 0;
        foreach (var riga in foglio.RowsUsed().Skip(1))
        {
            var n = riga.RowNumber();
            if (!int.TryParse(riga.Cell(ColonnaId).GetString().Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
            {
                if (!riga.Cell(ColonnaId).IsEmpty())
                    scartate.Add($"Riga {n}: ID «{riga.Cell(ColonnaId).GetString()}» non valido.");
                continue;
            }
            if (!dellAzienda(id))
            {
                altre++;
                continue;
            }
            if (!Numero(riga.Cell(ColonnaKg), out var kg) || !Numero(riga.Cell(ColonnaPeso), out var peso) || !Giorno(riga.Cell(ColonnaData), out var data))
            {
                scartate.Add($"Riga {n} (vigneto {id}): produzione, data o peso non si capiscono.");
                continue;
            }
            var note = riga.Cell(ColonnaNote).GetString().Trim();
            if (kg is null && data is null && peso is null)
            {
                vuote++;
                continue;
            }
            var x = new RigaVendemmiaDto(id, kg, data, peso, note);
            if (VendemmieCaricate.Riga(x, anno) is { } errore)
            {
                scartate.Add($"Riga {n} (vigneto {id}): {errore}");
                continue;
            }
            righe.Add(x);
        }
        return new LetturaVendemmie(righe, scartate, altre, vuote);
    }

    private static bool Numero(IXLCell cella, out double? valore)
    {
        valore = null;
        if (cella.IsEmpty())
            return true;
        if (cella.DataType == XLDataType.Number)
        {
            valore = cella.GetDouble();
            return true;
        }
        var testo = cella.GetString().Trim().Replace(" ", "");
        if (testo.Length == 0)
            return true;
        // «12.500» e «12500,5» all'italiana; «12500.5» col punto decimale.
        if (testo.Count(c => c == '.') >= 1 && testo.Contains(',') || testo.Count(c => c == '.') > 1)
            testo = testo.Replace(".", "");
        if (double.TryParse(testo.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v))
        {
            valore = v;
            return true;
        }
        return false;
    }

    private static bool Giorno(IXLCell cella, out DateOnly? valore)
    {
        valore = null;
        if (cella.IsEmpty())
            return true;
        if (cella.DataType == XLDataType.DateTime)
        {
            valore = DateOnly.FromDateTime(cella.GetDateTime());
            return true;
        }
        var testo = cella.GetString().Trim();
        if (testo.Length == 0)
            return true;
        if (DateOnly.TryParseExact(testo, ["d/M/yyyy", "dd/MM/yyyy", "yyyy-MM-dd", "d.M.yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
        {
            valore = d;
            return true;
        }
        return false;
    }

    /// <summary>
    /// Le viti del vigneto: <c>NumeroPianteContate</c>, altrimenti superficie (m²) ÷ sesto (sulla fila × tra le file, in cm) se plausibili.
    /// Null se non si può sapere.
    /// </summary>
    public static (double Viti, string Fonte)? Viti(VignetoFineStagioneDto? v)
    {
        if (v is null)
            return null;
        if (v.NumeroPianteContate is { } piante and > 0)
            return (piante, "piante contate");
        if (v.Superficie is { } s and > 0 && v.SullaFila is { } fila and >= 40 and <= 400 && v.TraFila is { } tra and >= 80 and <= 600)
            return (Math.Round(s / (fila / 100 * tra / 100)), "superficie ÷ sesto d'impianto");
        return null;
    }

    /// <summary>Produzione per vite (kg) dalla vendemmia caricata, come il parametro PRODUZIONE dell'indice; null senza viti o produzione.</summary>
    public static double? KgPerVite(VendemmiaCaricataDto vendemmia, VignetoFineStagioneDto? vigneto) =>
        vendemmia.ProduzioneKg is { } kg and > 0 && Viti(vigneto) is { } viti ? Math.Round(kg / viti.Viti, 3) : null;
}
