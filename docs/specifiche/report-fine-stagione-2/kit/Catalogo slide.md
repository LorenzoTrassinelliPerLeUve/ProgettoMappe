# Catalogo delle slide

Il catalogo elenca tutte le slide possibili di un report di fine stagione, nell'ordine del filo logico. Il modello `05 - Motore/modello-report.html` le contiene tutte, ognuna con l'attributo `data-scheda="N"` uguale al numero di questo catalogo.

**Come si usa**
- **B** = base: c'è quasi sempre. **O** = opzionale: si tiene se ci sono i dati e serve alla storia dell'azienda.
- Le slide marcate «ripetibile» si duplicano (una per prova, una per vigneto, una per malattia).
- Claude propone la scaletta scegliendo da qui in base ai dati trovati; il consulente approva, toglie, aggiunge. Una slide B si toglie solo con l'accordo del consulente.
- Si possono creare slide nuove fuori dal catalogo: si copia il tipo di slide più vicino e si rispettano le regole. Se una slide nuova si rivela utile, va segnalata a chi cura il kit perché entri nel catalogo.
- «Esempio» rimanda alle slide dei report in `06 - Esempi/` (S = Soldera Case Basse 2026, Z = Le Vigne di Zamò 2026, con il numero della slide).

I report di riferimento hanno 33 (Soldera) e 32 (Zamò) slide. Un report completo per un'azienda con molti dati può superare le 45 slide; per un'azienda con pochi dati ne bastano 20-25.

## A. Il punto di partenza

| N | Slide | Tipo | Che cosa mostra | Dati necessari | Si toglie se | Esempio |
|---|---|---|---|---|---|---|
| 1 | Copertina | B | azienda, luogo, mese, titolo, sottotitolo su foto | foto nitida scelta dal consulente | mai | S1, Z1 |
| 2 | Chi è Perleuve | O | squadra, metodo, Giovanni Bigot | testi verificati del modello | cliente che già conosce Perleuve | modello |
| 3 | Perché l'azienda ci ha chiamato | B | situazione, problemi, che cosa voleva l'azienda; mappe | richiesta di consulenza, prima visita | cliente storico, se il consulente lo decide (in Z manca) | S2 |
| 4 | Gli obiettivi concordati | B | gli obiettivi della stagione, numerati | report della visita in cui sono stati fissati | obiettivi mai formalizzati: si chiede al consulente | S3 |
| 5 | L'azienda in sintesi | B | superficie totale, numero di vigneti e di vigne, numero di varietà e % della superficie per varietà, giacitura (pianura, collina, terrazzi), quota media, esposizione prevalente, età media pesata sugli ettari, impianto più vecchio, classi di età, densità e forma di allevamento prevalenti; mappa | anagrafica vigneti (anno di impianto, sesto, forma, giacitura), mappa; quota, pendenza ed esposizione dalle schede dei vigneti sul portale 4Grapes (Vigneti, scheda di ogni vigneto) | mai: è la slide di contesto (Marco, 20/11/2026) | Sgubin 2026 |
| 6 | Zone omogenee: suoli e NDVI | O | le zone con cui si leggono i dati | mappe dei suoli, NDVI | nessuna mappa | S3 (mappe) |
| 7 | Le tappe della consulenza | B | cronologia di visite, report, formazione; riquadri con i totali | elenco visite e documenti consegnati | mai | S4 |
| 8 | I rilievi della stagione | B | numero di rilievi, vigneti, tipi; barre per tipo | export rilievi 4Grapes | nessun rilievo 4Grapes | S5, Z2 |

## B. Osservare: l'annata

| N | Slide | Tipo | Che cosa mostra | Dati necessari | Si toglie se | Esempio |
|---|---|---|---|---|---|---|
| 9 | Passaggio di sezione | B | numero e titolo della sezione | nessuno | mai | S6, Z3 |
| 10 | L'annata in numeri | B | 6 KPI scelti in base ai punti salienti dell'annata, non fissi (per esempio gradi giorno, giorni oltre 35 °C, notti oltre 20 °C, massima di agosto, pioggia, grandine) | meteo giornaliero della stagione e media storica | nessun dato meteo; numeri già mostrati nelle slide vicine | S7, Z4 |
| 11 | La stagione a confronto con le annate precedenti | B | bolle delle annate | serie storica di almeno 5 annate | serie troppo corta | S8 |
| 12 | Gradi giorno per annata e massime mensili | B | barre per anno e per mese | serie storica | serie troppo corta | S10, Z6 |
| 13 | Temperature e piogge mese per mese | O | stagione contro media | meteo mensile | ridondante con la 12 | Z5 |
| 14 | Andamento giornaliero contro un'annata di riferimento | B | massime e pioggia giorno per giorno, fasi fenologiche | meteo giornaliero di due annate, date delle fasi | manca l'annata di riferimento | S9 |
| 15 | Andamento giornaliero con piogge e trattamenti | O | quando ha piovuto e quando si è trattato | meteo giornaliero, date dei trattamenti | difesa non seguita da Perleuve | Z8 |
| 16 | Giornate calde e notti calde per mese | O | barre per mese | meteo giornaliero | estate nella norma | Z7 |
| 17 | Eventi estremi | O | grandine, gelate, alluvioni: quando, dove, danni | report di visita, foto | nessun evento | modello |
| 18 | Fenologia | O | date delle fasi contro gli anni precedenti | date BBCH di più anni | una sola annata | modello |
| 19 | Bilancio idrico e irrigazione | O | pioggia, ET0, restituzioni irrigue | ET0, volumi irrigui | vigneti non irrigui | modello |

