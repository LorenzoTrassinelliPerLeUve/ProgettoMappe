# «Analisi e controllo dell'indice»: la pagina rifatta (task #505)

Richiesta del proprietario (16/12/2026): la pagina della #501 deve spiegarsi da sola. Era una tabella con un riassunto a elenco e
il dettaglio in fondo, con avvisi che non si capivano («Fino alla vendemmia»).

## Com'è adesso

1. **Tre passi in cima**: *Controlla* (quanti vigneti ok, da guardare, con dati mancanti), *Correggi* (quanti corretti, correzioni
   dell'anno prima da confermare, «Cerca le ricostruzioni dei dati mancanti»), *Pubblica* (le correzioni entrano da sole nel report
   fine stagione 2.0, pulsante verso «Prepara e pubblica»). Il passo in cui si è ha il bordo viola, quelli fatti la spunta.
2. **Riquadri che filtrano** la tabella (`vedi=` nell'indirizzo): Tutti, Tutto ok, Dati incompleti, Produzione stimata, Corretti,
   Differenze nel doppio calcolo.
3. **Tabella per gravità** (`Web/IndiceBigot/StatoControllo`): prima i vigneti con parametri mancanti (rosso), poi quelli da
   guardare (giallo: avvisi aperti, doppio calcolo diverso, correzioni dell'anno prima da confermare), poi gli ok (verde). Indice
   nel database e corretto affiancati, con la differenza in verde o in rosso. Una correzione a mano su un parametro che l'avviso tocca
   lo **sistema**: il vigneto torna verde con la nota «✓ … corretto».
4. **Avvisi in parole semplici**: nome corto nella riga (spiegazione al passaggio del mouse), nel pannello la frase intera, il dettaglio
   del vigneto e «Cosa fare» (carica le vendemmie / correggi / usa la ricostruzione). «Fino alla vendemmia» si chiama ora «Rilievi
   fermi prima della vendemmia».
5. **Pannello laterale del vigneto** (`vigneto=`; a tutta larghezza su tablet e telefono): indice prima → dopo con l'effetto, cosa non
   va, i 9 parametri come schede (rilevato → corretto → punti, «fino a N punti»), pulsanti grandi «Usa la ricostruzione», «Usa la
   vendemmia reale», «Usalo anche nel {anno}», «Correggi».
6. **«Come si calcola l'indice»** chiuso in fondo: prima in parole semplici (somma dei punti, ogni parametro ha un massimo), poi
   l'equazione e la tabella dei pesi per i tecnici.
7. **Tablet**: sotto 800 px passi in colonna, riquadri a due a due, la tabella diventa una scheda per vigneto; tasti di almeno 44 px.

## Schermate

`prima/` = la pagina della #501 (le foto per Giovanni), `dopo/` = la pagina nuova, stessi dati veri (Michele Satta e Cusumano –
Tenuta Ficuzza, annata 2026, copie locali). Per rifarle, dalla radice dopo `dotnet build`: `bash docs/specifiche/controllo-indice/ux/giro.sh`.

Test: `StatoControlloTests`.
