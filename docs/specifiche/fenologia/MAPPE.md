# Fenologia in Mappe (task #487, passo c)

Data prevista ± forbice di germogliamento (G09), fioritura (F65), invaiatura (I81), rammollimento (M85) e vendemmia (V89)
per ogni vigneto, ogni notte. Modello = «ML in stagione» dell'analista (`script/04_ml_stagione.py`, decisione del
proprietario del 13/12/2026; la media ML + SCELTO resta una variante da riprovare nel 2027).

## Come è diviso il lavoro
- **Allenamento, una volta all'anno, in Python** (fuori da Mappe): `fenologia/esporta_modello.py` del repository, lanciato
  dall'analista nella cartella del lavoro dopo `02_modelli_gdd.py` e `04_ml_stagione.py`. Scrive `modello-fenologia.json`.
- **Previsione, ogni notte, in C#** nell'Api: `Infrastructure/Fenologia/` legge il pacchetto e calcola con i rilievi e il
  meteo dell'anno. Mappe non allena e non ha bisogno di Python né di LightGBM.

## Il pacchetto (`modello-fenologia.json`, versione 1)
Non sta nel repository (dati dei clienti, ~5 MB): il percorso è nella configurazione dell'Api (da fare, giro 2).
- `anni` [primo, ultimo] dell'allenamento; `baseGfv` (0 °C), `inizioGfv` (60° giorno), `maxKm` (20), `etaRilievoMax` (21),
  `gapMax` (10): costanti degli script.
- `fasi.{G09…V89}`: `bbch`; `sogliaGlobale`/`sogliaVitigno` (somma GFV mediana alla fase, ≥ 5 date per vitigno);
  `mancaRilievo` (gruppo BBCH a 5 a 5 → somma che manca, ≥ 20 casi); `mancaPrecedente` (fase → somma),
  `mancaPrecedenteVitigno` («fase|vitigno», ≥ 10 casi); `regole` (situazione A/B/C → GDD+ML, RILIEVO, PRECEDENTE: colonna
  dell'ultimo anno di `agg_regola_scelta_per_anno.csv`); `residuo` e `stagione` = modelli LightGBM
  (`caratteristiche` = nomi delle colonne, ultima il vitigno; `vitigni` = categorie con codice, le altre «ALTRO»; `alberi` =
  `tree_structure` di `dump_model()`; `esempi` = valori → previsione di LightGBM); `forbice` per fascia di giorni che mancano
  (1-7, 8-14, 15-30, 31-60, oltre 60): `giorni` = 80° percentile dell'errore del ML nella prova lascia-fuori-un-anno,
  `errore` = errore medio.
- `mediaFaseAnno` («fase|anno» → giorno medio della fase: serve all'anticipo dell'anno prima).
- `vitigni`: nome nel DB → nome normalizzato del passo 1.
- `punti.{IdPuntoMeteo}`: climatologia per giorno dell'anno (366 valori, `null` = mai un dato): `gfv` (incrementi GFV),
  `tmed`, `pioggia`.

Al caricamento `PacchettoFenologia.ScartoEsempi()` rifà gli esempi con gli alberi letti in C#: deve dare 0 (sopra 1e-6 il
pacchetto non va usato).

## Il calcolo di un giorno (`MotoreFenologia.Prevedi`)
Come `caratteristiche()` di `04_ml_stagione.py`, con t0 = **ieri** (l'ultimo giorno con il meteo osservato):
1. Incrementi GFV dell'anno: osservato fino a t0, poi **la previsione meteo se c'è** (gancio per l'ECMWF 15 giorni:
   `IngressiFenologia.Previsione`; oggi vuota), poi la climatologia del punto.
2. Fasi già raggiunte dai rilievi dell'anno fino a t0 (regole del passo 1: massimo del giorno, massimo progressivo,
   interpolazione; la data «vera» solo con qualità buona o media). Una fase raggiunta non si prevede più.
3. GDD (soglia del vitigno) + residuo del passo 3 = GDD+ML; RILIEVO (dall'ultimo rilievo); PRECEDENTE (dall'ultima fase
   già raggiunta); situazione A/B/C e metodo SCELTO.
4. «ML in stagione» = giorni che mancano. **Solo dal 1° marzo e se SCELTO dice ≤ 90 giorni** (il ML è stato allenato
   lì); fuori si usa SCELTO. Previsione = t0 + giorni (almeno 1). Forbice = fascia dei giorni che mancano.
5. Punto meteo oltre 20 km: si prevede lo stesso, con l'avviso «previsione poco affidabile». Punto senza climatologia nel
   pacchetto: nessuna previsione, restano le fasi raggiunte.

