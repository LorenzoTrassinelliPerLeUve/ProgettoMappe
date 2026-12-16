using ProgettoMappe.Contracts;

namespace ProgettoMappe.Web.IndiceBigot;

/// <summary>
/// L'equazione di un parametro in <c>dbo.ParametroIndice</c> (copiata nell'analisi del 21/10, lavori/2026-10-21-indice-bigot
/// §2.2): Valore bloccato fra <see cref="ValoreMin"/> e <see cref="ValoreMax"/> → Score = E4·V⁴ + … + E0 → Punteggio = Score /
/// <see cref="Max"/> × Peso / 223 × 100. RISERVATA: equazione e pesi si mostrano solo agli interni Perleuve.
/// </summary>
public sealed record EquazioneParametro(string Id, double? ValoreMin, double? ValoreMax, double Max, int Peso,
    double E4, double E3, double E2, double E1, double E0)
{
    /// <summary>Il valore che entra nel polinomio: bloccato nel dominio; la vigoria passa da 1–10 a 1–7 (<c>ROUND(FnS_MapValue(V, 1, 10, 1, 7), 1)</c>).</summary>
    public double Ingresso(double valore)
    {
        var v = valore;
        if (ValoreMin is { } min && v < min)
            v = min;
        if (ValoreMax is { } max && v > max)
            v = max;
        if (Id == "VIGORIA")
            v = Math.Round(Math.Clamp((v - 1) * 6 / 9 + 1, 1, 7), 1, MidpointRounding.AwayFromZero);
        return v;
    }

    public double Score(double valore)
    {
        var v = Ingresso(valore);
        return (((E4 * v + E3) * v + E2) * v + E1) * v + E0;
    }

    public double Punteggio(double valore) => Score(valore) * (Peso * 100.0 / Max) / CalcoloIndiceBigot.PesoTotale;
}

/// <summary>Un parametro di un vigneto nell'anno: quello del database, il ricalcolo e l'eventuale correzione a mano.</summary>
public sealed record ControlloParametro(
    ParametroIndice Parametro,
    double? ValoreDb,
    double? ScoreDb,
    double? PunteggioDb,
    double? PunteggioRicalcolato,
    CorrezioneIndiceDto? Correzione,
    double? PunteggioCorretto,
    CorrezioneIndiceDto? DaAnnoPrima)
{
    /// <summary>Ricalcolo e database non tornano (oltre <see cref="ControlloIndice.Tolleranza"/>).</summary>
    public bool Differenza => PunteggioDb is { } db && PunteggioRicalcolato is { } r && Math.Abs(db - r) > ControlloIndice.Tolleranza;

    /// <summary>Il punteggio che vale dopo le correzioni (corretto, altrimenti quello del database).</summary>
    public double? PunteggioFinale => Correzione is { Valore: not null } ? PunteggioCorretto : PunteggioDb;

    public bool Presente => PunteggioFinale is not null;
}

/// <summary>Un vigneto nell'anno: i 9 parametri, l'indice del database, quello ricalcolato e quello con le correzioni.</summary>
public sealed record ControlloVigneto(int IdVigneto, string Nome, IReadOnlyList<ControlloParametro> Parametri)
{
    public int NumParametriDb => Parametri.Count(p => p.PunteggioDb is not null);
    public int NumParametriFinali => Parametri.Count(p => p.Presente);
    public double? IndiceDb => NumParametriDb > 0 ? Parametri.Sum(p => p.PunteggioDb ?? 0) : null;
    public double? IndiceRicalcolato => NumParametriDb > 0 ? Parametri.Sum(p => p.PunteggioRicalcolato ?? 0) : null;
    public double? IndiceFinale => NumParametriFinali > 0 ? Parametri.Sum(p => p.PunteggioFinale ?? 0) : null;
    public bool Differenze => Parametri.Any(p => p.Differenza);
    /// <summary>Almeno un parametro con un valore corretto (una correzione tolta non conta, task #505).</summary>
    public bool Corretto => Parametri.Any(p => p.Correzione is { Valore: not null });
}

/// <summary>
/// «Analisi e controllo dell'indice» (task #501, richieste di Giovanni Bigot del 15/12): doppio calcolo (l'equazione rifatta in
/// Mappe sul Valore della vista, confrontata con Score e Punteggio di <c>VistaIndicePerParametro</c>) e correzioni a mano del
/// consulente, che stanno in Mappe (mai nel 4g) e ricalcolano l'indice con la stessa equazione.
/// </summary>
public static class ControlloIndice
{
    /// <summary>Scarto ammesso fra ricalcolo e database, in punti (i decimal di SQL Server arrotondano i passaggi intermedi).</summary>
    public const double Tolleranza = 0.01;

