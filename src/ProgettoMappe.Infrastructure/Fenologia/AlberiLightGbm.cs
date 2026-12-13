using System.Globalization;
using System.Text.Json;

namespace ProgettoMappe.Infrastructure.Fenologia;

/// <summary>
/// Un modello LightGBM letto da <c>booster.dump_model()</c> (task #487): Mappe non allena, valuta solo gli alberi.
/// Regole di LightGBM (tree.h): numerico con <c>missing_type</c> None/Zero/NaN e <c>default_left</c>; categorico «==» con
/// le categorie «a||b||c» a sinistra, NaN e negativi a destra. La previsione è la somma delle foglie (il valore iniziale
/// è già nelle foglie del primo albero).
/// L'ultima caratteristica è il vitigno, categorico: codice = posizione in <see cref="Vitigni"/>, «ALTRO» = l'ultimo.
/// </summary>
public sealed class ModelloAlberi
{
    private readonly Nodo[] _alberi;

    public ModelloAlberi(IReadOnlyList<string> caratteristiche, IReadOnlyList<string> vitigni, IEnumerable<JsonElement> alberi)
    {
        Caratteristiche = caratteristiche;
        Vitigni = vitigni;
        _alberi = alberi.Select(Leggi).ToArray();
    }

    /// <summary>Nomi delle colonne nell'ordine dell'allenamento (l'ultima è il vitigno).</summary>
    public IReadOnlyList<string> Caratteristiche { get; }

    /// <summary>I vitigni con un codice proprio; gli altri sono «ALTRO».</summary>
    public IReadOnlyList<string> Vitigni { get; }

    public int NumeroAlberi => _alberi.Length;

    /// <summary>Codice del vitigno per il modello: la sua posizione, altrimenti quella di «ALTRO» (dopo l'ultimo).</summary>
    public int CodiceVitigno(string? vitigno)
    {
        for (var i = 0; i < Vitigni.Count; i++)
            if (string.Equals(Vitigni[i], vitigno, StringComparison.Ordinal)) return i;
        return Vitigni.Count;
    }

    /// <summary>Previsione con i valori numerici nell'ordine di <see cref="Caratteristiche"/> (senza il vitigno).</summary>
    public double Prevedi(IReadOnlyList<double> numeri, string? vitigno)
    {
        if (numeri.Count != Caratteristiche.Count - 1)
            throw new ArgumentException($"Servono {Caratteristiche.Count - 1} valori, ne sono arrivati {numeri.Count}.");
        var x = new double[Caratteristiche.Count];
        for (var i = 0; i < numeri.Count; i++) x[i] = numeri[i];
        x[^1] = CodiceVitigno(vitigno);
        var somma = 0.0;
        foreach (var albero in _alberi) somma += albero.Valuta(x);
        return somma;
    }

    private static Nodo Leggi(JsonElement e)
    {
        if (e.TryGetProperty("leaf_value", out var foglia)) return new Nodo { Foglia = foglia.GetDouble() };
        var n = new Nodo
        {
            Caratteristica = e.GetProperty("split_feature").GetInt32(),
            SinistraSeManca = e.TryGetProperty("default_left", out var dl) && dl.GetBoolean(),
            Mancante = e.TryGetProperty("missing_type", out var mt) ? mt.GetString() ?? "None" : "None",
            Sinistra = Leggi(e.GetProperty("left_child")),
            Destra = Leggi(e.GetProperty("right_child")),
        };
        var soglia = e.GetProperty("threshold");
        if (e.GetProperty("decision_type").GetString() == "==")
            n.Categorie = (soglia.ValueKind == JsonValueKind.String ? soglia.GetString()! : soglia.GetRawText())
                .Split("||").Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToHashSet();
        else
            n.Soglia = soglia.ValueKind == JsonValueKind.String
                ? double.Parse(soglia.GetString()!, CultureInfo.InvariantCulture)
                : soglia.GetDouble();
        return n;
    }

    private sealed class Nodo
    {
        public double Foglia;
        public int Caratteristica = -1;
        public double Soglia;
        public HashSet<int>? Categorie;
        public bool SinistraSeManca;
        public string Mancante = "None";
        public Nodo? Sinistra, Destra;

        public double Valuta(double[] x)
        {
            var n = this;
            while (n.Caratteristica >= 0) n = n.Vai(x[n.Caratteristica]) ? n.Sinistra! : n.Destra!;
            return n.Foglia;
        }

        private bool Vai(double v)
        {
            if (Categorie is not null)
            {
                if (double.IsNaN(v) || v < 0) return false;
                return Categorie.Contains((int)v);
            }
            if (double.IsNaN(v) && Mancante != "NaN") v = 0;
            if ((Mancante == "Zero" && Math.Abs(v) <= 1e-35) || (Mancante == "NaN" && double.IsNaN(v)))
                return SinistraSeManca;
            return v <= Soglia;
        }
    }
}
