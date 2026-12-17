namespace ProgettoMappe.Contracts;

/// <summary>
/// Meteo giornaliero per vigneto di un'azienda per il report fine stagione (task #201): dati grezzi, i calcoli
/// (annata agraria, fasi, medie di Qlik) li fa il Web in <c>ReportFineStagione/CalcoloMeteoReport</c>.
/// <c>StoricoDisponibile</c> = false: solo dal 2026, i confronti con gli anni passati restano vuoti.
/// </summary>
public sealed record MeteoReportFineStagioneDto(
    IReadOnlyList<VignetoMeteoReportDto> Vigneti,
    IReadOnlyList<GiornoMeteoReportDto> Giorni,
    bool StoricoDisponibile,
    DateTimeOffset? Snapshot = null);

/// <summary>Suolo e scottature dei vigneti dell'azienda (snapshot); <c>Superfici</c> = Vigneto.Superficie grezza.</summary>
public sealed record CampoReportFineStagioneDto(
    IReadOnlyDictionary<int, double?> Superfici,
    IReadOnlyList<SuoloVignetoDto> Suolo,
    IReadOnlyList<ScottaturaDto> ScottatureVista,
    IReadOnlyList<ScottaturaDto> ScottatureRilievi,
    IReadOnlyList<VigoriaDto> Vigoria,
    IReadOnlyList<VignetoFineStagioneDto> Vigneti,
    IReadOnlyList<ProduzioneDto> Produzione,
    IReadOnlyList<RilievoFineStagioneDto>? Rilievi = null,
    IReadOnlyList<CollezioneEscaDto>? Collezione = null,
    IReadOnlyList<ParametroIndiceFineStagioneDto>? Parametri = null,
    IReadOnlyDictionary<int, string>? GestioniChioma = null,
    IReadOnlyDictionary<int, string>? SottoVigneti = null,
    SanitaFineStagioneDto? Sanita = null);

/// <summary>Rilievi distinti e organi controllati di un tipo in un anno (cruscotto del foglio 26).</summary>
public sealed record ConteggioRilieviDto(int Anno, int TipoRilievo, int Rilievi, double Organi, int? IdVigneto = null);

/// <summary>Giorno dell'anno medio di una fase per vigneto e anno: 1 germogliamento, 2 fioritura, 3 invaiatura, 4 vendemmia.</summary>
public sealed record FaseFenologicaDto(int IdVigneto, int Anno, int Fase, double Giorno);

/// <summary>Dati della sezione sanità oltre ai rilievi: conteggi per tipo, nomi dei tipi, vigneti monitorati per anno, fasi.</summary>
public sealed record SanitaFineStagioneDto(
    IReadOnlyList<ConteggioRilieviDto> Conteggi,
    IReadOnlyDictionary<int, string> NomiTipi,
    IReadOnlyDictionary<int, int> VignetiMonitorati,
    IReadOnlyList<FaseFenologicaDto> Fasi);

public sealed record VignetoFineStagioneDto(int IdVigneto, string Nome, string? Vigna, string? Vitigno, int? AnnoImpianto, double? Superficie,
    double? NumeroPianteContate = null, double? SullaFila = null, double? TraFila = null, double? Esposizione = null,
    double? Orientamento = null, double? NumeroPiante = null, double? NumeroPianteStimate = null);

/// <summary>Un rilievo di campo (tipi usati dai fogli, tappa 4): colonne grezze di <c>Rilievo</c>.</summary>
public sealed record RilievoFineStagioneDto(int IdVigneto, int? IdSubVigneto, DateTime Data, int Anno, int TipoRilievo, int? Organo,
    int? EtaEpoca, double? NrOrgani, double? PercDiffusione, double? PercIntensita, double? NrFormeMobiliNidi,
    double? CatturePerTrappola, double? SfePerVite, int? StatoIdrico, int? Bbch, double? AltezzaChioma, double? LarghezzaChioma,
    double? DistanzaPiante, double? SpaziVuoti, double? FormaAllevamento, int? GestioneChioma, int? IdUtente = null, string? Note = null,
    double? PotenzialeIdrico = null, double? ProduzioneTotale = null, double? Zuccheri = null, double? AciditaTotale = null, double? Ph = null);

