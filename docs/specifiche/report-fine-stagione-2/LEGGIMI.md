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

## Indirizzi (Web)
- `/report-fine-stagione-2/report?azienda=ID&annata=AAAA` rimanda a `/report-fine-stagione-2/ID/AAAA/Report fine stagione AAAA.html`,
  il report vero; `&slide=1,5,8,10` sceglie le slide; `&scarica=true` scarica il file «AAAAMMGG - Azienda - Report fine stagione
  AAAA.html». Un indirizzo per azienda e annata perché il tasto E del kit salva le correzioni nel browser con il percorso come chiave.
- `/report-fine-stagione-2/ID/AAAA/font/…` e `/img/…`: caratteri e immagini del kit (il modello li cerca accanto a sé).
- Nel report funzionano i tasti del kit: frecce, F, N (note), E (modifica dei testi, Ctrl+S scarica il file corretto),
  `?stampa` + Ctrl+P per il PDF.

## Tappe
1. Mappatura: `mappatura.md`. Fatta.
2. Motore: fatte le slide automatiche qui sopra. Prossime: le slide «DATI» della mappatura (vigoria, SFE, stato idrico,
   sanità dei grappoli, difesa).
3. Backend (scelta delle slide e campi del consulente sulle fondamenta R2, correzioni E salvate in Mappe e non solo nel browser,
   foto, PDF dal server): da fare.
4. Prova contro i report veri di Soldera e Zamò: `prova-esempi.md` (struttura fatta; i numeri affiancati con il test
   `ReportFineStagione2EsempiTests`, da lanciare fuori dal recinto).
5. Anteprima; produzione solo con il ✅ del proprietario.
