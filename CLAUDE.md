# ProgettoMappe

Webapp cartografica **interattiva** per la viticoltura di precisione, integrata con 4Grapes.
Vedi `README.md` per obiettivo, flusso funzionale e stack completo.

## Vincoli non negoziabili

* **Argentiera è un riferimento visivo**, non funzionale: non realizzare video, demo guidate,
  sequenze pre-registrate o percorsi camera obbligati. L'utente deve poter navigare
  liberamente la mappa (pan/zoom/rotate/pitch) in ogni momento, anche subito dopo un `flyTo`.
* **4Grapes è un database esistente, di sola lettura.** Non eseguire mai `dotnet ef migrations
  add`/`database update`, `EnsureCreated`, `EnsureDeleted` o seed verso 4Grapes.
  `FourGrapesDbContext` non ha DbSet: vanno aggiunti solo dopo aver analizzato lo schema reale
  (tabelle, colonne, relazioni, SRID, formato geometrie) — se serve continuare lo sviluppo del
  mapping reale e queste informazioni non sono nel repository, **fermarsi e chiederle**
  esplicitamente invece di inventare nomi di tabelle/colonne.
* **Non committare mai connection string, token o API key reali.** Vanno in
  `dotnet user-secrets` (già configurato per Api e Web) o in variabili d'ambiente.
* **Priorità**: prima aziende/vigneti/geometrie reali su mappa interattiva, poi (solo dopo)
  i layer di precision farming (NDVI, vigore, produzione, zonazioni, meteo, DSS, ...).

## Mapping 4Grapes confermato (dall'analisi dello schema reale)

In 4Grapes **non esiste una tabella `Azienda`**. Gerarchia reale confermata con l'utente:

```
Ente  (= "Azienda" nel modello applicativo; ha anche un self-FK Ente→Ente)
  └─ Vigna   (Vigna.Ente_IdEnte → Ente.IdEnte)
       └─ Vigneto   (Vigneto.Vigna_IdVigna → Vigna.IdVigna; PK: IdVigneto)
```

Decisione presa: **`Vigna` resta un join trasparente nel repository**, non un livello UI in più.
`GetVignetiPerAziendaAsync(entId)` interroga `Vigneto JOIN Vigna ON Vigneto.Vigna_IdVigna =
Vigna.IdVigna WHERE Vigna.Ente_IdEnte = @entId` — l'app resta a 2 livelli (Azienda → Vigneto).

Geometria: colonna `Vigneto.Poligono` (tipo `geometry`, WKT ottenibile con `.STAsText()`).
`Vigneto.Area` (geography) e `Vigneto.Coordinate` risultano sempre `NULL` nel campione: **non
usarle**. SQL Server non genera GeoJSON nativamente: va convertito da WKT lato applicazione.

SRID non uniforme sui dati reali (0 su ~6367 righe, 4326 su ~6473): **trattare sempre le
coordinate come WGS84** (lon/lat in gradi), ignorando l'SRID dichiarato quando è 0 — decisione
confermata con l'utente, non dedurla di nuovo.