## C. Osservare: il vigneto

| N | Slide | Tipo | Che cosa mostra | Dati necessari | Si toglie se | Esempio |
|---|---|---|---|---|---|---|
| 20 | Passaggio | B | sezione | nessuno | mai | Z9 |
| 21 | Vigoria visiva per vigneto | B | classi di vigoria per vigneto | rilievi vigoria 4Grapes | c'è già la 22 o la 24 | modello |
| 22 | Legno di potatura per vigneto e zona | O | peso del legno per vite e vigoria di luglio | pesate del legno, zone | legno non pesato | S12 |
| 23 | Vigoria negli anni | O | quota di vigneti a vigoria bassa per anno | export rilievi di più anni | una sola annata | Z11 |
| 24 | I vigneti che sono ripartiti | O | vigoria per vigneto negli anni: effetto della concimazione | export rilievi di più anni | nessuna concimazione mirata | Z12 |
| 25 | Equilibrio vegeto-produttivo | B | SFE contro produzione per vite, limite 1 m²/kg, tabella per zona | rilievi SFE e produzione, solo piante adulte | SFE non rilevata | S13 |
| 26 | SFE e produzione per varietà | O | stessa cosa raggruppata per varietà | come la 25 | una sola varietà | Z13 |
| 27 | Stato idrico nella stagione | B | linee per vigneto sulle classi di stress | rilievi stato idrico per date | stato idrico non rilevato | S14 |
| 28 | Stato idrico contro le annate precedenti | O | media di luglio e agosto per anno | export di più anni | una sola annata | Z10 |
| 29 | Stima di produzione contro vendemmia | O | scarto fra stima e reale per vigneto | stime e quintali vendemmiati | manca il dato reale | modello |
| 30 | Produzione per ettaro | O | q/ha per vigneto e annata | quintali per vigneto | dato non fornito dall'azienda | modello |
| 31 | Indice Bigot: i vigneti migliori | B | i vigneti con l'indice più alto | file Indice Bigot | indice non calcolato | Z14 |
| 32 | Indice Bigot: le componenti | O | quali parametri pesano di più | file Indice Bigot con le componenti | come la 31 | modello |
| 33 | Maturazione in numeri | O | 4 KPI: invaiatura, vendemmia, acidità, pH | analisi delle uve dell'azienda o del laboratorio | nessuna analisi | S11 |
| 34 | Curve di maturazione | O | zuccheri, acidità, pH per data e vigneto | prelievi di maturazione | c'è una relazione dedicata | modello |
| 35 | Analisi della linfa e stato nutrizionale | O | elementi nella linfa per data e vigneto | analisi della linfa | nessuna analisi | modello |
| 36 | Suolo e legami con i rilievi | O | un dato del suolo messo accanto a un rilievo | analisi del suolo per vigneto | nessuna domanda da verificare | S16 (magnesio) |
| 37 | Fallanze e piante in allevamento | O | tabella per vigneto con barretta; ettari vuoti e loro % sulla superficie | conteggi delle fallanze | nessun conteggio | S18 |

**Il mal dell'esca va subito dopo le fallanze** (Marco, 20/11/2026): le slide 49-52 si spostano qui, dopo la 37, e non stanno nella sezione sanità. Le piante con esca sono di fatto improduttive: si sommano alle fallanze nella **superficie improduttiva** (ettari e % della superficie), che va in evidenza nella slide dell'esca e nel piano rimpiazzi.

## D. Osservare: la sanità

