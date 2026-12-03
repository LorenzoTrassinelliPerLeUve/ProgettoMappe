# Grafici disponibili

Riferimento tecnico per Claude: le funzioni grafiche di `modello-report.html` e il formato delle voci in `DATI`. Le regole di contenuto dei grafici sono in `01 - Regole/04 - Grafici.md`.

## Come funziona

- In una slide il grafico è `<div class="g" data-grafico="nome"></div>`, di solito dentro `<div class="grafico">` con un `<h3>` di titolo.
- In cima allo script c'è l'oggetto `DATI`; la voce `DATI.nome` ha il campo `tipo`, che sceglie la funzione, e sopra una riga `// fonte: ...`.
- Le funzioni sono generiche: numero di vigneti, annate, serie, etichette, unità e massimo dell'asse si leggono dai dati. Non vanno modificate per un cliente.
- Se la voce manca o non ha valori, il grafico disegna solo gli assi e la scritta «nessun dato: inserire in DATI.nome».
- La legenda (HTML, sotto il grafico) si costruisce da sola dai nomi delle serie; `legenda: [["testo", "#colore"], ...]` la sostituisce, `legenda: false` la toglie, `notaLegenda: "..."` aggiunge una nota in grigio.
- Campi comuni facoltativi: `w` e `h` (larghezza e altezza del disegno in px, poi scalato alla colonna), `min`, `max`, `passo` dell'asse (se mancano si calcolano dai dati), `decimali`, `suffisso` (per esempio `"%"`), `evidenzia` (indice o nome della categoria da mettere in verde scuro), `aria` (descrizione per l'accessibilità).
- Costanti dei colori, definite sopra `DATI`: `V` #5E9130 dato in evidenza, `G` #BBBBBB confronto, `L` #8CC63E seconda serie, `S` #6B6B6B grigio testo, `N` #1A1A1A quasi nero, `R` #DCDCDC griglie, `V5` #3B5C1E, `V2` #C6E29E, `VELO` #E6E6E6.

## Regole che le funzioni applicano da sole

- Asse Y sempre con l'unità: è il campo `unita` (se manca compare «[unità]», da correggere).
- Valori scritti sulle barre; se non ci stanno si rimpicciolisce il carattere (fino a 14 px) e poi si scrivono in verticale.
- Etichette dell'asse X: se non ci stanno si rimpicciolisce il carattere, poi si va a capo sullo spazio, poi gli anni diventano '07, '08 (ogni anno resta visibile), infine si ruotano.
- Valori mancanti: `null` nell'elenco; le barre scrivono «n.r.» (non rilevato), le linee si interrompono.
- Griglie #DCDCDC, linee di riferimento tratteggiate nere, testo in Montserrat.

## Le funzioni

| Tipo | Che cosa disegna | Slide del catalogo |
|---|---|---|
| `barre` | barre verticali, una o più serie affiancate, linea di media tratteggiata | 12, 13, 16, 19, 21, 23, 28, 29, 30, 35, 42, 45, 49, 52, 55, 57, 63 |
| `barreH` | barre orizzontali, una serie, etichette lunghe a sinistra | 8, 31, 50, 57, 60 |
| `barreHGruppi` | barre orizzontali raggruppate (vigneto e zona) con una colonna di note a destra | 22 |
| `barreImpilate` | barre verticali a componenti impilate, in valore o in % di una base, totale scritto sopra | 32, 43, 51, 57, 58 |
| `linee` | linee su categorie (mesi, date, anni, settimane), livelli con nome (classi), legenda con il tratteggio | 12, 13, 24, 27, 28, 34, 40, 41, 46, 47 |
| `bolle` | un punto per annata: x, y e grandezza, medie tratteggiate | 11 |
| `giornaliero` | serie giornaliere con soglia, fasi in grigio, periodi, marcatori, trattamenti e pioggia sotto | 14, 15 |
| `dispersione` | punti x-y con retta y = pendenza × x e zona sotto la retta in grigio | 25, 26 |
| `pannelliH` | pannelli di barre orizzontali affiancati con le stesse etichette, una o due serie | 36, 44, 57 |
| `barreHVoci` | barre orizzontali per voce (prodotto, indicatore), ogni voce con la sua scala e la sua unità, una barra per serie (anno), colonna di note | 57 |
| `rameCumulato` | dose cumulata nella stagione a gradini, fascia fra due serie, limite tratteggiato | 56 |
| `fenologia` | date delle fasi per annata su un asse dei mesi | 18 |
| `gantt` | calendario a barre per mese, in HTML | 78 |
| `schemaFilari` | schema di una prova: gruppi di strisce colorate (tesi, testimoni) | 75 |