    /// <summary>Le righe di <c>dbo.ParametroIndice</c> (analisi del 21/10/2026), nell'ordine dei parametri del report.</summary>
    public static readonly IReadOnlyList<EquazioneParametro> Equazioni =
    [
        new("VIGORIA", null, null, 20.4, 8, 0, -0.41667, 4, -8.58333, 15.429),
        new("MORFOLOGIA", null, null, 12.6, 4, 0, 0.0833, -1.25, 6.6667, -0.4),
        new("SFE", 0.9, 5.5, 9.9, 22, 0.083, -0.6253, -1.2248, 13.861, -10.698),
        new("PRODUZIONE", 0.1, 5.3, 11.6, 17, -0.3286, 4.2227, -18.035, 26.007, -0.3545),
        new("SFEKg", 0.2, 7, 14.3, 50, -0.0701, 1.3971, -9.4464, 22.246, -2.5623),
        new("REGIME IDRICO", null, null, 18, 23, 0.875, -7.5833, 18.125, -6.4167, 5),
        new("AMPELOPATIE", 0, 100, 18.4, 77, 0, -0.00008, 0.0134, -0.7302, 18.447),
        new("BIODIVERSITA", null, null, 9.7, 12, 0, 0, 0.0303, 0.7636, 0.3333),
        new("ETA VIGNETO", null, null, 30, 10, 0, 1.6667, -12.5, 35.833, -20),
    ];

    private static readonly Dictionary<string, EquazioneParametro> PerId = Equazioni.ToDictionary(e => e.Id, StringComparer.OrdinalIgnoreCase);

    public static EquazioneParametro? Equazione(string parametro) => PerId.GetValueOrDefault(parametro);

    /// <summary>
    /// Il valore del parametro nella scala che il consulente vede e scrive: come la vista, salvo la sanità (100 − danno %) e
    /// l'età (anni → classe 1–4 la fa <see cref="ValoreVista"/>). Così la correzione si scrive come si legge nella pagina.
    /// </summary>
    public static double ValorePagina(string parametro, double valoreVista) =>
        parametro.Equals("AMPELOPATIE", StringComparison.OrdinalIgnoreCase) ? 100 - valoreVista : valoreVista;

    /// <summary>Il contrario di <see cref="ValorePagina"/>: dalla scala della pagina a quella della vista.</summary>
    public static double ValoreVista(string parametro, double valorePagina) =>
        parametro.Equals("AMPELOPATIE", StringComparison.OrdinalIgnoreCase) ? 100 - valorePagina : valorePagina;

    /// <summary>
    /// Il valore da cui la vista calcola lo Score: per SFE, produzione e SFE/kg la media non arrotondata (<c>Avg</c>; la colonna
    /// <c>Valore</c> è arrotondata a 2 decimali), per gli altri <c>Valore</c>.
    /// </summary>
    public static double? Ingresso(RigaIndiceParametroDto riga) =>
        riga.IdParametro.ToUpperInvariant() is "SFE" or "PRODUZIONE" or "SFEKG" ? riga.Avg ?? riga.Valore : riga.Valore;