| N | Slide | Tipo | Che cosa mostra | Dati necessari | Si toglie se | Esempio |
|---|---|---|---|---|---|---|
| 38 | Passaggio | B | sezione | nessuno | mai | Z18 (esca) |
| 39 | Quadro sanitario della stagione | B | un riquadro per malattia: pressione, esito | rilievi sanitari, report di visita | mai | S15, Z16 |
| 40 | Peronospora | O | infezioni, diffusione, intensità per vigneto | rilievi peronospora | annata senza peronospora | modello |
| 41 | Oidio | O | come la 40 | rilievi oidio | annata senza oidio | modello |
| 42 | Botrite e marciume acido | O | diffusione e intensità per vigneto | rilievi alla vendemmia | annata senza marciumi | modello |
| 43 | Sanità dei grappoli alla vendemmia | B | grappoli sani e colpiti per vigneto | rilievi pre-vendemmia | nessun rilievo | Z15 |
| 44 | Disseccamento del rachide | O | diffusione e intensità per vigneto e data | rilievi rachide | problema assente | S16 |
| 45 | Scottature e appassimento | O | grappoli colpiti per vigneto | rilievi di luglio e agosto | estate senza danni | modello |
| 46 | Tignole | O | catture per settimana, danni, confusione | trappole, rilievi nidi | nessun monitoraggio | Z17 |
| 47 | Scaphoideus e flavescenza dorata | O | catture, piante sintomatiche, trattamenti obbligatori | monitoraggio, censimento | zona indenne | modello |
| 48 | Altri parassiti | O | acari, cocciniglie, Popillia o altri | rilievi | nessun caso | modello |
| 49 | Mal dell'esca: serie storica (si mette dopo la 37) | B se c'è il censimento | % aziendale di piante con sintomi per anno | censimenti di luglio di più anni | nessun censimento | Z19 |
| 50 | Esca: i vigneti più colpiti | O | % per vigneto | censimento della stagione | censimento solo aziendale | Z20 |
| 51 | Esca: sintomi per tipo | O | forma cronica e colpo apoplettico per vigneto | censimento per tipo di sintomo | dato non disponibile | S17 |
| 52 | Esca per corpo o zona negli anni | O | barre raggruppate per anno | censimenti per corpo | una sola annata | Z21 |

## E. Difesa e input della stagione

| N | Slide | Tipo | Che cosa mostra | Dati necessari | Si toglie se | Esempio |
|---|---|---|---|---|---|---|
| 53 | Passaggio | O | sezione | nessuno | sezione corta | Z22 |
| 54 | La strategia di difesa | B | sequenza degli interventi, prodotti, intervalli | elenco trattamenti | difesa non seguita da Perleuve | Z24 |
| 55 | Rame metallo per ettaro negli anni | B per il biologico | media aziendale e vigneto più trattato, per anno | trattamenti con dosi ed ettari di più anni | azienda che non usa rame | Z23 |
| 56 | Rame: bollettini regionali e limite di legge | O | cumulato della stagione contro avvisi regionali; 28 kg/ha in 7 anni | bollettini regionali | bollettini non disponibili | Z25 |
| 57 | Bilancio dei fitosanitari (serie di cinque slide; si tengono quelle che i dati permettono) | B se Perleuve segue la difesa | scopo: mostrare che la difesa è mirata. 1) interventi per anno e per bersaglio; 2) trattamenti mirati: interventi contro equivalenti a tutta la superficie, superficie trattata per intervento; 3) interventi per vigneto o corpo; 4) quantità per prodotto o sostanza attiva per anno, in kg o l per ettaro aziendale; 5) confronto con il protocollo aziendale prima della consulenza, con la pressione delle annate | trattamenti con dosi ed ettari di almeno due anni; per la 3, i vigneti di ogni intervento; per la 5, il quaderno di campagna degli anni prima della consulenza, meteo e avvisi regionali | difesa non seguita, un solo anno di dati | modello (dati Zamò 2024-2026; la 5 senza dati) |
| 58 | Concimazioni eseguite | O | unità di N, P, K, Mg per vigneto | piano e registro concimazioni | nessuna concimazione | modello |
| 59 | Gestione del suolo eseguita | O | inerbimenti, sovesci, lavorazioni per vigneto | registro operazioni | nessun cambiamento | modello |
| 60 | Ore e costi delle operazioni | O | ore per operazione e per ettaro | consuntivo ore dell'azienda | dato non fornito | modello |

## F. Le prove in campo

