namespace ProgettoMappe.Web.IndiceBigot;

/// <summary>Quanto è grave lo stato di un vigneto: l'ordine è quello della tabella (prima i dati mancanti).</summary>
public enum GravitaControllo
{
    /// <summary>Rosso: mancano parametri dell'indice (valgono 0 punti).</summary>
    Mancano,
    /// <summary>Giallo: avvisi sui dati ancora aperti, doppio calcolo che non torna o correzioni dell'anno prima da confermare.</summary>
    DaGuardare,
    /// <summary>Verde: tutti i 9 parametri e niente da guardare (anche dopo le correzioni).</summary>
    Ok,
}

/// <summary>I riquadri di sintesi in cima alla pagina, che filtrano la tabella (<c>vedi=</c> nell'indirizzo).</summary>
public enum FiltroControllo
{
    Tutti,
    TuttoOk,
    Incompleti,
    Stimati,
    Corretti,
    Differenze,
}

/// <summary>Un vigneto nella pagina: il controllo, gli avvisi ancora aperti e quelli sistemati con una correzione.</summary>
public sealed record StatoVignetoControllo(
    ControlloVigneto Vigneto,
    GravitaControllo Gravita,
    IReadOnlyList<AvvisoQualita> Aperti,
    IReadOnlyList<AvvisoQualita> Sistemati,
    int DaConfermare)
{
    public int ParametriMancanti => 9 - Vigneto.NumParametriFinali;

    /// <summary>Dati incompleti: parametri mancanti, rilievi che non arrivano alla vendemmia o stress idrico senza l'estate.</summary>
    public bool Incompleto => ParametriMancanti > 0 || Aperti.Any(a => a.Tipo is TipoAvvisoQualita.Vendemmia or TipoAvvisoQualita.StressIdrico);

    /// <summary>Produzione stimata dalla conta dei grappoli, o assente.</summary>
    public bool Stimato => Aperti.Any(a => a.Tipo == TipoAvvisoQualita.Produzione);

    /// <summary>Effetto delle correzioni sull'indice (null senza correzioni o senza indice).</summary>
    public double? Effetto => Vigneto.Corretto && Vigneto.IndiceFinale is { } f ? f - (Vigneto.IndiceDb ?? 0) : null;
}