## Formato delle voci, con esempi

### barre
```js
// fonte: stazione meteo aziendale, 1/04-30/08
gradiGiorno: { tipo: "barre", unita: "Gradi giorno (°C giorno)", max: 2000, passo: 500,
  categorie: ["2024","2025","2026"],
  serie: [ { nome: "Gradi giorno", valori: [1613,1614,1829] } ],
  evidenzia: "2026", media: 1497, mediaEtichetta: "media 1.497",
  legenda: [["2026", V], ["2024-2025", G]] },
```
Più serie: `serie: [{nome:"2026", valori:[...], colore:V}, {nome:"media", valori:[...], colore:G}]`. Colori diversi per categoria: `colori: [G,G,V]` dentro la serie. `decimali` può essere un elenco, uno per categoria. Altri campi: `larghezzaBarra`, `dimValori`, `dimCategorie`, `unitaX`. Una categoria su due righe: `"Rachide disseccato|grappoli colpiti"`.

### barreH
```js
escaVigneti: { tipo: "barreH", unita: "Piante con sintomi (% delle piante osservate)", decimali: 2, suffisso: "%", max: 3,
  etichette: ["Tocai Sibau","Merlot Sibau","Altri vigneti (media)"], valori: [2.82,0.89,0.31], evidenzia: [0] },
```
Colori a scelta riga per riga con `colori: [V,L,G]`; `grassetto: [indici]`, `altezzaRiga` (px), `margineSinistro`.

### barreHGruppi
```js
legnoPotatura: { tipo: "barreHGruppi", unita: "Legno di potatura (g per vite)", max: 2000, passo: 500, titoloNota: "vigoria visiva",
  tipi: { a: { nome: "zona ad alta vigoria", colore: V }, b: { nome: "zona a bassa vigoria", colore: L }, u: { nome: "vigneto senza zone", colore: G } },
  gruppi: [ { nome: "Cantina", righe: [ {zona:"bassa", valore:1235, tipo:"b", nota:"alta"}, {zona:"alta", valore:1104, tipo:"a", nota:"molto alta"} ] } ] },
```

### barreImpilate
```js
escaSintomi: { tipo: "barreImpilate", unita: "Piante con sintomi (%)", suffisso: "%", decimali: 1,
  categorie: ["Orecchio","Fattoi"], base: [202,294],
  componenti: [ {nome:"Colpo apoplettico", colore:N}, {nome:"Tigratura estesa", colore:L} ],
  valori: [ [6,7], [9,7] ] },
```
`valori` ha una riga per categoria e un numero per componente. Con `base` (piante osservate per categoria) i valori diventano percentuali; senza `base` si usano così come sono.

### linee
```js
tmaxMese: { tipo: "linee", unita: "Temperatura massima media (°C)", min: 10, max: 40, passo: 5,
  categorie: ["giu","lug","ago"],
  serie: [ { nome: "media 2007-2025", valori: [27.4,30.3,30.6], colore: G, etichette: true, sotto: true },
           { nome: "2026", valori: [32.1,34.2,35.2], colore: V, etichette: true } ] },
```
Classi al posto dei numeri: `livelli: [{valore:0,nome:"assente"}, ..., {valore:4,nome:"molto severo",forte:true}]`, con `invertito: true` se il valore 0 va in alto. Per serie: `tratteggio: "10 6"`, `spessore`, `punti: false`. Altri campi: `sottoCategorie` (seconda riga sotto l'asse, per esempio il numero di rilievi), `ogni` (scrive un'etichetta ogni N), `sfalsa` (sposta le linee sovrapposte di N px), `annotazioni: [{serie:1, indice:2, testo:"1° volo · 3,3", allinea:"end"}]`, `unitaX`.

### bolle
```js
bolleAnnate: { tipo: "bolle", evidenzia: "2026", medie: true,
  x: { unita: "Pioggia dal 1 aprile al 30 agosto (mm)", min: 0, max: 450, passo: 50 },
  y: { unita: "Temperatura media (°C)", min: 17.5, max: 23, passo: 1 },
  posizioni: { "2008": "sotto", "2013": "sinistra" },
  punti: [ {nome:"2025", x:262, y:20.75, r:61}, {nome:"2026", x:281, y:22.19, r:80} ] },
```
`r` è il valore che dà la grandezza (per esempio i giorni sopra 30 °C). Le medie tratteggiate si calcolano sui punti non evidenziati. Posizione dell'etichetta: sopra (predefinita), `sotto`, `destra`, `sinistra`.