## Differenze dagli script (scelte di Mappe)
- Giorno di meteo osservato mancante = climatologia del punto (gli script interpolavano i buchi fino a 10 giorni).
- `Tmed_genfeb` e `Pioggia_novmar` usano l'osservato fino a t0 e dopo la previsione/climatologia (negli script erano
  sempre osservati: il residuo è stato allenato a stagione finita).
- Data stimata della fase raggiunta arrotondata per difetto (`astype(int)` degli script).
- Nessun controllo che le date previste siano in ordine (fioritura prima dell'invaiatura): il modello è per fase.

## Nell'Api (giro 2)
- **Letture** (`FourGrapesFonteFenologia`, una volta per tutto il perimetro, solo oggetti già concessi): vigneti non
  estirpati delle aziende del perimetro e tutti i punti meteo (`ElaboraMeteo = 1`), con nome del vitigno, quota, anno
  d'impianto e posizione (Latitudine/Longitudine, altrimenti centro del poligono); meteo osservato dei punti da
  `MeteoGiornaliero` (`Previsione = 0`; ha solo l'anno in corso) e, per i giorni prima del 1/1 (dal 1/9 dell'anno prima),
  `[4g_Storico].dbo.MeteoGiornaliero_Storico` (eccezione del proprietario del 13/12, task #489: sole colonne IdVigneto, Data,
  Previsione, TemperaturaMin/Med/Max, Precipitazione; lettura non bloccante: se fallisce, Warning e climatologia); un giorno
  presente nelle due tabelle vale quello corrente; Tmin = Tmax = 0 = mancante. Rilievi da
  `VistaRilievoBBCH` dal 1/1 dell'anno prima.
- **Punto meteo** (`CalcoloFenologia.ScegliPunto`, regola della copertura del dba): il vigneto stesso se è un punto con
  dati negli ultimi 30 giorni, altrimenti il più vicino fra quelli con dati; solo punti con la climatologia nel pacchetto.
- **Calcolo** (`Api/Servizi/PrevisioneFenologia`): ogni notte alle `Fenologia:OraNotturna` (5) e all'avvio se oggi manca,
  anche a comando. Il pacchetto si rilegge quando il file cambia; se gli esempi non tornano non si usa.
- **Archivio** `ArchivioPrevisioniFenologia` (SQLite `Fenologia:Database`, ripiego `DatabaseRipiego`): `calcoli` (un
  giro per giorno, con errore) e `previsioni` (giorno × vigneto × fase). Si tengono **tutti i giorni**: storia della
  previsione e verifica dell'errore a fine stagione.
- **Endpoint** (`PrevisioniFenologiaController`): `GET api/fenologia/previsioni/stato`, `POST api/fenologia/previsioni/
  ricalcola` (202 / 409; 503 senza 4Grapes), `GET api/aziende/{id}/fenologia/previsioni` (ultimo giorno calcolato: è il
  dato per bilancio idrico e difesa), `GET api/aziende/{id}/vigneti/{v}/fenologia/previsioni?anno=` (giorno per giorno).
- **Configurazione**: `Fenologia:Modello` = uno o più percorsi separati da «;» (vale il primo che esiste): produzione
  `/var/lib/mappe/dati/modello-fenologia.json`, anteprima `~/progetti/mappe/dati/modello-fenologia.json`; nei
  contenitori `/dati/api/modello-fenologia.json` e `/dati/api/fenologia.db`.

## Nel Web (giro 3)
- Pagina `/fenologia?azienda=` (voce «Fenologia» del menu, voce `fenologia` delle tre esperienze, visibile a tutti):
  una riga per vigneto con germogliamento, fioritura, invaiatura e rammollimento («30 mag ± 6 gg» o «raggiunta il 6 mag»),
  in cima chi ha la prossima fase più vicina, in verde le fasi entro 14 giorni, title = come è stata fatta la previsione.
  La vendemmia resta nei dati ma non in pagina (è una decisione dell'azienda). `&vigneto=` = come è cambiata la previsione
  di ogni fase giorno per giorno (solo i giorni in cui cambia). Testi in `Web/Fenologia/TestiPrevisioni`, client
  `Services/FenologiaApiClient`.

## Nel bilancio idrico (task #500)
Il bilancio usa l'ultimo giorno calcolato di questo archivio per le fasi dopo l'ultimo rilievo (BBCH per giorno da
`BilancioIdrico/FasiPrevisteBilancio`), con ripiego per vigneto sulla vista IA del 4g: vedi `docs/bilancio-idrico.md`.

## Cosa resta
- Il pacchetto vero: lo produce l'analista con `fenologia/esporta_modello.py` (in questa cartella mancano LightGBM e i dati).
- ECMWF 15 giorni: quando sarà nel DB, riempire `IngressiFenologia.Previsione` (la #457 è ERA5, storico, non questa).
  Nota: `MeteoGiornaliero` ha anche righe `Previsione = 1` (la previsione già nel DB, fonte da capire): oggi non si usano.