    /// <summary>
    /// Il controllo dei vigneti nell'anno, solo con le righe per vigneto (non i sottovigneti). <paramref name="correzioni"/>: le ultime
    /// versioni delle correzioni dell'azienda nell'anno e in quello prima (quelle dell'anno prima diventano «da confermare» dove
    /// nell'anno non c'è una correzione). Un vigneto senza righe compare solo se ha correzioni.
    /// </summary>
    public static IReadOnlyList<ControlloVigneto> Vigneti(IReadOnlyCollection<RigaIndiceParametroDto> righe, int anno,
        IReadOnlyCollection<CorrezioneIndiceDto> correzioni, IReadOnlyDictionary<int, string> nomi)
    {
        var dellAnno = righe.Where(r => r.Anno == anno && r.IdSubVigneto is null).ToList();
        var attuali = correzioni.Where(c => c.Anno == anno).ToDictionary(c => (c.IdVigneto, c.Parametro.ToUpperInvariant()));
        var prima = correzioni.Where(c => c.Anno == anno - 1 && c.Valore is not null).ToDictionary(c => (c.IdVigneto, c.Parametro.ToUpperInvariant()));
        var ids = dellAnno.Select(r => r.IdVigneto).Concat(attuali.Keys.Select(k => k.IdVigneto)).Distinct();

        return ids.Select(id =>
            {
                var delVigneto = dellAnno.Where(r => r.IdVigneto == id).ToList();
                RigaIndiceParametroDto? Riga(string p) =>
                    delVigneto.FirstOrDefault(r => string.Equals(r.IdParametro, p, StringComparison.OrdinalIgnoreCase));
                var sfeKg = SfeKgDerivato(id, anno, Riga("SFE"), Riga("PRODUZIONE"),
                    attuali.GetValueOrDefault((id, "SFE")), attuali.GetValueOrDefault((id, "PRODUZIONE")));
                var parametri = CalcoloIndiceBigot.Parametri.Select(p =>
                {
                    var eq = Equazione(p.Id)!;
                    var riga = Riga(p.Id);
                    var chiave = (id, p.Id.ToUpperInvariant());
                    var correzione = attuali.GetValueOrDefault(chiave);
                    if (p.Id == "SFEKg" && correzione is not { Valore: not null })
                        correzione = sfeKg ?? correzione;
                    return new ControlloParametro(p, riga?.Valore, riga?.Score, riga?.Punteggio,
                        riga is not null && Ingresso(riga) is { } v ? eq.Punteggio(v) : null,
                        correzione,
                        correzione?.Valore is { } c ? eq.Punteggio(ValoreVista(p.Id, c)) : null,
                        correzione is null ? prima.GetValueOrDefault(chiave) : null);
                }).ToList();
                return new ControlloVigneto(id, nomi.GetValueOrDefault(id) ?? $"Vigneto {id}", parametri);
            })
            .OrderBy(v => v.Nome, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// L'indice senza i vigneti estirpati (<c>Vigneto.Estirpo = 1</c>, task #509) **dall'anno dell'estirpo in poi** (decisione del
    /// proprietario, 16/12: gli anni prima restano per lo storico). Via le righe di quegli anni; con <paramref name="anno"/> anche
    /// vigneto, sottovigneti, vigne e vitigni rimasti vuoti dall'anagrafica, se in quell'anno è già estirpato. Lo usano il controllo
    /// dell'indice e il report fine stagione 2.0; il report Indice Bigot no (Qlik carica la tabella Vigneto intera).
    /// </summary>
    public static IndiceBigotReportDto SenzaEstirpati(IndiceBigotReportDto indice, int? anno)
    {
        var estirpi = indice.Vigneti.Where(v => v.Estirpato).ToDictionary(v => v.Id);
        if (estirpi.Count == 0)
            return indice;
        var fuori = anno is { } a ? Estirpati(indice, a) : [];
        var vigneti = indice.Vigneti.Where(v => !fuori.Contains(v.Id)).ToList();
        return indice with
        {
            Vigne = indice.Vigne.Where(g => vigneti.Any(v => v.IdVigna == g.Id)).ToList(),
            Vitigni = indice.Vitigni.Where(t => vigneti.Any(v => v.IdVitigno == t.Id)).ToList(),
            Vigneti = vigneti,
            Sottovigneti = indice.Sottovigneti.Where(s => !fuori.Contains(s.IdVigneto)).ToList(),
            Righe = indice.Righe.Where(r => !(estirpi.TryGetValue(r.IdVigneto, out var v) && EstirpatoNel(v, r.Anno))).ToList(),
        };
    }

    /// <summary>Gli IdVigneto già estirpati nell'<paramref name="anno"/> (<see cref="EstirpatoNel"/>).</summary>
    public static HashSet<int> Estirpati(IndiceBigotReportDto indice, int anno) =>
        indice.Vigneti.Where(v => EstirpatoNel(v, anno)).Select(v => v.Id).ToHashSet();

    /// <summary>
    /// Estirpato nell'anno: dall'anno di <c>DataEstirpo</c> (o <c>AnnoEstirpo</c>) in poi; senza anno noto, in tutti gli anni.
    /// </summary>
    public static bool EstirpatoNel(VignetoReportDto vigneto, int anno) =>
        vigneto.Estirpato && (vigneto.AnnoEstirpo is not { } da || anno >= da);

    /// <summary>
    /// L'indice con le correzioni applicate (task #501: il report fine stagione 2.0 usa l'indice corretto). Per ogni parametro corretto
    /// di un vigneto la riga della vista si sostituisce (o si aggiunge) con il valore corretto e il punteggio dell'equazione, comprese le
    /// SFE/kg ricalcolate; Min/Max/Avg/Valore = il valore corretto, così le pagine che leggono una colonna o l'altra vedono lo stesso
    /// numero. Le righe dei sottovigneti non cambiano.
    /// </summary>
    public static IndiceBigotReportDto ConCorrezioni(IndiceBigotReportDto indice, IReadOnlyCollection<CorrezioneIndiceDto> correzioni)
    {
        var valide = correzioni.Where(c => c.Valore is not null).ToList();
        if (valide.Count == 0)
            return indice;
        var nuove = new Dictionary<(int Anno, int IdVigneto, string Parametro), RigaIndiceParametroDto>();
        foreach (var anno in valide.Select(c => c.Anno).Distinct())
        {
            var vignetiCorretti = valide.Where(c => c.Anno == anno).Select(c => c.IdVigneto).ToHashSet();
            var righe = indice.Righe.Where(r => r.Anno == anno && vignetiCorretti.Contains(r.IdVigneto)).ToList();
            foreach (var v in Vigneti(righe, anno, valide, new Dictionary<int, string>()))
                foreach (var p in v.Parametri.Where(p => p.Correzione is { Valore: not null }))
                {
                    var eq = Equazione(p.Parametro.Id)!;
                    var vista = ValoreVista(p.Parametro.Id, p.Correzione!.Valore!.Value);
                    nuove[(anno, v.IdVigneto, p.Parametro.Id.ToUpperInvariant())] =
                        new RigaIndiceParametroDto(anno, v.IdVigneto, null, p.Parametro.Id, vista, vista, vista, vista, eq.Score(vista), eq.Punteggio(vista));
                }
        }
        var righeNuove = indice.Righe
            .Where(r => r.IdSubVigneto is not null || !nuove.ContainsKey((r.Anno, r.IdVigneto, r.IdParametro.ToUpperInvariant())))
            .Concat(nuove.Values)
            .ToList();
        return indice with { Righe = righeNuove };
    }

    /// <summary>Versione delle correzioni calcolate da Mappe (non scritte da nessuno): non si tolgono, cambiano con quelle da cui vengono.</summary>
    public const int VersioneAutomatica = 0;

    /// <summary>
    /// SFE/kg = SFE ÷ produzione (come <c>VistaIndiceSFEKg</c>): se il consulente corregge SFE o produzione (es. Satta: produzione +20%
    /// per la quota scartata in campo) e non SFE/kg, SFE/kg si ricalcola con i valori corretti, così l'indice resta coerente. Null se
    /// non c'è niente da ricalcolare o manca uno dei due valori.
    /// </summary>
    public static CorrezioneIndiceDto? SfeKgDerivato(int idVigneto, int anno, RigaIndiceParametroDto? sfe, RigaIndiceParametroDto? produzione,
        CorrezioneIndiceDto? correzioneSfe, CorrezioneIndiceDto? correzioneProduzione)
    {
        var sfeCorretta = correzioneSfe?.Valore;
        var produzioneCorretta = correzioneProduzione?.Valore;
        if (sfeCorretta is null && produzioneCorretta is null)
            return null;
        var s = sfeCorretta ?? (sfe is null ? null : Ingresso(sfe));
        var p = produzioneCorretta ?? (produzione is null ? null : Ingresso(produzione));
        if (s is not { } vs || p is not { } vp || vp <= 0)
            return null;
        var cosa = (sfeCorretta, produzioneCorretta) switch
        {
            (not null, not null) => "SFE e produzione corrette",
            (not null, null) => "SFE corretta",
            _ => "produzione corretta",
        };
        var ultima = new[] { correzioneSfe, correzioneProduzione }.Where(c => c?.Valore is not null).MaxBy(c => c!.CreatoIl)!;
        return new CorrezioneIndiceDto(ultima.IdEnte, idVigneto, anno, "SFEKg", Math.Round(vs / vp, 4),
            $"Ricalcolata da Mappe: {cosa} ({vs.ToString("0.##", Cultura)} m² ÷ {vp.ToString("0.##", Cultura)} kg)", VersioneAutomatica,
            "Mappe", ultima.CreatoIl);
    }

    private static readonly System.Globalization.CultureInfo Cultura = System.Globalization.CultureInfo.GetCultureInfo("it-IT");

    /// <summary>
    /// Il valore scritto dal consulente: un numero, oppure una variazione in percentuale sul dato del database («+20%», «-10 %»),
    /// arrotondata a 2 decimali. Null con <paramref name="errore"/> se non si capisce o manca il dato da cui partire.
    /// </summary>
    public static double? LeggiValore(string? testo, double? dato, out string? errore)
    {
        errore = null;
        var t = (testo ?? "").Trim().Replace(" ", "").Replace(',', '.');
        if (t.Length == 0)
        {
            errore = "Scrivi il valore corretto (per tornare al dato del database usa «Togli»).";
            return null;
        }
        var percento = t.EndsWith('%');
        if (percento)
            t = t[..^1];
        if (!double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) || !double.IsFinite(v))
        {
            errore = $"«{testo}» non è un numero (scrivi per esempio 1,8 oppure +20%).";
            return null;
        }
        if (!percento)
            return v;
        if (dato is not { } d)
        {
            errore = "Non c'è un dato del database da cui calcolare la percentuale: scrivi il valore.";
            return null;
        }
        return Math.Round(d * (1 + v / 100), 2, MidpointRounding.AwayFromZero);
    }
}
