# Proposta per Giovanni: Mappe secondo le linee guida del 16/12 (task #513)

Fonte: RIASSUNTO.md, trascrizione.txt, telefonata-15-12.md, prototipo-matrici-satta.html (il modello per le matrici).
Regola di Giovanni: **prima la proposta, poi il codice**. Qui c'è cosa faremmo; si costruisce solo dopo il suo sì.

**Bozza da cliccare** (dati inventati, non salva niente): anteprima → `/bozze/linee-guida-giovanni/index.html`
(https://prova-mappe.37-27-212-47.sslip.io/bozze/linee-guida-giovanni/index.html). Cinque schede, una per pezzo (A–E).

## Già corretto subito (errori segnalati da Giovanni, in rilascio)
- Slide 23 «Vigoria negli anni»: ora è la **colonna impilata per classi e anni** (8 classi, colori della mappa, % dei vigneti
  valutati ogni anno, numero di vigneti sotto l'anno). Prima mostrava solo bassa/molto bassa.
- Etichette delle medie (slide 10–13): «media delle temperature **medie** giornaliere» (slide 11, asse e testo), «media
  delle temperature **massime**» (slide 12 e agosto della 10), «gradi giorno sulle temperature medie giornaliere», «media
  delle annate AAAA-AAAA» al posto di «media AAAA-AAAA».
- Slide 12: colonne dei gradi giorno sulle **ultime 15 annate** (con lo storico dal 1984 anni e valori erano illeggibili); la
  media tratteggiata resta su tutte le annate.
- Testi sovrapposti: se il corpo di una slide non ci sta (testo sulla fonte o fuori dalla slide) Mappe lo rimpicciolisce a
  passi del 5% fino al 70%; i numeri grandi dei riquadri scendono di carattere se escono dal riquadro.

## A. Controllo dell'indice a matrici (sostituisce tabella + pannello di oggi)
Pagina «Analisi e controllo dell'indice», solo interni come oggi. In alto la vista d'insieme (completi / incompleti /
estirpati, sottoselezione dei vigneti), poi **una matrice per parametro**: righe = vigneti, celle colorate come sulla mappa,
clic sulla cella = il rilievo. Le correzioni vanno nell'**archivio provvisorio** (#511), con chi e perché; mai nel 4g.
- **Stress idrico**: colonne = settimane della stagione, cella = classe rilevata; settimana di vendemmia segnata. Tasto
  **«completa fino alla vendemmia»**: il modello (AWC del suolo, rilievi, piogge, anni precedenti, irriguo sì/no) riempie le
  settimane vuote; celle simulate tratteggiate e scritte nel report come «simulate, da confermare con l'azienda». Cambiando
  una cella il modello riparte da lì.
- **Vigoria**: colonne = anni; il 2026 marcato «senza legno di potatura» (provvisorio). Anomalie cerchiate con la proposta
  (es. sempre 7 e nel 2026 3 su un solo vigneto → proposta 7): **accetta / rifiuta / modifica**.
- **Sanità**: andamento fino alla pre-vendemmia (dato vero per le slide delle malattie) + colonna **pulizia in vendemmia**
  (% di uva malata lasciata in campo, si applica a più vigneti insieme) → sanità per l'indice (80 con pulizia 90% → 98).
- **Produzione**: stima, BBCH 89, data di vendemmia, uva in cantina, **vendemmia a macchina** sì/no (+10%, modificabile fino
  a 18%), **selezione** % (la quota buttata a terra si riaggiunge), **fallanze** verdi (2026 e osservazioni sufficienti) o
  rosse (vecchie, «fallanza vecchia di 3 anni» passando sopra), **cronaca** del calcolo («1,6 in cantina +10% macchina +20%
  selezione → 2,1 kg/vite in pianta»), spunta **certificato**.
- **Morfologia**: anni passati in colonna; il 2026 mancante proposto dalla mediana, da confermare.
- **SFE**: prime colonne gli anni prima, poi le settimane con le misure; allerta se nessuna misura negli ultimi 30 giorni
  prima della vendemmia, con un valore proposto (stagione, vigneti vicini, anni prima) da accettare.
- **SFE/kg**: tutti gli anni di tutti i vigneti; il 2026 si ricalcola da SFE e produzione corrette. Righe compattabili.
- **Conferma per parametro** e in fondo «ho controllato tutti i dati: usali per l'indice 2026».
Riusa: doppio calcolo e correzioni di `ControlloIndice`, avvisi di `QualitaIndice`, vendemmie caricate, archivio #511.

## B. Prepara del report 2.0 a capitoli
- Sotto-tab per **capitolo** (Apertura, Meteo, Fenologia, Vigoria, Stato idrico, Produzione, Sanità, Difesa, Indice Bigot):
  verde pieno = dentro, grigio = fuori, con «n dentro / totale». Un clic toglie o rimette **tutto il capitolo**; dentro, le
  singole slide con il loro interruttore.
- Sotto la slide scelta **solo le cose strane** (record, dati mancanti, ripieghi, anomalie del controllo), non le tabelle
  intere; le righe grezze restano a un clic (Excel di oggi).

## C. Modificare la slide parlando
- Di fianco alla slide una **chat con Claude su quella slide**: «scrivi media delle massime», «il 2019 è sbagliato, togli quel
  vigneto», «ingrandisci gli anni sull'asse». Claude propone la modifica (testo, dati del grafico, caratteri), il consulente
  **tiene o annulla**; ogni modifica è salvata con chi l'ha chiesta e si può tornare indietro.
- Resta la **modifica a mano** del testo (tasto, o «E» come oggi).
- Claude non cambia i numeri dei dati in silenzio: una correzione di un dato passa dall'archivio (A) e si vede lì.
- Serve una chiave dell'API di Claude per Mappe (file in `~/segreti`, la mette il proprietario) e un tetto di spesa.

## D. Meteo con due periodi di confronto
- Al posto del 30/08 fisso, **due periodi per azienda** (di solito bianchi e rossi; Etna 15/10, Presti e Pegni 15/08), scelti
  nel Prepara; la slide «L'annata in numeri» esce **una volta per periodo** (10 e 10 bis), e così le altre slide del clima
  che dipendono dal periodo. In seguito anche per singolo vigneto/vino.
- **Tabelle per fase** come il «Commento meteo» di Giovanni (annate in riga dal 1984, colorati solo i valori fuori dal 10%).
  Il «Commento meteo» di Jan **non si rifà**: si collega (link dalla scheda Meteo del Prepara, dati pubblicati letti dal
  report, come per l'indice). Da chiarire con Jan come leggere i suoi dati (API o file pubblicato) e collegare tutte le aziende.

## E. Eventi estremi precaricati
- Dai dati: **grandine** (rilievi danni), **gelate** (minima sotto soglia dopo il germogliamento), **piogge intense** (mm in un
  giorno), **ondate di calore** (giorni di fila ≥ 35 °C), **siccità** (giorni senza pioggia, % sullo storico). Il consulente
  tiene / scarta / modifica e aggiunge quello che i dati non vedono. Soglie da decidere con Giovanni.

## Stima (giorni di lavoro dell'agente, con anteprime frequenti per Giovanni)
| Pezzo | Giorni |
|---|---|
| A. Matrici: insieme, vigoria, sanità, produzione, morfologia, SFE, SFE/kg, conferme | 5–6 |
| A. Stress idrico con «completa fino alla vendemmia» (modello in tempo reale) | 2–3 |
| B. Prepara a capitoli + «cose strane» | 2–3 |
| C. Chat sulla slide con Claude + modifica a mano | 3–4 |
| D. Due periodi (slide 10–16 replicate) | 2 |
| D. Collegamento al «Commento meteo» di Jan (dipende da come espone i dati) | 1–2 |
| E. Eventi estremi precaricati | 1,5–2 |
| **Totale** | **17–22** |
Ordine proposto: A (serve per Satta e per l'indice) → B → D → E → C.

## Domande per Giovanni
1. Matrici: l'ordine dei parametri e le colonne della bozza vanno bene? Il meteo va prima o dopo i parametri?
2. Sanità: «pulizia in vendemmia» = % dell'uva malata lasciata in campo, e sanità per l'indice = pre-vendemmia + quella quota
   (80 → 98 con 90%)?
3. Produzione: +10% di perdita a macchina come predefinito per tutte le aziende? Chi può spuntare «certificato»?
4. Stress idrico simulato: va bene che entri nell'indice dopo la conferma, segnato «simulato» nelle slide?
5. Eventi estremi: soglie (gelata sotto −1 °C dopo BBCH 09? pioggia oltre 40 mm/giorno? 3 giorni ≥ 35 °C?).
6. Due periodi: bastano due date per azienda, o servono già per vigneto/vino?
7. Chat: quali modifiche può fare Claude da solo (testi e aspetto del grafico) e quali solo passando dal controllo (dati)?
