# Analisi e controllo dell'Indice Bigot (richieste di Giovanni Bigot, telefonata 15/12/2026)
Via del proprietario (Telegram 16/12 08:31): «Va fatto quello che chiede Giovanni come chiede Giovanni».
Fonte: telefonata-giovanni-15-12.md (in questa cartella; trascrizione completa in
~/progetti/report-fine-stagione/documenti/chiamate-giovanni/2026-12-15-telefonata/trascrizione.txt).

## Cosa fare in Mappe (agente mappe), in quest'ordine (Giovanni: «partire semplice»)
1. Pagina interna «Analisi e controllo dell'indice» (solo utenti Perleuve interni, MAI clienti: contiene equazione e
   pesi, memoria modello-indice-riservato), per azienda e annata, vigneto per vigneto:
   a. doppio calcolo: ricalcolo con l'equazione dell'indice e confronto con la vista del DB (differenze evidenziate);
   b. controllo qualità con avvisi: rilievi che non arrivano a vendemmia/BBCH 89, stress idrico con ultimo dato a giugno,
      date e dati di vendemmia mancanti, vendemmia stimata dal peso medio del grappolo invece che reale.
2. Correzioni a mano: il consulente forza un valore di un parametro, l'indice si ricalcola, si vede la coerenza e si
   pubblica. Archivio separato «correzioni post-elaborazione» in Mappe, NON nel 4g; l'anno dopo il valore diventa punto
   di partenza «da confermare» (forzato, non rilevato). Il report fine stagione 2.0 usa l'indice corretto.
3. Caricamento dei dati mancanti (es. vendemmie reali) in archivio provvisorio di Mappe, non nel 4g per ora.
4. Ricostruzione dei dati mancanti, sempre evidenziata e motivata (regole da rivedere con Giovanni parametro per
   parametro; proporle, non deciderle):
   - stress idrico: giorni senza pioggia, piogge estive rispetto allo storico, irriguo o no, anni precedenti;
   - morfologia del grappolo: stessa logica;
   - biodiversità: anni precedenti, dato aziendale esteso ai vigneti, default 3 e mai 0 (0 solo a mano dal consulente).
Anteprima a ogni tappa con schermate per Giovanni; produzione col ✅ del proprietario.

## Altro (boss / analista)
- Satta (e ogni altra azienda): NIENTE ricalcolo a parte del boss. Proprietario 16/12 08:33: «come per altre aziende si
  regola il nostro consulente» → sanità al 100% e produzione + quota scartata le inserisce il consulente con le
  correzioni a mano del punto 2 (servono quindi: forzare la sanità e la produzione, con la percentuale scelta da lui).
- Vendemmie reali: Cusumano in corso (lavori/2026-12-15-cusumano-vendemmie-2026, Excel a Pietro Banfi).
