# Fenologia, passo 1 (dba, 12/12/2026): dati per i modelli

Solo SELECT con agente_lettura. Rifare tutto: `estrai.py` (query in `*.sql`, risultati in `*.csv.gz`) poi `analizza.py`
(copie degli script in questa cartella; originali in ~/progetti/dba/uscite/2026-12-fenologia-480/).

## File
- `fasi_vigneto_anno.csv` — una riga per vigneto × stagione × fase (146.865 righe, 10.379 vigneti, 2013-2026).
- `vitigni_normalizzazione.csv` — 681 vitigni del DB → 668 nomi normalizzati (303 con rilievi), con NVigneti e NRilieviBBCH.
- `previsione_attuale.md` — dove sta la previsione BBCH «IA» e quanto sbaglia (2026), più il Modello BBCH 2024-2026.
- `copertura_meteo.md` + `copertura_meteo.csv` — punto meteo, distanza e giorni con dato per vigneto e anno.
- Grezzi: `rilievi_bbch`, `anagrafica`, `vitigni`, `meteo_conteggi`, `ml_2026`, `bach_fasi` (.sql + .csv.gz); `riassunto.json`.

## Regole di fasi_vigneto_anno.csv
- Fasi: **G09** germogliamento (BBCH ≥ 9), **F65** piena fioritura, **I81** inizio invaiatura, **M85** rammollimento, **V89**
  vendemmia (per il BBCH 89 la data è `DataDiVendemmia`, come in VistaRilievoBBCH).
- Stagione (`Anno`): emisfero nord = anno solare; sud = anno della vendemmia (luglio → giugno).
- Per giorno si prende il BBCH massimo dei rilievi; poi il massimo progressivo (il BBCH non torna indietro). `Regressioni` =
  giorni in cui un rilievo è sceso di oltre 5 punti rispetto a prima (rilievi da controllare).
- `DataRaggiunta` = interpolazione lineare fra l'ultimo giorno sotto soglia (`DataUltimoPrima`, `BBCHUltimoPrima`) e il primo
  sopra (`DataPrimoDopo`, `BBCHPrimoDopo`); `GiorniIntervallo` = distanza fra i due.
- `Qualita`: buona ≤ 14 giorni, media ≤ 30, scarsa > 30, «non stimabile» se censurata. `Censura`: sinistra = la fase c'era già
  al primo rilievo dell'anno; destra = mai raggiunta/osservata.
- Fasi datate con qualità buona o media: G09 5.261, F65 8.945, I81 6.069, M85 4.487, V89 3.663. Moltissime «non stimabili»:
  rilievi che iniziano a stagione avanzata o finiscono presto.
- `Vitigno` = nome nel DB, `VitignoNormalizzato` = proposta (sigle N./B./Rs. tolte, `idVitignoRiferimento` se c'è, pochi
  sinonimi sicuri: Tocai Friulano = Friulano, Moscato Ottonel = Muscat Ottonel, Welschriesling = Riesling Italico,
  Garnacha = Grenache). Cannonau e Grenache restano **separati** (decisione del proprietario, 12/12/2026).

## meteo_giornaliero_punti.csv.gz (task #482, 12/12 sera)
- Una riga per punto meteo e giorno **osservato** (`Previsione = 0`): 528 punti (tutti gli `IdPuntoMeteo` di
  copertura_meteo.csv, tutti con dati), 1.661.041 righe, 01/09/2012 → 09/12/2026. Storico + corrente, nessun giorno doppio.
  Query: `meteo_giornaliero_punti.sql`; script: `estrai_meteo_punti.py` (in ~/progetti/dba/uscite/2026-12-fenologia-480/).
- Colonne: IdPuntoMeteo, Data, Tmin, Tmax, Tmed (°C), Pioggia (mm, quella usata), FontePioggia, FonteTemperatura (sempre
  MeteoBlue), la pioggia per fonte (Utente, StazionePrivata, StazionePubblica, ECMWF, MeteoBlue), Tabella (storico/corrente).
- FontePioggia: MeteoBlue 845.667 giorni, ECMWF 793.807, stazione pubblica 14.295, privata 7.191, utente 81.
- 90 giorni con Tmin = Tmax = 0 (88 nel 2022, 2 nel 2024): messi a vuoto, sono dati mancanti.
- Buchi di calendario: 1.854 giorni-punto. Quasi tutti nel 2026 sono **giorni passati ancora segnati come previsione**
  (07/10: 462 punti, 01/12: 396, 07/12: 379; problema noto del meteo rimasto in previsione): esclusi perché non osservati.
  Il resto: 515 nel 2025, 64 nel 2021 (09-12/03), 4 punti con buchi lunghi (101118: 255 giorni; 100010, 18295, 18085: ~77).
  Se servono, si possono aggiungere i valori «previsione» di quei giorni (chiedere al dba).
- 250 punti hanno dati da prima del 2013, 278 partono dal 2020 in poi (punti nuovi).

## Attenzione per il passo 2
- Dal 2020 il punto meteo è in mediana sotto il km; prima 7-8 km. Ogni anno 75-250 vigneti a più di 20 km.
- Le temperature hanno una sola fonte (MeteoBlue); la pioggia cambia fonte negli anni (vedi copertura_meteo.md).
- La previsione IA esiste solo per il 2026 dal 29/05: niente germogliamento, poca fioritura.
