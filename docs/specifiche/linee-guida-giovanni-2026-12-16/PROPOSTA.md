# Proposta per Giovanni: Mappe secondo le linee guida del 16/12 (task #513)

Fonte: RIASSUNTO.md, trascrizione.txt, telefonata-15-12.md, prototipo-matrici-satta.html **versione 3** (con
prototipo-dati-satta.json) e FEEDBACK-PROTOTIPO-V2.md. Decisione del proprietario (16/12 14:32): «se la proposta di Mappe
rispetta la versione 3 dell'artefatto, iniziamola». Ordine: A → B → D → E → C; a ogni pezzo anteprima, schermate, rilascio.

## Dopo la riunione del 17/12 con Giovanni: le voci 12-33 per Mappe (RICHIESTE-GIOVANNI.md)
Giudizio: la pagina di controllo va bene; il report 2.0 va rifatto in buona parte, come un percorso «detto, fatto, ottenuto».
Regole di Giovanni che valgono ovunque nel report: vigna e azienda a **media pesata sugli ettari**; sanità = solo grappolo, intensità
per causa, la selezione toglie una quota del danno; sotto-vigneto mancante = complementare del vigneto.

**Fatto subito (17/12, in rilascio con stampa di prova)**
- n. 32 Indice Bigot: media aziendale di nuovo **pesata sugli ettari**, con le due annate prima nel riquadro.
- n. 21 slide «vigoria visiva per vigneto» tolta dalla proposta del report (si può rimettere dal Prepara).
- n. 3 asterischi delle fallanze con le soglie di Giovanni (*** ≥ 10% dei ceppi, ** ≥ 5%, * ≥ 1%, sotto niente), nella pagina e
  nella slide delle piante mancanti.

**Ordine proposto, un rilascio per gruppo con stampa di prova**
| Gruppo | Voci | Cosa | Giorni |
|---|---|---|---|
| 1 Meteo | 12, 14, 15, 16, 17, 18 (13 come variante) | annata in numeri e «stagione a confronto» per bianchi e per rossi dalle date dell'azienda; medie 10 e 30 anni e gradi giorno base 10 sulle medie; andamento giornaliero marzo-settembre con soglie 30/35/40 °C colorate, bande delle fasi 2026 con il 2025 e la media 10 anni (così la slide 18 può uscire), piogge con linee a 5 e 10 mm e somma del mese; la schermata spezzata bianchi/rossi (13) come variante | 4-5 |
| 2 Sanità come percorso | 23, 24, 25, 26, 27, 33 | pressione di peronospora e oidio per settimana (azienda, vigna, vigneto migliore e peggiore, anni prima) al posto del quadro sanitario; diffusione finale con il contesto; sanità dei grappoli con tutte le cause dell'indice più tignole e cocciniglia (barre 2026, 2025, media); linea di difesa e trattamenti come triangolini sul termopluviometrico (pieno = tutta la superficie, vuoto = parte); piano contro fatto | 8-10 |
| 3 Ecotossicologia | 28 | prodotti per sostanza attiva, classe di rischio PPDB, applicazioni e quantità per anno, persistenza stagionale | 3 |
| 4 Vigoria ed equilibrio | 19, 20, 22 | legno di potatura a colori; equilibrio vegeto-produttivo per bianchi e rossi con le fasce obiettivo, i vigneti buoni in evidenza, KPI per classi di SFE/kg e nomi leggibili; piano di nutrizione descrittivo (i fogliari qui, non nella difesa) e commento dei vigneti ripartiti | 4-5 |
| 5 Indice e obiettivi | 32, obiettivi R6 | una slide per parametro con i dati corretti e gli anni prima per vigneto; obiettivi per vigneto nella pagina (come il prototipo v18) e nel report fascia dell'obiettivo sui grafici e «n parametri in linea su 9» | 4-5 |
| 6 Produzione e programmazione | 29, 30, 31 | tabella delle potature (priorità, gemme); programmazione 2026 (gestione del suolo per vigneto L/S/C/TR2, rinnovi, sovesci); costi delle operazioni (slide 60) e concimazioni eseguite (slide 58) dai dati caricati | 4-5 |
| **Totale** | | | **27-33** |

