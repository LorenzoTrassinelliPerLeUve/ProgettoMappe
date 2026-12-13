namespace ProgettoMappe.Contracts;

/// <summary>
/// Una fase di un vigneto (task #487): <see cref="Stato"/> «raggiunta» (con <see cref="DataRaggiunta"/> dai rilievi),
/// «prevista» (<see cref="DataPrevista"/> ± <see cref="Forbice"/> giorni) o «non prevedibile». Fasi: G09 germogliamento,
/// F65 fioritura, I81 invaiatura, M85 rammollimento, V89 vendemmia.
/// </summary>
public sealed record PrevisioneFaseDto(string Fase, string Nome, int Bbch, string Stato, DateOnly? DataRaggiunta,
    DateOnly? DataPrevista, int? Forbice, string? Metodo, int? GiorniMancano);

/// <summary>Le fasi di un vigneto; <see cref="Avviso"/> se la previsione è poco affidabile o impossibile.</summary>
public sealed record PrevisioneVignetoDto(int IdVigneto, string? Vitigno, int? IdPuntoMeteo, double? DistanzaKm, string? Avviso,
    IReadOnlyList<PrevisioneFaseDto> Fasi);

/// <summary>Le previsioni di un'azienda nell'ultimo giorno calcolato; <see cref="Pronto"/> false = nessun calcolo ancora.</summary>
public sealed record PrevisioniAziendaDto(bool Pronto, string? Messaggio, DateOnly? Giorno, string? Modello,
    IReadOnlyList<PrevisioneVignetoDto> Vigneti);

/// <summary>Come era la previsione di una fase in un giorno.</summary>
public sealed record StoriaPrevisioneDto(DateOnly Giorno, string Fase, string Stato, DateOnly? DataRaggiunta, DateOnly? DataPrevista,
    int? Forbice);

/// <summary>La previsione di un vigneto giorno per giorno nell'anno.</summary>
public sealed record StoriaPrevisioniVignetoDto(int IdVigneto, int Anno, IReadOnlyList<StoriaPrevisioneDto> Giorni);

/// <summary>Stato della previsione: modello caricato, ultimo giro, errori.</summary>
public sealed record StatoPrevisioniFenologiaDto(bool ModelloPronto, string? Problema, string? Modello, bool InCorso,
    DateOnly? UltimoGiorno, DateTime? UltimoCalcoloUtc, int Vigneti, string? UltimoErrore);
