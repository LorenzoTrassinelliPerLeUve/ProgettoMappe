# Report fine stagione 2.0: mappatura delle 83 slide (task #444, tappa 1)

Catalogo: `kit/Catalogo slide.md` (kit di Marco Broggi, versione 03/12/2026). Fonte in Mappe:
- **AUTO** = Mappe la riempie già da sola (giro 1 della #444).
- **DATI** = il dato è nel 4Grapes o nello snapshot `rfs.sqlite` e Mappe lo legge già per il report di fine stagione
  attuale (Qlik): manca solo la slide nel formato del kit (prossime tappe).
- **DB?** = il dato potrebbe essere nel 4Grapes ma Mappe non lo legge: domanda al dba.
- **CONS** = lo mette il consulente (testo, foto, decisioni, documenti). Nel report resta il contenuto d'esempio del kit
  con l'etichetta ESEMPIO finché non lo sostituisce.
- **FISSA** = testo fisso del kit.

Nel codice la stessa classificazione è in `src/ProgettoMappe.Web/ReportFineStagione2/CatalogoSlide2.cs`
(Automatica / Parziale = DATI e DB? / Consulente / Fissa).

| N | Slide | B/O | Fonte | Da dove, in Mappe |
|---|---|---|---|---|
| 1 | Copertina | B | AUTO + CONS | azienda, annata, mese da REPORT; foto e sottotitolo dal consulente |
| 2 | Chi è Perleuve | O | FISSA | testo verificato del kit, foto della squadra |
| 3 | Perché l'azienda ci ha chiamato | B | CONS | richiesta di consulenza, prima visita |
| 4 | Gli obiettivi concordati | B | CONS | report di visita; in parte gli obiettivi Bigot della R6 (`obiettivi_bigot`) |
| 5 | L'azienda in sintesi | B | AUTO | `/campo`: vigneti, vigne, varietà, superficie, anno di impianto. Mancano giacitura, quota, pendenza (non lette), forma di allevamento (`FormaAllevamento` non concessa), mappa (dalla stampa di Mappe, tappa successiva) |
| 6 | Zone omogenee: suoli e NDVI | O | DATI + CONS | NDVI per vigneto (`/srv/mappe-ndvi`); carta dei suoli dal consulente |
| 7 | Le tappe della consulenza | B | CONS | visite e documenti non sono nel 4Grapes |
| 8 | I rilievi della stagione | B | AUTO | `/campo` Rilievi dell'annata per tipo (solo i tipi che Mappe legge per il report) |
| 9 | Passaggio: l'annata | B | AUTO | annata e numero di annate a confronto |
| 10 | L'annata in numeri | B | AUTO | meteo dello snapshot (media dei vigneti con `DatiMeteoStorico`), 1/04-30/08, base 10 °C |
| 11 | Annate a confronto (bolle) | B | AUTO | come la 10, storico dal 1984 |
| 12 | Gradi giorno e massime mensili | B | AUTO | come la 10 |
| 13 | Temperature e piogge mese per mese | O | AUTO | come la 10 |
| 14 | Giornaliero contro un'annata di riferimento | B | DATI + CONS | meteo giornaliero e fasi BBCH (`Sanita.Fasi`); l'annata di riferimento la sceglie il consulente |
| 15 | Giornaliero con piogge e trattamenti | O | DATI | meteo + `Trattamento` (letture del portale, `LettureTrattamenti`) |
| 16 | Giornate calde e notti calde | O | AUTO | come la 10 |
| 17 | Eventi estremi | O | CONS | report di visita, foto |
| 18 | Fenologia | O | DATI | `Sanita.Fasi` (giorno medio delle fasi per vigneto e anno) |
| 19 | Bilancio idrico e irrigazione | O | DATI | DSS Bilancio idrico (`ArchivioRisultatiBilancio`: ET0, irrigazioni) |
| 20 | Passaggio: il vigneto | B | FISSA | |
| 21 | Vigoria visiva | B | DATI | `CalcoloVigoriaReport`, `VigoriaDto.StatoVegetativo` |
| 22 | Legno di potatura | O | DATI | `VigoriaDto.LegnoPotatura`; le «zone» = sottovigneti |
| 23 | Vigoria negli anni | O | DATI | `VigoriaDto` di più anni |
| 24 | Vigneti che sono ripartiti | O | DATI + CONS | vigoria per vigneto negli anni; il legame con la concimazione lo scrive il consulente |
| 25 | Equilibrio SFE e produzione | B | DATI | `Parametri` SFE e PRODUZIONE (VistaIndicePerParametro) |
| 26 | SFE e produzione per varietà | O | DATI | come la 25 con il vitigno |
| 27 | Stato idrico nella stagione | B | DATI | `CalcoloStatoIdricoReport` (rilievi stato idrico) |
| 28 | Stato idrico contro le annate | O | DATI | come la 27, più anni |
| 29 | Stima contro vendemmia | O | DATI | `ProduzioneDto` (Stima / reale) |
| 30 | Produzione per ettaro | O | DATI | `ProduzioneDto.RealeEttaro` |
| 31 | Indice Bigot: i migliori | B | DATI | snapshot Indice Bigot (`CalcoloIndiceBigot`) |
| 32 | Indice Bigot: le componenti | O | DATI | come la 31, per parametro |
| 33 | Maturazione in numeri | O | DATI + DB? | invaiatura e vendemmia da `Sanita.Fasi`; acidità e pH: analisi delle uve, da chiedere al dba |
| 34 | Curve di maturazione | O | DB? / CONS | prelievi di maturazione: da chiedere al dba, altrimenti file del laboratorio |
| 35 | Linfa | O | DB? / CONS | analisi della linfa: da chiedere al dba |
| 36 | Suolo e legami con i rilievi | O | DATI + CONS | report analisi del suolo (`LettureAnalisiSuolo`); il legame da mostrare lo sceglie il consulente |
| 37 | Fallanze e piante in allevamento | O | DATI | `CalcoloFallanzeReport` |
| 49 | Esca: serie storica (dopo la 37) | B se censimento | DATI | `CollezioneEscaDto` per anno |
| 50 | Esca: vigneti più colpiti | O | DATI | `CollezioneEscaDto` per vigneto |
| 51 | Esca: sintomi per tipo | O | DATI | valori della collezione (colpo apoplettico, cronica) |
| 52 | Esca per corpo negli anni | O | DATI | corpo = vigna |
| 38 | Passaggio: la sanità | B | FISSA | |
| 39 | Quadro sanitario | B | DATI + CONS | `CalcoloSanitaReport` (pressione); esito a parole dal consulente |
| 40 | Peronospora | O | DATI | rilievi peronospora (diffusione, intensità) |
| 41 | Oidio | O | DATI | rilievi oidio |
| 42 | Botrite e marciume acido | O | DATI | rilievi botrite e marciume |
| 43 | Sanità dei grappoli alla vendemmia | B | DATI | rilievi pre-vendemmia |
| 44 | Disseccamento del rachide | O | DATI | rilievi rachide, se il tipo è fra quelli letti |
| 45 | Scottature e appassimento | O | DATI | `ScottaturaDto` |
| 46 | Tignole | O | DATI | catture (`CatturePerTrappola`) e nidi |
| 47 | Scaphoideus | O | DATI | catture dei tipi di monitoraggio |
| 48 | Altri parassiti | O | DATI + CONS | rilievi degli altri tipi |
| 53 | Passaggio: difesa e input | O | FISSA | |
| 54 | Strategia di difesa | B | DATI | `Trattamento`, `TrattamentoAvversita`, prodotti (già concessi) |
| 55 | Rame metallo per ettaro | B bio | DATI + DB? | trattamenti con dosi; il titolo in rame del prodotto: da chiedere al dba |
| 56 | Rame: bollettini regionali | O | CONS | bollettini ERSA o regionali |
| 57 | Bilancio dei fitosanitari (5 slide) | B | DATI | trattamenti con dosi ed ettari di più anni; la 5 (prima della consulenza) dal consulente |
| 58 | Concimazioni eseguite | O | DATI | `ConcimazioneReale` (portale, tappa 3) |
| 59 | Gestione del suolo eseguita | O | CONS | registro operazioni dell'azienda |
| 60 | Ore e costi | O | CONS | consuntivo dell'azienda |
| 61-64 | Le prove in campo | B/O | CONS | diario e analisi delle prove |
| 65 | Obiettivi raggiunti? | B | CONS | obiettivi della 4 + dati del report |
| 66 | Conclusioni | B | CONS | |
| 67 | Punti di forza | O | CONS | questionario di fine stagione |
| 68-80 | Il piano della stagione successiva | B/O | CONS | decisioni del consulente (78 calendario: grafico gantt) |
| 81 | Fonti dei dati | B | AUTO + CONS | le fonti delle slide automatiche le scrive Mappe; i documenti il consulente |
| 82 | Glossario | O | FISSA | |
| 83 | Come sono stati fatti i rilievi | O | CONS | protocolli di rilievo |

## In numeri
- **AUTO** oggi: 1, 5, 8, 9, 10, 11, 12, 13, 16, 81 (giro 1), 18, 31, 49, 50 (giro 2), 21, 23, 25, 27 (giro 4): 18 slide.
  Esca 49-50 dal censimento di luglio (tabelle RS_ dello snapshot), come Marco. Giro 5: sanità 39, 40, 41, 43, 45, 46 (24 slide). Giro 6: 14 (giornaliero contro l'annata precedente più calda),
  28, 29, 30, 32, 37, 52, 26 (SFE per varietà), 33 (invaiatura e vendemmia; acidità e pH dal consulente): 33 slide.
  Giro 7: 24 (vigneti ripartiti) e 51 (esca per tipo di sintomo, dalla collezione dell'anno): 35 slide. La **22** (legno di
  potatura in grammi per vite) non si può fare: in Mappe il legno di potatura è un punteggio, non un peso.
- **Difesa e rame (54, 55, 57)**, risposta del dba del 03/12 notte: i trattamenti con le dosi ci sono (`Trattamento`,
  `TrattamentoAvversita.Dosaggio`, già concessi) ma **non** nello snapshot; ettari trattati = superficie dei vigneti trattati
  (regola di Mappe già decisa: `SuperficieFourGrapes`); l'**unità della dose** non è in nessuna colonna (solo per le righe con
  linea di difesa; per le altre va dedotta da `ProdottoVite.CodiceFormulazione`, senza tabella di traduzione: decisione da
  prendere); rame metallo = dose × `ProdottoVite_SostanzaAttiva.PercSostanzaAttiva` / 100 per le sostanze 133 e 158 (titolo
  non verificato, colonna **non concessa**: serve un GRANT o la tabella nello snapshot del dba).
- **DATI** (prossime tappe, nessun permesso nuovo): circa 40 slide, dalla 14 alla 58.
- **DB?**: maturazione (33-34), linfa (35), titolo in rame dei prodotti (55). Domande per il dba.
- **CONS**: circa 30 slide (contesto, prove, conclusioni, piano). Si riempiono nel backend (tappa 3).