Il pezzo G (assistente dentro Mappe) parte dopo questi gruppi.

**Cosa serve da fuori**
- Trattamenti reali 2024-2026 di Satta nel 4g (registri mandati dal proprietario, import del dba): servono al gruppo 2.
- Foto dei rilievi (n. 24, 43): servono le chiavi Azure di ForGrapes (n. 35).
- PPDB (n. 28): da dove leggere classi di rischio e persistenze (file o servizio, con la licenza).
- Fasce SFE/kg da confermare (n. 42: bianchi 1,5-2, rossi 1,4-1,6?) e soglie di colore delle fallanze (n. 41: 3% e 7%).
- Potature, programmazione, costi, concimazioni eseguite: nell'archivio provvisorio (una riga per voce, come proposto per il
  consuntivo) o come documenti in Bacca per le parti in parole.
- Obiettivi scritti nel prototipo: sì, con PUT su `api/indice-bigot/obiettivi`, anche a livello di vigneto.

## Aggiornamento 16/12 pomeriggio: il report «alla Giovanni» (REPORT-COME-GIOVANNI.md)
Ordine deciso dal proprietario: A matrici → B capitoli + punti 1, 2, 4, 5 → C chat sulla slide → D meteo → E eventi estremi.
Fatto il 16/12 (prima versione, in anteprima, rilascio chiesto a ogni tappa):
| Punto | Stato | Resta da fare (giorni) |
|---|---|---|
| A matrici per parametro, sotto-vigneti, meteo per fase | fatto | conferma finale «metti tutto nel report» che porta le correzioni nell'indice (1–2); date delle fasi modificabili, irriguo, AWC, scottature con data (1–2) |
| 1 esce già fatto | tasto «Scrivi tutti i testi»: Claude scrive i commenti di ogni slide automatica dai suoi dati; le slide senza dati restano fuori con il motivo | partire da solo dopo la conferma delle matrici, prompt della skill del kit di Marco, testi da Bacca (1–2) |
| 2 lettura a sfoglio con pallini | pannello «Slide da guardare»: verde/giallo/rosso per slide, filtro «solo da guardare», clic = vai alla slide | miniature delle slide (1) |
| 3 correggere parlando | testi e aspetto dei grafici (caratteri, asse, dimensioni, togli un'annata), ogni modifica con «Annulla» | richieste sui dati che passano dall'archivio con il motivo, dettatura (2) |
| 4 capitoli | fatto (Prepara) | capitoli anche dentro il report a sfoglio (0,5) |
| 5 solo le cose strane | fatto (Prepara e pannello) | record e posizioni («agosto 4° più caldo su 43») per le slide del clima (1) |
| 6 ricostruiti segnati | nella fonte delle slide dell'indice con correzioni, anche nel PDF e per il cliente | segnare anche lo stress idrico simulato e i meteo presi da altri vigneti (0,5) |
| C chat · D due periodi · E eventi estremi | fatti | soglie degli eventi da decidere con Giovanni |
Stima di quello che resta: **8–11 giorni**. La chat (1 e 3) si accende con la chiave di Claude in un file (vedi la task).

## Cosa è cambiato rispetto alla prima stesura (allineamento alla versione 3)
Il pezzo A **non** è più la bozza a dati inventati: Mappe fa **come la versione 3** (stesse schede, stesse regole), con i
dati di Mappe e le correzioni nell'archivio provvisorio #511. Punto per punto:
1. **Schede**: Quadro d'insieme, Stress idrico, Sanità, Produzione, Vigoria, SFE, SFE/kg, Morfologia, Meteo, Conferma
   (prima: Insieme, Stress, Vigoria, Sanità, Produzione, Morfologia, SFE, SFE/kg, «Usa per l'indice»; il Meteo entra qui).
2. **Filtri**: «seleziona tutti» e poi togli i singoli; filtro per vitigno separato dalla spunta per vigneto; solo i
   selezionati; righe compatte.
3. **Vigna → vigneto → sotto-vigneto**: righe raggruppate per vigna con una riga «media vigna» in fondo; sigla «sub» sul
   vigneto, clic → righe dei sotto-vigneti con rilievi, stessi dati e Indice Bigot ricalcolato per sotto-vigneto, chiudibili.
4. **Anni prima uno per uno** (ultimi 10 con dati, i più vecchi in una media), corsivi e più piccoli, doppia linea prima
   dell'anno in corso; mai una mediana sola.
5. **Stress idrico**: «entra nell'indice» = la classe più alta fino alla vendemmia, come il DB (senza correzioni coincide con
   «nel DB»); dopo la vendemmia grigio; «completa fino alla vendemmia» = mediana degli altri vigneti della vigna nella
   settimana, poi l'ultimo dato corretto col meteo (settimane secche +1 ogni 2, piovose −1, irriguo al massimo Medio);
   colonna AWC del suolo iniziale.
6. **Sanità**: filtro per causa (peronospora, oidio, tignole, botrite, marciume acido, scottatura…), dettaglio per causa in
   ogni cella, anni prima; **due numeri distinti**: «uva sana in cantina %» (lo scarto si riaggiunge alla produzione) e
   «pulizia del danno %» (sanità 80, pulizia 90% → 98); avviso se lo scarto è più grande del danno rilevato.
7. **Produzione**: spiegazione su ogni colonna, kg pesati in cantina, produzione degli anni prima, colonne «a macchina» solo
   se dichiarata (+10%), scarto «dichiarato dal produttore» distinto dalla stima in pianta, fallanze con anno e attendibilità,
   cronaca, certificato.
8. **Vigoria e morfologia**: scala con legenda (vigoria 1 verde chiaro … 10 rosso; morfologia 6 molto spargolo … 1 molto
   compatto); proposta in una colonna «2026 proposta» separata, accetta/scarta anche tutte con un clic; celle modificate a righe;
   vigoria 2026 segnata «senza legno».
9. **SFE**: proposta mai sotto l'ultima misura né sotto l'anno prima (più alto fra ultima misura, anno prima, anni prima ×
   andamento dell'azienda); le cimature vere restano; data di vendemmia in colonna; celle apribili.
10. **SFE/kg**: «nel DB» (prima) e «corretto» (con le correzioni delle schede prima), con quanto e perché è cambiato.
11. **Conferma**: riepilogo delle celle corrette per parametro e conferma finale esplicita «metti tutto nel report».
12. **Meteo**: tabelle per fase come il Commento meteo, con le **date delle fasi per anno** (germogliamento, fioritura,
    invaiatura, vendemmia bianchi/rossi) verificabili e modificabili.
13. **Dove si salva**: archivio provvisorio #511 (parametri `matrice.*`, tipo «forzato» a mano / «ricostruito» proposta
    accettata, fonte `pagina_mappe`), mai nel 4g. Entrano nell'indice solo dopo la conferma finale.
La bozza a dati inventati resta solo per B, C, D ed E finché non si costruiscono.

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

## F. Slide del consulente generate da Mappe (richiesta del proprietario, 16/12 sera)
Oggi le 29 slide «del consulente» del kit (testo scritto a mano da Marco) o sono ancora d'esempio, e allora restano fuori dal PDF
(cancello duro, già in produzione), o il consulente le scrive col tasto E. Proposta: Mappe scrive per ognuna una **bozza vera**
con Claude (stessa chiave della chat sulla slide), partendo da tre fonti, e la bozza la conferma Giovanni.

**Regole**
1. Una slide del consulente non esce mai col testo d'esempio: o c'è la bozza di Mappe, o resta fuori dal PDF con scritto in
   Prepara **cosa manca** («nessun documento sugli obiettivi in Bacca né su OneDrive»).
2. La bozza esce **gialla, «scritta da Mappe, da confermare»**. Giovanni la corregge (a mano o parlando) e la conferma. Nel PDF e
   al cliente entra **solo confermata**: per il cancello duro una bozza non confermata vale come una slide d'esempio.
3. Ogni bozza cita sotto la slide da dove viene (es. «Bacca: chat del 12/06; 4Grapes: rilievi del 2026; OneDrive: Offerta
   2026.pdf»). Claude scrive **solo** da quello che gli si passa: se le fonti non dicono una cosa, la bozza non la inventa e
   lascia la riga gialla «da completare».
4. A Claude va solo il pezzo di testo che serve alla slide, non i documenti interi. Le persone escluse e le cose da non copiare
   di `governo/privacy.json` si tolgono prima. Nell'archivio di Mappe si salvano la bozza e i riferimenti, non i documenti.

**Le tre fonti, dietro un'interfaccia sola** («fonte di conoscenza»: trova l'azienda, dai i pezzi di testo per un argomento,
ognuno con origine, data e collegamento)
- **4Grapes** (c'è già, dallo snapshot e dalle letture di Mappe): date dei rilievi e chi li ha fatti, trattamenti, vendemmie,
  fasi fenologiche e loro previsione, fallanze, concimazioni, tipi di rilievo. Dà le slide dei fatti (tappe, calendario, come
  sono stati fatti i rilievi) e i numeri per le slide di giudizio.
- **OneDrive/SharePoint** (lettore Graph in sola lettura, come `~/progetti/server/entra/onedrive.py`): app Entra «Perleuve -
  Lettura OneDrive» (Files.Read.All), token `client_credentials` con scopo `https://graph.microsoft.com/.default`. Il segreto sta
  in un file, mai nel codice: su Coolify `/dati/accesso/entra-onedrive.txt`, variabile `MAPPE_SEGRETO_ONEDRIVE` mappata nel
  compose su `Graph__FileSegreto`; tenant e client id (non sono segreti) in configurazione. Senza file la fonte è spenta.
- **Bacca** (Evoseed, documentazione in `~/progetti/lavori/2026-12-16-bacca-api/`): REST in sola lettura, `Authorization:
  Bearer`, token in `/dati/accesso/bacca.txt` (variabile `MAPPE_SEGRETO_BACCA` → `Bacca__FileToken`), indirizzo in
  configurazione (oggi lo staging). La tenuta si trova per nome dell'azienda in `GET /tenute`; poi `GET /testo?tenuta=` (testo
  dei documenti a blocchi) e `GET /chat?tenuta=` (WhatsApp/Telegram). Pagine col campo `prossimo`, al massimo 60 richieste al
  minuto (Mappe si mette in coda e rispetta il 429), 409 = indice rifatto, si riparte dalla prima pagina. Copia di lavoro
  per azienda aggiornata con `aggiornati_dal`, così non si rilegge tutto ogni volta. Finché il token non c'è, il lettore si prova
  con un file finto e risposte registrate.