### giornaliero
```js
giornalieroRiferimento: { tipo: "giornaliero", inizio: "2026-03-15", unita: "massima (°C)", min: 5, max: 40, passo: 10,
  soglia: { valore: 35, etichetta: "35 °C" },
  serie: [ { nome: "massima 2022", valori: [/* un valore al giorno */], colore: G, spessore: 2.5 },
           { nome: "massima 2026", valori: [/* ... */], colore: V, spessore: 3.5 } ],
  fasi: [ { da: "2026-05-20", a: "2026-05-31", nome: "fioritura" } ],
  periodi: [ { da: "2026-06-18", a: "2026-06-29", testo: "12 giorni sopra 35 °C", colore: V, livello: 13 } ],
  marcatori: [ { data: "2026-08-29", testo: "vendemmia 2022" } ],
  ondate: { serie: 1, giorni: 3, nome: "ondata di caldo (3 o più giorni sopra 35 °C)" },
  trattamenti: [ { data: "10/04", tipo: "parziale" }, { data: "25/04", tipo: "totale" } ],
  pioggia: { unita: "mm", max: 50, altezza: 96, etichettaDa: 30, serie: [ { nome: "pioggia 2026", valori: [/* ... */], colore: L } ] } },
```
Tutte le serie partono dal giorno `inizio`, un valore al giorno, `null` per i giorni mancanti. Le date si scrivono `"aaaa-mm-gg"` o `"gg/mm"` (anno di `inizio`). `livello` è la quota (in unità dell'asse) della barra del periodo. `altezzaTemp` cambia l'altezza del pannello delle temperature (270 px).

### dispersione
```js
sfeProduzione: { tipo: "dispersione",
  x: { unita: "Produzione stimata (kg per vite)", min: 0, max: 4, passo: 0.5 },
  y: { unita: "SFE (m² per vite)", min: 0, max: 4.5, passo: 0.5 },
  retta: { pendenza: 1, etichetta: "limite 1 m²/kg", zona: "troppa uva per la foglia", posEtichetta: [1.95,1.5], posZona: [3.1,1.0] },
  punti: [ {nome:"Cantina", x:2.49, y:2.795, pos:[14,32,"start"]} ] },
```
`colora: "sotto"` colora in verde i punti sotto la retta e in grigio gli altri. Per punto: `peso` (grandezza, per esempio gli ettari), `etichetta` (testo diverso dal nome), `pos: [dx, dy, "start"|"middle"|"end"]` in px, `pos: false` per non scriverla, `colore`.

### pannelliH
```js
suoloMagnesio: { tipo: "pannelliH", evidenzia: "Fontone", separaUltimo: true,
  etichette: ["Orecchio","Fontone"],
  pannelli: [ { titolo: "Grappoli colpiti", sottotitolo: "% dei grappoli", max: 60, tacche: [0,30,60], decimali: 1, suffisso: "%", colore: G, coloreEvid: V, valori: [46.0,7.7] },
              { titolo: "Magnesio nel suolo", sottotitolo: "scambiabile, mg/kg", max: 250, colore: VELO, coloreEvid: V2, valori: [184,149] } ] },
```
Il `sottotitolo` porta l'unità. Due serie in un pannello: `serie: [{nome:"14 luglio", valori:[...], colore:G, coloreEvid:V2}, {nome:"24-25 agosto", valori:[...], colore:S, coloreEvid:V}]` al posto di `valori`.
Nella scheda 57 (bilancio dei fitosanitari) i pannelli sono trattamenti equivalenti, rame e zolfo per corpo aziendale, con `evidenzia` sui corpi a rischio peronospora.

### barreHVoci
```js
// fonte: trattamenti consigliati 2024-2026; quantità = dose × ettari trattati, divise per la superficie aziendale
fitoQuantita: { tipo: "barreHVoci", w: 900, titoloNota: "totale",
  unita: "Quantità per ettaro aziendale (ogni voce ha la sua scala)",
  serie: [ { nome: "2024", colore: G }, { nome: "2025", colore: S }, { nome: "2026", colore: V } ],
  voci: [ { nome: "Rame metallo", unita: "kg/ha", decimali: 1, valori: [4.5,4.1,2.4], note: ["186 kg","168 kg","100 kg"] },
          { nome: "Olio di arancio", unita: "l/ha", decimali: [1,1,0], valori: [0.25,3.57,0], note: ["10 l","148 l","0 l"] } ] },
```
Una voce per prodotto o indicatore, una barra per serie (di solito gli anni: il più recente in verde scuro, i precedenti in grigio). Ogni voce ha la sua scala (la barra più lunga della voce occupa tutta la larghezza, oppure `max` nella voce), quindi le barre confrontano gli anni dentro la voce, non le voci fra loro: per questo grandezze e unità diverse (kg/ha, l/ha, n°) possono stare nello stesso grafico, con l'unità scritta sotto il nome di ogni voce e `unita` come titolo dell'asse. `note` (una per serie) scrive una colonna a destra, con `titoloNota` in testa: per esempio il totale aziendale. `decimali` può essere un elenco, uno per serie. Altri campi: `altezzaBarra` (20 px), `spazioVoci` (24 px), `margineSinistro`. Al massimo 6-8 voci. Con `valori: []` in tutte le voci disegna la scritta «nessun dato» (scheda 57, confronto prima e dopo la consulenza).

### rameCumulato
```js
rameCumulato: { tipo: "rameCumulato", anno: 2026, da: "1/04", a: "31/07", max: 5, unita: "Rame metallo (kg/ha)",
  limite: { valore: 4, etichetta: "4 kg/ha, media annua consentita" }, fascia: [0, 1],
  serie: [ { nome: "ERSA dose minima", etichetta: "ERSA min", colore: G, decimali: 2, divisore: 1000, interventi: [["17/04",100],["24/04",150]] },
           { nome: "ERSA dose massima", etichetta: "ERSA max", colore: G, decimali: 2, divisore: 1000, interventi: [["17/04",150],["24/04",200]] },
           { nome: "Perleuve, media aziendale", etichetta: "media", colore: L, spessore: 4.5, divisore: 41.4, interventi: [["10/04",1.4]] } ] },
```
Ogni intervento è `[data, dose]`; la dose si divide per `divisore` (1000 per passare da g/ha a kg/ha, gli ettari dell'azienda per passare dai kg totali ai kg/ha). `fascia` colora lo spazio fra due serie (indici).

### fenologia
```js
fenologia: { tipo: "fenologia", da: "15/03", a: "31/08",
  fasi: ["Germogliamento","Fioritura","Invaiatura"],
  annate: [ { nome: "2026", date: ["3/04","27/05","2/08"], colore: V },
            { nome: "media ultimi 10 anni", date: ["18/04","7/06","12/08"], colore: G } ] },
```
La prima annata è quella in evidenza: punto più grande e data scritta.

### gantt
```js
calendario: { tipo: "gantt", mesi: ["gen","feb","mar"],
  tipi: { "": "operazione aziendale", "lime": "prova sperimentale", "chiara": "rilievi e misure" },
  righe: [ { op: "Potatura, degemmatura, Trichoderma", periodi: [[1,3]], tipo: "" },
           { op: "Censimento fallanze", periodi: [[1,1],[3,3]], tipo: "chiara" } ] },
```
I mesi possono partire da qualunque mese (per esempio da ottobre a settembre); `periodi` conta da 1 sul primo mese dell'elenco. Al massimo 13-14 righe. `larghezzaOperazioni` (px, predefinita 470).

### schemaFilari
```js
schemaProva: { tipo: "schemaFilari",
  gruppi: [ { nome: "Replica 1", strisce: [ {nome:"Testimone", colore:G}, {nome:"A macchina", colore:V} ] },
            { nome: "Replica 2 + Bactoforce", evidenzia: true, strisce: [ {nome:"Testimone", colore:G}, {nome:"A macchina", colore:V} ] } ],
  note: ["ogni striscia: uno o più filari interi, contigui"] },
```
Senza `nome` nelle strisce lo schema diventa a filari stretti (per esempio 9 filari per vigneto con 3 testimoni grigi: `strisce: [{colore:V}, {colore:V}, {colore:G}, ...]`).

## Classi CSS del modello

Struttura: `slide`, `racconto`, `passaggio`, `con-foto`, `copertina-foto`, `sfondo`, `testa` (la scrive lo script), `sezione`, `sotto`, `corpo`, `colonna`, `piede`, `fonte`, `num`, `nota`.
Contenuti: `riquadri`, `riquadro`, `etichetta`, `kpi-griglia`, `kpi` (con `n`, `l`, `c`), `grafico`, `legenda`, `foto`, `foto segnaposto`, `tab` (`stretta`, `amp`, `fallanze`), `esito` (`si`, `forse`, `no`, `nd`), `cerchi`, `punti`, `crono`, `tappa`, `flusso`, `passo`, `fonti-lista`, `glossario`, `forte`, `minore`, `compatto`.
Attributi delle slide: `data-scheda` (numero del catalogo), `data-esempio` (dati di esempio da sostituire), `data-appendice` (slide senza numero). Attributo `data-report` (`titolo`, `copertina`): testo scritto da `REPORT`.
