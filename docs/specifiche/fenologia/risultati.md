# Fenologia, passi 2-3: modelli e prova lascia-fuori-un-anno (analista, task #481, 13/12/2026)

## In breve
- Con la **somma termica** (modello GFV: somma della temperatura media dal 1° marzo, soglia per vitigno e fase)
  l'errore medio scende a **5,3 giorni per la fioritura** e **6,0 per l'invaiatura**. Senza meteo si sta a 7,0 e 6,6.
- Il **gradient boosting sul residuo** (luogo, quota, età, inverno, anno prima) toglie ancora qualcosa: fioritura **5,3**,
  invaiatura **5,8**, germogliamento **5,7**.
- **Obiettivi del progetto:** invaiatura ≤ 7 gg raggiunto (19 vitigni su 21); fioritura ≤ 5 gg quasi (5,3 in media, 15 vitigni su 29).
- **Rispetto alla previsione IA del 2026:** da 2 settimane a 1 mese prima la IA è più precisa sull'invaiatura; oltre un
  mese prima il nostro modello è molto migliore (invaiatura 5,3 contro 12,4 giorni; maturazione 8,2 contro 15,8).
- **Dove non è affidabile:** rammollimento e vendemmia (8-9 giorni), Cannonau e Vermentino, vigneti con il punto meteo
  lontano.

## Come è fatta la prova
- Date delle fasi dal passo 1 (`dati/fasi_vigneto_anno.csv`): emisfero nord, qualità buona o media. Esclusi 1.529 casi con
  il punto meteo oltre 20 km e 33 senza punto. Meteo: `dati/meteo_giornaliero_punti.csv.gz` (temperature MeteoBlue);
  buchi fino a 10 giorni interpolati, i rari buchi lunghi riempiti con la media del giorno nello stesso punto.
- **Lascia fuori un anno**: per ogni anno dal 2017 al 2026 i modelli imparano sugli altri anni e prevedono quello lasciato
  fuori. Soglie, scelta del modello e gradient boosting si calcolano solo sugli anni di allenamento.
- **Prova A, meteo vero**: il modello usa il meteo osservato fino alla fase. È il meglio che si può ottenere.
- **Prova B, come in campo**: alla data della previsione (7-75 giorni prima della fase) usa il meteo osservato fino a quel
  giorno e, dopo, la media degli altri anni dello stesso punto. È la prova giusta per il confronto con la IA.

## I modelli
- **M1** media per vitigno; **M2** gradient boosting senza meteo (vitigno, latitudine, longitudine, quota, età).
- **GDD5, GDD10**: somma di (T media − 5 °C) o (− 10 °C) dal 1° gennaio. **GFV**: somma di T media dal 60° giorno, base 0 °C
  (Parker 2011). La fase arriva quando la somma supera la soglia del vitigno (mediana degli anni di allenamento, almeno 5 date;
  altrimenti la soglia di tutti i vitigni).
- **GDD**: la migliore delle tre sugli anni di allenamento. In tutti e 50 i giri ha vinto il **GFV**.
- **GDD+ML**: GDD più LightGBM sul residuo, con vitigno, luogo, quota, età, distanza del punto meteo, T media gen-feb, pioggia
  nov-mar e anticipo/ritardo dello stesso vigneto l'anno prima.

## Errore medio in giorni (prova A, lascia fuori un anno 2017-2026)
| Fase | n | M1 vitigno | M2 senza meteo | GDD (GFV) | GDD+ML | GDD+ML entro ±7 gg |
|---|---|---|---|---|---|---|
| G09 germogliamento | 4.732 | 7,2 | 6,1 | 6,2 | **5,7** | 72% |
| F65 fioritura | 7.781 | 7,2 | 7,0 | 5,3 | **5,3** | 75% |
| I81 invaiatura | 5.206 | 7,1 | 6,6 | 6,0 | **5,8** | 69% |
| M85 rammollimento | 3.912 | 9,3 | 8,4 | 8,6 | **8,1** | 52% |
| V89 vendemmia | 3.217 | 9,6 | 8,3 | 9,5 | **8,7** | 50% |

