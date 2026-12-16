# Report fine stagione 2.0 (task #444)

Il report di fine stagione di Mappe diventa il report a slide del kit di Marco Broggi («Pacchetto redazione Perleuve»,
skill report-fine-stagione, versione 03/12/2026). Richiesta e tappe: `~/progetti/lavori/2026-12-03-report-fine-stagione-2/`.

## Come è fatto
- Il motore è il **modello HTML di Marco, copiato senza modifiche** in `src/ProgettoMappe.Web/ReportFineStagione2/Kit/`
  (con i caratteri, il logo e la foto della squadra; non le foto dei clienti). Quando Marco aggiorna il kit si sostituisce
  il file: il test `Catalogo_CopreTutteLeSlideDelModello` controlla che le slide siano ancora 1-83.
- `ModelloKit` divide il modello in slide (`data-scheda`) e lo ricompone: slide scelte nell'ordine del catalogo (esca 49-52
  dopo la 37), oggetti `REPORT` e `DATI` scritti da Mappe. In `DATI` ci sono **solo** i grafici calcolati da Mappe: un
  grafico del consulente senza dati mostra «nessun dato», mai i numeri di Soldera o di Zamò del modello.
- `SlideAutomatiche2` (più `SlideVigneto2` per fenologia, Indice Bigot ed esca) riempie le slide automatiche (oggi 1, 5, 8,
  9, 10, 11, 12, 13, 16, 18, 31, 49, 50, 81) con le classi e i grafici del
  kit; ogni slide ha la fonte nel piè di pagina e la nota per il relatore. Clima in `ClimaReport2` (1/04-30/08, gradi giorno
  base 10 °C, annate con almeno il 95% dei giorni, almeno 5 annate precedenti).
- Le slide del consulente restano quelle del modello con l'etichetta ESEMPIO (in stampa «DATI DI ESEMPIO DA SOSTITUIRE»).
- Scaletta proposta (`CatalogoSlide2.Proposta`): tutte le base, delle automatiche solo quelle con i dati.

## Scelte del consulente (backend, fondamenta R2, report `rfs2`)
- Pagina `/report-fine-stagione-2/prepara?azienda=&annata=` (voce «Fine stagione 2.0 (prova)» fra i report da preparare).
- Per azienda (edizione `tutti`, commenti in italiano): periodo del clima `rfs2.impostazioni.periodo` («1/04-30/08»), prima
  annata, vigneto 4Grapes usato come stazione, nome della stazione per la fonte (`ImpostazioniReport2`).
- Per annata (o per tutte le annate): mostra/nascondi di ogni slide `rfs2.slide.N`; senza scelta vale la proposta.
- Meteo, giorno per giorno: vigneto scelto → vigneti con serie storica → altri vigneti dell'azienda (`ClimaReport2.Giorni`).

## Opzione B (decisione del proprietario, 15/12): testi e foto in Mappe, pubblicazione, PDF dal server
- **B1, fatta**: le correzioni del tasto E si salvano in Mappe da sole (`CorrezioniTesti`): uno script di Mappe, messo fra i
  dati e le funzioni del kit (il kit non cambia), le mette nel localStorage all'apertura e dopo ogni modifica le manda a
  `POST /report-fine-stagione-2/{azienda}/{annata}/correzioni`, raggruppate per slide (numero del catalogo, «#2» per le slide
  ripetute, indice dell'elemento nella slide). Salvate come commenti `rfs2.testi.N` della reportistica (edizione = annata), una
  versione per modifica. Solo chi è entrato (non il client di servizio del boss). Il file scaricato le rimette ma non salva.
- **B2, fatta (da provare in anteprima)**: foto del consulente (`FotoReport2`). Con il tasto E, su ogni riquadro `figure.foto` compaiono
  «Metti una foto» / «Togli» e sulle slide con foto di sfondo (copertina, 68, 79) «Foto di sfondo». Il browser rimpicciolisce la foto
  (lato lungo 2400 px, JPEG) e la manda a `POST /report-fine-stagione-2/{azienda}/{annata}/foto`; l'Api (`PUT …/edizioni/{annata}/foto`
  della reportistica) controlla posto, tipo dai primi byte (JPEG, PNG, WebP) e grandezza (4 MB) e la tiene nella tabella `foto` del
  SQLite della reportistica, una versione per modifica (vuota = tolta). Posto = «{slide}.{i}» (i-esimo riquadro della slide, «#2» per
  le slide ripetute) o «{slide}.sfondo». Il server mette le foto nella pagina come `data:` al posto dei riquadri tratteggiati, come dice
  il kit (punto 10): valgono anche nel file scaricato e nel PDF. Didascalia e autore si scrivono con E nel testo del riquadro e nella fonte.
- **B3, fatta (da provare in anteprima)**: in Prepara la sezione «Stato e pubblicazione»: Segna pronto / Riapri, Pubblica (con
  nota), elenco delle versioni con Apri, PDF e Ritira. Pubblicare congela la pagina com'è adesso (`ReportFineStagione2.PaginaAsync`
  senza i tasti per salvare: dati, slide, foto e correzioni dentro) come contenuto della pubblicazione `rfs2`, senza PowerPoint
  (`ReportisticaController.SoloPagina`). Indirizzi: `/report-fine-stagione-2/{azienda}/{annata}/pubblicato/Report fine stagione
  AAAA.html` (ultima in vista, `?versione=N` per le altre; servita con `<base>` verso i caratteri del kit) e `…/pubblicato/pdf`
  (stampata da Chromium dalla pagina congelata, in cache per versione). Chi è in consulenza (`TipiEsperienza.SoloConsultazione`)
  dalle pagine dal vivo e dal PDF finisce sempre sulla versione pubblicata; senza pubblicazioni vede «non ancora pubblicato».
  Le foto cambiate dopo la pubblicazione non accendono l'avviso «modifiche non pubblicate» (lo fanno scelte e correzioni).
