# Il report fine stagione 2.0 con la mentalità di Giovanni (deciso dal proprietario il 16/12/2026, 15:10)

Come lavorava Giovanni prima: dati da Qlik → Claude con il prompt di Broggi → report di 40-60 pagine già buono →
correzioni a voce slide per slide («in quella slide fai così») → in un'ora finito. Mappe deve fare lo stesso, con i
dati veri collegati e la memoria delle correzioni. Obiettivo: il report di un'azienda in un'ora.

1. **Esce già fatto.** Dopo la conferma delle matrici, Mappe genera tutto il report in automatico, testi compresi:
   Claude scrive il commento di ogni slide dai dati (poi anche da Bacca). Le slide senza dati si tolgono da sole
   (restano nell'elenco, spente, con il motivo). Niente apri-chiudi slide per slide.
2. **Si legge come un PDF.** Vista a sfoglio a tutto schermo; ogni slide ha un pallino: verde dati solidi, giallo
   dati ricostruiti/simulati, rosso dati mancanti o testo ancora d'esempio. Filtro «solo le slide da guardare».
3. **Si corregge parlando.** Su ogni slide un riquadro (scritto o dettato): testi e aspetto dei grafici li cambia Claude
   subito; se la richiesta tocca un DATO, la modifica passa dall'archivio provvisorio (#511) con il motivo, così vale
   anche per l'indice e per l'anno dopo. Ogni modifica annullabile (versioni per slide).
4. **Capitoli a sinistra**: metti/togli un capitolo intero o una slide sola (dentro = pieno, fuori = grigio).
5. **Sotto la slide niente tabelle**: le 2-3 cose strane in una riga («agosto: 4° più caldo su 43», «2 vigneti senza
   SFE vicina alla vendemmia»); il dettaglio grezzo solo a richiesta.
6. **Onestà verso il cliente**: i dati ricostruiti restano segnati anche nel PDF e nella versione al cliente
   («ricostruito, da confermare con l'azienda»).
7. **Pubblica**: congela la versione, PDF, versione cliente (già fatto in #444).

Ordine dei pezzi aggiornato: A matrici (fatto) → B capitoli + punti 1, 2, 4, 5 → C chat sulla slide (punto 3) →
D meteo a due periodi → E eventi estremi.