La vendemmia è una decisione dell'azienda, non solo una fase della pianta: il meteo spiega poco. Per la fioritura il GDD10
da solo (5,3) vale quanto il GFV. Gli anni difficili sono il 2018 e il 2019 (fioritura 5,4-6,7, invaiatura 7,3-7,6).

## Come in campo: errore secondo i giorni di anticipo (prova B, GDD+ML)
| Fase | 7 gg prima | 14 | 30 | 45 | 75 |
|---|---|---|---|---|---|
| G09 | 5,8 | 6,0 | 6,2 | 6,4 | 6,4 |
| F65 | 5,5 | 5,7 | 6,2 | 6,7 | 7,0 |
| I81 | 5,8 | 5,7 | 5,6 | 5,6 | 6,0 |
| M85 | 8,1 | 8,0 | 7,9 | 7,9 | 7,9 |

Quasi piatto: la climatologia degli altri anni regge bene, per l'invaiatura fino a 2 mesi e mezzo prima.

## Confronto con la previsione IA del 2026 (stessi vigneti, stesso anticipo)
| Fase | Anticipo IA | Anticipo nostro | n | IA | GDD+ML |
|---|---|---|---|---|---|
| F65 | 1-7 gg | 7 gg | 171 | **3,8** | 4,1 |
| F65 | 8-14 gg | 14 gg | 43 | **2,0** | 3,7 |
| F65 | 15-30 gg | 30 gg | 13 | 8,2 | **4,6** |
| I81 | 1-7 gg | 7 gg | 338 | 5,3 | **5,1** |
| I81 | 8-14 gg | 14 gg | 391 | **3,5** | 4,9 |
| I81 | 15-30 gg | 30 gg | 408 | **4,3** | 5,1 |
| I81 | 31-60 gg | 45 gg | 407 | 12,4 | **5,3** |
| I81 | oltre 60 gg | 75 gg | 74 | 4,6 | **4,2** |
| M85 | 1-7 gg | 7 gg | 241 | 8,3 | **7,6** |
| M85 | 8-14 gg | 14 gg | 267 | **5,9** | 7,8 |
| M85 | 15-30 gg | 30 gg | 289 | 7,7 | 7,9 |
| M85 | 31-60 gg | 45 gg | 291 | 15,8 | **8,2** |
| M85 | oltre 60 gg | 75 gg | 260 | 16,2 | **8,8** |

La IA vede l'ultimo rilievo dell'anno e a 1-4 settimane è più precisa; il nostro modello non usa ancora i rilievi in
stagione (è il passo 3c della strategia). Lontano dalla fase la IA perde molto, il nostro no.
Il Modello BBCH dell'app non è una previsione (ripete l'ultimo rilievo): non si confronta.

## Dove il modello non è affidabile
- **Vitigni dove GDD+ML va peggio del modello senza meteo** (almeno 50 date): Vermentino (fioritura 8,8 contro 5,5),
  Cannonau (tutte le fasi), Barbera e Sagrantino (germogliamento), Feteasca Regala (rammollimento), Grechetto. Sono soprattutto
  zone calde o costiere, dove la soglia del GFV in base 0 °C non funziona bene: servono basi o partenze diverse per vitigno.
- **Distanza del punto meteo**: fioritura 4,9 giorni sotto i 2 km, 6,2 fra 10 e 20 km; invaiatura 5,3 contro 6,6.
- **Rammollimento e vendemmia**: 8-9 giorni, oltre gli obiettivi.
- **Temperature solo MeteoBlue**: nessun dato di stazione nelle temperature; la pioggia cambia fonte negli anni.

## Passo 3c: aggiornamento in stagione con l'ultimo rilievo (task #483, 13/12/2026)
**In breve.** Usando i rilievi dell'anno la previsione migliora vicino alla fase: fioritura a 7 giorni **4,6** (prima 5,5),
germogliamento a 7 giorni **4,4** (prima 5,8), invaiatura da 7 a 45 giorni prima **4,8-5,0** (prima 5,6-5,8). Facendo la
previsione **nello stesso giorno della IA 2026**, il nostro modello è migliore in 10 casi su 13; la IA resta migliore solo a
8-14 giorni dalla fase.