- La corrispondenza **azienda di Mappe ↔ tenuta di Bacca ↔ cartella di OneDrive** la propone Mappe dal nome e la conferma una
  persona una volta (salvata nell'archivio); un nome dubbio non si usa da solo.

**Da dove viene ogni slide** (A = si può fare già solo coi dati di 4Grapes; B = serve Bacca o OneDrive; senza, la slide resta
fuori con «cosa manca»)
| Slide | Fonte | Senza documenti |
|---|---|---|
| 3 Perché l'azienda ci ha chiamato | Bacca (prime chat, offerta), OneDrive (proposta di consulenza) | fuori (B) |
| 4 Gli obiettivi concordati | Bacca/OneDrive (proposta, verbale della prima visita); 4g: obiettivo produttivo e target enologico | solo i numeri dei target (B) |
| 7 Le tappe della consulenza | 4g: giorni con rilievi Perleuve e chi c'era, trattamenti; Bacca: visite citate in chat | bozza dai soli rilievi (A) |
| 34 Curve di maturazione | 4g: analisi delle uve (tipo 110, serve lo snapshot allargato); OneDrive: analisi del laboratorio | da 4g appena c'è lo snapshot (A) |
| 35 Analisi della linfa e stato nutrizionale | 4g: rilievi della nutrizione; OneDrive: referti | da 4g se ci sono rilievi (A/B) |
| 56 Rame: bollettini regionali e limite di legge | 4g: rame della slide 55; testo fisso sul limite; bollettini regionali da OneDrive/Bacca | rame e limite sì, bollettini no |
| 59 Gestione del suolo eseguita | Bacca (chat), OneDrive (diario lavori) | fuori (B) |
| 60 Ore e costi delle operazioni | solo documenti dell'azienda (OneDrive) | fuori (B) |
| 61 Passaggio: le prove | fissa, esce se c'è almeno una prova | (A) |
| 62–64 Quadro, scheda, diagnosi delle prove | OneDrive (protocollo, diario delle prove), Bacca; 4g: rilievi per sotto-vigneto come tesi | fuori (B) |
| 65 Gli obiettivi concordati: raggiunti? | slide 4 + numeri delle slide automatiche (produzione, indice, sanità) | solo se c'è la 4 |
| 66 Le conclusioni della stagione | Claude dalle slide automatiche + Bacca (chat di fine stagione) | bozza dai soli numeri (A) |
| 67 Punti di forza e cose da migliorare | come la 66 | bozza dai soli numeri (A) |
| 68 Passaggio con foto: il piano | foto del consulente (già nel modo E) | fuori senza foto |
| 69–77 Il piano per tema (potatura, rimpiazzi, difesa, concimazione, suolo, chioma, nuova prova, monitoraggio, strutture) | numeri dell'annata (fallanze, difesa e rame, concimazioni, vigoria, chioma) + decisioni da Bacca/OneDrive o dettate da Giovanni | bozza dei fatti, decisioni gialle (A/B) |
| 78 Calendario delle operazioni | 4g: date dei trattamenti e delle fasi dell'annata, previsione delle fasi di Mappe | (A) |
| 79 Le priorità | Claude dalle 65–77 | dopo le 65–77 |
| 80 Prossime visite e collaborazione | Bacca (accordi in chat); ritmo dalle tappe (slide 7) | bozza col ritmo dell'anno (A) |
| 83 Come sono stati fatti i rilievi | 4g: tipi di rilievo, quanti, quando, da chi | (A), può diventare automatica |

**Cosa serve ancora**
- OneDrive: in quale drive o sito e in quale cartella stanno i documenti di ogni azienda (per Satta, la prima prova).
- Bacca: il token (in arrivo) e, per la produzione, l'indirizzo di produzione di Evoseed.
- Il sì del proprietario a mandare a Claude pezzi di chat e documenti dei clienti (oggi Claude riceve solo i dati di 4Grapes).

## G. Un assistente dentro Mappe per i consulenti (richiesta del proprietario, 16/12 sera)
È il pezzo C allargato: non più «parla con la slide» ma **«parla con il report»**. Un pannello «Assistente» nelle pagine del
report 2.0 (Prepara, report, controllo dell'indice, matrici) e una pagina sua, dove il consulente scrive o detta: «fammi il report
di Satta 2026», «cosa manca per il report di Satta?», «importa le correzioni di Giovanni», «rifai il PDF». L'assistente usa la
chiave di Claude che Mappe ha già, e lavora **solo attraverso le funzioni di Mappe** (le stesse dei pulsanti), con i permessi di
chi gli parla: un cliente vede solo le sue aziende, le pagine solo interne restano solo interne.

**Cosa fa da solo** (leggere, spiegare, preparare)
- Dice a che punto è un report: pallini delle slide, slide da scrivere, avvisi del controllo dell'indice, dati che mancano (snapshot
  vecchio, analisi delle uve assenti, vendemmie non caricate), con il collegamento alla pagina giusta.
- Guida la catena nell'ordine giusto: controllo dell'indice → correzioni → archivio → report 2.0 → PDF, e dice a ogni passo cosa
  serve dal consulente.
- Scrive le bozze dei testi (gialle, «da confermare») dai dati di Mappe e dalle fonti del pezzo F, citando da dove vengono.
- Prova un import di correzioni (per esempio il file di Giovanni) **in prova**, senza salvare, e mostra cosa cambierebbe.
- Mette in coda il PDF e avvisa quando è pronto.

**Cosa chiede sempre prima** (un pulsante «Sì, fallo» con scritto esattamente cosa cambia)
- Salvare correzioni nell'archivio, confermare una bozza, togliere o rimettere slide e capitoli.
- Pubblicare il report o renderlo visibile al cliente.
- Qualunque cosa che esce da Mappe (invio, condivisione).

**Cosa non fa mai** (gli stessi cancelli di oggi, nel codice, non nelle istruzioni a Claude)
- Inventare un dato: un numero viene solo da Mappe o da una fonte citata; se manca dice che manca.
- Scrivere in 4Grapes, cambiare i permessi, toccare le aziende di altri.
- Mandare al cliente slide d'esempio o bozze non confermate (cancello duro).

**Come si costruisce**: Claude con un elenco chiuso di «strumenti», uno per funzione di Mappe (stato del report, avvisi del
controllo, import in prova, salva correzione, bozza dei testi, coda del PDF…); ogni strumento rifà sul server i controlli di
permesso, e quelli che cambiano qualcosa partono solo dopo il «Sì» della persona. Ogni azione resta nel registro (chi, quando,
cosa, con quale richiesta), e c'è un tetto di spesa per persona e per giorno. Prima per il proprietario (l'agente dei report sulla
macchina, come chiesto), poi lo stesso motore dentro Mappe per i consulenti.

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