- **PDF vero provato** (15/12, test `Pdf_Vero_ConIlChromiumDellAnteprima`): con il Chromium completo di Playwright la stampa resta
  appesa (dopo 2 minuti nessun PDF, solo errori di DBus); con la sua **headless shell** (`chromium_headless_shell-*`, la stessa del
  contenitore) il PDF esce in meno di un secondo, una pagina 1600 × 900 per slide, caratteri e logo giusti (`prova-pdf/`).
- **B4, fatta (da provare in anteprima)**: `/report-fine-stagione-2/{azienda}/{annata}/pdf` (pulsante «Scarica il PDF» in Prepara,
  oppure `/report-fine-stagione-2/report?…&pdf=true`). La stessa pagina, con le correzioni salvate, scritta in una cartella
  temporanea con `font/` e `img/` del kit e stampata da Chromium senza interfaccia con `?stampa` e le opzioni di stampa-pdf.ps1
  (`ConvertitorePdf.RichiediHtml`/`DaHtmlAsync`): mai dentro la richiesta, coda da uno e cache dei PDF, chiave = impronta della
  pagina. `Report:Chromium` del Web = riga di comando (vuota o programma non trovato = PDF spento, 503 con «stampa dal browser»).
  Anteprima: la headless shell di Playwright,
  `~/.cache/ms-playwright/chromium_headless_shell-*/chrome-headless-shell-linux64/chrome-headless-shell --no-sandbox` (vince la
  versione più nuova). Contenitore: su Ubuntu `chromium` è uno snap, quindi `Dockerfile.web` scarica la shell senza interfaccia di Chrome for
  Testing alla stessa versione (build arg `CHROME_VERSIONE`, oggi 153.0.8010.12) e la mette come `chromium`. `--no-sandbox`: la pagina
  è nostra, e senza i namespace utente (contenitori, AppArmor di Ubuntu) Chrome non parte. Nel recinto Chromium non si può lanciare:
  la prova vera è in anteprima. Rilascio di infrastruttura (immagine più grande), solo con il ✅.

## Dati dietro la slide (richiesta del proprietario, 16/12)
- In Prepara il titolo di ogni slide apre `/report-fine-stagione-2/slide?azienda=&annata=&n=` (**solo interni Perleuve**): anteprima
  della slide com'è nel report (il report con `slide=N` in una cornice), cosa c'è (automatica con o senza dati, testo fisso, del
  consulente ancora d'esempio o corretta, foto messe) e sotto **tutte le righe di dati** che Mappe legge per quella slide, come
  arrivano dall'Api, con il nome del vigneto e del tipo di rilievo accanto agli Id (`DatiSlide2`: per il clima anche annate, mesi e
  giorni calcolati). Nella pagina le prime 100 righe per tabella; tutte in Excel da `/report-fine-stagione-2/{azienda}/{annata}/slide/{n}/excel`
  (un foglio per tabella con la fonte in cima, numeri come numeri). Test `DatiDietroLaSlide_*`.
- Slide 11 (bolle): grafico su due terzi con il testo di fianco, come il modello; a tutta larghezza l'asse finiva sulla fonte
  (PDF di produzione, Mirafiore 2026, 16/12).

## Indirizzi (Web)
- `/report-fine-stagione-2/report?azienda=ID&annata=AAAA` rimanda a `/report-fine-stagione-2/ID/AAAA/Report fine stagione AAAA.html`,
  il report vero; `&slide=1,5,8,10` sceglie le slide; `&scarica=true` scarica il file «AAAAMMGG - Azienda - Report fine stagione
  AAAA.html». Un indirizzo per azienda e annata perché il tasto E del kit salva le correzioni nel browser con il percorso come chiave.
- `/report-fine-stagione-2/ID/AAAA/font/…` e `/img/…`: caratteri e immagini del kit (il modello li cerca accanto a sé).
- Nel report funzionano i tasti del kit: frecce, F, N (note), E (modifica dei testi, Ctrl+S scarica il file corretto),
  `?stampa` + Ctrl+P per il PDF.
- `/report-fine-stagione-2/ID/AAAA/pdf`: il PDF stampato dal server (`&slide=` come sopra; 202 «in preparazione» finché non è pronto).

## Tappe
1. Mappatura: `mappatura.md`. Fatta.
2. Motore: fatte le slide automatiche qui sopra. Prossime: le slide «DATI» della mappatura (vigoria, SFE, stato idrico,
   sanità dei grappoli, difesa).
3. Backend (scelta delle slide e campi del consulente sulle fondamenta R2, correzioni E salvate in Mappe e non solo nel browser,
   foto, PDF dal server): da fare.
4. Prova contro i report veri di Soldera e Zamò: `prova-esempi.md` (struttura fatta; i numeri affiancati con il test
   `ReportFineStagione2EsempiTests`, da lanciare fuori dal recinto).
5. Anteprima; produzione solo con il ✅ del proprietario.