**Come.** Tre modi di prevedere la data di una fase il giorno della previsione, tutti con la somma termica GFV (meteo vero
fino a quel giorno, poi la media degli altri anni dello stesso punto):
- **GDD+ML**: la previsione del passo 3, senza rilievi dell'anno;
- **RILIEVO**: dall'ultimo rilievo, la somma termica che manca dal suo BBCH (a gruppi di 5) alla fase;
- **PRECEDENTE**: dall'ultima fase già superata quest'anno e confermata da un rilievo (es. fioritura → invaiatura), la
  somma termica fra le due fasi, per vitigno se ci sono almeno 10 casi.

Quale usare dipende da cosa si sa quel giorno: **A** rilievo recente (≤ 21 giorni) e vicino alla soglia (≤ 10 punti BBCH sotto);
**B** c'è una fase precedente confermata; **C** nessuno dei due. Il metodo per fase e situazione si sceglie sugli anni di
allenamento (lascia-fuori-un-anno): è la previsione **SCELTA**. Scelte (uguali in quasi tutti gli anni): fioritura A → rilievo,
B → fase precedente; germogliamento A → rilievo; invaiatura A e B → fase precedente; rammollimento A → fase precedente;
vendemmia sempre GDD+ML.

Perché non solo l'ultimo rilievo: prima dell'invaiatura il BBCH resta fermo per settimane (77-79, chiusura del grappolo) e un
rilievo «77» non dice quanto manca. Da solo il metodo RILIEVO peggiora l'invaiatura (9,6 giorni) e le fasi dopo; la data della
fioritura dello stesso vigneto invece la migliora (4,7).

**Errore medio in giorni secondo l'anticipo** (lascia fuori un anno 2017-2026; prima GDD+ML, poi SCELTO):

| Fase | 7 gg prima | 14 | 30 | 45 | 75 |
|---|---|---|---|---|---|
| G09 germogliamento | 5,8 → **4,4** | 6,0 → 5,8 | 6,2 → 6,7 | 6,3 → 6,5 | 6,4 → 6,4 |
| F65 fioritura | 5,5 → **4,6** | 5,7 → **5,4** | 6,2 → 6,4 | 6,7 → 6,6 | 7,0 → 7,0 |
| I81 invaiatura | 5,8 → **5,0** | 5,7 → **5,0** | 5,6 → **4,8** | 5,6 → **4,8** | 6,0 → 6,0 |
| M85 rammollimento | 8,1 → 8,0 | 8,0 → 8,0 | 7,9 → 8,2 | 7,9 → 8,0 | 7,9 → 8,1 |
| V89 vendemmia | 8,7 → 8,7 | 8,8 → 8,8 | 8,7 → 8,7 | 8,6 → 8,6 | 8,5 → 8,5 |

Entro ±7 giorni con SCELTO: fioritura 84% a 7 giorni, invaiatura 77-79% fino a 45 giorni prima. A 30-45 giorni il
germogliamento peggiora un po' (pochi rilievi a inizio stagione): lì conviene restare su GDD+ML.