Pezzo F (in più, dopo i precedenti o in parallelo alla parte già fatta):
| Pezzo F | Giorni |
|---|---|
| Interfaccia «fonte di conoscenza» + fonte 4Grapes | 1 |
| Lettore OneDrive (Graph, sola lettura) e corrispondenza azienda ↔ cartella | 1–1,5 |
| Lettore Bacca (tenute, testo, chat, pagine, limiti) provato con file finto | 1 |
| Bozza gialla con citazioni, conferma, cancello duro sulle bozze non confermate | 2–3 |
| Le 29 slide: cosa chiedere a Claude per ognuna, «cosa manca» in Prepara | 2–3 |
| Prima prova su Satta 2026 con Giovanni | 1 |
| **Totale F** | **8–10,5** |

Fatto il 16/12 sera: il lettore di Bacca (`Web/Conoscenza/LettoreBacca`, provato con un token finto e risposte registrate) e la
variabile `MAPPE_SEGRETO_BACCA` nei compose. Restano 7–9,5 giorni.

Pezzo G (dopo C e F, che ne sono la base):
| Pezzo G | Giorni |
|---|---|
| Strumenti di Mappe per Claude (stato del report, avvisi, import in prova, salva, bozze, PDF) con i controlli di permesso | 2,5–3 |
| Pannello e pagina dell'assistente, storia della conversazione, dettatura | 1,5–2 |
| Conferme «Sì, fallo», registro delle azioni, tetto di spesa | 1–1,5 |
| Catena guidata (controllo → correzioni → archivio → report → PDF) e risposte «cosa manca» | 2 |
| Prova su Satta 2026 con Giovanni, poi apertura ai consulenti | 1–1,5 |
| **Totale G** | **8–10** |

## Domande per Giovanni (intanto si usa la scelta della versione 3)
1. Matrici: l'ordine dei parametri e le colonne della bozza vanno bene? Il meteo va prima o dopo i parametri?
2. Sanità: «pulizia in vendemmia» = % dell'uva malata lasciata in campo, e sanità per l'indice = pre-vendemmia + quella quota
   (80 → 98 con 90%)?
3. Produzione: +10% di perdita a macchina come predefinito per tutte le aziende? Chi può spuntare «certificato»?
4. Stress idrico simulato: va bene che entri nell'indice dopo la conferma, segnato «simulato» nelle slide?
5. Eventi estremi: soglie (gelata sotto −1 °C dopo BBCH 09? pioggia oltre 40 mm/giorno? 3 giorni ≥ 35 °C?).
6. Due periodi: bastano due date per azienda, o servono già per vigneto/vino?
7. Chat: quali modifiche può fare Claude da solo (testi e aspetto del grafico) e quali solo passando dal controllo (dati)?