| N | Slide | Tipo | Che cosa mostra | Dati necessari | Si toglie se | Esempio |
|---|---|---|---|---|---|---|
| 61 | Passaggio | B se ci sono prove | sezione e numero di prove | nessuno | nessuna prova | S19 |
| 62 | Quadro delle prove | B | tabella: prova, dove, che cosa abbiamo visto, esito | diario e analisi delle prove | nessuna prova | S20 |
| 63 | Scheda di una prova (ripetibile) | B per le prove principali | tesi contro testimone, risultato a parole, «Per l'anno prossimo» | dati per tesi e replica, test statistico | prova non valutabile | S21, S22 |
| 64 | Prova come diagnosi, ipotesi, risultato | O | flusso in tre passi e decisione | report di visita, analisi | prova semplice | S23 |

## G. Dedurre

| N | Slide | Tipo | Che cosa mostra | Dati necessari | Si toglie se | Esempio |
|---|---|---|---|---|---|---|
| 65 | Gli obiettivi concordati: raggiunti? | B | tabella obiettivo, indicatore, risultato, stato | obiettivi della slide 4 e dati della stagione | obiettivi mai fissati | modello |
| 66 | Le conclusioni della stagione | B | 4-6 conclusioni numerate, una per parte del piano | sintesi di tutto il report | mai | S24 |
| 67 | Punti di forza e cose da migliorare | O | due colonne | questionario di fine stagione, colloquio | questionario non compilato | modello |

## H. Il piano della stagione successiva

| N | Slide | Tipo | Che cosa mostra | Dati necessari | Si toglie se | Esempio |
|---|---|---|---|---|---|---|
| 68 | Passaggio con foto | B | titolo del piano | foto | mai | S25, Z26 |
| 69 | Potatura | O | tecniche da inserire nelle procedure | decisioni del consulente | nessun cambiamento | S26 |
| 70 | Rimpiazzi e fallanze | O | procedura passo per passo | decisioni del consulente | nessun rimpiazzo | S27 |
| 71 | Difesa | B | strategia e prodotti, zone focolaio | decisioni del consulente | difesa non seguita | Z27 |
| 72 | Concimazione e nutrizione | B | piano per zona e classe d'età | piano di concimazione | nessuna concimazione | Z28 |
| 73 | Suolo e sostanza organica | O | inerbimenti, sovesci, compost, lavorazioni | decisioni del consulente | coperta dalla 72 | S30, Z28 |
| 74 | Gestione della chioma | O | defogliatura, cimature, diradamenti | decisioni del consulente | nessun cambiamento | Z27 |
| 75 | Nuova prova (ripetibile) | O | obiettivo, tesi, schema dei filari, rilievi | protocollo concordato | nessuna prova nuova | S28, S29 |
| 76 | Monitoraggio | O | quali rilievi, quando, chi | piano dei rilievi | coperto dal calendario | S30 |
| 77 | Strutture e investimenti | O | reti, irrigazione, nuovi impianti | decisioni dell'azienda | nessun progetto | Z29 |
| 78 | Calendario delle operazioni | B | Gantt per mese | piano lavori | mai | S31, Z30 |
| 79 | Le priorità | B | 4-6 priorità numerate su foto | decisioni del consulente | ripete le slide del piano e il calendario (Sgubin 2026) | S32, Z31 |
| 80 | Prossime visite e collaborazione | O | date e temi delle visite | accordo con l'azienda | non ancora definito | modello |

## I. Appendice

| N | Slide | Tipo | Che cosa mostra | Dati necessari | Si toglie se | Esempio |
|---|---|---|---|---|---|---|
| 81 | Fonti dei dati | B | elenco completo delle fonti | foglio Fonti | mai | S33, Z32 |
| 82 | Glossario | O | SFE, Indice Bigot, BBCH, gradi giorno | definizioni verificate | cliente esperto | modello |
| 83 | Come sono stati fatti i rilievi | O | metodi e strumenti | protocolli di rilievo | non richiesto | modello |

## Scalette reali dei due report di riferimento

**Soldera Case Basse 2026** (33 slide, cliente dal 2025, molte prove): 1, 3, 4, 7, 8, 9, 10, 11, 14, 12, 33, 22, 25, 27, 39, 44 con 36, 51, 37, 61, 62, 63, 63, 64, 66, 68, 69, 70, 75, 75, 73 con 76, 78, 79, 81.

**Le Vigne di Zamò 2026** (32 slide, cliente dal 2023, biologico, tema rame ed esca): 1, 8, 9, 10, 13, 12, 16, 15, 20, 28, 23, 24, 26, 31, 43, 39, 46, 38, 49, 50, 52, 53, 55, 54, 56, 68, 71 con 74, 72 con 73, 77, 78, 79, 81.

Le due scalette mostrano che il filo è lo stesso ma il peso delle sezioni cambia con l'azienda: a Soldera le prove, a Zamò il clima, l'esca e il rame.
