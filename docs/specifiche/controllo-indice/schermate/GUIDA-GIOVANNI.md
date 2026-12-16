# Analisi e controllo dell'Indice Bigot — guida per Giovanni

La pagina è in Mappe, nel menù di Perleuve sotto «Report da preparare»: **Analisi e controllo dell'indice**
(`/indice-bigot/controllo`), solo per chi è Perleuve. Si sceglie azienda e annata; per ogni vigneto si vede l'indice, cosa non va nei dati e si può correggere prima di
pubblicare. Le correzioni restano in Mappe, **non** nel database 4Grapes.

Le immagini sono fatte il 16/12/2026 con i dati veri di quella notte (Michele Satta e Cusumano – Tenuta Ficuzza, annata 2026), su
una copia locale di Mappe.

## Le parti della pagina

1. **Riassunto e doppio calcolo** (`1-satta-2026.png`, intera in `1-satta-2026-intera.png`). In cima: quanti vigneti hanno
   l'indice e quanti con tutti i 9 parametri. «Doppio calcolo»: Mappe rifà l'indice con l'equazione (polinomi e pesi dei 9
   parametri, in fondo alla pagina sotto «L'equazione dell'indice») e lo confronta con quello del database. Oggi torna su tutti i
   vigneti di tutte le aziende (0 differenze su circa 416.000 righe). Se un vigneto non torna, la riga diventa arancione.
2. **Avvisi di qualità** (colonna «Avvisi», `4-ficuzza-avvisi.png` e `4-ficuzza-avvisi-dettaglio.png`):
   - *Rilievi fermi prima della vendemmia* (prima si chiamava «Fino alla vendemmia»; dalla #505 la pagina è rifatta, vedi
     `../ux/LEGGIMI.md`): i rilievi non arrivano a BBCH 89 o manca la data di vendemmia (a Ficuzza tutti i 44 vigneti);
   - *Produzione*: produzione stimata dalla conta dei grappoli e dal peso medio del grappolo, non dalla vendemmia reale;
   - *Stress idrico*: nessun rilievo, oppure l'ultimo rilievo è entro giugno (manca l'estate).
3. **Correzioni a mano** (`2-satta-correzione.png`). «Dettaglio e correzioni» apre i 9 parametri: valore nel database, score,
   punteggio, ricalcolo. Il consulente scrive il valore giusto e il perché (obbligatorio); l'indice si ricalcola subito
   («Con le correzioni»). Si può scrivere anche una variazione: «+20%» sulla produzione aggiunge la quota scartata (caso Satta).
   Se si corregge la produzione, SFE/kg si ricalcola da solo. Nell'esempio (Cabernet Sau La Torre): sanità 99,7% → 100% e
   produzione 0,88 → 1,06 kg/vite: l'indice **scende** da 87,39 a 86,88, perché SFE/kg passa da 1,6 a 1,33. È il controllo di
   coerenza che chiedevi: la correzione si vede tutta prima di pubblicare. L'anno dopo i valori corretti tornano come «da
   confermare». Il report fine stagione 2.0 usa l'indice corretto.
4. **Ricostruzioni proposte** (`3-satta-ricostruzione.png`). «Proponi le ricostruzioni» propone un valore per stress idrico,
   morfologia e biodiversità dove mancano o sono deboli, sempre con il perché. Non si applica da solo: il consulente preme
   «Usala» e diventa una correzione con il motivo «Ricostruita: …». Nell'esempio (Cabernet Sauvignon MAP, ultimo rilievo lieve a
   giugno): proposta *severo*, perché gli altri vigneti dell'azienda sono medio, l'estate 2026 ha avuto 52 giorni di fila senza
   pioggia e il 39% di pioggia in meno dello storico.
5. **Vendemmie reali** (in fondo alla pagina). Si carica il file Excel «Vendemmie da compilare» (come quello per Cusumano):
   le vendemmie restano in Mappe, tolgono gli avvisi e danno la produzione per vite da usare come correzione con un clic.

## Da decidere con te

1. **Le soglie dello stress idrico ricostruito** (oggi sono una proposta nostra):
   - estate secca = piogge da giugno ad agosto almeno il **40% sotto** lo storico, oppure **30 giorni di fila** senza pioggia
     (meno di 1 mm) → una classe in più;
   - estate piovosa = almeno il 40% sopra lo storico e meno di 15 giorni secchi → una classe in meno;
   - vigneto irriguo → al massimo «medio»; mai sotto quello già rilevato;
   - si parte dalla mediana degli anni prima del vigneto, o degli altri vigneti dell'azienda nell'annata.
   La morfologia oggi usa solo gli anni prima e lo stesso vitigno, senza meteo: serve una regola tua.
2. **Biodiversità e fitoseidi**: oggi la proposta usa l'ultimo anno con il dato, poi il dato aziendale, poi 3 (mai 0). Il
   database dei fitoseidi non è ancora in Mappe: ci serve sapere da dove arriva e come deve pesare.
