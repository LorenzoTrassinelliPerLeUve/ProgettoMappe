# Telefonata Lorenzo – Giovanni, 15/12/2026 (mattina)
Fonte: trascrizione incollata dal proprietario nella console del boss il 15/12 (testo grezzo in trascrizione.txt;
errori tipici: «Click/Rick/Harkony» = Qlik, «Bacca/BACA/Bacchus» = Bacca, «indice bigode/Vigod» = Indice Bigot,
«SATA» = Satta, «Pellegrube» = Perleuve, «Grandwire/Crown2Wire» = Groundwire).

## Di cosa si è parlato
Il report di fine stagione 2.0 (schema di Marco, dati dal database e da Bacca, pagina azienda + back-end per i
consulenti) e, soprattutto, il controllo di qualità dell'Indice Bigot prima della pubblicazione.

## Richieste di Giovanni
1. **Pagina «Analisi e controllo dell'indice»** nel portale che crea il report (solo interna):
   - doppio calcolo: ricalcolo con l'equazione dell'indice e confronto con la vista del DB;
   - controllo qualità con avvisi: dati incompleti (rilievi che non arrivano alla vendemmia / BBCH 89), stress idrico
     con ultimo dato a giugno, date e dati di vendemmia mancanti, vendemmia stimata dal peso medio del grappolo;
   - ricostruzione dei dati mancanti, sempre evidenziata e motivata:
     - stress idrico: giorni senza pioggia, piogge estive rispetto allo storico (es. −50%), vigneto irrigabile o no,
       anni precedenti → es. «severo perché 30 giorni senza pioggia, −50% dello storico, non irriguo»;
     - morfologia del grappolo: stessa logica;
     - biodiversità: anni precedenti, database fitoseidi (da caricare), un dato aziendale esteso a tutti i vigneti,
       default 3 e mai 0 (lo 0 lo mette a mano solo il consulente).
2. **Correzioni a mano** dal back-end: il consulente forza un valore, l'indice si ricalcola, si giudica la coerenza e si
   pubblica. Le correzioni vanno in un archivio separato «correzioni post-elaborazione», NON nel DB; l'anno dopo diventano
   un punto di partenza «da confermare» (forzato, non rilevato).
3. **Caricamento dei dati mancanti** (es. vendemmie reali) in un archivio provvisorio, non nel 4g per ora.
4. **Satta subito**: ricalcolo dell'indice con sanità al 100% (selezione fatta in campo), togliendo il peso di
   scottatura/appassimento e aumentando la produzione della quota scartata (es. +20%: era la produzione reale).
5. **Recuperare i dati di vendemmia reali.**
6. Ordine: partire semplice (doppio calcolo + correzione), poi le regole parametro per parametro da rivedere insieme.
7. Nel pomeriggio: schermate o primo risultato, poi si risentono.

## Da chiarire
- Percentuale di appassimento per Satta: uguale per tutti i vigneti o dai rilievi di scottatura?
- Groundwire su iPhone: compare un tasto «registra» (su Android no): è normale?

## Riservatezza
La pagina di controllo contiene equazione e pesi dell'indice: solo interna (memoria «modello-indice-riservato»).
