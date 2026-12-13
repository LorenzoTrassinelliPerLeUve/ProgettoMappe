# Previsione BBCH «attuale»: dove sta e quanto sbaglia (task #480, dba, 12/12/2026, sola lettura)

## Dove sta
- **Previsione IA (ML)**: `dbo.ModelloPrevisioneIAFenologia`, **solo 2026**: 77 calcoli dal 29/05 al 09/12/2026, 7.065 vigneti,
  fasi BBCH 0-25, 53-85, 91-97 (manca l'89). Per ogni calcolo (`DataAsOf`), vigneto e fase: giorno dell'anno previsto
  (`GiornoAnnoPrevisione`, con `…Basso`/`…Alto`), `FaseTargetGiaRaggiunta`, errore che il modello si attribuisce (P50/P90),
  ultimo BBCH osservato, numero di rilievi, sorgente meteo usata e sua distanza. Lo calcola un programma esterno sul server
  (`C:\4G\4GModelloMLFenologia`, attività pianificata `4G_Fenologia_ML_Daily` alle 05:00; c'è anche una cartella
  `…_rigiro2026`); il codice non è nel DB e non l'ho letto. Viste che la usano: `VistaModelloPrevisioneIAFenologia*`.
- **Modello BBCH** («Bach», quello che l'app mostra): `dbo.ModelloBBCH`, dal 2020, per vigneto e giorno il BBCH dell'ultima
  settimana e da dove viene (`VIGNETO` = rilievo del vigneto ripetuto per 7 giorni; se manca `ENTE`, `COMUNE`, `PROVINCIA`,
  `REGIONE`). Non è una previsione: è l'ultimo rilievo disponibile vicino (analisi del 03/11, task #164).
- Associazione vigneto → punto meteo: la procedura `AggiornaModelloFenologiaAssociazioneMeteo` (punto meteo più vicino, solo
  aziende in consulenza) scrive in `dbo.ModelloFenologiaAssociazioneMeteo`, **che oggi non esiste** nel DB.

## Come ho misurato
Data «vera» della fase = interpolazione lineare fra l'ultimo rilievo sotto soglia e il primo sopra (`fasi_vigneto_anno.csv`),
solo fasi senza censura e con rilievi a ≤ 30 giorni (qualità buona/media), emisfero nord. Soglie: G09 germogliamento (BBCH 9),
F65 piena fioritura, I81 inizio invaiatura, M85 rammollimento, V89 vendemmia. Errore = previsto − vero, in giorni (positivo =
previsione in ritardo). «Anticipo» = giorni fra il calcolo e la data vera; per ogni fascia si prende per vigneto la previsione
più recente in quella fascia.

## Previsione IA, 2026
| Fase | fasi datate 2026 | con una previsione prima | anticipo 1-7 gg | 8-14 gg | 15-30 gg | 31-60 gg | >60 gg |
|---|---|---|---|---|---|---|---|
| G09 | 641 | 0 | – | – | – | – | – |
| F65 | 845 | 177 | 3,8 (+3,8) n 177 | 1,9 (−1,7) n 45 | 8,2 (−8,2) n 13 | – | – |
| I81 | 483 | 431 | 5,2 (+5,0) n 355 | 3,4 (+1,5) n 413 | 4,3 (−2,3) n 431 | 12,3 (−0,4) n 430 | 4,5 (+1,5) n 77 |
| M85 | 351 | 308 | 8,1 (+8,1) n 256 | 5,8 (+3,6) n 282 | 7,7 (−0,1) n 306 | 15,8 (+0,2) n 308 | 16,1 (+8,0) n 276 |

Errore medio assoluto in giorni (fra parentesi la distorsione). Entro ±7 giorni: I81 83-93% fino a 30 giorni prima, 23% a 31-60;
M85 61-77% fino a 30 giorni, 18-31% oltre.
- **Germogliamento**: nessuna previsione verificabile (il modello parte il 29/05). **Fioritura**: solo 177 vigneti, quasi tutte
  a pochi giorni.
- A 1-7 giorni il modello è **in ritardo** di 4-8 giorni: aspetta di vedere la fase nei rilievi, mentre la data vera stimata sta
  a metà fra due rilievi. A 8-30 giorni l'invaiatura va meglio (3-4 giorni).
- Obiettivi del progetto (≤ 5 gg fioritura, ≤ 7 invaiatura): l'invaiatura li rispetta fino a un mese prima; oltre no.

## Modello BBCH (quello che vede l'app), 2024-2026
| Fase | 2024 | 2025 | 2026 |
|---|---|---|---|
| G09 | 8,0 (−2,2) n 484 | 5,2 (+0,6) n 619 | 6,7 (−1,2) n 627 |
| F65 | 11,7 (−6,3) n 945 | 4,1 (+2,2) n 1028 | 6,4 (+6,4) n 838 |
| I81 | 21,4 (−13,2) n 647 | 5,4 (+4,1) n 765 | 4,8 (+3,2) n 476 |
| M85 | 34,7 (−20,8) n 344 | 10,9 (+4,2) n 485 | 6,9 (+1,0) n 326 |
| V89 | 46,6 (−27,3) n 266 | 18,6 (+2,2) n 355 | 10,7 (+3,7) n 250 |

Primo giorno con BBCH ≥ soglia nel Modello BBCH, qualunque origine. Nel 2025-2026 è in pratica il primo rilievo sopra soglia
(qualche giorno dopo la data vera). Il **2024 è molto in anticipo** (−13/−27 giorni dall'invaiatura in poi). Ipotesi da verificare: quell'anno i giorni
senza rilievo del vigneto prendono il BBCH da azienda/comune/provincia, che arriva prima. Da guardare nel passo 2.

## Punto di partenza da battere
Per il modello nuovo: invaiatura ~4 giorni fino a 30 giorni prima (IA 2026), maturazione ~6-8; per fioritura e germogliamento
non c'è oggi nessuna previsione misurabile. Un solo anno di IA: la prova «lascia-fuori-un-anno» si potrà fare solo sul modello nuovo.