/// <summary>Organi contati del mal dell'esca per vigneto, anno e valore (100 colpo apoplettico … 0 sintomi assenti).</summary>
public sealed record CollezioneEscaDto(int IdVigneto, int Anno, int Valore, double NumOrgani);

/// <summary><c>Avg</c> di un parametro dell'Indice Bigot (SFE, PRODUZIONE) per vigneto e anno.</summary>
public sealed record ParametroIndiceFineStagioneDto(int IdVigneto, int Anno, string Parametro, double? Valore);

/// <summary>Produzione per vigneto e anno in kg; <c>Stima</c> = da conta grappoli, altrimenti da vendemmia.</summary>
public sealed record ProduzioneDto(int IdVigneto, int Anno, bool Stima, double? RealeVigneto, double? RealeEttaro,
    double? PercFallanze, double? PercInAllevamento);

public sealed record VigoriaDto(int IdVigneto, int Anno, double? LegnoPotatura, double? SfePerMetro, double? StatoVegetativo,
    double? GestioneChioma, double? Punteggio);

public sealed record SuoloVignetoDto(int IdVigneto, string Nome, string? Vigna, double? CapacitaDiCampo, double? AcquaDisponibile,
    double? PuntoDiAppassimento, double? Profondita, double? Pietrosita, double? AwcRealeVigneto, double? AwcRealeVigna,
    double? Conducibilita);

public sealed record ScottaturaDto(int IdVigneto, int Anno, int? Organo, double? Intensita, double? Diffusione);

/// <summary>Un controllo del dba sui dati del report, con le sole righe dell'azienda (vuote = tutto a posto).</summary>
public sealed record ControlloReportDto(
    string Codice,
    string Titolo,
    string? Perche,
    string Gravita,
    int? Annata,
    IReadOnlyList<string> Colonne,
    IReadOnlyList<IReadOnlyList<string>> Righe);

public sealed record VignetoMeteoReportDto(int Id, string Nome, int? IdVigna, string? Vigna, bool DatiMeteoStorico);

public sealed record GiornoMeteoReportDto(
    int IdVigneto,
    DateOnly Data,
    bool Previsione,
    decimal? Precipitazione,
    decimal? TemperaturaMin,
    decimal? TemperaturaMed,
    decimal? TemperaturaMax);

/// <summary>
/// Trattamenti, prodotti e rame dell'azienda dallo snapshot del dba (task #446, per il report 2.0 della #444): solo i trattamenti
/// visibili (effettivi e suggeriti non ancora confermati; i suggeriti nascosti sono già diventati effettivi). Vuoto se lo snapshot
/// non ha le tabelle.
/// </summary>
public sealed record DifesaReportFineStagioneDto(
    IReadOnlyList<TrattamentoFineStagioneDto> Trattamenti,
    IReadOnlyList<ProdottoFineStagioneDto> Prodotti,
    IReadOnlyList<RameVignetoAnnoDto> Rame,
    DateTimeOffset? Snapshot);

/// <summary>Una riga di trattamento × prodotto × avversità; dose per ettaro = <c>Dosaggio_Rif_Perleuve</c> (kg o l secondo il formulato).</summary>
public sealed record TrattamentoFineStagioneDto(int IdTrattamento, DateOnly Data, int Anno, int IdVigneto, bool Effettivo,
    int? IdAvversita, string? NumReg, double? DosePerEttaro);

/// <summary>Un prodotto: unità del formulato («kg» o «l»), biologico, percentuale di rame e sostanze attive.</summary>
public sealed record ProdottoFineStagioneDto(string NumReg, string? Nome, string? UnitaFormulato, bool Bio, double? PercRame,
    IReadOnlyList<string> Sostanze);

/// <summary>Rame metallo kg/ha per vigneto e anno (i liquidi contati 1 l = 1 kg, regola di Marco), con le righe suggerite.</summary>
public sealed record RameVignetoAnnoDto(int Anno, int IdVigneto, double RameKgHa, double RameKgHaSoloEffettivi, int TrattamentiConRame,
    int RigheSuggerite);
