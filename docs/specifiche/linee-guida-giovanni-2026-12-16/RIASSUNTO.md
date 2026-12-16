# Riunione Teams Giovanni – Lorenzo – Jan, 16/12/2026 (mattina, 53 min)
Fonte: trascrizione.txt (dal .vtt di Teams). Giovanni ha visto la pagina «Analisi e controllo dell'indice» e il Prepara
del report 2.0. Giudizio: troppo «informatico classico» (tabelle, apri un vigneto, maschera, parametro) e troppo lento
(«15 slide solo apri e chiudi in un'ora»; con Qlik + Claude rifaceva un report in un'ora).

## Il metodo che chiede (regola generale)
- Prima di costruire: proporre la soluzione e confrontarsi con lui; mandargli spesso cose da guardare («è così che
  intendevi?»), non arrivare alla fine da soli.
- Visualizzazioni a colpo d'occhio + IA che propone; l'ultima parola al consulente. Il report deve uscire quasi pronto e
  si corregge parlando («in quella slide fai così»).

## 1. Controllo qualità = una MATRICE per parametro (righe = vigneti, celle colorate con la tematizzazione solita)
- Prima: vista d'insieme dei vigneti (completi / incompleti / estirpati), sottoselezione manuale dei vigneti.
- Ordine: (meteo dopo) → parametri dell'indice uno alla volta.
- **Stress idrico**: colonne = settimane da inizio a fine stagione; cella = classe rilevata (colore + valore), clic → il
  rilievo; segnata la settimana (e data) di vendemmia. Tasto «completa fino alla vendemmia»: il modello (AWC del suolo,
  rilievi, piogge, anni precedenti) riempie le settimane mancanti in tempo reale; il consulente cambia da una settimana in
  poi; «conferma e usa nel report 2026». Nelle visualizzazioni i dati ricostruiti restano segnati come «simulati, da
  confermare con l'azienda».
- **Vigoria**: colonne = anni; vale quella che entra nell'indice; indice di vigoria «coerente» solo se c'è il legno di
  potatura (2026 non ancora: evidenziarlo); anomalie evidenziate (es. sempre alta e nel 2026 medio-bassa su un solo
  vigneto = probabile errore) con correzione proposta: accetta / rifiuta / modifica.
- **Sanità**: andamento stagione fino alla pre-vendemmia (dato reale per le slide delle malattie) + ultima colonna
  «selezione di vendemmia» (es. pulizia 70/80/90%, si può tirare giù per più vigneti) → sanità per l'indice (es. 80 → 98).
- **Produzione**: per vigneto stima → BBCH 88/89 con coerenza; colonna **vendemmia a macchina sì/no** (+10% di perdita,
  modificabile, fino a 15-18%); **selezione** in percentuale → la produzione per vite aumenta della stessa quota buttata a
  terra (uva prodotta ≥ uva arrivata in cantina; caso Satta: 40 q/ha arrivati, 70 prodotti); **fallanze** verdi se
  aggiornate all'anno e con osservazioni sufficienti, rosse se vecchie (passando sopra: «fallanza vecchia di 3 anni»);
  data di vendemmia visibile; «cronaca» del calcolo (aumento X% per selezione → resa in pianta per l'indice); spunta
  «certificato».
- **Morfologia**: anni passati più che rilievi di stagione.
- **SFE**: colonne = settimane (piccole) con i giorni delle misure, più gli anni precedenti nelle prime colonne; allerta se
  nessun rilievo negli ultimi 30 giorni prima della vendemmia; l'IA propone un valore coerente (stagione, altri vigneti,
  anni prima) da verificare.
- **SFE/produzione**: matrice di tutti gli anni di tutti i vigneti. Righe compattabili.
- In fondo: «ho controllato tutti i dati nella matrice, usali per il calcolo dell'indice».

## 2. Prepara del report 2.0
- Sotto-tab per **sezione/capitolo** (es. Meteo contiene le sue slide): metti/togli un capitolo intero o solo alcune slide;
  stato a colpo d'occhio (dentro = verde pieno/neretto, fuori = grigio).
- I dati sotto la slide sono «troppo tabellari»: meglio una resa che parla (matrice che evidenzia solo le cose strane).
- **Modificare la slide**: testo (es. «media delle massime»), dati anomali, grafici (font, sovrapposizioni) → chatbot
  in alto: «in questa slide fai così». Lorenzo: commenti delle slide anche dai dati di Bacca (lavoro in corso).

## 3. Meteo (slide 10-12)
- Periodo di confronto non fisso al 30/08: almeno **due date** (bianchi / rossi; per azienda: Etna 15/10, Presti e Pegni
  15/08), slide «annata in numeri» replicata per ogni data. Possibile anche per singolo vigneto/vino.
- Slide 11: è la media delle medie, non delle massime; etichette da chiarire. Gradi giorno vanno con le medie.
- Slide 12: anni dell'asse illeggibili, sovrapposizioni.
- Molto è già fatto nel suo applicativo **«Commento meteo»** (Jan l'ha messo nella suite, collegato per ora solo a una
  azienda → collegare tutte): non rifare, integrarlo (come per l'indice: si lavora lì, si pubblica, il report lo usa).

## 4. Altre slide
- **Eventi estremi**: precaricati dai dati (grandine dai rilievi, gelate dagli abbassamenti termici, piogge intense dal
  meteo); il consulente completa.
- **Vigoria negli anni**: rotta (mostra solo bassa/molto bassa); deve essere la colonna impilata per classi e anni.
- Testi che si sovrappongono: regolare i font.

## 5. Tempi e organizzazione
- Satta: lo chiede da più di una settimana; Giovanni ci lavora **oggi pomeriggio** (da metà pomeriggio, disponibile al
  telefono fino alle 15), domani mattina pre-ricovero, domani pomeriggio in viaggio, **venerdì mattina presenta a Satta**.
- Lorenzo ha promesso: **in mattinata uno strumento solo per Satta** (HTML/artefatto con le matrici per parametro, dai dati
  già in mano), mentre lui e Jan rifanno il portale con queste regole.
- Lorenzo e Jan si dividono il lavoro (Jan ha accesso al codice di Mappe su GitHub).
