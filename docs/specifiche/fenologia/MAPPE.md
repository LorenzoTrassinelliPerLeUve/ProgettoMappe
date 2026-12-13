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

## Cosa resta (giri successivi)
- Lettura da 4Grapes: vigneti del perimetro (vitigno, quota, anno d'impianto, coordinate), rilievi BBCH dell'anno e
  dell'anno prima (`VistaRilievoBBCH`), meteo osservato del punto (`MeteoGiornaliero`, `Previsione = 0`), punto meteo
  = il vigneto stesso se ha meteo, altrimenti il più vicino nel pacchetto con dati nell'anno.
- Calcolo notturno nell'Api, risultati in SQLite, endpoint per azienda e vigneto (anche per bilancio idrico e difesa),
  pagina nel Web, anteprima.
- ECMWF 15 giorni: quando sarà nel DB, riempire `IngressiFenologia.Previsione` (la #457 è ERA5, storico, non questa).