/// <summary>
/// Stato dei vigneti della pagina «Analisi e controllo dell'indice» (task #505, la UX rifatta della #501): gravità con i colori
/// (rosso dati mancanti, giallo da guardare, verde ok), riquadri di sintesi, ordine della tabella e le frasi che spiegano ogni avviso
/// a un consulente, con cosa fare per toglierlo.
/// </summary>
public static class StatoControllo
{
    /// <summary>
    /// I vigneti nell'ordine della tabella: gravità (prima i parametri mancanti, i più incompleti in cima), poi nome. Un avviso è
    /// <em>sistemato</em> quando uno dei parametri che tocca ha una correzione a mano (non quella automatica di SFE/kg).
    /// </summary>
    public static IReadOnlyList<StatoVignetoControllo> Vigneti(IReadOnlyList<ControlloVigneto> vigneti, IReadOnlyList<AvvisoQualita> avvisi)
    {
        var perVigneto = avvisi.ToLookup(a => a.IdVigneto);
        return vigneti
            .Select(v =>
            {
                var corretti = v.Parametri.Where(p => p.Correzione is { Valore: not null, Versione: > ControlloIndice.VersioneAutomatica })
                    .Select(p => p.Parametro.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var suoi = perVigneto[v.IdVigneto].ToList();
                var sistemati = suoi.Where(a => a.Parametri.Any(corretti.Contains)).ToList();
                var aperti = suoi.Except(sistemati).ToList();
                var daConfermare = v.Parametri.Count(p => p.DaAnnoPrima is not null);
                var gravita = v.NumParametriFinali < 9 ? GravitaControllo.Mancano
                    : aperti.Count > 0 || v.Differenze || daConfermare > 0 ? GravitaControllo.DaGuardare
                    : GravitaControllo.Ok;
                return new StatoVignetoControllo(v, gravita, aperti, sistemati, daConfermare);
            })
            .OrderBy(s => s.Gravita)
            .ThenBy(s => s.Vigneto.NumParametriFinali)
            .ThenByDescending(s => s.Aperti.Count)
            .ThenBy(s => s.Vigneto.Nome, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public static bool Nel(StatoVignetoControllo s, FiltroControllo filtro) => filtro switch
    {
        FiltroControllo.TuttoOk => s.Gravita == GravitaControllo.Ok,
        FiltroControllo.Incompleti => s.Incompleto,
        FiltroControllo.Stimati => s.Stimato,
        FiltroControllo.Corretti => s.Vigneto.Corretto,
        FiltroControllo.Differenze => s.Vigneto.Differenze,
        _ => true,
    };

    /// <summary>Il filtro dall'indirizzo (<c>vedi=</c>); sconosciuto o assente = tutti.</summary>
    public static FiltroControllo Filtro(string? testo) =>
        Enum.TryParse<FiltroControllo>(testo, ignoreCase: true, out var f) && Enum.IsDefined(f) ? f : FiltroControllo.Tutti;

    public static string? Chiave(FiltroControllo f) => f == FiltroControllo.Tutti ? null : f.ToString().ToLowerInvariant();

    /// <summary>Titolo e frase del riquadro di sintesi.</summary>
    public static (string Titolo, string Frase) Riquadro(FiltroControllo f) => f switch
    {
        FiltroControllo.TuttoOk => ("Tutto ok", "tutti i 9 parametri, niente da guardare"),
        FiltroControllo.Incompleti => ("Dati incompleti", "parametri mancanti o rilievi che si fermano prima"),
        FiltroControllo.Stimati => ("Produzione stimata", "dalla conta dei grappoli, non dalla vendemmia"),
        FiltroControllo.Corretti => ("Corretti", "con almeno una correzione a mano"),
        FiltroControllo.Differenze => ("Differenze nel doppio calcolo", "il database e il ricalcolo di Mappe non tornano"),
        _ => ("Tutti", "i vigneti con l'indice nell'annata"),
    };

    public static string NomeGravita(GravitaControllo g) => g switch
    {
        GravitaControllo.Mancano => "Dati mancanti",
        GravitaControllo.DaGuardare => "Da guardare",
        _ => "Ok",
    };

    /// <summary>La frase che spiega l'avviso, uguale per tutti i vigneti (il dettaglio del vigneto è in <see cref="AvvisoQualita.Testo"/>).</summary>
    public static string Spiegazione(TipoAvvisoQualita tipo) => tipo switch
    {
        TipoAvvisoQualita.Vendemmia =>
            "I rilievi si fermano prima della vendemmia (fase BBCH 89) o manca la data di vendemmia: produzione e sanità possono essere parziali.",
        TipoAvvisoQualita.Produzione =>
            "La produzione non viene dalla vendemmia reale: è stimata contando i grappoli e moltiplicando per un peso medio, oppure manca. L'indice può essere lontano dal vero.",
        _ =>
            "Lo stress idrico va seguito fino a fine estate: qui non ci sono rilievi o l'ultimo è di giugno, quindi la classe può essere più bassa del vero.",
    };

    /// <summary>Cosa fare per togliere l'avviso.</summary>
    public static string CosaFare(TipoAvvisoQualita tipo) => tipo switch
    {
        TipoAvvisoQualita.Vendemmia or TipoAvvisoQualita.Produzione =>
            "Carica le vendemmie reali (in fondo alla pagina) oppure correggi la produzione a mano.",
        _ => "Usa la ricostruzione proposta oppure correggi lo stress idrico a mano.",
    };

    public const string SpiegazioneMancano =
        "Un parametro che manca vale 0 punti: l'indice è più basso del vero e non si confronta con quello degli altri vigneti.";

    public const string CosaFareMancano = "Ricostruisci il parametro (dove Mappe lo propone) oppure correggilo a mano.";

    public const string SpiegazioneDifferenza =
        "Mappe rifà il conto dell'indice con la stessa formula del database: qui i due numeri non tornano. Vale il numero del database; segnalalo a chi gestisce 4Grapes.";

    public const string SpiegazioneDaConfermare =
        "L'anno scorso il valore era stato corretto a mano: se vale ancora, confermalo.";

    /// <summary>I punti massimi che un parametro può dare all'indice (il suo peso su 223, in centesimi).</summary>
    public static double PuntiMassimi(ParametroIndice p) => p.Peso * 100.0 / CalcoloIndiceBigot.PesoTotale;

    /// <summary>Il passo del percorso guidato in cui si è: 1 controlla, 2 correggi, 3 pubblica.</summary>
    public static int Passo(IReadOnlyList<StatoVignetoControllo> vigneti) =>
        vigneti.All(v => v.Gravita == GravitaControllo.Ok) ? 3
        : vigneti.Any(v => v.Vigneto.Corretto) ? 2
        : 1;
}