Superficie mostrata in UI (decisione confermata con l'utente dopo l'analisi dei dati reali,
logica in `Repositories/FourGrapes/SuperficieFourGrapes`): candidati **> 0** (NULL, 0 e
negativi ignorati) nell'ordine `SuperficieMisurata` → `SuperficieDichiarata` →
`SuperficieCalcolataDaGis` → `Superficie` (è l'ordine del gestionale: `Superficie` =
`COALESCE(Misurata, Dichiarata, CalcolataDaGis)` nel 97% dei casi, ed è l'unica valorizzata su
~2.600 vigneti). Le altre colonne `Superficie*` (`SuperficieCalcolataDaDB`, `Superficie_ABACO`,
`SuperficieDaDEM10m`) non si usano.
**Unità**: ~95% dei valori è in **m²** (verificato contro l'area del poligono); una minoranza
(~24 vigneti) è già in ettari. Il DTO espone sempre `superficieEttari`. Con un poligono: si usa
il primo candidato coerente con la sua area in m² (rapporto 0,5–2 → / 10.000) o in ettari
(× 10.000 nel rapporto 0,5–2 → invariato); i candidati ambigui si saltano e, se nessuno è
coerente, `superficieEttari` è `null` (meglio mancante che palesemente errata). **Senza
poligono** si usa il primo candidato **assumendolo in m²** (convenzione prevalente, non
verificabile). Tolleranza fissa ×2: non allargarla per recuperare casi singoli.
**Poligoni enormi** (richiesta del proprietario, 2026-10-13; es. vigneti 16792/16793, ~30.000 ha):
controllo esplicito in `Repositories/FourGrapes/QualitaGeometrie`, soglia
`QualitaGeometrie:SogliaEttari` dell'Api (500; ≤ 0 = spento). Oltre la soglia il vigneto resta in
elenco senza geometria (`GeometriaNonAttendibile` nel DTO, nota «geometria non attendibile» nella
UI, Warning nel log con gli IdVigneto); la superficie si risolve come **senza poligono** e, se
supera anche lei la soglia, resta `null`. Il poligono non si corregge.
**Vigneti solo punto** (task #64, dba 2026-10-13): in 4Grapes non ci sono punti né linee nei poligoni
(tutti Polygon/MultiPolygon; le tabelle `Morfometria*` sono vuote e non servono). Un vigneto con
`Poligono` NULL ma `Latitudine`/`Longitudine` (decimal(15,12), gradi WGS84 nell'ordine giusto: 63 nel
perimetro, es. Monsupello 1673) diventa un Point (`Vigneto.SoloPunto`, `FourGrapesVignetiRepository.
PuntoGeoJson`, scarta 0/0 e fuori intervallo); un WKT rotto o enorme **non** si sostituisce col punto.
Pallino sulla mappa, «solo punto» in elenco, interruttore nei Filtri; **fuori dai totali di
superficie** (`RiepilogoAziendaDto.VignetiSoloPunto`); strato «punti» a parte nell'export.

**Repository reale implementato**: `FourGrapesAziendeRepository`/`FourGrapesVignetiRepository`
(`Repositories/FourGrapes/`) fanno query SQL dirette (non LINQ/DbSet) sulla connessione di
`FourGrapesDbContext`, che resta senza DbSet. `Ente`: `IdEnte` (PK), `RagioneSociale`
(NOT NULL), `NomeCommerciale` (nullable, preferito come nome se presente; il nome scelto viene
solo `Trim()`-ato — nessun filtro su nomi/codici tipo `#ARZACHENA_PI_CA_01_SU` finché non c'è
una regola funzionale). Righe segnaposto
note da escludere con `IdEnte > 0`/`IdVigneto > 0`: `IdEnte -1` (">> Azienda da codificare"),
`IdEnte 0` ("NON USARE"), `IdVigneto -1` (">> Vigneto da codificare"). `WktGeoJsonConverter`
(`Infrastructure/GeoJson/`) converte il WKT in GeoJSON (Point/MultiPoint/LineString/
MultiLineString/Polygon/MultiPolygon).
**Dati sporchi**: le letture passano da `Repositories/FourGrapes/LetturaSicura` (NULL, tipo
inatteso o valore non convertibile → null, mai eccezione) e non usano `GetString`/`GetInt32`
diretti. Una riga senza Id leggibile si salta; nomi mancanti → "Azienda {Id}"/"Vigneto {Id}";
un WKT malformato (`WktGeoJsonConverter.TryToGeoJson` → false) lascia il vigneto in elenco
senza geometria. Righe saltate e WKT rotti si contano nel log (Warning), con i primi IdVigneto.
Da verificare col dba: `v.Poligono.STEnvelope()` nella query dei vigneti potrebbe fallire su
geometrie non valide (`STIsValid() = 0`); in quel caso usare `MakeValid()` anche lì.
Test in `LetturaRigheSporcheTests` (righe costruite con un `DataTable`).

**Indici BIGOT** (`dbo.VistaIndiceBIGOT`, SELECT concesso all'utente `ProgettoMappe_ReadOnly`, che
non è `db_datareader`: ogni nuovo oggetto 4Grapes richiede un GRANT esplicito). Una riga per
(Anno, IdVigneto), 2019–2026, ~112.000 righe. `NumParametri` = parametri disponibili (max 9),
`Peso` = somma dei loro pesi, `Punteggio` = somma pesata (≤ Peso): **punteggi con completezza
diversa non sono confrontabili** → il tematismo Punteggio usa solo i vigneti 9/9. Vigoria,
Morfologia, RegimeIdrico sono classi testuali ordinate; Produzione è in kg/ceppo (altre unità non
note); Punteggio e Ampelopatie sono 0–100 con 100 positivo (scala rosso→verde), gli altri senza
direzione nota (scala neutra). `EtaVigneto` contiene anomalie (negativi, anni al posto dell'età):
mostrate come "Dato anomalo", non corrette. **La vista impiega 30–40 s per qualsiasi query**, anche
filtrata: l'Api la legge tutta una volta in background (`CacheIndiciBigot`, riletta ogni 12 h) e
serve le aziende dalla memoria; l'endpoint risponde `Pronto = false` finché non è caricata.
Classificazione e colori dei tematismi sono in C# (`Web/Tematismi/TematismiBigot`, soglie
numeriche provvisorie); il JS riceve solo IdVigneto → indice colore (feature-state `tema`).
**4Grapes non ha scale colori né soglie per il BIGOT** (dba, 2026-10-13: le decide l'app). Le classi
testuali sono calcolate nella vista (Vigoria su soglie del valore, Morfologia/RegimeIdrico da
`floor(valore)`): un valore testuale non previsto va nella classe "Altro" (colore proprio, Warning
nel log una volta per valore), mai in "Nessun dato". Soglie della vista (dba, 2026-10-13), scritte
in legenda: Vigoria ≤1 / <2,5 / <4 / <5,5 / <7 / <8,5 / <10 / ≥10; Morfologia floor 1 = Molto
compatto … 6 = Molto spargolo; RegimeIdrico floor 0 = Assente … 4 = Molto severo; fuori range → NULL.
Legenda: "Nessun dato" (riga BIGOT nell'anno, parametro vuoto, classe -1) è distinto da "Non
valutato nel {anno}" (nessuna riga nell'anno, -2; voci fuori scala solo se contano vigneti,
`Web/Tematismi/LegendaTematismo`); clic su una voce = filtro di mappa ed elenco
(vedi `docs/mappe/mappa-interattiva.md`). Anni con le pillole «Anno»/«Confronta con» su una barra
dei soli anni con dati; **confronto fra due anni** (`Web/Tematismi/ConfrontoBigot`, `da=` nel link,
task #49): 5 classi per grandezza con verso e soglie per parametro in `Tematismi:Confronto` del Web.
**I valori per parametro della vista sono misure grezze, non punteggi** (dba, 2026-10-13): il verso
(alto/basso/ottimo centrale) è dedotto dalle curve di 4Grapes, **proposta da confermare col
proprietario** (tabella in `docs/mappe/mappa-interattiva.md`). Tipi della vista: interi Anno, IdVigneto,
NumParametri, Punteggio, Peso, EtaVigneto; varchar le tre classi; decimal(38,2) gli altri.
`dbo.ParametroIndice` (limiti e pesi dei 9 parametri, somma pesi 223) **non** è concessa. La mappa
di 4Grapes (`VistaStatisticheIndiceBIGOTMappaVigneti`, non concessa) mostra il punteggio solo con
`Peso >= 190`, non con 9/9 parametri.
Ricarico a comando: `POST api/indici-bigot/ricarica` (202 / 409 se già in corso), stato in
`GET api/indici-bigot/stato` (pronto, in caricamento, ultimo aggiornamento, ultimo errore).

**Report «Indice Bigot»** (task #189, pilota «portale al posto di Qlik»; rifà l'app Qlik «INDICE BIGOT - REPORT»):
pagina `/indice-bigot` (voce del menu) e `/indice-bigot/parita`. Dati da **snapshot notturno**, mai da 4Grapes a ogni
clic: `Api/Servizi/AggiornamentoSnapshotIndice` alle 3 italiane (e all'avvio se manca o ha > 26 h) legge con
`FourGrapesFonteIndiceBigot` `VistaIndicePerParametro` e `VistaIndicePerParametro_Sub` **con due SELECT separate**
(la join con `VistaIndicePerVigneto[_Sub]` di Qlik dura ore: NumParametri si conta) più Ente/Vigna/Vigneto/Vitigno/
V_SubVigneto, e scrive `Infrastructure/Repositories/IndiceBigot/SnapshotIndiceBigot` (SQLite `IndiceBigot:Database`,
produzione `/var/lib/mappe/dati/indice-bigot.db`; non scrivibile → cartella temporanea). GRANT SELECT sulle due viste
chiesto il 12/11 (prima negato). Endpoint `GET api/aziende/{id}/indice-bigot`, `GET api/indice-bigot/stato`,
`POST api/indice-bigot/ricarica`. Formule di Qlik in `Web/IndiceBigot/CalcoloIndiceBigot` (indice = somma dei
Punteggio non arrotondata; KPI e media solo vigneti con 9 parametri, media pesata con `Vigneto.Superficie` grezza;
classi di vigoria del foglio storico 8,2/7, confermate dal proprietario; stress idrico e sanità da `Max`; pesi dei
parametri copiati perché `ParametroIndice` non è concessa). Excel `/indice-bigot/esporta` (`ExcelIndiceBigot`,
ClosedXML). **Parità con Qlik** (`ParitaQlik`, tolleranza 0,05) contro
`~/progetti/lavori/2026-11-12-pilota-indice-bigot/verita-qlik.json` (`IndiceBigot:VeritaQlik` del Web): test
`ParitaQlikTests` (sui dati veri: `MAPPE_INDICE_SNAPSHOT=… dotnet test --filter ParitaQlik`).
**Per vigna/vitigno e quadranti** (task #194, fogli 4–7 di Qlik): `Web/IndiceBigot/RiassuntoIndice` (testato in
`RiassuntoIndiceTests`). Tabella, righe per **nome** di vigna/vitigno come la dimensione di Qlik: indice = media
**semplice** dei vigneti con 9 parametri (decisione del proprietario, 12/11: **non** pesata), vigoria su tutti i vigneti,
gli altri parametri sui soli completi, stress idrico da `Max`, età = anno corrente − `AnnoImpianto` (`AVG(EtaImpianto)`) su **tutti** i vigneti del gruppo, anche senza indice
nell'anno (Qlik carica la tabella Vigneto intera; parità verificata il 12/11),
ettari dei soli vigneti con 9 parametri; fogli «Per vigna»/«Per vitigno» nell'Excel. Quadranti
(`Components/QuadranteIndice.razor`, SVG): scala e fasce colorate dei gauge di Qlik copiate in `IndiceBigot/QuadrantiQlik`
(da `quadranti-qlik.json`, task #195; sanità in % invece di 0–1), lancetta sulla misura del gauge di Qlik (tutti i
vigneti, stress idrico da `Avg`, età = anno dell'indice − AnnoImpianto), sotto il punteggio; vista «Barre/Quadranti» in
localStorage. La parità controlla `per_vigna`/`per_vitigno` e `indicatori` della verità (formato in `verita-qlik.md`,
«Estensione task #195») solo con l'anagrafica vera (`conAnagrafica`), quindi sullo snapshot e nella pagina di parità.
**Report PowerPoint** (task #198, al posto dell'automazione Qlik «IB_REPORT», specifica in
`~/progetti/lavori/2026-11-12-pilota-indice-bigot/report-ppt/specifica.md`): «Scarica il report PowerPoint» accanto a
«Scarica in Excel», `/indice-bigot/powerpoint` del Web (stessi parametri dell'Excel). `Web/IndiceBigot/PowerPointIndiceBigot`
dà copertina + le slide di Qlik nello stesso ordine (istogramma+KPI, vigneti, per vigna, per vitigno, 3 slide di quadranti,
9 storici, sottovigneti) e in fondo le note metodologiche (fonte, data dei dati, i 9 parametri; task #197), sempre
tutte anche senza dati; tabella dei vigneti con l'indice dell'anno prima, logo Perleuve (`Report/Risorse/logo-perleuve.png`,
risorsa dell'assembly, `LogoReport`) in copertina e nel piè di pagina «[logo] 4Grapes · Indice Bigot · {azienda} · {anno} ·
generato il {data}», con i numeri di `CalcoloIndiceBigot`/`RiassuntoIndice`; `Avvisi`
(meno della metà dei vigneti con 9 parametri, parametri assenti nell'anno) nella pagina e in copertina. Nome
«{Azienda} - Indice Bigot {anno} - {AAAA-MM-GG HHmm}.pptx» (`Report/NomeFileReport`). Il generatore **comune ai report**
è `Web/Report/PresentazionePptx` (OpenXML scritto a mano, nessuna immagine: tabelle vere che vanno a capo oltre 25 righe,
grafico a colonne vero con foglio Excel incorporato, quadranti a forme) con il modello in `Report/ModelloReport`.
Test `PowerPointIndiceBigotTests` (validatore OpenXML, ordine delle slide, numeri uguali alla pagina; sui dati veri con
`MAPPE_INDICE_SNAPSHOT`, file salvati in `MAPPE_PPT_CARTELLA`). SharePoint non ancora (serve il permesso Graph).

**Report fine stagione** (task #201, a tappe; rifà l'app Qlik «REPORT FINE STAGIONE», formule e regole in
`~/progetti/lavori/2026-11-12-report-fine-stagione/` (`struttura.md`, `schemi.md`, `regole-script.md` del principale,
`dati.md` del dba). Pagina `/report-fine-stagione?azienda=&annata=&lingua=en`; testi IT/EN solo in
`Web/ReportFineStagione/TestiReport` (un dizionario unico), sezioni nell'ordine del sommario di Qlik in `SezioniReport`.
Meteo: `GET api/aziende/{id}/report-fine-stagione/meteo` (`IFonteMeteoReport`; oggi `FourGrapesFonteMeteoReport` da
`dbo.MeteoGiornaliero`, solo dal 2026: **lo storico `4g_Storico` non si dà a Mappe** (decisione del 12/11), arriverà
dallo snapshot del dba). `AnnataAgraria` non è concessa: si ricava dalla data (dal 1/11). **Tutte le misure meteo usano solo
i vigneti con `Vigneto.DatiMeteoStorico = 1`** (come Qlik, confermato dal proprietario) e fasi a date fisse
(`CalcoloMeteoReport.Fase`). `MeteoPerFase` rifà l'`Aggr` di Qlik (livello vigneto / vigneto+annata / giorno) e tiene
le varianti dei fogli (Tmax e dev. st. per giorno d'inverno, confronti «/10» dei giorni caldi e di pioggia): non
«uniformarle» senza la verità di Qlik. Test `ReportFineStagioneTests`, `MeteoPerFaseTests`.
**Snapshot del dba** (`rfs.sqlite`, rifatto alle 3:10, `ReportFineStagione:Snapshot` dell'Api: primo percorso che esiste fra
`/srv/mappe-indice/rfs.sqlite` e la copia per l'anteprima): `Infrastructure/Repositories/ReportFineStagione/
SnapshotReportFineStagione`, sola lettura, tabelle già filtrate sui vigneti di Qlik (gruppi 1, 3, 4, 24, 34), vista `Meteo` =
storico + anno in corso (storico **dall'annata 2015**: le medie a 30 anni sono più corte di Qlik finché il dba non lo allarga).
Endpoint `…/report-fine-stagione/meteo` (snapshot, senza file da 4Grapes), `/campo` (suolo, scottature, vigoria, produzione;
204 senza snapshot), `/controlli` (tabella `_controlli`: righe filtrate per ragione sociale, mostrate in cima alla pagina).
Tappa 3 nel Web: `CalcoloCampoReport` (suolo foglio 42, scottature 43–44 ponderate sulla superficie), `CalcoloVigoriaReport`
(fogli 45–46, classi e contachilometri di Qlik, `Components/Contachilometri.razor`), `CalcoloProduzioneReport` (fogli 50–54,
anno = annata scelta al posto del 2026 scritto in Qlik), sezione XI = collegamento a `/indice-bigot`.
**Tappa 4** (task #203): lo snapshot ha lo storico dal 1984 e le tabelle del dba `MeteoMedieStoriche*`/`MeteoAnnataAzienda`;
le medie 5/10/30 anni dell'app coincidono con quelle (test `MedieStoricheDbaTests` sui dati veri con `MAPPE_RFS_SNAPSHOT`).
`/campo` porta anche i rilievi dei tipi dei fogli (`SnapshotReportFineStagione.TipiRilievo`, più quelli con BBCH o generazione),
la collezione dell'esca, SFE/PRODUZIONE di `VistaIndicePerParametro`, nomi di gestioni chioma/sottovigneti/tipi e le fasi
fenologiche già ridotte in SQL. Calcoli: `CalcoloStatoIdricoReport` (fogli 38–41, settimana = `Week(DayNumberOfYear())` di
Qlik; pre-alba 165 del report ENG), `CalcoloChiomaReport` (47–49), `CalcoloFallanzeReport` (55; «% capitozzate» non è nello
snapshot), `CalcoloSanitaReport` (26–36, 71), `PioggiaCumulata` (23–24). **PowerPoint** `PowerPointFineStagione`: una slide
per foglio nell'ordine delle automazioni Qlik (`SlideIt` 71, `SlideEn` 75 con le ripetizioni dell'ENG), titoli `slide.*` in
`TestiReport`, slide IB = `PowerPointIndiceBigot.SlideIndice` coi titoli del report; grafici a più serie/linee in
`PresentazionePptx.GraficoSerie`. **PDF** = il PowerPoint convertito da LibreOffice (`Report/ConvertitorePdf`, `Report:Soffice`
del Web, vuoto = spento; serve /tmp scrivibile). Rotte `/report-fine-stagione/powerpoint|pdf?azienda=&annata=&lingua=`.
PDF **mai dentro la richiesta**: coda da uno in background, cache in `Report:CartellaPdf`, 10 minuti al massimo, pagina «in
preparazione» che si ricarica (LibreOffice arriva a 1,9 GB e >10 s a slide sulle tabelle larghe: `Report:Soffice` può essere
`systemd-run --user --scope -q -p MemoryMax=1500M soffice`). Tabelle oltre 17 colonne spezzate (`PresentazionePptx.MassimoColonne`).
**Parità con Qlik** (tappa 5–6, `ParitaFineStagione`, test `ParitaFineStagioneTests` con `MAPPE_RFS_SNAPSHOT`, verità
`verita-qlik.json` del lavoro): confronto per slide, scarti «voluti» con la causa in `ParitaFineStagione.Spiegazione`, soglia
`DaCapireMassimo`. Trovato: settimane di Qlik **domenica–sabato** (`PioggiaCumulata.SpostamentoSettimana`); fogli 15–18 di
Qlik su **tutte** le aziende con meteo storico (errore di Qlik: l'app resta per azienda, `MeteoPerFase.Calcola(…, meteoInvaiatura)`
per copiarlo); la selezione dell'annata agraria in Qlik restringe i fogli collegati al meteo ai vigneti con meteo
nell'annata (`FogliCollegatiAlMeteo`, `SoloVignetiConMeteo`: oggi solo nella parità, l'app usa tutti i vigneti) e rende lo
«storico» delle slide 23–24 uguale all'annata; pioggia settimanale con la media per vigneto e giorno (meteo doppio di San
Giacomo); `Day_Ref` = giorno + `Yearend(Today())` alle 23:59:59. Tappa 7 (task #204): con un'annata passata i fogli di
campo di Qlik (cruscotto, fallanze, stime, apici, nidi, vigoria…) mostrano i dati dell'**anno più recente** (scarti voluti
riconosciuti con `Nostri(…, annoDati)` + `Confronta(…, annoPiuRecente)`; l'app resta sull'annata scelta); «% vigneti
monitorati» di Qlik = vigneti con rilievi della selezione / tutti; il 31/10 (giorno 365) va nella settimana 53
(`PioggiaCumulata.SettimanaAgraria`), il 1/11/2025 Qlik lo mette lì e l'app no; rilievi arrivati dopo l'ultimo caricamento
di Qlik in `ParitaFineStagione.DopoQlik`. Tappa 8: anche nell'anno solare (foglio 23) gli ultimi giorni di dicembre vanno
nella 53; Qlik elenca vendemmie senza produzione con la sola età; SFE annuale e KPI della fenologia di Qlik sui vigneti della
selezione; storico BBCH: anno precedente e media storica su tutti i vigneti. Task #205: `DayNumberOfYear` di Qlik conta
**su 366 giorni** (negli anni non bisestili dal 1/3 un giorno in più: `SnapshotReportFineStagione.GiornoQlik`), quindi
`GiornoMese` legge il giorno su un anno bisestile (data vera; Qlik la mostra un giorno avanti dal 1/3); i KPI della vendemmia
di Qlik partono da `Max(Anno_Vendemmia)`, non dall'annata (scarto voluto). Parità: 0 numeri da capire.
Storici dell'Indice Bigot solo con gli anni che hanno dati. Grafici veri al posto di tabelle (giro 3 della #204):
`PresentazionePptx.Dispersione` (scatter XY con etichette, ≤ 60 punti), `Pannelli` (fino a 4 grafici a punti per slide),
`GraficoSerie(…, soloPunti)` (distributionplot); esposizione/orientamento dei vigneti nello `/campo`. Differenze volute
documentate in `decisioni.md` del lavoro (test `CauseVolute_DocumentateInDecisioni`) e in fondo alla pagina. PDF a pezzi: `Report/ConvertitorePdf.Pezzi` + `pdfunite`, impostazioni in
`Web/Report/LEGGIMI.md`. Nel recinto LibreOffice non parte (/tmp): prove vere del PDF solo fuori.

**Report fine stagione 2.0** (task #444, a tappe; tutto in `docs/specifiche/report-fine-stagione-2/`: `LEGGIMI.md`,
`mappatura.md` delle 83 slide): il report a slide del kit di Marco Broggi. Il modello HTML del kit è copiato **senza modifiche** in
`Web/ReportFineStagione2/Kit/` (risorse `rfs2.*`; aggiornare il kit = sostituire il file); `ModelloKit` sceglie le slide
(`data-scheda`, ordine di `CatalogoSlide2`, esca dopo la 37) e scrive `REPORT` e `DATI` con **solo** i grafici di Mappe (mai i
numeri d'esempio del modello). Slide automatiche in `SlideAutomatiche2` (clima in `ClimaReport2`: 1/04-30/08, base 10 °C, ≥ 95%
dei giorni, ≥ 5 annate precedenti); fenologia, Indice Bigot ed esca in `SlideVigneto2` (sui calcoli del fine stagione e di
`CalcoloIndiceBigot`); le altre restano del modello con l'etichetta ESEMPIO. Rotta `/report-fine-stagione-2/report`.
Scelte del consulente (decisioni del 03/12) con le fondamenta R2, report `rfs2` (`ImpostazioniReport2`, pagina
`/report-fine-stagione-2/prepara`): per azienda (edizione `tutti`) periodo del clima, prima annata, vigneto stazione e nome;
per annata mostra/nascondi `rfs2.slide.N`. Meteo giorno per giorno: vigneto scelto → storici → altri vigneti (ripiego scritto
nella fonte). Slide 8 conta **tutti** i tipi da `Sanita.Conteggi` (come l'export di Marco). Esca 49-50 dal **censimento di
luglio** (`CensimentiEsca`: rilievi tipo 9 di luglio dalle tabelle RS_ via `report-settimanale/rilievi`, una riga di collezione
per pianta; ripiego = collezione per anno). Vigoria (21, 23), SFE/produzione (25), stato idrico per vigna (27) in `SlideCampo2`;
sanità (39 quadro, 40-41 peronospora/oidio per settimana, 43 grappoli da agosto, 45 scottature, 46 voli) in `SlideSanita2`;
stato idrico negli anni (28), stima/vendemmia (29), q/ha (30), componenti IB (32), fallanze (37), esca per vigna (52) in
`SlideProduzione2`; giornaliero (14, riferimento predefinito = annata precedente con più gradi giorno) in `SlideGiornaliero2`;
ripartiti (24) ed esca per tipo (51) in `SlideAltre2`. Il report vero sta a `/report-fine-stagione-2/{azienda}/{annata}/Report fine
stagione AAAA.html` (`/report` rimanda lì): il tasto E del kit salva le correzioni con il **percorso** come chiave, quindi uno per
azienda e annata.
Difesa e rame (54 interventi, 55 rame per ettaro, 57 quantità) in `SlideDifesa2` dalle tabelle del dba #446 dello snapshot
(`LeggiDifesaAsync`, `GET …/report-fine-stagione/difesa`): solo trattamenti **visibili**, suggeriti segnalati con «*», un prodotto
una volta per trattamento, liquidi 1 l = 1 kg (Marco). Opzione B (15/12): correzioni del tasto E salvate in Mappe per slide
(`CorrezioniTesti`, commenti `rfs2.testi.N`, POST `…/{azienda}/{annata}/correzioni`; script di Mappe prima delle funzioni del kit,
selettore uguale al kit: test `Correzioni_StessoSelettoreDelKit`). PDF dal server (B4): `…/{azienda}/{annata}/pdf`, la pagina
stampata da Chromium con `?stampa` (`ConvertitorePdf.RichiediHtml`, stessa coda e cache; `Report:Chromium` del Web, «~/» e «*» nel
percorso: in anteprima la **headless shell** di Playwright (il Chromium completo resta appeso), nel contenitore la headless shell
di Chrome for Testing a versione fissa perché su Ubuntu `chromium` è uno snap; test `Pdf_Vero_ConIlChromiumDellAnteprima`). Foto del
consulente (B2, `FotoReport2`): tasti nel modo E, tabella `foto` della reportistica (`PUT …/foto`, tipo dai primi byte), messe nella
pagina come `data:` al posto «{slide}.{i}» / «{slide}.sfondo». Pubblicazione (B3): la pagina congelata (`ReportFineStagione2.PaginaAsync`)
è il contenuto della pubblicazione `rfs2`, senza PowerPoint (`ReportisticaController.SoloPagina`), servita a `…/pubblicato/{pagina}`
e `…/pubblicato/pdf`; chi è in consulenza vede solo quella. Dati dietro la slide (16/12, solo interni): in Prepara il titolo apre
`/report-fine-stagione-2/slide?azienda=&annata=&n=` (anteprima + righe grezze per slide da `DatiSlide2`, Excel `…/slide/{n}/excel`).
Correzioni di Giovanni (task #513, proposta del resto in `docs/specifiche/linee-guida-giovanni-2026-12-16/PROPOSTA.md`): slide 23 =
colonne impilate per classi di vigoria e anni (colori di `Tematismi:Vigoria`), etichette delle medie esplicite («media delle temperature
medie/massime»), gradi giorno della 12 sulle ultime `MassimoAnnateColonne` (15) annate, `AdattaTesti` (stile in più,
**impaginazione fissa**: il rimpicciolimento in JavaScript nel PDF non agiva). Bozza statica con dati inventati in `wwwroot/bozze/linee-guida-giovanni/`. **Prepara a capitoli** (pezzo B):
`CatalogoSlide2.Capitoli` (ogni slide in un capitolo solo; l'esca sta con la sanità), linguette verde pieno/in parte/grigio, «metti/togli
tutto il capitolo» (una scelta per slide), sotto ogni slide solo le cose da guardare di `CoseStrane2` (test `PreparaCapitoliTests`).
Test `ReportFineStagione2Tests`; prova contro i report di Marco in `prova-esempi.md` (i report d'esempio sono dati dei clienti:
**mai** copiarli nel repo; `ReportFineStagione2EsempiTests` li legge dove sono, con `MAPPE_RFS_SNAPSHOT`).

**Report settimanale** (task #213, a tappe; rifà l'app Qlik «REPORT SETTIMANALE» IT/ENG, lavoro in
`~/progetti/lavori/2026-11-13-report-settimanale/`; **specifica nel repository** in `docs/specifiche/report-settimanale/`:
struttura, schemi, regole-script, automazione, `dati/DOY_WEEK.csv` e `WEEK_REF*.csv`). Pagina
`/report-settimanale?azienda=&settimana=AAAA-SS&lingua=en`. Settimana = `Week(DayNumberOfYear())` di Qlik: giorno di Qlik
su 366 giorni letto nella tabella `DOY_WEEK.csv` (1/1 = settimana 53), etichette da `WEEK_REF.csv`, entrambe risorse del
Web (`Web/ReportSettimanale/SettimanaQlik`); predefinita quella di oggi. **La colonna `Week` del dba (RS_Rilievo) non si usa**:
conta il giorno su 365 e negli anni non bisestili un giorno a settimana finisce nella settimana prima (22/7/2026: dba 29, Qlik
30; trovato con la verità LAORE, task #220); `CalcoloSettimanale.Settimana` usa sempre `SettimanaQlik.Di`.
**Verificato con la verità (task #214)**: KPI, tabelle e grafici per vigneto usano **solo la settimana scelta**
(`SelezioneSettimanale.Settimana`, `SettimanaReport.Nella`); le linee per settimana (BBCH, stato idrico, catture, meteo) l'anno
fino a quella settimana (`Stagione`; in Qlik un punto solo, differenza voluta). Qlik, selezionando solo `Week`, mostra
l'**ultimo anno con rilievi in quella settimana** e come denominatori i vigneti con rilievi in quella settimana in un anno
qualsiasi: il portale usa l'anno scelto e tutti i vigneti (differenze volute; la parità rifà Qlik in `ParitaSettimanaleQlik`
dei test). Dati dalle tabelle **RS_** del dba (task #212, `dati-dba.md`): rilievi per `IdAziendaDaApp` con presenza avversità
(S22), germogli (slide 13) e IdRilievo (contato al millesimo come Qlik), danni (`RS_VistaDanniDaAmpelopatie`, slide 3: Qlik
tutti gli anni, il portale l'anno scelto), collezione dell'esca per rilievo, meteo per settimana (`RS_MeteoSettimana`, slide in
più «Andamento termo pluviometrico»: in Qlik vuota, decisione provvisoria del boss), controlli `RS_RiepilogoSettimana` in cima
alla pagina e in copertina, fasi della slide 7 come Qlik dal modello giornaliero `ModelloBBCH` (cascata 9→8→7, 68→63, 83→81,
vendemmia 89 da `RS_Vendemmia`; media sulle coppie vigneto–anno).
Slide nell'ordine dell'automazione (`SezioniSettimanale`: 18 IT, 12 ENG), testi solo in `TestiSettimanale`, schemi di Qlik in
`CalcoloSettimanale` (S03 pesata sulla superficie, S21 copertura, S22 senza danno, S12 stato idrico, S10/S02 vigoria, S18b
generazioni, catture, BBCH per settimana, esca), fasce dei contachilometri copiate. `GET api/aziende/{id}/report-settimanale/
rilievi?da=&a=` (≤ 6 anni): dallo snapshot `rfs.sqlite` con le misure (`SnapshotReportFineStagione.LeggiRilieviAsync`), senza
file da 4Grapes (`FourGrapesFonteRilieviSettimana`: solo tipo, data e BBCH di `VistaRilievoBBCH` come tipo 0); superfici,
vigneti, superfici e vigoria dal `/campo` del fine stagione. Slide 8–9 = BBCH per vitigno e settimana. **PowerPoint**
`ReportSettimanale/PowerPointSettimanale` (una slide per foglio: 18 IT, 12 ENG, più il meteo; nei fogli con grafico e
contachilometri questi diventano tessere), nomi come le automazioni («AAMMGG - azienda - Report settimanale», «WEEK_REF -
azienda - Weekly Report»), rotte `/report-settimanale/powerpoint|pdf?azienda=&settimana=&lingua=` (PDF dalla coda/cache di
`ConvertitorePdf`, chiave `rs-…`). **Parità** (`ParitaSettimanale`): ogni numero della verità si riconosce dalla formula di
`struttura.md` (`Firma` → nome stabile `s03.int.12.2-5`, `s22.28.tutti`, `s7.fase1.annata`…); test
`ParitaSettimanale_SullaVeritaDiQlik` (snapshot da `MAPPE_RFS_SNAPSHOT` o /srv/mappe-indice/rfs.sqlite), solo le 3 selezioni
riuscite in Qlik (425/46, 425/45, 2254/45: nelle altre Qlik non aveva rilievi e mostra altre aziende), rilievi dal 5/11/2026 esclusi
(dopo il caricamento di Qlik), danni del 2026 (anno scritto nello script, dba), vendemmia da `Max(Anno_Vendemmia)`. Si
confrontano anche le righe dei grafici con etichetta (`FirmaRiga`/`MisureRighe`/`ConfrontaRighe`: slide 2 per tipo, 4 e 6 per
vigneto, 16, 17); linee per settimana e distribuzioni senza etichette no. 1.736 confronti: 1.698 tornano, 38 voluti
(`ParitaSettimanaleQlik.Voluta`: fasi, vendemmia, vigoria e danno pesati da Qlik sui vigneti associati alla settimana, insieme
non riproducibile dallo snapshot; storico fasi da `4g_Storico`; vendemmia 2026 non più nel DB, dba #215), 0 da capire.
Test `ReportSettimanaleTests`, `PowerPointSettimanaleTests`.
**Report settimanale LAORE** (task #217, pagina separata `/report-settimanale-laore`, piano e differenze volute in
`docs/specifiche/report-settimanale-laore/piano.md`): **per Provincia/Comune, non per azienda**, come l'app Qlik. Perimetro
dello script (dba #218, decisione provvisoria del boss): aziende `IdTipoEnte = 1` con vigneti in Sardegna (`RS_VignetoMaps`),
**non** `Perimetro:Gruppi` né il gruppo 32. Api `api/report-settimanale-laore/luoghi|rilievi` (solo snapshot, stessa query
del settimanale con un altro filtro: `RilieviEscaRsAsync`); Web `ReportSettimanaleLaore/` (`CalcoloLaore` per provincia sopra
`CalcoloSettimanale`, 17 fogli in `SezioniLaore`, testi IT in `TestiLaore` con quelli comuni dal settimanale, `PowerPointLaore`;
nessuna automazione Qlik → nome «AAMMGG - LAORE {territorio} - Report settimanale»). Test `ReportSettimanaleLaoreTests`.
**Snapshot condiviso** (dba #219): le tabelle RS_ hanno le colonne 0/1 `VTS` e `LAORE` (`RS_RiepilogoSettimana.Perimetro`):
il settimanale legge **solo `VTS = 1`**, il LAORE `LAORE = 1` (estirpati inclusi come Qlik); controlli LAORE sommati sulle
aziende del territorio, slide meteo in più (quasi sempre vuota: 165 aziende su 173 senza punto meteo). **Parità** (task #220):
`MisureLaore` (chiavi = id degli oggetti Qlik, linee = il punto della settimana) contro `verita-qlik.json` della specifica
(selezioni RagioneSociale + Week: nei test i vigneti dell'azienda, l'anno mostrato da Qlik, rilievi fino al 28/07/2026 =
`ParitaLaoreQlik.DopoQlik`); 5 selezioni su 9 «cadute» in Qlik (azienda senza rilievi nella settimana: Qlik mostra altre
aziende, `ParitaLaoreQlik.Cadute`); le altre 4: 102 numeri, tutti tornano, e nessun numero del portale dove Qlik ha «-».
Test `Parita_SullaVeritaDiQlik` in `ReportSettimanaleLaoreTests`.
**Report nascosti per ora** (task #502, decisione del proprietario 16/12): `Report:VociVisibili` del Web (`Web/Report/VisibilitaReport`)
lascia nei menù (tendina, `/report`, esperienze, cruscotto) solo Indice Bigot e fine stagione 2.0; gli altri sono nascosti, non
cancellati, e le loro pagine e file restano raggiungibili dall'indirizzo. Riaccenderli: elenco vuoto o `*` (`Report__VociVisibili__0=*`).
Test in `MenuReportTests`.
**Backend dei report** (task #416, tappa R2 della Reportistica, pilota sul settimanale; tutto in
`docs/specifiche/reportistica/r2/LEGGIMI.md`): id stabili in `Web/Report/CatalogoReport` + `ReportSettimanale/CatalogoSettimanale`
(`rs.{sezione}`, **non cambiarli**: test `Catalogo_IdStabiliUniciEValidi`), scelte nascondi/mostra (settimana > predefinita
dell'azienda > visibile), commenti per sezione e lingua, stati Bozza → Pronto → Pubblicato, pubblicazioni congelate (dati
`ContenutoSettimanale` + PowerPoint) nel SQLite `Infrastructure/Reportistica/ArchivioReportistica` (`Reportistica:Database`, una
riga per modifica), Api `ReportisticaController`, pagina `/report-settimanale/prepara`; `/report-settimanale` e il suo pptx/pdf
applicano le scelte, `&pubblicato=1` mostra la versione congelata, chi è in consulenza vede solo quella. Test `ReportisticaTests`.
**«Da dove viene questo numero»** (task #417, tappa R3, `docs/specifiche/reportistica/r3/LEGGIMI.md`): KPI del settimanale
toccabili → `Components/PannelloOrigine` con la traccia di `ReportSettimanale/OrigineSettimanale` (rifà `CalcoloSettimanale`: la
somma delle righe = il numero, test `OrigineSettimanaleTests`) e il dettaglio del rilievo **dallo snapshot** (`RS_Collezione` =
valori per pianta, `RS_Documento` = foto; nessun GRANT) via `GET api/aziende/{id}/report-settimanale/rilievo?id=`. Non per chi è
in consulenza (Q6 provvisoria).
**Backend esteso a fine stagione, Indice Bigot, suolo** (task #418, tappa R4, `docs/specifiche/reportistica/r4/LEGGIMI.md`): cataloghi
`CatalogoFineStagione` (`rfs.*`, edizione = annata), `CatalogoIndiceBigot` (`ib.*`, anno), `CatalogoAnalisiSuolo` (`suolo.*`, anno o
`tutti`; il suolo sulle aziende con analisi, non il perimetro), id stabili; pagina unica `/report/prepara?report=` (`Report/DefinizioniPrepara`).
Pubblicazione congelata con `Report/PubblicazioniReport` e `ContenutoReport<T>` (dati + codice del report), pagine con
`&pubblicato=1`/`&versione=N` (`Components/VersionePubblicata`), PowerPoint salvato da `/report/pubblicato/powerpoint`. Su questi tre
report chi è in consulenza vede ancora il report dal vivo (da decidere). Test `ReportisticaR4Tests`.
**Report metà stagione** (task #420, tappa R5, `docs/specifiche/reportistica/r5/LEGGIMI.md`; non esiste in Qlik): il fine stagione
fermato a una data di taglio (`Web/ReportMetaStagione/TaglioMetaStagione`: `fino=` o l'invaiatura media dei vigneti, poi dei 10 anni
prima, poi 31/7; mai oltre ieri) **uguale per tutti gli anni**, così l'annata si confronta con le passate fino allo stesso giorno.
Pagina `/report-meta-stagione`, pptx/pdf con `PowerPointFineStagione.Crea(…, VarianteReport)`; catalogo `rms.*` (`CatalogoMetaStagione`,
sezioni del fine stagione riusate via `ComeFineStagione` + IB provvisorio + «Da qui alla vendemmia»). Test `ReportMetaStagioneTests`.
**Obiettivi Bigot e «A che punto sono»** (task #419, tappa R6, `docs/specifiche/reportistica/r6/LEGGIMI.md`): obiettivi per parametro e
annata (predefinito ente 0 → azienda → vigneto) nella tabella `obiettivi_bigot` del SQLite della reportistica, Api
`api/indice-bigot/obiettivi` (predefiniti solo interni), controlli in `Contracts/ObiettiviBigot`, proposte dalle curve di
`ParametroIndice` copiate dal dba (#424) in `Web/IndiceBigot/ObiettiviIndice` (niente per vigoria ed età), cruscotto
`Web/IndiceBigot/CruscottoIndice` (indice **provvisorio**, mai confrontato con quello completo). Pagine `/indice-bigot/obiettivi`,
`/indice-bigot/cruscotto`. Test `ObiettiviIndiceBigotTests`.
**Analisi e controllo dell'indice** (task #501, richieste di Giovanni in `docs/specifiche/controllo-indice/`): pagina `/indice-bigot/controllo`
**solo interni** (mostra equazione e pesi: anche l'Api rifiuta i non interni). Doppio calcolo in `Web/IndiceBigot/ControlloIndice`: le righe
di `ParametroIndice` copiate (`Equazioni`, vigoria 1–10 → 1–7), SFE/produzione/SFE-kg dall'`Avg` (il `Valore` della vista è arrotondato):
0 differenze su tutto lo snapshot (test `DoppioCalcolo_SuiDatiVeri`). Correzioni a mano nella tabella `correzioni_indice` del SQLite della
reportistica (mai nel 4g), versionate, valore nella scala della pagina (sanità %, età in classe 1–4), motivo obbligatorio; quelle
dell'anno prima tornano «da confermare». `CorrezioniIndiceController` (`api/indice-bigot/correzioni`). Test `ControlloIndiceTests`.
Valore anche come «+20%» sul dato (`ControlloIndice.LeggiValore`, caso Satta: sanità 100 e produzione + quota scartata); SFE o produzione
corrette → SFE/kg ricalcolata da Mappe (`SfeKgDerivato`, versione 0, non si toglie). Avvisi di qualità in `QualitaIndice` (dal `/campo`
del fine stagione: vendemmia/BBCH 89, produzione stimata da conta grappoli, stress idrico fermo a giugno). Vendemmie reali caricate in
Mappe (tabella `vendemmie_caricate`, `api/indice-bigot/vendemmie`, file «Vendemmie da compilare» L–O + ID in P letto da `VendemmieExcel`,
kg/vite da piante contate o superficie ÷ sesto → correzione della produzione con un clic). Ricostruzioni = **proposte** motivate
(`RicostruzioneIndice`, soglie da rivedere con Giovanni), confermate diventano correzioni «Ricostruita: …». Il report fine stagione 2.0
usa l'indice corretto (`VignetiApiClient.GetIndiceBigotCorrettoAsync` → `ControlloIndice.ConCorrezioni`; i valori, senza motivi, da
`GET api/aziende/{id}/indice-bigot/correzioni`).
UX rifatta (task #505, `docs/specifiche/controllo-indice/ux/`): passi Controlla → Correggi → Pubblica, riquadri che filtrano (`vedi=`),
tabella per gravità e avvisi spiegati con «cosa fare» in `Web/IndiceBigot/StatoControllo` (una correzione a mano su un parametro
dell'avviso lo sistema), dettaglio del vigneto in un pannello laterale (`vigneto=`) con i 9 parametri a schede. Test `StatoControlloTests`.
**Matrici per parametro** (task #513, pezzo A della proposta in `docs/specifiche/linee-guida-giovanni-2026-12-16/PROPOSTA.md`):
`/indice-bigot/matrici?azienda=&anno=` (rotte in `Program.cs` del Web, solo interni) = la **versione 16 del prototipo di Giovanni** (17/12: schede
Età vigneto e Biodiversità dagli anni dei parametri `ETA VIGNETO`/`BIODIVERSITA`, esclusione per vigneto nella scheda Conferma, salvata
nella riga del vigneto e letta dal report con `ArchivioDati.Esclusi`; asterischi delle fallanze in attesa di `fallanzeRil`; prima era la v10)
(v10 = sanità con due colonne: selezione sanitaria % tocca solo la sanità, pulizia quantitativa % solo la produzione in pianta)
(allineamento in `ALLINEAMENTO-V9.md`: sanità = max `PercIntensita` per causa sul grappolo, organo 2, tipi 11/30/32/73/86 di
`DatiMatrici.CauseIndice`; sotto-vigneti con id «vigneto-sottovigneto», tutti, superficie da `GetSottovignetiAsync`; pesata propria =
rilievi BBCH 89 con IdSubVigneto e `ProduzioneTotaleDelVigneto` (colonna letta dallo snapshot se c'è), viti = quota di superficie, «resto
del vigneto» o avviso «pesata non torna» in `DatiMatrici.Resto`; produzione stimata, morfologia e rilievi visivi della vigoria mancano
nello snapshot: query proposte dal dba in `~/progetti/dba/uscite/mappe-513/risposta-dba.md`, da aggiungere a `snapshot-rfs.py`)
copiata in `Web/IndiceBigot/Matrici/matrici.html` (risorsa; aggiornare = sostituire il file e rifare le poche modifiche scritte in
cima) con i dati di `DatiMatrici` (snapshot indice + `/campo` + meteo del fine stagione + vendemmie caricate, forma di
`prototipo-dati-satta.json`) e un adattatore al posto di `window.claude.use('db')` (`PaginaMatrici`). Le scelte vanno
nell'archivio #511 con parametri `matrice.*` (`MatriciArchivio`, `GET/POST api/indice-bigot/correzioni/matrici`): non sono i nove
dell'indice, quindi non lo cambiano finché non si fa il passaggio «usa per l'indice». Sotto-vigneti (con rilievi o indice) nella
pagina con id = −IdSubVigneto, «sub N» sul vigneto (unica aggiunta di Mappe alla v3, `TUTTI`/`S.aperti`); nell'archivio sul vigneto
con parametro `matrice.s{IdSubVigneto}.…`. Scheda Meteo = `DatiMatrici.MeteoFasi` (fasi a date fisse come lo script di Qlik,
invaiatura–vendemmia fino alla fine dei due periodi del report 2.0; niente indice di torridità: formula non nota). Mancano ancora:
date delle fasi modificabili, irriguo, scottature con data, colonna AWC. Test `MatriciIndiceTests`.
**Meteo a due periodi** (pezzo D): `ImpostazioniReport2.Periodo2` (`rfs2.impostazioni.periodo-2`, per azienda, nel Prepara) → la slide 10
esce due volte, una per periodo (chiave `SlideAutomatiche2.AnnataInNumeriSecondoPeriodo` = 1010, messa subito dopo la 10 in `Crea`).
**Eventi estremi** (pezzo E): la slide 17 è automatica (`SlideEventi2`): gelate dopo il germogliamento, piogge ≥ 40 mm, ondate di calore,
siccità dal meteo del clima, grandine dai rilievi con «GRANDIN» nel nome del tipo; soglie in costanti, **da decidere con Giovanni**.
**Slide «parlando»** (pezzo C): `ChatSlide` (Web, chiama direttamente l'API di Anthropic, `ReportFineStagione2:Chat:FileChiave` = file
con la chiave, vuoto = spenta, letto a ogni richiesta, mai nei log; `Chat:Modello`), rotta `POST …/{azienda}/{annata}/chat`, script nella
pagina solo per chi salva e mai in stampa: Claude propone **solo testi** (i dati si correggono nel controllo/matrici), «Tieni» li mette
nella slide entrando e uscendo dal modo E, così si salvano come le correzioni a mano. Test `ChatSlideTests`.
**Report alla Giovanni** (`REPORT-COME-GIOVANNI.md`, test `ReportComeGiovanniTests`): pallini per slide `StatoSlide2` (verde/giallo/rosso,
pannello «Slide da guardare» solo per chi prepara; nota «dati in parte corretti o ricostruiti» nella fonte delle slide dell'indice con
correzioni, **sempre**, anche PDF e cliente); grafici cambiati parlando = proprietà ammesse (`ChatSlide.ProprietaGrafico`, mai i valori)
salvate per slide nel commento `rfs2.grafici.N` (`GraficiSlide2`, applicate a DATI prima del disegno, rotta `…/grafici`); «Scrivi tutti i
testi» = `ChatSlide.RichiestaScriviTesti` slide per slide con i DATI dei suoi grafici. **Cancello duro** (`DaScrivere2`): una slide del
modello ancora d'esempio (`data-esempio`, segnaposto fra quadre fuori da didascalie e note, nomi dei report d'esempio) e mai corretta
**non va mai** nel PDF né nella pubblicazione (tolta con `salva = false`), per chi prepara resta segnata e non si stampa; «Pubblica»
rifiuta e dice quali; le slide automatiche non devono mai avere segnaposto fra quadre (test `CancelloDuro_NienteEsempiNelPdfNeAlCliente`).
Scritte sovrapposte (PDF di Satta del 16/12): rimedi **fissi**, mai adattivi. `AdattaTesti` = CSS: nelle slide con grafico il piè di pagina
entra nel flusso sotto il corpo (margine `MargineSopraPiede`) e il disegno si stringe nello spazio che resta (`flex:1 1 0`; con `flex:0 1 auto`
Chromium non lo stringeva). Nomi dei vigneti sempre **interi** (niente accorciati: Giovanni non li capiva): stima/vendemmia, q/ha e sanità dei grappoli
con `SlideAutomatiche2.PannelliVigneti` (barre orizzontali `pannelliH`, un pannello per serie, stessa scala; sanità coi riquadri a
destra), componenti dell'indice ed esca ruotati con lo spazio calcolato da `StileNomiRuotati` (le funzioni del kit sono chiuse nel
motore: si cambia solo DATI e lo stile del riquadro), scottature a barre orizzontali, etichette della dispersione per varietà da `PosizioniEtichette`, prodotti al massimo 5. Prova sul PDF vero di Chromium:
`ImpaginazionePdfTests` (slide con le forme di Satta, PDF nella cartella temporanea, da guardare con pdftoppm).
Maturazione (slide 33): acidità e pH dell'ultimo giorno di analisi delle uve (tipo 110, `Rilievo.Zuccheri/AciditaTotale/PH`, dba #513),
letti dallo snapshot solo se `snapshot-rfs.py` copia le colonne (`SnapshotReportFineStagione.TipoAnalisiUve`); senza, «n.d.».
**Bacca** (pezzo F, fonte delle slide del consulente): `Web/Conoscenza/LettoreBacca` (sola lettura, `Bacca:Indirizzo`, token dal file
`Bacca:FileToken` = `MAPPE_SEGRETO_BACCA` a ogni richiesta e mai nei log, pagine con `prossimo`, 1 richiesta al secondo, 429 attende, 409
riparte; tenuta dal nome con `LettoreBacca.Trova`, dubbio = null). Test `LettoreBaccaTests` con token finto.
**Bozze del consulente** (pezzo F, sì del proprietario del 16/12): «Bozze da Bacca» nel pannello della chat → per ogni slide del consulente da
scrivere `POST …/chat` con `bozza` = estratti di `Conoscenza/FontiBacca` (parole per slide in `Argomenti`, ≤ 6.000 caratteri, recapiti tolti,
copia di un'ora per tenuta) + `ChatSlide.RichiestaBozza` (fonte fra parentesi tonde dopo ogni frase); la slide diventa `rfs2.bozza.N` =
`da-confermare` (`BozzeSlide2`, rotta `…/bozza`): gialla per chi prepara, **tolta** da PDF e pubblicazione e rifiutata da Pubblica finché
«Confermo questa slide» non la segna `confermata`. Test `BozzeBaccaTests`. Media aziendale della slide 31
= media **semplice** dei vigneti completi (prototipo di Giovanni); la pesata di Qlik resta nel report Indice Bigot.
Chiave di Claude: `MAPPE_CHIAVE_CLAUDE` nel compose, `~/segreti/anthropic-mappe.txt` predefinito per l'anteprima.
**Fallanze con attendibilità** (task #513, v12): `Web/ReportFineStagione/FallanzeRilievo` (ultimo anno ≤ annata con `PercFallanze`, ceppi
controllati = `NrOrgani` dell'ultimo rilievo tipo 109 dell'anno, totale = NumeroPianteContate → NumeroPiante → NumeroPianteStimate, questi
due letti dallo snapshot solo se ci sono; soglie di Giovanni del 17/12: *** ≥ 10%, ** ≥ 5%, * ≥ 1%, sotto niente; livello < 3 / < 7 / oltre, provvisorio): `fallanzeRil` nella
pagina a matrici e anno + asterischi accanto alla percentuale nella slide 37 (`SlideAutomatiche2.Attendibilita`). Test `FallanzeRilievoTests`.
**Vigneti esclusi dal report** (task #513, prototipo v15): parametro `ESCLUSO_REPORT` = 1 per vigneto e annata nell'archivio #511
(`ArchivioDati.Esclusi`: vale l'ultimo dato, «da confermare» no, 0 lo rimette), `GET api/aziende/{id}/report/vigneti-esclusi?anno=`;
`ReportFineStagione2.CaricaAsync` li toglie da tutti i dati (`EsclusiReport2`: campo, indice, difesa, censimenti; il meteo resta). Test
`EsclusiReportTests`.
**Vigneti estirpati** (task #509): lo snapshot dell'indice tiene `Vigneto.Estirpo` e l'anno dell'estirpo (`YEAR(DataEstirpo)`, poi
`AnnoEstirpo`; `VignetoReportDto.Estirpato/AnnoEstirpo`; snapshot di prima senza le colonne = nessuno estirpato). Controllo dell'indice
e report fine stagione 2.0 li tolgono **dall'anno dell'estirpo in poi** (decisione del proprietario 16/12: gli anni prima restano per
lo storico; anno ignoto = sempre) con `ControlloIndice.SenzaEstirpati(indice, anno)` (anche correzioni e vendemmie caricate); il
report Indice Bigot no (Qlik carica Vigneto intera).

**Report analisi del suolo** (task #317, rifà l'app Qlik «ANALISI TERRENI - REPORT - NEW» e l'automazione
PPT_REPORT_ANALISI_DEL_TERRENO; specifica in `docs/specifiche/report-analisi-suolo/`: `struttura.md`, `regole-dati.md`).
Fonte = rilievi 144 con analisi di laboratorio (pH, SO, CO o CSC), **tutte le aziende** (non `Perimetro:Gruppi`), senza
l'ente 10003; `Api/AnalisiSuolo/LettureAnalisiSuolo` + `ReportAnalisiSuoloController` (`api/report-analisi-suolo/aziende`,
`…/aziende/{id}`), letti a richiesta. Tessitura da `dbo.Tessitura` via `IdTessitura` (una riga per terna; solo classe =
niente tessitura, come Qlik). Le 13 colonne nascoste nel portale le calcola **sempre** Mappe (`Web/ReportAnalisiSuolo/
CampiSuolo`, decisioni del 17/11; il valore del laboratorio solo se mancano i dati): meq = ppm / 200,4 · 121,5 · 391 · 229,9,
SO = CO × 1,724, azoto `_perc` < 0,4 = % (× 10), K2 di Hénin-Dupuis in g/kg × 100. `CalcoloAnalisiSuolo`: 52 fogli
nell'ordine dell'automazione (Rame EDTA una volta e Ferro EDTA, correzione decisa), medie `Avg` per Vigna × punto/vigneto,
campi della tessitura una volta per terna. Pagina `/report-analisi-suolo` (filtri del foglio «0 - FILITRI»), PowerPoint
`/report-analisi-suolo/powerpoint` («Report Analisi del Terreno - {RagioneSociale}.pptx», `PowerPointAnalisiSuolo`; colonne
impilate e linee di riferimento in `PresentazionePptx.GraficoSerie(…, impilato, serieLinea)`). Test `ReportAnalisiSuoloTests`.
**Parità con Qlik** (task #322): `ParitaAnalisiSuoloTests` confronta i KPI dei fogli (e le barre) di `dati/parita-qlik-suolo.json`
(TIKVES 1862, Jidvei 35, Mirafiore 425; tutti gli anni e ultimo anno) con le query del dba in `MAPPE_SUOLO_DATI` (predefinita
`~/progetti/lavori/2026-11-17-report-maturazione-suolo/dati/query-mappe-317`, `azienda-{id}.xlsx`; `tessitura-{id}.xlsx` lì o nella
specifica); cause in `ParitaAnalisiSuoloTests.Causa`, esito in `parita-qlik-suolo-esito.md`: 215 uguali, 199 voluti (fonte Excel ≠ 4g,
decisione 2, dati non validi), 0 da capire. **Dati non validi** (regola del boss, 17/11): azoto < 0,1 ‰ scartato e C/N dal
laboratorio; C/N fuori 1–50 vuoto; `RigaSuolo.NonValidi`, «N dati non validi» nella pagina e nella nota delle slide.

**Portale 4Grapes in Mappe** (task #225 = tappa 0 di `docs/specifiche/portale/piano.md`; come si lavora in
`docs/portale/LEGGIMI.md`): voce «Portale» (`/portale`) con le 22 sezioni scelte dal proprietario in `Api/Portale/SezioniPortale`,
visibili secondo le regole di `AuthorizePortalAttribute` del portale (`RegolaAccesso`: app abilitata, MasterUser,
abilitazioni, `IdApp` 100 per i Trattamenti; vale la regola del controller, non del menù). **Le abilitazioni sono per ruolo**
(`VistaAbilitazioniUtente` = ruoli di `Utente` × tabella `Abilitazione`, dba 14/11); servono i GRANT su quella vista e sulle
colonne `Is*`/`IdApp` di `Utente` (senza: voci spente). IdUtente nel cookie (claim `mappe:id_utente`) → intestazione
`X-Mappe-Utente` verso l'Api. **Scritture su 4Grapes** (decisione del proprietario, 14/11) solo da `Infrastructure/Scrittura/
ScritturaFourGrapes` con `ConnectionStrings:FourGrapesScrittura` e `Portale:Scritture:Modo` (`spente` predefinito, `prova` =
transazione sempre annullata, `vere`), tabelle ammesse in `TabelleScrivibili`, ogni modifica con la sua riga di `dbo.LogOp`
nella stessa transazione come `SaveAndLog` (`RigaLogOp`, Json nel formato di Newtonsoft in `JsonLogOp`, IdRiga = colonna `Id`
intera altrimenti 0, Data in ora italiana). Componenti comuni `ListaPortale`/`FiltriPortale`/`SchedaPortale`/`CampoPortale`
(esempio `/portale-esempio`). Test `PortaleTests`. Sezioni: 23 (la 21 Notifiche aggiunta il 14/11; il ricalcolo
GeneraModelliProtezione **non** si rifà, resta sul portale). **Tappa 1** (letture): Home, export rilievi (Excel in
`Web/Portale/ExcelRilievi`, rotta `/portale/rilievi/excel`), asportazioni, galleria in `FourGrapesLetturePortale` +
`PortaleLettureController` + `Components/Portale/Sezioni/`; regole e differenze volute in `docs/portale/LEGGIMI.md`.
Senza i GRANT ruoli/abilitazioni il menù usa le 11 abilitazioni di chi ha l'app (`PermessiUtente.Ridotti`).
Indicatori aziendali (sezione 3): `Api/Portale/CalcoloIndicatori` (formule del portale, particolarità comprese) +
`LettureIndicatori` + `PortaleIndicatoriController`, test `IndicatoriAziendaliTests`; sorgenti del portale in
`docs/specifiche/portale/sorgenti/`. Parità con il portale da fare appena ci sono i GRANT.
**Tappa 2** (task #246, scritture semplici; regole, schema dal dba e differenze volute in `docs/portale/LEGGIMI.md`): componente
comune `Components/Portale/TabellaPortale` (lista + scheda + elimina). Tabelle della difesa 13–17 in `PortaleDifesaController`
(linee di difesa solo MasterUser in scrittura, soglie a livelli in `Api/Portale/CalcoloSoglie`, avversità in sola lettura come il
portale); rilievi della nutrizione 6–9 in `PortaleNutrizioneController` con **una `DefinizioneRilievo` per sezione**
(`Api/Portale/RilieviNutrizione`: tipo, vista, campi) e `Components/Portale/SezioneRilievo`; un rilievo si indica con i Ticks di
`IdRilievo` (datetime2, chiave = adesso in ora italiana); obiettivo produttivo in `TargetProduttivo` (`Web/Portale/ModuloObiettivo`
per i ricalcoli), formule del suolo in `Api/Portale/CalcoloSuolo`. Modifiche ed eliminazioni solo MasterUser o aziende con
`Utente_Ente.AggiornamentiAbilitati`, anche nell'API. **Un rilievo si cancella solo con `dbo.EliminaRilievoCompleto`** (task #257:
foto, conte, posizione e LogOp li fa la procedura, mai un DELETE né una seconda riga di LogOp; il suo messaggio d'errore si
mostra com'è; foto e conte contate prima per la conferma, `Collezione` non ancora concessa alla lettura). Controlli «già esistente» dentro la transazione (`op.ContaAsync`,
`RifiutoPortaleException` → 400). Test senza DB: `ScritturaFinta`/`DbFinto` in `tests/…/PortaleScrittureFinte.cs`,
`PortaleDifesaTests`, `PortaleNutrizioneTests`.
**Tappa 3** (task #260, sezione 18 Concimazioni): `PortaleConcimazioniController` + `ILettureConcimazioniPortale`, pagina
`SezioneConcimazioni` (Unità, Fattori, Target Enologico, Resoconto). Le funzioni `FnT_FattoriConcimazione*` e
`FnT_DiffConcimazione_Elementi` sono **inline TVF** (permesso SELECT, già concesso; `…_ConVariazione(@Anno)` non concessa e non
usata), chiamate con gli stessi parametri del portale. Scrive `UnitaBaseConcimazione` (**chiave doppia** Anno + IdVigneto:
`TabellaScrivibile.Chiave2`, `ChiaveDoppia`; mai DELETE) e `ConcimazioneReale` (identity), con LogOp. Regole e differenze in
`docs/portale/LEGGIMI.md`. Test `PortaleConcimazioniTests`. Parità (task #276) con i numeri del dba su 2269/1173/2279 nel 2026:
`Api/Portale/ParitaConcimazioni`, test `ParitaConcimazioniTests` (sul 4Grapes vero con `MAPPE_4G_CONNESSIONE`).
**Tappa 4** (task #269, Difesa, a sotto-tappe 4a lettura / 4b scrittura dei Trattamenti / 4c Bollettini senza invio email):
4a in `PortaleTrattamentiController` (`giornalieri`, scheda `{id}`), calcolo puro `Api/Portale/CalcoloTrattamenti` (pagina
`TrattamentiAziendaliGiornalieri` del portale: 8 colonne da − 3, pulsanti per vigneto e per ente con `RaggruppaTrattamenti`),
letture `Api/Portale/LettureTrattamenti` (tutto già concesso, dba #273; `TipoTrattamento` 100/200; prodotti da
`AgrofarmaciUnivoco`), pagina `SezioneTrattamenti`, test `PortaleTrattamentiTests`; stato e cosa manca in `docs/portale/LEGGIMI.md`.
Parità (task #281) coi numeri del dba su 1673/2023/620 al 06/06 e 10/07/2026: `Api/Portale/ParitaTrattamenti`, test
`ParitaTrattamentiTests` (sul 4Grapes vero con `MAPPE_4G_CONNESSIONE`); medie di `ModelloProtezione` in `float`. Tabelle Pressione/
Probabilità/Protezione in `CalcoloTabelleTrattamenti` (export Excel `Web/Portale/ExcelTrattamenti`; **4g_Storico non si usa**:
Probabilità degli anni passati vuota). **4b scritture** in `PortaleScrittureTrattamentiController` + `Api/Portale/ScrittureTrattamenti`
(dosaggi dalla chioma, validazioni), `ModuloTrattamento.razor`: cancellare un Trattamento porta via in cascata prodotti e modelli
(fallisce se citato in `GeneratoDa_IdTrattamento` → 409); **LogOp solo per la testata** (`TabellaScrivibile.SenzaLogOp` su
`TrattamentoAvversita`); test `PortaleScrittureTrattamentiTests`. **4b-bis** (task #280): «Escludi» vigneti in modifica
(`VignetiDaEscludere`: nel gruppo «ESCLUSI» del giorno, copiandone dati e prodotti se c'è) e automatici → suggerito
(`…Controller.Automatici.cs`, `GET/POST api/portale/trattamenti/da-automatici`, per vigneto o «Tratta azienda»).
**4c Bollettini** (task #280, sezione 12): `PortaleBollettiniController` (`api/portale/bollettini/giornalieri|anteprima|invia|archivio`),
`Api/Portale/GeneratoreBollettini` (regole di `GeneraBollettino*` sui **18 modelli HTML del portale** in `Portale/ModelliBollettino/`,
risorse con `WithCulture="false"`), letture `LettureBollettini`, `CalcoloBollettini`; numero = massimo **dell'anno** + 1 per ente e
tipo (decisione del proprietario). Posta Perleuve: `Api/Posta/PostaGraph` (Graph `client_credentials` + `sendMail` per destinatario,
config `Posta:FileSegreti|Mittente|Modo|Archivio`; non `vere` o senza segreti = simulata), invio annotato in LogOp con
`IOperazioniScrittura.AnnotaAsync` (operazione `inviato`). Test `PostaGraphTests`, `GeneratoreBollettiniTests`, `PortaleBollettiniTests`.
**Tappa 5** (task #284, Amministrazione, a sotto-tappe). **5a**: `PortaleAmministrazioneController` (`api/portale/utenti`,
`impostazioni`), letture `FourGrapesLettureAmministrazionePortale`, pagine `SezioneUtenti`/`SezioneImpostazioni`. Utenti: UTENTI,
ruoli e «Attivo» (in modifica) solo con ABILITAZIONI, utente nuovo **disattivo** come il portale salvo «Attivo» spuntato alla creazione, DataCreazione vera,
DELETE come il portale (409 se 4Grapes lo rifiuta per i dati collegati). `Utente` nel Json di LogOp **senza** password e codici
(`TabellaScrivibile.FuoriDalLog`). Impostazioni: riga 0, tre campi, niente ricalcolo dei modelli. Test `PortaleAmministrazioneTests`.
**5b** (`PortaleAmministrazioneController.Abilitazioni.cs`): Abilitazioni per categoria (sei ruoli di `Abilitazione`, Id testo),
abilitazioni per persona/azienda (`AbilitazioneUtente`, `PannelloAbilitazioniPersona` nella scheda utente: dai/riaccendi/togli,
aziende abbinate; **non** cambiano i permessi del portale: `VistaAbilitazioniUtente` non le legge, valgono per l'accesso unico),
Gruppi di utenti (MasterUser, `ComponenteGruppoUtenti` a chiave doppia). Test `PortaleAbilitazioniGruppiTests`.
**5c** (`PortaleAmministrazioneController.Notifiche.cs`, INVIA_NOTIFICHE): una riga di `Notifica` per destinatario (senza gruppi né
utenti = tutti con l'app abilitata) + push FCM HTTP v1 al topic `user-{LoginName}` (`Api/Posta/PushFirebase`, `Notifiche:Firebase:File`)
+ email con la posta Perleuve (in più del portale), una riga LogOp `inviato` (`AnnotaAsync` scrive anche per le tabelle `SenzaLogOp`);
push/email vere solo con scritture `vere` e credenziali. Struttura vera di `Notifica` dal dba (#290, `RigaNotifica`: Testata ≤ 1000,
DataCreazione scritta da noi, DataLettura NULL = non letta; GRANT già tutti). Test `PortaleNotificheTests`.
**Sezione 22 Accesso e password** (task #289): login e uscita restano quelli di Mappe. `/portale/account` = profilo (nome, cognome,
lingua, cellulare; email solo da leggere) e cambio password con quella attuale (`PortaleAmministrazioneController.Account.cs`);
«Password dimenticata» come pagine Perleuve `/perleuve/password-dimenticata` e `/perleuve/reimposta` (`PasswordDimenticataController`,
`AccessoUnico/RecuperoPassword`): `Utente.CodiceSicurezza` come il portale, collegamento firmato valido un'ora e una volta sola, solo con
`AccessoUnico:Indirizzo` (mai dall'indirizzo della richiesta). Password almeno 8 caratteri, LogOp senza password né codice. Cambia
utente e Decision 4Grapes non fatti. Test `PortaleAccountTests`. **Cosa serve per il rilascio del Portale**: `docs/portale/RILASCIO.md`.
**Menù «Decision 4Grapes Nutrizione»** (task #293, `/nutrizione/{voce}`, voce del menù di Mappe): il sotto-portale Nutrizione del
vecchio nello stesso ordine, `Web/Portale/MenuNutrizione` (voce → sezione + `Vista`, la pagina della sezione: `SezioneConcimazioni`
e `SezioneProduzione` hanno il parametro `Vista`), stessa pagina `Portale.razor`. Nuove: sezione 2 **Dashboard nutrizione** (4 numeri
da `sys.partitions`, Collezione «—» senza GRANT) e sezione 4 **Vigneti** (lista + export `VistaExportVigneti_IT`). **Scheda del vigneto** (task #296,
`PortaleVignetiController`, `ILettureVignetiPortale`, `Web/Portale/ModuloVigneto`): modifica ed eliminazione come `VignetiController.Form`/
`Elimina` del portale, MasterUser o aziende con aggiornamenti abilitati; **coordinate solo da leggere** (GeoRef gira solo sul server
del portale: Mappe non tocca Latitudine/Longitudine/Maps/VignetoMaps se non per cancellare il vigneto); eliminazione = `VignetoMaps` +
`Vigneto` con una riga di LogOp, il rifiuto di 4Grapes (24 FK NO ACTION) diventa un messaggio che dice cosa blocca. Serve lo script del
dba `2026-11-17-grant-nutrizione-vigneti.sql` (A letture, B UPDATE/DELETE); senza permesso di scrittura (SQL 229) il Portale risponde
503 con un messaggio chiaro. Dettagli e GRANT in `docs/portale/LEGGIMI.md`. Test `PortaleMenuNutrizioneTests`, `PortaleVignetiTests`.
**Nuova UX del Portale** (task #387, fase 1: critica, proposta e prototipo in `docs/specifiche/portale-ux/`, da decidere col
proprietario): prototipo su `/portale-nuovo` (`Pages/Portale/PortaleNuovo.razor`): menù per lavoro `Web/Portale/MenuPortaleNuovo`
(ogni sezione una volta sola), azienda in cima nell'indirizzo, pagina «Oggi» (`Components/Portale/Nuovo/OggiPortale`,
`Web/Portale/RiepilogoOggi`), Trattamenti rifatti (`TrattamentiNuovo`); le altre sezioni dentro com'erano (`Portale.Pagine`).
Foto con `docs/specifiche/portale-ux/giro.sh`: Api senza 4Grapes con `Portale:UtenteDiProva` (tutti i permessi a quell'Id,
mai con 4Grapes) e trattamenti di esempio (`Api/Portale/EsempioTrattamenti`). Un parametro `string` di componente va passato
con la `@` (`Errore="@_errore"`): senza è testo (test `PortaleUxTests`).

**Statistiche 4Grapes (rischi, vigoria, potenziale idrico)** — task #43, viste lette dal dba il
2026-10-13; SELECT concesso a `ProgettoMappe_ReadOnly` (GRANT del proprietario, verificati
sull'Api di anteprima il 2026-10-13); se una lettura fallisce l'Api registra l'errore e la UI dice
«non disponibili».
`VistaStatisticheMappaVigneti` (Rischio_OIDIO, Rischio_PERONOSPORA: decimal(5,2) arrotondati a interi
1–9, più alto = più rischio; in 4Grapes «alto» è > 5), `VistaStatisticheVigoriaMappaVigneti`
(PunteggioVigoria 1–10 interi, equilibrio al centro: scala divergente, classi della vigoria BIGOT),
uniche per (IdVigneto, Anno), righe con Anno NULL saltate; `VistaStatistichePotenzialeIdricoMappaVigneti`
(PotenzialeIdrico, mm, senza anno, più alto = più riserva). Il poligono delle viste non si legge.
Tutte veloci (1–7 s): copia in memoria `CacheStatisticheVigneti` (base comune `CacheVista` con
`CacheIndiciBigot`, servizio `AggiornamentoCopia<T>`, 12 h), endpoint `GET api/aziende/{id}/statistiche`,
`GET api/statistiche/stato`, `POST api/statistiche/ricarica`. **Oidio e peronospora restano sempre
separati**: niente rischio «combinato» né in mappa, legenda, scheda o export (decisione del
proprietario, 2026-10-13: non reintrodurlo).
Soglie, colori e nomi delle classi in `Tematismi` di appsettings.json del Web (in 4Grapes non ci sono;
scala non valida → predefinita + Warning); tematismi in `Web/Tematismi/TematismiStatistiche`,
`CatalogoTematismi` = BIGOT + statistiche. Ogni tematismo ha una `Fonte` con i suoi anni (il cursore
usa quelli della fonte scelta; il potenziale idrico non ha cursore né confronto).

**Fenologia BBCH** (task #44, dba 2026-10-13; SELECT concesso su `dbo.VistaRilievoBBCH` e
`dbo.BBCH(BBCH, DescrizioneBBCH, DescrizioneBBCH_EN)`): vista con `Anno`, `IdVigneto`, `BBCH` int e
`Data` datetime2 **con l'ora** (per la vendemmia la data di vendemmia), ~199.000 righe 2008–2026,
lettura completa 3–8 s; `dbo.BBCH` 55 righe, `DescrizioneBBCH` comincia col numero («65 - …», tolto
da `CacheFenologia.SenzaNumero`). Più rilievi per vigneto e giorno con BBCH diversi sono normali.
Copia in memoria `CacheFenologia` (12 h, come le statistiche) che tiene solo il riassunto
`Riassumi`: per (IdVigneto, Anno) la fase del giorno più recente (più rilievi quel giorno → la più
alta) e le altre fasi con il loro primo giorno. Endpoint `GET api/aziende/{id}/fenologia`,
`GET api/fenologia/stato`, `POST api/fenologia/ricarica`; export `bbch`/`fase_bbch`/`data_bbch`.
Nel Web `Tematismi/TematismiFenologia`: una classe per codice 0–99 (`SoloSePresente`: in legenda
solo le fasi presenti, coi nomi dai dati), colori a tappe in `Tematismi:Fenologia` di appsettings
del Web; **non confrontabile** fra anni (`Tematismo.Confrontabile`) e si apre sull'anno più recente.
**Previsione delle fasi** (task #487, tutto in `docs/specifiche/fenologia/MAPPE.md`): modello «ML in stagione» dell'analista
(`docs/specifiche/fenologia/script/04_ml_stagione.py`). Allenato **in Python una volta all'anno** fuori da Mappe
(`fenologia/esporta_modello.py` → `modello-fenologia.json`, fuori dal repo); Mappe **non allena**: `Infrastructure/Fenologia/`
legge il pacchetto (`PacchettoFenologia`, alberi LightGBM valutati in C# da `ModelloAlberi`, controllo `ScartoEsempi`) e
`MotoreFenologia.Prevedi` dà data ± forbice per fase con t0 = ieri; meteo osservato → previsione (`IngressiFenologia.Previsione`,
gancio per l'ECMWF 15 giorni, oggi vuota) → climatologia del punto. Nell'Api: letture `FourGrapesFonteFenologia` (vigneti,
punti `ElaboraMeteo = 1`, `MeteoGiornaliero` `Previsione = 0` e, prima del 1/1, `[4g_Storico].dbo.MeteoGiornaliero_Storico`:
**unica eccezione** alla regola «4g_Storico non si dà a Mappe», solo 7 colonne, task #489; `VistaRilievoBBCH`), punto meteo `CalcoloFenologia.ScegliPunto`,
giro notturno `Api/Servizi/PrevisioneFenologia` (`Fenologia:OraNotturna` 5, `Fenologia:Modello` = percorsi separati da «;»),
storico giorno per giorno in SQLite (`ArchivioPrevisioniFenologia`, `Fenologia:Database`), endpoint in
`PrevisioniFenologiaController` (`api/aziende/{id}/fenologia/previsioni` = dato per bilancio idrico e difesa). Web: pagina
`/fenologia?azienda=&vigneto=` (`PrevisioniFenologia.razor`, `Web/Fenologia/TestiPrevisioni`, voce `fenologia` delle esperienze).
Test `PrevisioneFenologiaTests`.

**Ultimo rilievo** (task #45, GRANT per colonna del 2026-10-13): `dbo.Rilievo` (IdRilievo,
Vigneto_IdVigneto, TipoRilievo_idTipoRilievo, IdUtente int NOT NULL, InizioRilievo datetime2 NOT
NULL), `dbo.TipoRilievo` (idTipoRilievo, `TipoRilevo` **senza la i**), `dbo.Documento`
(Rilievo_IdRilievo), Nome/Cognome di `Utente`. **`IdRilievo` è un datetime2(7), non un intero** (dba):
si ripassa com'è (parametro DateTime2, mai `datetime`). `Rilievo` ha 1,19 milioni di righe: **mai**
leggerla tutta né copiarla in memoria; `FourGrapesRilieviRepository` fa per azienda un `CROSS APPLY
TOP 1` per vigneto su Vigneto_IdVigneto + InizioRilievo (indice IX_Rilievo_Vigneto_Data), ignorando le
date oltre domani. `Documento` **non ha indice** su Rilievo_IdRilievo: le foto si cercano con una
seconda query sola (`IN` sui rilievi trovati), mai un EXISTS per vigneto. Autore = «M. Broggi»
(iniziale del nome e cognome; nomi tutti minuscoli/maiuscoli → iniziali maiuscole). Il tipo
(`TipoRilevo`, 158 valori maiuscoli e lunghi) si mostra corto in elenco e scheda
(`TematismiRilievi.TipoBreve`: «PERONOSPORA - Plasmopara viticola» → «Peronospora»), intero come title. Cache 10 minuti per azienda in `CacheVignetiAziende.GetUltimiRilieviAsync`,
endpoint `GET api/aziende/{id}/rilievi` (una riga per vigneto, `Data` null = mai rilevato; 503 se
4Grapes non risponde). Web: `Tematismi/TematismiRilievi` (senza anno, classi fisse < 7 / < 30 / ≥ 30
giorni grigio «scoperto» / mai rilevato, giorni contati da oggi in ora italiana); riga «Ultimo rilievo»
sempre nella scheda; export `ril_data`/`ril_giorni`/`ril_tipo`/`ril_autore`/`ril_foto`.

**Filtri Vigna/Vitigno**: `Vigna.IdVigna`/`Vigna.Vigna` (nome) e `Vitigno.idVitigno`/
`Vitigno.Vitigno` (nome; FK `Vigneto.Vitigno_idVitigno`, SELECT concesso), in LEFT JOIN nel
repository: il nome del vitigno valorizza `Vigneto.Varieta`. `Vitigno.idVitignoRiferimento` (FK
su se stessa) non si usa ancora.

**Filtro Gruppo** (SELECT concesso su `Gruppo` e `Componente`): `Gruppo.IdGruppo`,
`Gruppo.Descrizione` (nome), `DataInizio`/`DataFine`; `Componente` è la tabella ponte
(`Gruppo_IdGruppo`, `Ente_IdEnte`, relazione molti-a-molti: un'azienda può stare in più
gruppi). Solo i gruppi con almeno un componente valido (`Ente_IdEnte > 0`) compaiono; i gruppi
con `DataFine` passata restano selezionabili, marcati "concluso". `TipoGruppo`,
`Componente.Capogruppo`/`Ruolo`/`StatoEntita` non si usano (valori costanti nel campione).
Nella UI il gruppo restringe il menu Aziende (`Web/Filtri/FiltriAziende`); se l'azienda aperta
non ne fa parte si passa alla prima del gruppo. Nota: `FK_Ente_Ente` collega `IdEnte` a se
stesso, non è un legame azienda → gruppo.

**Perimetro (gruppi VTS)** — richiesta del proprietario, 2026-10-09: l'app mostra **solo** le
aziende dei gruppi in `Perimetro:Gruppi` dell'Api (`appsettings.json`, oggi `[1, 3, 4]` = VTS
FVG / VTS extra FVG / VTS Estero, 68 aziende, ~2.978 vigneti). Logica in
`Api/Servizi/PerimetroAziende`, usata da tutti i controller di dati: fuori perimetro un'azienda
risponde come inesistente (NotFound / liste vuote) e il filtro Gruppo offre solo i gruppi
configurati. Lista vuota = nessuna restrizione. `Componente` non ha date di uscita: valgono le
righe con `StatoEntita = 1` (dba: oggi lo sono tutte). Il Web non filtra: si fida dell'Api.

**Login (tabella `Utente`)** — schema verificato dal dba il 2026-10-09: PK `idUtente`;
`LoginName` nvarchar(50), collation CI, **non unico** (6 nomi ripetuti), 25 con spazi ai bordi;
`ShaPassword` nvarchar(256): SHA-256 esadecimale (maiuscolo o minuscolo), senza sale né prefissi
(4 valori anomali su 5405, che non entrano). Entrano solo `StatoEntita = 1` **e**
`IsAppEnabled = 1` (~467 utenti, decisione del proprietario). Codifica
della password prima dell'hash assunta UTF-8 (da confermare). Si entra solo se **una sola** riga
ha la password giusta. Logica in `Repositories/VerificaPassword` (testata),
`FourGrapesUtentiRepository`, `AccessoController` (Api interna) e nel Web `Accesso/` (cookie,
`LimiteTentativi`: 5 errori per nome utente in 15 min). `Accesso:Abilitato` (Web) è spento per
default. **Solo le proprie aziende** (task #499, decisione del proprietario 15/12): gli interni Perleuve vedono
tutto il perimetro, i clienti (abbonati, consulenza) solo le aziende abbinate in `Utente_Ente` (`StatoEntita = 1`), chi è
fuori nessuna, anche in mappa, report, export e scritture di Mappe. Il Web mette l'utente in `X-Mappe-Utente` su **ogni**
chiamata all'Api (`Web/Esperienze/UtenteVersoApi`, dal circuito o dalla richiesta); nell'Api `Api/Portale/ControlloAziende`
(middleware: azienda nella rotta `api/aziende/{id}`, `bilancio-idrico/aziende/{id}`, `reportistica/…/aziende/{id}`,
`report-analisi-suolo/aziende/{id}` o nel parametro `azienda` → 404; ricariche, ricalcoli generali e LAORE solo interni → 403)
e `AziendeUtenti` (5 minuti in memoria; elenchi filtrati nei controller con `SoloDellUtenteAsync`). Senza intestazione nessuna
restrizione (lavori in background, accesso spento); `ControlloAziende:UtenteObbligatorio` rifiuta le scritture senza utente.
Il Portale ha i suoi controlli e resta fuori. Test `AziendeUtentiTests`. `ProgettoMappe_ReadOnly` ha SELECT **per colonna**:
`Utente` (idUtente, LoginName, Nome, Cognome, ShaPassword, StatoEntita, IsAppEnabled) e
`Utente_Ente` (Ente_IdEnte, Utente_idUtente, StatoEntita); le altre colonne restano chiuse.
**Accesso unico per le app esterne** (task #234, le app di Jan; tutto in `docs/accesso-unico.md`): `POST api/accesso/token`
(email = `LoginName`, dba 16/11: `Utente` non ha Email), `GET api/accesso/me`, `GET api/accesso/chiavi` (JWKS) in
`AccessoUnicoController`; JWT **RS256** (`Api/AccessoUnico/TokenAccesso`, chiave in `AccessoUnico:ChiavePrivata`, creata se
manca), `aud` = app chiamante, ruoli/abilitazioni da `IPermessiRepository`, aziende da `Utente_Ente` attive con `Gestione`
(`IAccessoUnicoRepository`). Queste tre rotte saltano `X-Mappe-Chiave` e vogliono `X-Mappe-App` + `X-Mappe-App-Segreto`
(impronta SHA-256 in `AccessoUnico:App`), limiti in `LimitiAccessoUnico`. Test `AccessoUnicoTests`.
**Single sign-on** (task #403, tutto in `docs/specifiche/sso/LEGGIMI.md`): Mappe Web è client OIDC dell'accesso unico
(`Web/Accesso/AccessoUnicoClient`, `Accesso:AccessoUnico`; spento = login di prima, `/accesso` resta solo come rimando);
sessione dell'accesso unico 10 h + 60 min di inattività (`SessioneAccesso`), codice 5 min, token ≤ 60 min, `sid` nei token,
uscita unica server + browser (`UscitaUnica`, Mappe `/accesso/uscita-retro|uscita-frontale`, `SessioniChiuse`), registro
`registro_accessi` (`RegistroAccessi`), «I tuoi servizi» `/perleuve/servizi` con `app.UtenteCategoria` (`AppEsternaOptions.Categorie`).
Test `SingleSignOnTests`; i test del login di prima spengono `Accesso:AccessoUnico:Abilitato`.
Cookie temporanei del login (task #431, errore 431): solo le navigazioni partono verso l'accesso unico (richieste in
background → 401), cookie su `/accesso` puliti a ogni partenza, pagina di pulizia oltre 12
(`Web/Accesso/CookieTemporanei`, sezione dedicata in `docs/specifiche/sso/LEGGIMI.md`). Task #435: Kestrel del Web a 1 MB e
intestazione Cookie oltre 32 KB → tutti i cookie cancellati (+ `Clear-Site-Data`) e si riprova una volta (`pulizia-cookie=1`).
Utenti con migliaia di aziende (task #432, 502): `aziende`/`abilitazioni_azienda` **mai nell'id_token** (Mappe lo tiene nel
cookie) né nel codice dell'authorize (`OidcPerleuve.Principal(…, conAziende: false)`); restano in access token e userinfo.
«Entra» da `Accesso:AccessoUnico:RimandaSito` (accesso.4grapes.it) va su mappe.4grapes.it. Test `Task432_*`.
Pagine di accesso (task #400): `/accesso` del Web (layout `LayoutAccesso`, senza menù) e `/perleuve/accesso` dell'Api
(`OidcController.Pagina`) neutre, IT/EN con i testi comuni di `Contracts/Accesso/TestiAccesso`, «Stai entrando in» solo da
app e redirect_uri registrati, piè `Privacy`/`Assistenza` da configurazione; test `PaginaAccessoTests`, `OidcPerleuveTests`.
Indirizzi OIDC delle 5 app (task #310): produzione in `RedirectUri`/`PostLogoutRedirectUri`, quelli localhost in
`RedirectUriProva`/`PostLogoutRedirectUriProva`, registrati **solo** con `AccessoUnico:PermettiLocalhost` (spento in
produzione, acceso nell'anteprima) e solo se loopback; `RegistrazioneApp` riscrive le app a ogni avvio. Tabella in `docs/accesso-unico.md`.
**API per le app** (task #259, `docs/api-app.md`, le app di Jan scrivono nel 4g **solo via Mappe**): `/api/app/…` in
`AccessoUnicoController.Irroratrici` (inoltrate dal proxy del Web, senza `X-Mappe-Chiave`): irroratrici dell'azienda
(`Irroratrice_Ente`, validazioni e valori della sezione 17 del portale, `PortaleDifesaController.Valida/Valori`, più
`NumeroUgelli`/`PortataLminuto`/`Pressionebar` facoltativi, null in modifica = invariato), catalogo `Irroratrice` in lettura.
Chiamata = chiave dell'app + token della persona, oppure (app browser) access token OIDC con lo scopo `portale.irroratrici`
(`TokenAccesso.LeggiAsync`). Permessi: MasterUser/Perleuve tutte; gli altri aziende abbinate con la famiglia dell'abilitazione
dell'app o IRRORATRICI, scrittura solo con `AggiornamentiAbilitati` e mai da `_TRATTORISTA`. «Regolazione verificata» non c'è
nel 4g (dba 16/11): non inventarla. Test `AppIrroratriciTests`.
**Rilievi delle app** (task #265, tipi 169 «Prova irroratrice» e 170 «Riassunto potatura», script del dba in
`docs/specifiche/app-jan/2026-11-16-tipi-rilievo-app.sql`): `/api/app/prove-irroratrice` e `/api/app/riassunti-potatura` in
`AccessoUnicoController.Rilievi` (scopo OIDC `portale.rilievi`; per le prove vale anche IRRORATRICI). POST = `dbo.Rilievo`
(`PortaleNutrizioneController.RigaRilievo`, IdRilievo = adesso, autore = chi crea) + riga in `RilievoProvaIrroratrice`/
`RilievoRiassuntoPotatura` (chiave IdRilievo, CASCADE) con LogOp; **stesso codice dell'app = aggiorna** (UNIQUE nel 4g;
uguale = «invariato», niente scritto); DELETE solo con `EliminaRilievoCompleto`. Colonne, limiti dei decimal e CHECK in
`Api/AppRilievi/RilieviApp` (proprietà del DTO = nome della colonna), letture `FourGrapesLettureRilieviApp`. Il vigneto deve
essere dell'azienda (400). Test `AppRilieviTests`.
**Riassunto potatura v2** (task #307, `docs/specifiche/app-jan/PR-potatura-tappa2.md`, script del dba
`2026-11-17-riassunto-potatura-v2.sql`): `fase` obbligatoria (Bruno|Germogliamento), `tipoConteggio` obbligatorio solo al
germogliamento (`DefinizioneRilievoApp.Controlli`, regole fra campi), campi nuovi in fondo al DTO; colonna mancante (SQL 207,
tabella ancora vecchia) → 503 con messaggio chiaro, niente scritto.
**Invio senza persona** (task #275): il solo POST dei rilievi accetta `X-Mappe-App` + segreto **senza token** se l'app ha
`AccessoUnico:App:{app}:RilieviSenzaPersona` (spento = 401 come prima), con `idUtenteAutore` nel corpo: permessi controllati
sull'autore come se chiamasse lui (`AutoreRilievoAsync`), autore e LogOp a nome suo più una riga `inviato` su Rilievo
«app X per conto di …». Letture, DELETE e irroratrici sempre con la persona.
**API per il boss** (task #479, tutto in `docs/api-boss.md`): client di servizio `boss` in `AccessoUnico:App` con
`AgisceCome` (IdUtente 10058, il proprietario): solo `client_credentials` con lo scopo `mappe.lettura`
(`RegistrazioneApp.Descrittore`, `OidcController.TokenServizioAsync`, `OidcPerleuve.PrincipalServizio`: claim `via`, niente
aziende). Il Web accetta `Authorization: Bearer` solo su `/api-boss/…` e sulle rotte dei file dei report
(`Web/Accesso/AccessoServizio`, schema «Servizio» scelto da `MappeScelta`), lo fa verificare all'Api (`GET api/accesso/servizio`,
1 minuto in memoria = revoca entro un minuto) e lo tratta come la persona; **solo GET/HEAD** (403 altrimenti). Verso l'Api
`X-Mappe-Via: boss` su ogni chiamata, e l'Api rifiuta con 403 ogni non-GET con quell'intestazione (`ControlloChiaveApi`): da
usare per «via boss» in LogOp quando arriveranno le scritture. Rotte JSON in `Web/ApiBoss/RotteBoss` (portale inoltrato con una
lista di sezioni ammesse, senza amministrazione). Segreto creato da Mappe nel file dei segreti delle app, copiato dal
proprietario in `~/segreti/mappe-boss.txt`. Test `ApiBossTests`.
**Archivio provvisorio** (task #511, sezione in `docs/api-boss.md`): l'unica scrittura dei client di servizio, scopo `mappe.archivio`
(`ScriveArchivio`: `boss` e `giovanni` = utente 24), rotte `/api/app/archivio` (GET, POST import idempotente, `?prova=true`), solo
interni. Tabella `archivio_dati` nel SQLite della reportistica (`ArchivioReportistica.Dati`, solo INSERT, stato attivo/sostituito
ricavato dall'ordine; regole in `Contracts/ArchivioDati`). Le correzioni dell'indice si leggono e si salvano **qui** (la pagina
compresa; `correzioni_indice` resta solo come storico di prima, Id 0): i nove parametri sull'annata con il vigneto, tranne
`da_confermare`. Nel 4g niente. Test `ArchivioDatiTests`.
**Chiavi dei cookie** (task #222): `DataProtection:Cartella` del Web = `/var/lib/mappe/dati/chiavi-web` (creata se
manca, `Accesso/CartellaChiavi`; non scrivibile = chiavi predefinite + Warning), così i rilasci non invalidano i cookie.
Cookie di accesso non decifrabile o modulo con token antiforgery non valido (anche «Esci»): **mai 400**, i cookie vecchi
si cancellano e si torna a `/accesso?scaduta=1` («La sessione è scaduta: accedi di nuovo.»), `Accesso/SessioneScaduta`,
test `SessioneScadutaTests` (riavvio simulato con due cartelle di chiavi).

**Scheda del vigneto** (dba, 2026-10-13): `ProgettoMappe_ReadOnly` legge tutte le colonne di
`dbo.Vigneto`. `AnnoImpianto` (int, 66% valorizzato, sporco: 0 e anni futuri) si mostra solo fra
1900 e l'anno corrente (`FourGrapesVignetiRepository.AnnoImpiantoPlausibile`).
`FormaAllevamento_idFormaAllevamento` è FK verso `dbo.FormaAllevamento` (nome in
`FormaAllevamento`), **non concessa**: la forma non si mostra finché il proprietario non dà il
GRANT. L'indirizzo della pagina del vigneto nel portale 4Grapes **non è nel database**: «Apri in
4Grapes» usa `PortaleFourGrapes:IndirizzoVigneto` del Web (modello con `{id}`; vuoto = nascosto).

**Sottovigneti** (task #66, dba 2026-10-13; SELECT concesso su `dbo.V_SubVigneto` per IdSubVigneto, Nome,
IdVigneto, Poligono, Superficie, IdVitigno): la vista contiene solo i sottovigneti col poligono (1.771 su
1.992), già SRID 4326; `StatoEntita` vale 0 per tutti (non filtrare). `Nome` nvarchar(100) NOT NULL,
`Superficie` decimal(15,2) **in m²** (96% coerente col poligono, una riga in ettari): si risolve con
`SuperficieFourGrapes.Risolvi` come per i vigneti. `FourGrapesSottovignetiRepository` legge per azienda
(join Vigneto → Vigna), cache 1 minuto in `CacheVignetiAziende`, endpoint `GET api/aziende/{id}/sottovigneti`
(503 se 4Grapes non risponde: i vigneti restano). Mappa: strato tratteggiato da zoom 15, senza riempimento
proprio; scheda: elenco con superficie; export: strato a parte. **I tematismi restano per vigneto**:
`dbo.Rilievo.IdSubVigneto` (19.143 rilievi) e le viste `…_Sub` (BIGOT, vigoria, produzione) esistono ma non
sono concesse né usate.

**Filari disegnati** (task #95, decisione del proprietario 2026-10-14): **non** stanno in 4Grapes (l'utente
DB resta in sola lettura) ma in un database SQLite di Mappe, l'unico che l'Api scrive: `Disegni:Database`
dell'Api (produzione `/var/lib/mappe/dati/filari.db`, cartella che deve essere scrivibile dall'utente `mappe`;
file e tabella nascono al primo salvataggio, senza file le letture dicono «nessun filare»).
`Infrastructure/Repositories/Filari/ArchivioFilari`: tabella `filari` (id_vigneto, versione, geometria WKT
MultiLineString WGS84, interfila_m, azimut_gradi, scostamento_m, n_filari, lunghezza_m, autore = login,
autore_nome, creato_il UTC, note); ogni salvataggio è una versione nuova, la più alta è quella valida.
Calcolo in `Api/Filari/GeneratoreFilari` (NetTopologySuite, in metri nella zona UTM del vigneto,
`ProiezioneUtm` scritta a mano, formule di Snyder): rette parallele al primo filare ogni interfila, spostate
dello scostamento verso la sinistra del primo filare, ritagliate col poligono (un filare spezzato da un buco
diventa più filari, pezzi < 1 m scartati). Ogni filare è un segmento di due punti `[[lon, lat], [lon, lat]]`.
Endpoint in `FilariController`, sempre sotto l'azienda (perimetro + vigneto dell'azienda, altrimenti 404):
`GET api/aziende/{id}/filari` (riassunti + una LineString per filare), `GET …/vigneti/{v}/filari` (storico),
`GET …/vigneti/{v}/filari/{versione}`, `POST …/vigneti/{v}/filari/genera`, `PUT …/vigneti/{v}/filari`
(403 senza `Autore`: lo mette il Web dall'utente entrato, mai il browser; numero, lunghezza e azimut li
ricalcola l'Api). Web: `Components/PannelloFilari.razor` nella scheda (due clic = primo filare, cursori
interfila 1,5–4 e scostamento, ritocchi col mouse, annulla/ripristina `Filari/StoriaModifiche`, storico con
ripristino = nuova versione), strato e disegno in mappa.js (`mostraFilari`, `iniziaFilari`…; durante il
disegno i clic non selezionano vigneti), interruttore «Filari (N vigneti)» nei Filtri. Export: strato
`filari` (GeoJSON `geometria = filare`, cartella KML, shapefile `-filari`). Test in `FilariTests`.
**Dai dati 4Grapes e carico** (task #146, tabelle viste dal dba nella #96: in 4Grapes **non ci sono linee dei
filari**, solo numeri su `dbo.Vigneto`): `Filari` int, `TraFila` interfila in cm (sporco: < 10 = metri, 10–100 e
> 500 non credibili), `SullaFila` cm, `Orientamento` int gradi da nord 0–180; letti grezzi nel `Vigneto`
(`FilariDichiarati`, `TraFilaCm`…), interpretati in `Api/Filari/SestoImpianto`. «Genera dai dati 4Grapes»
(`GET …/vigneti/{v}/filari/da-4grapes`): primo filare per il centro con l'orientamento (senza: lato lungo del
rettangolo minimo, «stimato»), poi la generazione normale; senza interfila credibile 400 e si traccia a mano.
«Carica in 4Grapes» (`GET/POST …/vigneti/{v}/filari/carico-4grapes`, `Api/Filari/PropostaFourGrapes`): l'Api
**non scrive in 4Grapes**, deposita una proposta JSON nel formato dell'esecutore del dba in
`Disegni:CartellaProposte` (vuota = spento, 503) e l'esecutore la esegue dopo il ✅ del proprietario. Scrive solo
`Vigneto.Filari` (allineamenti distinti, un filare spezzato conta uno) e `Orientamento`, con WHERE sui valori letti;
**mai TraFila/SullaFila** (il trigger ricalcola le piante stimate).

**Meteo per azienda** (task #67, dba 2026-10-13; GRANT su `VistaMeteoGiornalieroAzienda`, `ModelloInfezione`,
`AvversitaDaTrattare`): `VistaMeteoGiornalieroAzienda` (IdEnte, Data datetime2 a mezzanotte, PrecipitazioneMedia
mm, TemperaturaMin/MaxMedia) fa la media dei vigneti dell'ente con righe in `MeteoGiornaliero` e **mischia
osservato e previsione** (Data ≥ oggi = previsione): si leggono solo i 7 giorni prima di oggi (ora italiana),
filtrando sempre per IdEnte e Data (0,5 s). `ModelloInfezione` (42,5 M righe, indice solo su IdVigneto): si
usa **`PercInfezione`** (0–100; `ProbabilitaInfezione` è sempre 0), avversità 11 = oidio, 12 = peronospora,
solo per oggi e solo via join da Vigneto (mai una query solo per data; 2–3 s). Il modello ML
(`ArchivioRischioInfezioni`) e la pressione (`VistaPressione`) **non si usano** (decisione del proprietario).
Per azienda: massimo fra i vigneti e vigneti sopra `SogliaProbabilitaInfezione` (30): «alta» se almeno uno
(4Grapes non ha una regola per azienda: scelta da confermare). `FourGrapesMeteoRepository`, cache 30 minuti
in `CacheVignetiAziende.GetMeteoAsync` (tutte le aziende del perimetro in una lettura), `MeteoController`
(`GET api/aziende/meteo`, `GET api/aziende/{id}/meteo`, 503 se 4Grapes non risponde); Web `Meteo/TestiMeteo`.
Senza dati: «nessun dato meteo», mai zero. Nulla sui poligoni.

**Difesa: ultimo trattamento e linea** (task #68, dba 2026-10-13; GRANT per colonna su `Trattamento`,
`TrattamentoAvversita`, `ProdottoVite`, `ProdottoVite_SostanzaAttiva`, `SostanzaAttiva`, `TipologiaLinea`,
`Rischio`): `Trattamento` (Id int, IdVigneto int, Data datetime2 **spesso con l'ora**, Effettivo/Visibile/
Suggerito bit; 70.000 righe) — «fatto» = `Effettivo = 1 AND Visibile = 1` (i Suggerito sono consigli di
4Grapes); ultimo giorno su `CAST(Data AS date)`, due trattamenti nello stesso giorno (210 vigneti) si
uniscono; ultimo effettivo 03/07/2026, 1.104 vigneti VTS su 2.978 ne hanno. `TrattamentoAvversita`
(200.000 righe, una per prodotto; `IdLineaDifesa` non si usa) → `AvversitaDaTrattare`, `ProdottoVite`
(`NumReg` nvarchar(5), **senza FK**: LEFT JOIN, un prodotto fuori anagrafica è «n. reg. 12345»),
`ProdottoVite_SostanzaAttiva` → `SostanzaAttiva` (nomi maiuscoli). **Né `Trattamento` né
`TrattamentoAvversita` hanno indici per vigneto/trattamento**: `FourGrapesDifesaRepository` legge tutte le
aziende del perimetro in una query (RANK per vigneto) e la cache le tiene 10 minuti
(`CacheVignetiAziende.GetDifesaAsync`), mai riga per riga. Linea assegnata = `Vigneto.IdTipologiaLinea` →
`TipologiaLinea` (38 linee, 9 usate dai VTS, ~metà dei vigneti senza), classe di rischio = `Vigneto.IdRischio`
→ `Rischio` («ALTO / BASSO» = **peronospora, poi oidio**): decisione del proprietario, 2026-10-13. Endpoint
`GET api/aziende/{id}/difesa` (una riga per vigneto, 503 se 4Grapes non risponde); Web
`Tematismi/TematismiDifesa` (gruppo «Difesa»: «Ultimo trattamento» 4 classi < 7 / 7–14 / 15–30 / oltre 30
o mai; «Linea di difesa» un colore per Id, nomi dai dati come le fasi BBCH: `Tematismo.NomiDaiDati`);
riga «Ultimo trattamento» sempre nella scheda; export `tratt_data`/`tratt_gg`/`tratt_pa`/`tratt_prod`/
`tratt_avv`/`tratt_lin`/`tratt_risc`.

**Dispositivi: stazioni meteo, sensori, trappole** (task #69, dba 2026-10-13; GRANT per colonna su
`Dispositivo`, `Sensore`, `StazioniMeteo`, `Trappola`): **4Grapes non registra l'ultima lettura** di stazioni e
dispositivi (le tabelle `Stazione_<marca>` sono vuote). Scelte del proprietario (2026-10-13): stazione
(`StazioniMeteo`, Latitudine/Longitudine float, azienda del vigneto o `IdEnte`) → ultimo dato = MAX(Data) di
`MeteoGiornaliero` con IdVigneto della stazione e `Previsione = 0`; trappole (`Trappola`: solo CodiceTrappola e
vigneto, nessuna posizione propria) → un segnaposto per vigneto con il numero di trappole, ultimo dato = ultimo
`Rilievo` dei tipi 147–155 (monitoraggio) del vigneto, colonne già concesse; le catture
(`Rilievo.CatturePerTrappola`/`CodTrappolaStrumento`) **non** sono concesse né usate; dispositivo (`Dispositivo` +
`Sensore`, 1 nel perimetro) → sempre grigio con `Status` e `DataRegistrazione`. Posizione senza coordinate proprie =
centro del bbox del vigneto. Colori (`DispositiviController.Classifica`): oggi/ieri verde, ≤ 10 giorni giallo,
oltre rosso «ferma», mai grigio. `FourGrapesDispositiviRepository` legge tutte le aziende del perimetro insieme,
cache 10 minuti (`CacheVignetiAziende.GetDispositiviAsync`); endpoint `GET api/aziende/{id}/dispositivi` e
`GET api/aziende/dispositivi` (pagina iniziale: puntino rosso solo per **stazioni** ferme; le trappole non
contano, decisione del proprietario 2026-10-13: fuori stagione sarebbero rosse quasi ovunque; sulla mappa restano
colorate con «Nessun monitoraggio da N giorni»), 503 se 4Grapes non risponde.
Web: `Dispositivi/TestiDispositivi` (testi del popup), marker HTML in `mappa.js` (`mostraDispositivi`).

**Avvisi** (task #70): regole semplici in `Avvisi:Regole` dell'Api (rischio oidio/peronospora dell'anno ≥ 4 e
nessun trattamento da più di 10 giorni, una regola per malattia; nessun rilievo da più di 30 giorni; **solo stazioni
meteo** senza dati da più di 10 giorni, non le trappole). Task #82: ogni regola ha `Mesi` (assente =
aprile–settembre, stazioni tutto l'anno; fuori stagione nessun avviso e «Regola ferma fino ad aprile»);
le aziende senza nessun trattamento registrato nell'anno non hanno avvisi «senza trattamento» per vigneto
ma uno solo per azienda (regola `NessunTrattamentoRegistrato`); pagina con aziende chiuse e 12 schede al
massimo per azienda; file non scrivibile = un Warning al giorno. Logica pura in `Api/Avvisi/RegoleAvvisi` (testata in
`AvvisiTests`), calcolo in background ogni ora (`CalcoloAvvisi`/`AggiornamentoAvvisi`) sulle stesse cache della
mappa, endpoint `GET api/avvisi` e `GET api/aziende/{id}/avvisi` dalla memoria; file JSON per il boss in
`Avvisi:File` (scrittura atomica, `chiave` stabile per avviso). Web: pagina `/avvisi` (`?azienda=ID` = solo quell'azienda), riga nella pagina iniziale.
Dettagli in `docs/mappe/mappa-interattiva.md`. **Notifiche** (task #147): `notifiche-avvisi/avvisi_notifica.py`
(Python, servizio dell'utente alle 7:00, fuori dal rilascio) manda gli avvisi nuovi rispetto al giorno prima
all'app delle task e su Telegram, un messaggio al giorno per azienda; vedi `notifiche-avvisi/LEGGIMI.md`.

**Non ancora risolto** (non bloccante per l'MVP, non inventare): `Ente.Città`/`Ente.Provincia`
sono colonne `int` (probabile FK verso un'anagrafica geografica non identificata, nessun
vincolo FK dichiarato in DB) — `Azienda.Comune`/`Azienda.Provincia` restano `null`. Se serve
sbloccarlo, chiedere all'utente le colonne dell'anagrafica coinvolta, come fatto per `Ente`/`Vigneto`.

## Struttura

- `src/ProgettoMappe.Domain` — modello applicativo (Azienda, Vigneto, `LayerDataset`), **non**
  necessariamente lo schema fisico di 4Grapes. `LayerDataset.Tipo` è una stringa estendibile
  (vedi `LayerTipi`), non un enum chiuso: un nuovo tipo di layer è solo una nuova stringa.
- `src/ProgettoMappe.Infrastructure`
  - `FourGrapes/FourGrapesDbContext` — accesso in sola lettura a 4Grapes (no tracking,
    `SaveChanges` bloccato a livello di codice). Resta senza DbSet: i repository fanno query
    SQL dirette (`Database.GetDbConnection()` + `SqlCommand`), non LINQ/entity mapping.
  - `GeoJson/WktGeoJsonConverter` — converte WKT (da `.STAsText()`) in GeoJSON.
  - `Repositories/` — `IAziendeRepository`/`IVignetiRepository` astraggono l'accesso ai dati;
    due implementazioni: `Repositories/InMemory` (dati di esempio) e `Repositories/FourGrapes`
    (query reali su `Ente`/`Vigneto`, vedi sopra). `Program.cs` dell'Api sceglie quale
    registrare in base alla presenza di `ConnectionStrings:FourGrapes`.
- `src/ProgettoMappe.Api` — controller REST che dipendono dai repository (non dal DbContext
  direttamente); tutto `/api` richiede la chiave condivisa col Web (intestazione
  `X-Mappe-Chiave`, `ChiaveApi:Valore` in entrambi, mai nel repo; vuota = controllo spento;
  `Api/Servizi/ControlloChiaveApi`, `Web/Services/ChiaveApi`), e risponde 403 senza; generazione
  GeoJSON in `GeoJson/VignetoGeoJsonBuilder` (scarta geometrie mancanti/non valide; ogni
  Feature ha `id` = IdVigneto e `bbox` [W, S, E, N], la FeatureCollection il bbox complessivo:
  la logica geometrica resta in C#, testabile). `GET api/aziende/{id}/vigneti` restituisce in
  una risposta sola elenco (`HaGeometria`, senza la geometria) e FeatureCollection
  (`VignetiAziendaDto`); i vigneti per azienda passano da `Api/Servizi/CacheVignetiAziende`
  (1 minuto, condivisa con `indici-bigot`: una query sola all'apertura di un'azienda). Non
  esistono endpoint per singola azienda o singolo vigneto (nessuno li usava).
  **Pagina iniziale** (task #52): `GET api/aziende/riepilogo` (`RiepilogoAziendeController`, calcolo
  puro in `Calcola`, testato) dà in una chiamata numero di vigneti, ettari (somma delle superfici
  note) e punteggio BIGOT medio per azienda: media dei soli vigneti 9/9 nell'anno più recente con
  indici (≤ anno corrente), colore con la scala della mappa (`TematismiBigot.ClassePunteggio`).
  Superfici da `IVignetiRepository.GetSuperficiAsync` (una query senza WKT, in cache 10 minuti in
  `CacheVignetiAziende`); ricerca, linguette per gruppo e ordine nel Web (`Web/Filtri/ElencoAziende`).
  **Esportazione** (pulsante «Scarica»): `GET api/aziende/{id}/vigneti/esporta?formato=geojson|kml|shp
  &anno=&ids=` (`EsportazioneController`, scrittori in `Api/Esportazione/`): solo vigneti con
  geometria, WGS84, stessi attributi in tutti i formati (nomi ≤ 10 caratteri per il .dbf, elenco in
  `EsportazioneVigneti.Campi`), file `azienda-AAAAMMGG`; shapefile = zip .shp/.shx/.dbf/.prj/.cpg
  (UTF-8, MultiPolygon, NetTopologySuite.IO.Esri.Shapefile). Il browser scarica da `esporta/{id}` del
  Web (`Program.cs`), che ricostruisce la richiesta solo da parametri controllati
  (`Web/Services/EsportazioneVigneti`) e la inoltra con la chiave; `ids` = vigneti filtrati
  (vigna/vitigno/voce di legenda), assente = tutta l'azienda.
  **Layout di stampa** (task #90, nel Web): pagina `/stampa/{id}` (`Components/Pages/Stampa.razor`, stessi
  parametri del link della mappa), vigneti a riquadri per vicinanza come i gruppi NDVI, riquadri grandi
  in proporzione a vigneti ed estensione (task #91, `RiquadriStampa.Disponi`, tagli ricorsivi; testata),
  foglio A4/A3 in mm con l'indice che continua su altre pagine (`Web/Stampa/FoglioStampa.PagineIndice`),
  numeri che non si coprono con linea di richiamo (`sistemaNumeri` in stampa.js), tematismo con
  `Tematismi/CalcoloTematismo` (lo stesso della mappa). `wwwroot/js/stampa.js`: una mappa MapLibre per
  volta, fotografata e distrutta; stampa con `@page`, PNG ridisegnando il foglio dagli stili calcolati
  (dentro il foglio niente ombre né sfumature). **Modo manuale** (task #92, `modo=manuale`, solo dal
  computer): l'utente disegna i riquadri su una mappa d'insieme (stampa.js `apriInsieme`), che vanno in
  una griglia a 12 colonne (`Web/Stampa/StampaManuale`: `GrigliaManuale`, `FileLayout` per il JSON di
  localStorage e di «Salva/Carica layout»; testati). **Più pagine** (task #94): manuale con `PagineManuali`
  (campo pagina, «+ Pagina», trascina fra pagine, «×» sulle vuote; `pagine`/`pagina` nel JSON, versione 1),
  automatico con `RiquadriStampa.Pagine` (minimo per riquadro: oltre 40 vigneti mezza pagina) e
  `DisponiPagine`; indice dopo l'ultima pagina di riquadri, PNG un file per pagina (`-p1`, `-p2`; testati in
  `StampaPagineTests`). Dettagli in `docs/mappe/mappa-interattiva.md`.
- `src/ProgettoMappe.Contracts` — i DTO scambiati fra Api e Web, scritti una volta sola e
  usati da entrambi (nessuna dipendenza dal dominio: non esporre mai le entità di dominio/EF;
  la conversione dal dominio sta nei controller).
- `src/ProgettoMappe.Web` — Blazor (Interactive Server). Sta dietro Caddy (http su 127.0.0.1):
  `UseForwardedHeaders` è il primo middleware e accetta X-Forwarded-Proto/For **solo dal
  loopback** (`Web/Services/ProxyInverso`, testato), così i rimandi escono in https.
  `Components/Pages/Mappa.razor` è la
  pagina cartografica interattiva (elenco vigneti + mappa + pannello info + controlli
  Mappa/Satellite/3D); `Options/MapOptions` (sezione `Map`) contiene sorgenti provider-neutral
  (`SorgenteMappa`, dizionario per Id, ruoli Basemap/Imagery/Terrain) validate e risolte una volta
  da `Options/ConfigurazioneMappa` (singleton): mai loggare URL risolti o chiavi. JS interop in
  `wwwroot/js/mappa.js`: la mappa nasce con uno style **interno** senza rete, poi tenta la
  basemap (provider → `BasemapFallback` → interno; il fallimento dello style si rileva con
  fetch + timeout per generazione, **mai** dagli eventi `error` delle singole tile);
  `applicaOverlay()` ripristina imagery, terreno, vigneti e selezione dopo ogni `style.load`.
  Esri World Imagery (senza chiave) è in `appsettings.json` ed è l'imagery del pulsante Satellite
  **anche in produzione**: scelta **provvisoria** del proprietario (2026-10-09), da sostituire con
  un servizio con account (Esri ArcGIS Location Platform o MapTiler). Se Esri blocca le richieste
  smette di funzionare solo il Satellite, la mappa no. MapTiler resta solo in Development (chiave).
  Aspetto grafico ispirato a perleuve.it/4grapes.it: token colore/font in `:root` di
  `wwwroot/css/app.css` (verde marchio `#8dc63e`, viola `#3c3950`, ardesia `#5f727f`;
  Montserrat per i titoli, Source Sans 3 per il testo, serviti da `wwwroot/fonts`), tema solo chiaro. MapLibre (js+css) è
  in `wwwroot/lib/maplibre-gl-4.7.1/`: **nessun CDN** per librerie e caratteri.
  Responsive con un solo breakpoint `max-width: 800px` (stesso valore in `paddingSchedaVigneto`
  di `mappa.js`): su mobile mappa a tutto schermo e tre pannelli dal basso trascinabili (Filtri =
  barra laterale, Mappe tematiche con la legenda, scheda del vigneto ridotta/espansa: `data-foglio`,
  `collegaFogli` in mappa.js), classi `solo-mobile`/`solo-desktop`, tasti ≥ 44 px, safe-area;
  dettagli in «Disposizione sul telefono» di `docs/mappe/mappa-interattiva.md`.
  **Guida** (task #88): pagina `/guida` (voce «Guida» nel menu), testo in `docs/mappe/guida.md`
  incluso nell'assembly del Web e convertito con Markdig (`Web/Guida/TestoGuida`, HTML grezzo
  disattivato); `[AllowAnonymous]` e statica (`[ExcludeFromInteractiveRouting]`): si vede senza
  login. Per cambiarla basta modificare il Markdown. Test con `WebApplicationFactory` in `GuidaTests`.
  La casella di ricerca in cima al pannello (`Web/Filtri/RicercaMappa`, testata) cerca nel Web sui
  dati già caricati: aziende sull'elenco, vigne e vigneti solo dell'azienda aperta (nessun endpoint).
  Lo stato della pagina (gruppo, vigna, vitigno, tematismo, anno, centro e zoom) sta nella query
  dell'indirizzo (`Web/Filtri/LinkMappa`, testata): Blazor lo riscrive con `NavigateTo(replace)`,
  mappa.js segnala l'inquadratura a fine movimento (`OnInquadratura`) e copia `location.href` nel
  click di «Copia link» (Safari/iOS non permettono la copia dopo un giro sul server).
  Stati ed errori ("mai una mappa vuota muta": caricamento, Riprova, avviso sfondo dopo 3 tessere
  fallite di fila, ora BIGOT) sono descritti in `docs/mappe/mappa-interattiva.md`: tenerlo allineato.
  I nomi da 4Grapes entrano nel DOM solo come testo (`textContent`, mai `setHTML`/`innerHTML`:
  lo controlla `ChiaveApiTests`). La selezione da elenco usa un indice locale IdVigneto → Feature costruito dalla
  FeatureCollection (bbox dal server): **mai** `queryRenderedFeatures`/`querySourceFeatures`
  per trovare il vigneto selezionato, così funziona a qualsiasi zoom/posizione.
- `tests/ProgettoMappe.Api.Tests` — xUnit, contro i repository in-memory e contro
  `VignetoGeoJsonBuilder`/`WktGeoJsonConverter` puri (nessuna dipendenza da MapLibre/JS da
  testare qui: la logica JS resta la più isolata e semplice possibile). I repository
  `FourGrapes` non hanno test automatici (richiederebbero un database reale raggiungibile):
  verificarli manualmente contro un'istanza di sviluppo quando si ha accesso a 4Grapes.
- `ndvi/` — programma Python notturno (task #83, fuori dall'app .NET, servizio dell'utente
  `mappe-ndvi`): NDVI medio per vigneto da Sentinel-2 L2A (Copernicus Data Space) in
  `/srv/mappe-ndvi/ndvi.db` (cartella `dati` di `ndvi/config.json`), geometrie dall'export GeoJSON dell'Api. Credenziali in
  `~/segreti/copernicus.txt`, lette solo a runtime. Test `unittest` senza rete; dettagli in
  `ndvi/LEGGIMI.md`. GeoTIFF salvati in int16 × 10000 compressi (task #85), cancellati dopo
  `conserva_raster_giorni` (90); lo storico si fa con `--senza-raster`. L'Api non legge i GeoTIFF.
  **Quota Copernicus** (task #87, piano gratuito ~40.000 PU/mese, finita il 13/10 con lo storico): giorni
  nuvolosi saltati dal catalogo (`eo:cloud_cover` > 80, `passaggi.scartato_catalogo`), riquadri per gruppi
  di vigneti vicini (2 km), tetto per giro (300 PU / 400 richieste, `--senza-tetto`), 403 di quota = stop
  del giro, registro `richieste` e `ndvi.py --quota`. PU stimate con la formula di Sentinel Hub.
  **NDVI nell'app** (task #84): l'Api legge quel database **solo in lettura** (`Infrastructure/Repositories/
  Ndvi/LettoreNdvi`, Microsoft.Data.Sqlite `Mode=ReadOnly`, percorso `Ndvi:Database`, `~` = home di chi fa
  girare l'Api; file assente = «non ancora calcolato», mai errore), solo passaggi `valido = 1` e `media` non
  NULL, 30 minuti in `CacheVignetiAziende.GetNdviAsync`; endpoint `GET api/aziende/{id}/ndvi?anno=` e
  `.../ndvi/passaggi` (`NdviController`). Web: `Tematismi/TematismiNdvi` (gruppo «Satellite», 5 classi
  fisse, righe `RigaNdvi` costruite nel Web al passaggio scelto, l'anno prima allo stesso giorno per il
  confronto, valori più vecchi di 30 giorni = grigio), grafico della scheda in `Tematismi/GraficoNdvi` +
  `Components/GraficoSerieNdvi.razor` (SVG a mano), export `ndvi`/`ndvi_data`. **Cartelle condivise** (task #86,
  create dal proprietario): `/srv/mappe-ndvi` (di `agente`, gruppo `mappe` in lettura: scrive ndvi.py,
  legge l'Api, anche in anteprima) e `/srv/mappe-avvisi` (di `mappe`, gruppo `agente` in lettura: l'Api
  scrive `Avvisi:File`, legge il boss; in anteprima non scrivibile = un Warning al giorno).

- `src/ProgettoMappe.BilancioIdrico` — **DSS Bilancio Idrico** (task #330, fase 1 di `docs/specifiche/bilancio-idrico/PIANO.md`):
  motore C# puro (nessun DB), `MotoreBilancio.Calcola(IngressiAzienda, Parametri)` rifà sempre la stagione intera dal 1/1
  (bug AWPrev non riprodotto; `PartenzaComeIlVecchio` solo per la parità). **Unità di calcolo = vigneto**, anche senza
  settore (niente settore «Regime in Asciutta»); il settore è facoltativo e dà irrigazioni, impianto e ore
  (`ConsiglioSettore`). Quote = parte del **vigneto** nel settore (REGOLE.md § 9; `QuoteDelSettore` solo per la parità).
  Ogni scelta del vecchio SQL e ogni domanda all'agronomo (REGOLE.md § 8, 1–23) è una proprietà di `Parametri` (valori di
  oggi in `Parametri.ComeOggi`): mai costanti nel motore. Parità con i run salvati: `src/ProgettoMappe.BilancioIdrico.Parita`
  (`dotnet run`, `--dati docs/specifiche/bilancio-idrico/dati-interi` per gli 83 run, fuori da git; 74 su 82 tornano, i run
  3–10 del 5/5 no per cause note), test in `tests/ProgettoMappe.BilancioIdrico.Tests`. Tutto in `docs/bilancio-idrico.md`.
  **Fase 2** (task #333): `Infrastructure/BilancioIdrico/` = lettore `FourGrapesFonteBilancio` (tabelle di base, **mai** le
  `BI_Input*`; vigneto attivo = `Estirpo = 0 AND Carico = 1 AND Vigna.Visibile = 1`, non `StatoEntita`; oggetto non concesso →
  `FontiMancanti`, non errore), configurazione versionata `ArchivioConfigurazioneBilancio` (SQLite `BilancioIdrico:Database`,
  tabella `voci` con versione/autore/data, tipi in `TipiVoce`), `ComposizioneIngressi`, `CalcoloBilancioAzienda`/`RiepilogoCalcolo`;
  Api `BilancioIdricoController` (`api/bilancio-idrico/aziende/{id}/…`); comandi `importa`/`ingressi`/`calcola` nello strumento
  di parità (`MAPPE_4G_CONNESSIONE`). GRANT mancanti e parità degli ingressi in `docs/bilancio-idrico.md`.
  **Fase 3** (task #335): `Api/Servizi/RicalcoloBilancioIdrico` rifà ogni notte (`BilancioIdrico:OraNotturna`, 4) tutto il
  perimetro e salva in `ArchivioRisultatiBilancio` (stesso SQLite: `calcoli`, `vigneti_giorno`, `settori_giorno`,
  `shift_giorno`; solo l'ultimo calcolo riuscito per azienda), anche a comando e dopo ogni modifica della configurazione;
  `MotoreBilancio.Versione` va cambiata con le formule. Letture in `BilancioIdricoRisultatiController` (mai un calcolo in una
  GET), viste e anomalie in italiano in `VistaBilancio`. Web: `/bilancio-idrico` (pagina dell'azienda), sezione della scheda
  `Components/SezioneBilancioIdrico` (grafici `Web/BilancioIdrico/GraficoBilancio`, pre-alba 165 dallo snapshot `rfs.sqlite`),
  `/bilancio-idrico/configurazione` (record in Contracts con gli stessi campi dell'archivio). Cartella non scrivibile →
  `BilancioIdrico:DatabaseRipiego` (anteprima).
  **Regole di Matteo** (task #349): preset `Parametri.ComeMatteo` (`BilancioIdrico:Preset`, predefinito; `ComeOggi` solo per
  la parità), calibrazione per vigneto (voce `calibrazione`: scheletro, radici, AWC), suolo medio del settore, stile dal target
  di concimazione (`UnitaBaseConcimazione`, corrispondenza `StiliDaTarget` nel modello, da compilare con Matteo), «Suolo e
  radici usati» nella scheda. Tutto in `docs/bilancio-idrico.md`.
  **Fasi future** (task #500): dopo l'ultimo rilievo la fase viene dalla previsione di Mappe (#487, ultimo giorno calcolato
  in `ArchivioPrevisioniFenologia`), trasformata in BBCH per giorno da `BilancioIdrico/FasiPrevisteBilancio` (retta dall'ultimo
  rilievo alla fase prevista, poi da fase a fase); ripiego **per vigneto** sulla vista IA del 4g, letta solo se serve. Fonte
  nella scheda e nell'Excel (`FasiPrevisteBilancioDto`). Test `FasiPrevisteBilancioTests`.
  **Meteo del vicino** (task #383): nei giorni senza meteo dell'azienda il vigneto prende quello del vigneto attivo più vicino
  di un'altra azienda entro `RaggioMeteoVicinoKm` (15), giorno per giorno (`RipiegoMeteo`, `MeteoDaVigneto` nelle righe,
  `MeteoDaVicini` nel riepilogo, riga nella scheda). I vigneti **non attivi** (291 su 2.978 il 27/11) restano fuori dal calcolo.
  **Configurazione, passata UX** (task #384, critica e foto in `docs/specifiche/bilancio-idrico/ux-config/`): una sezione per volta
  (`?sezione=stile|suolo|irrigazione|fatte|esperti`, `&solo=mancanti`, `&vigneto=`), cosa manca per vigneto in
  `Web/BilancioIdrico/VignetiConfigurazione` (dall'ultimo calcolo + configurazione), stile e calibrazione **in blocco** con
  `PUT …/configurazione/{stile|calibrazione}/blocco` (tutto o niente, `BilancioIdricoController.VociInBlocco`), plausibilità di
  impianti e irrigazioni in `ConfigurazioneWeb.ControllaImpianto/ControllaIrrigazione`; la corrispondenza target → stile (comune a
  tutte le aziende) sta in «Per esperti». Test `ConfigurazioneBilancioUxTests`.
  **Storico giorno per giorno** (task #386): nella scheda un giorno qualsiasi della stagione (data, tocco sul grafico o sulla
  tabella dell'anno per mese) va in cima al posto di oggi, segno sui grafici; «Scarica Excel» `/bilancio-idrico/excel` con tutte le
  colonne di `vigneti_giorno` (`Web/BilancioIdrico/ExcelBilancioVigneto`); pagina `/bilancio-idrico/vigneto` dalla pagina azienda.
  Il meteo del vicino del giorno è in `vigneti_giorno.meteo_da/meteo_km` (aggiunte ai file vecchi al primo salvataggio).
  **Configurazione intorno al vigneto** (task #405, flusso e foto in `docs/specifiche/bilancio-idrico/config-v2/`): è la pagina
  `/bilancio-idrico/configurazione` (`ConfigurazioneNuova.razor`, legge anche `sezione`/`solo`/`vigneto` di `VignetiConfigurazione.Indirizzo`);
  quella di prima è `/bilancio-idrico/configurazione/esperti`, solo interni (`IndirizzoEsperti`). Tabella per vigneto con salvataggio a ogni
  scelta, suolo guidato (classi di `TessituraSuolo` dal dba, `SuoloGuidato`: AWC salvata nella calibrazione, pietre della colonna),
  **scheletro a parte** (dato dei dati `SuoloVigneto.ScheletroDatiPerc`/`FonteScheletroDati`/`DataAnalisi` via `ScelteDelGiorno.SuoloDaiDati`,
  in `StatoVignetoBilancioDto.Suolo`; valore a mano = `calibrazione.ScheletroPerc`), irrigazione solo se serve (voce `azienda`
  `AziendaBilancio(IdEnte, Irriga)` per ricordare «non irriga», il motore non la legge; gruppo irriguo = settore, turno = shift: quelle
  parole non vanno a schermo; un vigneto in un gruppo solo), impianto con i campi del tipo (`ImpiantoGuidato.Tipi`), «Ho irrigato» + diario.
  Logica in `Web/BilancioIdrico/ConfigurazioneVigneti`, test `ConfigurazioneNuovaTests`.

- **Contenitori** (task #210, tappa 1 del trasloco su Coolify): `Dockerfile.api`, `Dockerfile.web` (con LibreOffice
  Impress senza interfaccia, `pdfunite`, i caratteri dei report), `docker-compose.yml`, `.env.example`; build dalla
  radice. Configurazione solo da variabili, volume `/dati` (snapshot da fuori, filari, cache PDF, chiavi del login):
  elenco in `docs/mappe/contenitori.md`. `GET /salute` su tutti e due; `ProxyInverso:Reti` (reti fidate del proxy
  oltre al loopback) e `DataProtection:Cartella` del Web servono solo lì (vuote = come prima).
  **Trasloco** (task #428): un compose unico (`docker-compose.yml`, variabili `MAPPE_*`; `docker-compose.locale.yml` per la
  porta in locale), `/dati` con `api/`, `accesso/` (chiavi di firma/cifratura OIDC e `accesso-app.json`: **si copiano, mai
  rigenerate**, le usano le app di Jan), `segreti/`; inventario, variabili e lavori notturni in `contenitori.md`, passi in
  `docs/mappe/trasloco-coolify.md`. `ProxyInverso:Reti` vale anche per l'Api (`Api/Servizi/ProxyInversoApi`: X-Forwarded-*
  dal proxy del Web, senza l'issuer sarebbe `http://api:8080`). `ContenitoriTests` controlla che i Dockerfile copino tutti i
  progetti collegati e i file di `docs/` inclusi nell'assembly.
  **Coolify usa `docker-compose.coolify.yml`** (task #430): Coolify non sostituisce le variabili nei volumi, quindi lì
  `/home/agente/mappe-dati:/dati` è scritto per esteso; per il resto è uguale al compose normale (test in `ContenitoriTests`).
  Accesso unico che non risponde: «Entra» dà 503 con un messaggio, «Esci» esce solo da Mappe (`AccessoUnicoClient.RaggiungibileAsync`).
  **Dopo il trasloco** (01/12/2026, task #437): sorgenti dei lavori del cervello in `cervello/` (`LEGGIMI.md`, li installa il
  boss): rilascio = commit fissato nella risorsa di Coolify + deploy via API (`rilascia_coolify.py`, stesso flusso del ✅),
  copie notturne verso/da produzione e backup (`copie_produzione.py`), controllo dei domini e del `kid` (`controllo_produzione.py`).
  Recupero password con `AccessoUnico:IndirizzoRecupero` (`MAPPE_ACCESSO_RECUPERO`), separato dall'issuer.

## Convenzioni

- Nullable reference types abilitato ovunque; nomi di dominio in italiano, codice/commenti in
  italiano.
- Le geometrie (vigneti, dataset layer) sono stringhe GeoJSON in WGS84: valutare un tipo
  geografico nativo (es. NetTopologySuite) solo se necessario.
- Nuovi endpoint REST: controller in `ProgettoMappe.Api/Controllers`, DTO in
  `ProgettoMappe.Contracts` (il Web li usa così come sono, niente copie).
- Evitare over-engineering: niente CQRS/MediatR/event sourcing/repository generici/plugin
  system complesso finché non serve concretamente. Priorità: correttezza → semplicità →
  estendibilità → funzionalità visibile.

## Verifica delle modifiche

L'SDK .NET non è detto sia installato in ogni ambiente di sviluppo di questa sessione
(verificare con `dotnet --version`). Se disponibile:

```bash
dotnet build
dotnet test
```

Se l'SDK non è disponibile, segnalarlo esplicitamente invece di dichiarare che la build è
stata verificata.
