# Prova contro i report veri di Marco (tappa 4, task #444)

Report di riferimento: Soldera Case Basse 2026 e Le Vigne di Zamò 2026 (cartella `06 - Esempi` del kit, nel lavoro
`~/progetti/lavori/2026-12-03-report-fine-stagione-2/`). Sono dati veri dei clienti: **non si copiano qui**. Qui ci sono
solo le differenze, descritte a parole.

## Com'è fatta la prova
- **Struttura (fatta, 03/12 sera):** letti i due report e messe a confronto le slide che Mappe fa da sola (titoli, KPI,
  grafici, periodi, fonti, note).
- **Numeri (da fare fuori dal recinto):** il test `ReportFineStagione2EsempiTests` legge i due report e lo snapshot
  `rfs.sqlite` dove sono e stampa affiancati i KPI di Marco e quelli di Mappe. Nel recinto dell'agente automatico non si
  può lanciare sui dati veri; si lancia così:
  `MAPPE_RFS_SNAPSHOT=/srv/mappe-indice/rfs.sqlite dotnet test --filter ReportFineStagione2Esempi --logger "console;verbosity=detailed"`.

## Differenze trovate, con il motivo

| Slide | Marco | Mappe oggi | Motivo / che cosa serve |
|---|---|---|---|
| 10-13, 16 clima | **una stazione fisica** scelta dal consulente: per Soldera quella aziendale, con la serie corretta per un cambio di sensore; per Zamò quella regionale più vicina (ARPA) | media giornaliera dei vigneti dell'azienda con `DatiMeteoStorico` nel 4Grapes | Le regole del kit chiedono una stazione fisica, controllata contro quella regionale. I numeri **non saranno uguali**: Mappe non ha le stazioni regionali né le correzioni del consulente. Serve una scelta: tenere il meteo 4Grapes come base e lasciare al consulente la stazione, o portare in Mappe le serie regionali. |
| 10-13, 16 clima | **periodo diverso per azienda**: 1 aprile-30 agosto per Soldera; marzo-settembre e aprile-settembre per Zamò | sempre 1 aprile-30 agosto | Il periodo va reso una scelta del consulente (tappa 3, backend). |
| 10-12 clima | serie lunga per Soldera (circa 20 annate); per Zamò 5 annate | tutte le annate complete dello snapshot (storico dal 1984), almeno 5 | Coerente con il kit. Il consulente deve poter scegliere da che anno partire. |
| 10 | i sei KPI cambiano da report a report (per Zamò anche la massima del giorno più caldo e le giornate oltre 30 °C) | i sei del report Soldera | Il kit dice di sceglierli in base all'annata: oggi il consulente li corregge con il tasto E; più avanti una scelta fra un elenco di KPI calcolati. |
| 8 rilievi | conta **tutti** i tipi di rilievo dell'export 4Grapes; per Zamò anche le **ore di rilievo** e le giornate | solo i tipi che Mappe legge per il report di fine stagione; nessuna durata | Mappe deve contare tutti i rilievi dell'azienda (dalle tabelle RS_ dello snapshot o da `Rilievo`) e leggere la durata: domanda al dba. |
| 5 / 8 | «parcelle» e «corpi» | vigneti e vigne | Stessa cosa con un nome diverso: corpo = vigna. Da allineare nei testi (scelta di Marco). |
| 14 | annata di riferimento scelta dal consulente, fasi da fonti diverse (laboratorio esterno e BBCH) | non ancora fatta | Tappa successiva: serve la scelta dell'annata nel backend. |
| 18 fenologia | tabella con l'annata, l'anno prima e la media dei 10 anni, «media dei vitigni» | uguale, media dei vigneti (regola del report di fine stagione di Mappe) | Media dei vigneti o dei vitigni: da chiedere a Marco. |
| 31 Indice Bigot | i 12 vigneti migliori con due colori (sopra 87 punti, 85-87), media pesata sugli ettari; KPI «vigneti sopra 87» | i 12 migliori tutti in verde scuro e la media pesata; KPI media aziendale | Le soglie 87 e 85 sono scelte di Marco per quell'azienda, non regole: il consulente le mette se servono. |
| 49 esca storico | per Zamò gli anni prima del 2026 vengono da un report precedente (un anno non rilevato) | solo i censimenti presenti in 4Grapes | Mappe usa solo il 4Grapes: gli anni censiti fuori dal 4Grapes non ci sono. La formula è la stessa (piante con sintomi / piante osservate). |
| 49-50 esca | testo a destra del grafico (che cosa funziona, dove insistere) | solo il grafico e i KPI | Il testo è del consulente (tappa 3). |
| tutte | fonte con la data dell'export | fonte con la data della copia dei dati di Mappe | Normale. |

## Da decidere con il proprietario (e con Marco)
1. Meteo: base 4Grapes con la stazione scelta dal consulente, oppure stazioni regionali in Mappe.
2. Periodo del clima e prima annata della serie: scelta del consulente per azienda (backend).
3. Rilievi: contare tutti i tipi e la durata (domanda al dba).