**Confronto con la IA 2026, stesso giorno di previsione** (per ogni vigneto l'ultima previsione IA nella fascia):

| Fase | Anticipo | n | IA | SCELTO |
|---|---|---|---|---|
| F65 | 1-7 gg | 171 | 3,8 | **2,6** |
| F65 | 8-14 gg | 43 | **2,0** | 2,8 |
| F65 | 15-30 gg | 13 | 8,2 | **4,7** |
| I81 | 1-7 gg | 332 | 5,2 | **4,4** |
| I81 | 8-14 gg | 386 | **3,5** | 4,3 |
| I81 | 15-30 gg | 402 | 4,4 | **4,2** |
| I81 | 31-60 gg | 401 | 12,4 | **4,4** |
| I81 | oltre 60 gg | 74 | 4,6 | **4,3** |
| M85 | 1-7 gg | 238 | 8,1 | **6,5** |
| M85 | 8-14 gg | 264 | **5,7** | 7,0 |
| M85 | 15-30 gg | 286 | 7,6 | **7,5** |
| M85 | 31-60 gg | 288 | 15,5 | **8,0** |
| M85 | oltre 60 gg | 257 | 15,7 | **8,9** |

Anche la distorsione è più bassa: la IA è in ritardo di 4-8 giorni a ridosso della fase, la nostra previsione di 0-2.
Limite: quando non c'è né rilievo vicino né fase precedente, per il giorno della IA si usa la previsione GDD+ML dell'anticipo
più vicino (7, 14, 30, 45 o 75 giorni).

**Dove non serve ancora:** rammollimento e vendemmia restano a 8-9 giorni: il rilievo non aiuta, la vendemmia è una decisione.

File: `script/03_aggiornamento_rilievo.py` (~40 secondi), risultati in `risultati/agg_*.csv` (per anticipo, per situazione,
per vitigno a 14 giorni, regola scelta per anno, confronto con la IA).

## Passo a: gradient boosting «in stagione» con i rilievi (task #486, 13/12/2026)
**In breve.** Un gradient boosting che il giorno della previsione usa anche i rilievi dell'anno abbassa molto l'errore vicino
alla fase: a 1-7 giorni fioritura **3,2** (prima 4,3 con la previsione SCELTA del passo 3c), invaiatura **3,4** (prima 5,0),
rammollimento **5,1** (prima 8,0), vendemmia **5,9** (prima 8,7). Contro la IA 2026, nello stesso giorno, siamo migliori in
10 fasce su 13 e alla pari in una; l'obiettivo «battere la IA anche a 1-4 settimane» è **raggiunto a 1-7 e 15-30 giorni, non ancora a 8-14 giorni**
(invaiatura 3,9 contro 3,5; fioritura 2,4 contro 2,0, su soli 43 vigneti; rammollimento alla pari).

**Cosa sa il modello il giorno della previsione.** Ultimo BBCH osservato, quanti giorni ha il rilievo, quanti punti BBCH mancano
alla soglia, quanti rilievi ci sono stati nell'anno; somma termica GFV già accumulata e il suo rapporto con la soglia del vitigno;
l'ultima fase già superata e da quanti giorni; le tre previsioni del passo 3c (GDD+ML, RILIEVO, PRECEDENTE) e quella SCELTA,
come giorni che mancano; vitigno, latitudine, quota, distanza dal punto meteo. Un LightGBM per fase stima i giorni che mancano.

**Come è stato provato.** Giorni di previsione su una griglia fissa del calendario (1/3, 8/3, 15/3, …) negli ultimi 90 giorni
prima della fase, finché i rilievi non la mostrano; lascia-fuori-un-anno 2017-2026 (anche le somme che mancano e la regola di
scelta si calcolano senza l'anno di prova). Nota: una prima versione partiva «90 giorni prima della data vera» e i giorni che
mancano erano sempre multipli di 7 più 6: il modello lo imparava e sembrava troppo bravo (fioritura 2,2). Corretto prima di
qualunque confronto.

**Errore medio in giorni secondo i giorni che mancano davvero** (griglia a calendario, 2017-2026):

| Fase | 1-7 gg | 8-14 | 15-30 | 31-60 | oltre 60 |
|---|---|---|---|---|---|
| G09 germogliamento | 5,7 → 3,8 → **3,4** | 5,9 → 5,5 → **4,7** | 5,9 → 6,1 → **5,4** | 6,2 → 6,5 → 6,4 | – |
| F65 fioritura | 5,5 → 4,3 → **3,2** | 5,6 → 4,9 → **4,2** | 6,0 → 6,3 → **5,6** | 6,6 → 6,6 → 7,1 | 6,9 → 6,9 → **6,6** |
| I81 invaiatura | 5,8 → 5,1 → **3,4** | 5,7 → 5,0 → **4,3** | 5,6 → 4,9 → **4,8** | 5,7 → 5,0 → **4,9** | 6,0 → 6,0 → **5,2** |
| M85 rammollimento | 8,1 → 8,0 → **5,1** | 8,1 → 8,0 → **5,5** | 8,0 → 8,1 → **7,2** | 7,9 → 8,0 → **7,6** | 8,0 → 8,1 → **6,8** |
| V89 vendemmia | 8,7 → 8,7 → **5,9** | 8,8 → 8,8 → **5,9** | 8,7 → 8,7 → **7,2** | 8,5 → 8,5 → **7,9** | 8,5 → 8,5 → **7,0** |

In ogni casella: GDD+ML (passo 3) → SCELTO (passo 3c) → **ML in stagione**. Entro ±7 giorni a 1-7 giorni: fioritura 90%,
invaiatura 88%, rammollimento 74%. Per la fioritura a 31-60 giorni il ML va un po' peggio (7,1 contro 6,6): lì meglio SCELTO.

**Confronto con la IA 2026, stesso giorno di previsione**

| Fase | Anticipo | n | IA | SCELTO (3c) | ML in stagione | Media ML e SCELTO |
|---|---|---|---|---|---|---|
| F65 | 1-7 gg | 171 | 3,8 | 2,6 | 2,9 | **2,4** |
| F65 | 8-14 gg | 43 | **2,0** | 3,0 | 2,6 | 2,4 |
| F65 | 15-30 gg | 13 | 8,2 | 5,0 | **4,5** | 4,7 |
| I81 | 1-7 gg | 338 | 5,3 | 4,4 | 3,7 | **3,4** |
| I81 | 8-14 gg | 391 | **3,5** | 4,3 | 4,1 | 3,9 |
| I81 | 15-30 gg | 408 | 4,3 | 4,1 | 4,2 | **3,9** |
| I81 | 31-60 gg | 407 | 12,4 | 4,3 | 4,1 | **4,0** |
| I81 | oltre 60 gg | 74 | 4,6 | 4,0 | **3,7** | 3,8 |
| M85 | 1-7 gg | 241 | 8,3 | 6,5 | 6,2 | **5,7** |
| M85 | 8-14 gg | 267 | **5,9** | 6,9 | 5,9 | 6,1 |
| M85 | 15-30 gg | 289 | 7,7 | 7,4 | 7,3 | **7,2** |
| M85 | 31-60 gg | 291 | 15,8 | 7,7 | 8,0 | **7,5** |
| M85 | oltre 60 gg | 260 | 16,2 | 8,5 | 7,8 | **7,7** |

Sul 2026 la media fra ML e SCELTO è la più precisa in 8 fasce su 13; sui 10 anni della prova a calendario è il ML da solo il
migliore. Un solo anno di IA non basta per scegliere: proposta, usare il **ML in stagione** e tenere la media come variante da
riprovare nel 2027. Il ML è in ritardo di circa 2 giorni a ridosso dell'invaiatura (la IA di 1,6): da correggere.

**Cosa conta di più nel modello (invaiatura):** vitigno, latitudine, distanza dal punto meteo, quota, ultimo BBCH, previsione
SCELTA, giorni dall'ultima fase superata.

File: `script/04_ml_stagione.py` (~3-4 minuti), risultati in `risultati/mls_*.csv` (per fascia, per vitigno entro 30 giorni,
confronto con la IA, previsioni nei giorni della IA, importanza delle variabili, righe della prova).

## File
- Script: `script/01_modelli_base.py` (modelli senza meteo), `script/02_modelli_gdd.py` (GDD/GFV, gradient boosting, prove).
  Rifare tutto: `~/progetti/analista/.venv/bin/python script/01_modelli_base.py`, poi `script/02_modelli_gdd.py` (~1 minuto).
- Risultati: `risultati/gdd_errore_per_fase.csv`, `_per_fase_anno.csv`, `_per_vitigno.csv`, `_per_anticipo.csv`,
  `gdd_confronto_IA_2026.csv`, `gdd_configurazione_scelta.csv`, previsioni riga per riga in `gdd_previsioni_*.csv.gz`;
  i modelli senza meteo in `base_*.csv`.

## Prossimi passi proposti
1. ~~Aggiornamento in stagione con l'ultimo rilievo~~: fatto il 13/12 (passo 3c, sezione sopra).
2. **Soglia, base e partenza per vitigno** (oggi uguali per tutti): per Cannonau, Vermentino e i vitigni del sud.
3. **Passo 5, uso**: ECMWF 15 giorni + climatologia → data ± forbice, in Mappe; pilota 2027 con i consulenti.
