# API di Mappe per il boss (task #479)

Il boss (l'agente del proprietario, dal telefono) usa Mappe con un **client di servizio** dell'accesso unico:
chiede un token con `client_credentials` e chiama il Web **come il proprietario** (utente 4Grapes 10058), con i
suoi permessi di adesso. Report e portale **solo in lettura**; l'unica scrittura è l'archivio provvisorio di Mappe
(task #511, sezione in fondo), con uno scopo a parte.

## Come funziona

1. **Client `boss`** in `AccessoUnico:App` dell'Api (`appsettings.json`):
   `"boss": { "AgisceCome": 10058, "Abilitata": true }`. All'avvio Mappe gli crea un segreto casuale nel file
   dei segreti delle app (`AccessoUnico:FileSegreti`, `accesso-app.json`, permessi 600) e lo registra in
   OpenIddict con un solo permesso: `client_credentials` con lo scopo `mappe.lettura` (niente login, niente
   redirect, niente refresh token).
2. **Token**: `POST /connect/token` con `grant_type=client_credentials`, `client_id=boss`, `client_secret`,
   `scope=mappe.lettura`. L'Api rilegge da 4Grapes la persona di `AgisceCome` (attiva e con l'app abilitata),
   e dà un access token JWT di **al massimo 60 minuti** con `sub` = 10058, `via` = `boss`, ruoli e abilitazioni,
   senza le aziende. Ogni token dato finisce nel registro degli accessi (`registro_accessi`, evento `servizio`).
3. **Chiamate**: al Web con `Authorization: Bearer <token>`. Il Web fa verificare il token all'Api
   (`GET api/accesso/servizio`, solo con la chiave del Web) e tiene la risposta **un minuto**. L'utente
   diventa il proprietario, come se fosse entrato dal login, con in più `via = boss`.
4. **Solo lettura**, controllata due volte:
   - il Web lascia passare il client di servizio solo in GET/HEAD e solo su `/api-boss/…` e sulle rotte dei
     file dei report elencate sotto (pagine, circuito Blazor e scritture → 403);
   - ogni chiamata del Web all'Api fatta per il boss porta `X-Mappe-Via: boss`, e l'Api rifiuta con 403
     qualsiasi richiesta che non sia GET/HEAD con quell'intestazione.
5. **Traccia**: ogni chiamata del boss è nel log del Web («Via boss: utente 10058 GET …»). In LogOp di 4Grapes
   oggi non si scrive niente perché le letture non toccano 4Grapes; l'intestazione `X-Mappe-Via` è già lì per
   scrivere «via boss» nelle righe di LogOp quando arriveranno le scritture.

## Revocare

- Subito per i token nuovi, entro un minuto per quelli già dati: `AccessoUnico__App__boss__Abilitata=false`
  (variabile d'ambiente dell'Api) e riavvio dell'Api. Anche togliere `AgisceCome` spegne il client.
- Cambiare il segreto: togliere la riga `"boss"` dal file dei segreti delle app e riavviare l'Api (ne crea uno
  nuovo), poi ricopiarlo in `~/segreti/mappe-boss.txt`.
- Se la persona non è più attiva in 4Grapes, i token smettono di valere da soli.

## Il segreto del boss

Il segreto **non passa mai** dalla chat né da un commit. Lo crea Mappe nel file dei segreti delle app, al primo
avvio dell'Api con il client `boss` in configurazione. Anteprima e produzione hanno **segreti diversi** (file
diversi), quindi due file sul cervello, permessi 600, letti solo dallo strumento del boss
(`~/boss/strumenti/mappe.py`). Formato: una riga sola, il segreto.

| Dove | File dei segreti delle app | Copia sul cervello |
|---|---|---|
| Produzione (Coolify, server 77.42.19.27) | `/home/agente/mappe-dati/accesso/accesso-app.json` (nel contenitore `/dati/accesso/accesso-app.json`) | `~/segreti/mappe-boss.txt` |
| Anteprima (cervello) | `/home/agente/.aspnet/mappe-accesso/accesso-app.json` (`AccessoUnico__FileSegreti` del servizio `mappe-prova-api`; **non** `/var/lib/mappe/dati`, che è la copia ferma del vecchio server) | `~/segreti/mappe-boss-anteprima.txt` |

### Produzione (dopo il rilascio)

Da SSH sul cervello, un comando solo (il segreto non compare a schermo, passa da un server all'altro dentro SSH):

```
ssh agente@77.42.19.27 "python3 -c \"import json;print(json.load(open('/home/agente/mappe-dati/accesso/accesso-app.json'))['boss'])\"" | (umask 077; cat > ~/segreti/mappe-boss.txt) && wc -c ~/segreti/mappe-boss.txt
```

Deve dire `65` (64 caratteri più l'a capo). Se dice `0`:
- `KeyError: 'boss'`: l'Api di produzione non è ancora ripartita con questa versione (rilascio non fatto);
- `Permission denied`: il file è dell'utente del contenitore. Stesso comando con `sudo python3` dopo le virgolette
  (`ssh -t agente@77.42.19.27 "sudo python3 -c …"`): è un comando da amministratore sul server di produzione.

Controllo, senza mostrare il segreto: un token si ottiene (vedi «Esempi», `MAPPE=https://mappe.4grapes.it`).

### Anteprima

Da SSH sul cervello:

```
python3 -c "import json,os;s=json.load(open('/home/agente/.aspnet/mappe-accesso/accesso-app.json'))['boss'];os.umask(0o077);open(os.path.expanduser('~/segreti/mappe-boss-anteprima.txt'),'w').write(s+'\n')" && wc -c ~/segreti/mappe-boss-anteprima.txt
```

Deve dire `65`. Se dice `KeyError: 'boss'`, l'anteprima non ha ancora creato il segreto: va riavviata
(`systemctl --user restart mappe-prova-api`), la crea all'avvio.

## Esempi

`MAPPE` = indirizzo del sito (anteprima `https://prova-mappe.37-27-212-47.sslip.io`, produzione
`https://mappe.4grapes.it`).

```bash
# 1. Token (valido 60 minuti): il segreto letto dal file, mai scritto nel comando.
#    Produzione: ~/segreti/mappe-boss.txt; anteprima: ~/segreti/mappe-boss-anteprima.txt.
TOKEN=$(curl -s "$MAPPE/connect/token" \
  -d grant_type=client_credentials -d client_id=boss -d scope=mappe.lettura \
  --data-urlencode client_secret@<(tr -d '\n' < ~/segreti/mappe-boss.txt) | python3 -c "import json,sys;print(json.load(sys.stdin)['access_token'])")

# 2. Chi sono
curl -s -H "Authorization: Bearer $TOKEN" "$MAPPE/api-boss/io"

# 3. Aziende, poi annate e anni di un'azienda
curl -s -H "Authorization: Bearer $TOKEN" "$MAPPE/api-boss/aziende"
curl -s -H "Authorization: Bearer $TOKEN" "$MAPPE/api-boss/aziende/425/annate"

# 4. Indice Bigot dell'anno (numeri della pagina)
curl -s -H "Authorization: Bearer $TOKEN" "$MAPPE/api-boss/aziende/425/indice-bigot?anno=2026"

# 5. Fine stagione dell'annata (testo e numeri delle slide automatiche)
curl -s -H "Authorization: Bearer $TOKEN" "$MAPPE/api-boss/aziende/425/fine-stagione?annata=2026"

# 6. I file dei report dell'azienda, poi uno da scaricare
curl -s -H "Authorization: Bearer $TOKEN" "$MAPPE/api-boss/aziende/425/file?annata=2026&settimana=2026-30"
curl -s -H "Authorization: Bearer $TOKEN" -o report.pptx \
  "$MAPPE/report-fine-stagione/powerpoint?azienda=425&annata=2026&lingua=it"

# 7. Portale in sola lettura (stessi parametri dell'Api del portale)
curl -s -H "Authorization: Bearer $TOKEN" "$MAPPE/api-boss/portale/indicatori?data=2026-07-15&regione=-&provincia=-&comune=-&azienda=425"
curl -s -H "Authorization: Bearer $TOKEN" "$MAPPE/api-boss/portale/asportazioni?azienda=425"

# 8. Bilancio idrico
curl -s -H "Authorization: Bearer $TOKEN" "$MAPPE/api-boss/bilancio-idrico/425"
```

## Rotte

Tutte GET, tutte con `Authorization: Bearer`. Errori come JSON con `title` in italiano: 401 token mancante,
scaduto o revocato (se ne chiede uno nuovo); 403 rotta o sezione non ammessa; 404 azienda non disponibile;
503 dati non ancora pronti o 4Grapes che non risponde (riprovare).

### Dati (JSON)

| Rotta | Parametri | Cosa dà |
|---|---|---|
| `/api-boss/io` | | idUtente, nome, via |
| `/api-boss/aziende` | | le aziende del perimetro di Mappe (id, nome, gruppi…) |
| `/api-boss/aziende/{id}/annate` | | anni con l'Indice Bigot, annata e settimana di oggi |
| `/api-boss/aziende/{id}/indice-bigot` | `anno` (assente = ultimo con dati) | anni, KPI, istogramma dei 9 parametri, tabelle per vigna e per vitigno, indice per vigneto, avvisi |
| `/api-boss/aziende/{id}/fine-stagione` | `annata` (assente = quella di oggi, dal 1/11 la successiva) | le slide che Mappe calcola da sola nel report fine stagione 2.0, in ordine: numero, titolo, testo della slide, numeri dei grafici (`dati`), fonte |
| `/api-boss/aziende/{id}/file` | `annata`, `settimana` (`AAAA-SS`), `anno` | gli indirizzi dei file dei report (sotto) |
| `/api-boss/portale/{sezione}` | quelli dell'Api del portale | la risposta di `api/portale/{sezione}` con i permessi del proprietario |
| `/api-boss/bilancio-idrico/{id}` | | stato del bilancio idrico dell'azienda (ultimo calcolo, vigneti) |
| `/api-boss/bilancio-idrico/{id}/vigneti/{v}` | | i giorni della stagione di un vigneto |

Sezioni del portale ammesse: `utente`, `esperienza`, `indicatori`, `rilievi/esporta`, `asportazioni`,
`galleria`, `dashboard-nutrizione`, `vigneti`, `vigneti/esporta`, `produzione/obiettivi`,
`concimazioni/unita|fattori|resoconto|opzioni|esporta`, `trattamenti/giornalieri|pressione|probabilita|protezione|{id}`,
le sezioni dei rilievi della nutrizione (`{sezione}`, `{sezione}/vigneti`, `{sezione}/aziende`). Fuori:
utenti, abilitazioni, gruppi, notifiche, impostazioni, account, bollettini.

### File (le rotte di sempre, con lo stesso token)

| Rotta | Parametri |
|---|---|
| `/report-fine-stagione/powerpoint` · `/pdf` | `azienda`, `annata`, `lingua=it\|en` (il PDF può rispondere 202 «in preparazione»: riprovare dopo 30 s) |
| `/report-fine-stagione-2/report` | `azienda`, `annata` (HTML del kit) |
| `/report-meta-stagione/powerpoint` · `/pdf` | `azienda`, `annata`, `fino` |
| `/report-settimanale/powerpoint` · `/pdf` | `azienda`, `settimana=AAAA-SS`, `lingua` |
| `/report-settimanale-laore/powerpoint` · `/pdf` | `provincia`, `comune`, `settimana` |
| `/indice-bigot/powerpoint` · `/indice-bigot/esporta` (Excel) | `azienda`, `anno`, `vigna`, `vitigno`, `vigneto` |
| `/report-analisi-suolo/powerpoint` | `azienda`, `anno` |
| `/portale/rilievi/excel` | `azienda`, `anno`, `tipo` |
| `/portale/vigneti/excel` · `/portale/concimazioni/excel` | `azienda` (+ `anno` per le concimazioni) |
| `/bilancio-idrico/excel` | `azienda`, `vigneto` |

## Archivio provvisorio: l'unica scrittura (task #511)

I dati che non stanno nel 4g (correzioni a mano, ricostruzioni, vendemmie reali, uva sana, conferme, testi del consulente) vanno
nell'**archivio provvisorio di Mappe**: una tabella `archivio_dati` nel SQLite della reportistica (`Reportistica:Database`).
**Nel 4g non si scrive niente**, e il resto di Mappe resta in sola lettura per i client di servizio.

- **Chi scrive**: i client di servizio con `"ScriveArchivio": true` in `AccessoUnico:App`: `boss` (come il proprietario, 10058) e
  `giovanni` (l'agente di Giovanni Bigot, come giovanni@perleuve.it = utente 24). Solo interni Perleuve.
- **Token**: lo stesso `client_credentials`, con lo scopo `mappe.archivio` (anche insieme: `scope=mappe.lettura mappe.archivio`).
  Un token con il solo `mappe.lettura` sulle rotte dell'archivio prende 403.
- **Dove**: sull'Api attraverso il Web, `$MAPPE/api/app/archivio` (inoltrato come le altre API per le app).
- **Storia completa**: niente si cancella né si modifica. Un dato con la stessa chiave sostituisce il precedente, che resta con
  `stato = "sostituito"`. Valore e testo vuoti = dato tolto (torna a valere il database).
- **Log**: ogni invio ha un codice (`boss-20261216…`), scritto in ogni riga (`invio`) e nel log dell'Api con entrati/invariati/scartati.
  Ogni riga tiene autore (l'email della persona), `via` (il client), data, tipo, fonte, motivo.

Il segreto di `giovanni` lo crea Mappe come quello del boss, nello stesso file (`accesso-app.json`, chiave `"giovanni"`); per
copiarlo valgono i comandi della sezione «Il segreto del boss», con `['giovanni']` al posto di `['boss']` e un file suo
(`~/segreti/mappe-giovanni.txt`). Revoca: `AccessoUnico__App__giovanni__Abilitata=false`; solo la scrittura:
`AccessoUnico__App__boss__ScriveArchivio=false`.

### Un dato

| Campo | Obbligatorio | Cosa |
|---|---|---|
| `idEnte` | sì | l'azienda (del perimetro di Mappe) |
| `idVigneto` | no | il vigneto dell'azienda; 0 o assente = tutta l'azienda |
| `anno` | sì | l'annata |
| `parametro` | sì | i nove dell'indice con il nome di 4Grapes (`VIGORIA`, `MORFOLOGIA`, `SFE`, `PRODUZIONE`, `SFEKg`, `REGIME IDRICO`, `AMPELOPATIE`, `BIODIVERSITA`, `ETA VIGNETO`; maiuscole libere) oppure un nome libero (`uvaSana`, `kgForzato`, `certificato`…: lettere, cifre, spazi, `_-./%`, al massimo 60) |
| `periodo` | no | vuoto = l'annata; `S27` = settimana; `2026-07-15` = giorno |
| `valore` / `testo` | uno dei due | numero / testo (al massimo 500); tutti e due vuoti = dato tolto |
| `tipo` | sì (o nell'invio) | `rilevato`, `ricostruito`, `forzato`, `da_confermare` |
| `fonte` | sì (o nell'invio) | `pagina_mappe`, `agente_giovanni`, `pagina_satta`, `excel_azienda` |
| `motivo` | per `ricostruito`/`forzato` con un valore | perché (al massimo 500) |

Chiave = azienda + vigneto + annata + parametro + periodo. **I nove parametri dell'indice sull'annata, con il vigneto, sono
correzioni dell'indice**: valore nella **scala della pagina di controllo** (vigoria 1–10, sanità `AMPELOPATIE` in %, età in classe 1–4,
biodiversità 0–9…), altrimenti la riga si scarta. Le usa subito tutto Mappe: indice corretto, pagina «Analisi e controllo dell'indice»
(avvisi compresi: una correzione sul parametro dell'avviso lo sistema), report fine stagione 2.0; l'anno dopo la pagina le ripropone
«da confermare». I dati `da_confermare` restano nell'archivio ma **non** cambiano l'indice. Gli altri dati (per settimana, per
giorno, nomi liberi) per ora si conservano e si leggono via API: nessun calcolo di Mappe li usa ancora.

### Rotte

| Rotta | Cosa |
|---|---|
| `GET /api/app/archivio?azienda=` | i dati attivi dell'azienda; facoltativi `anno`, `vigneto`, `parametro`, `storia=true` (anche i sostituiti) |
| `POST /api/app/archivio` | import in blocco `{ "tipo": …, "fonte": …, "dati": [ … ] }` (al massimo 5.000 righe; tipo e fonte dell'invio valgono per le righe che non li hanno) |
| `POST /api/app/archivio?prova=true` | come sopra ma **non scrive**: dice cosa entrerebbe |

L'import è **idempotente**: una riga uguale all'ultimo dato della sua chiave (valore, testo, tipo, fonte, motivo) torna
`invariato` e non si riscrive, quindi rimandare lo stesso file non cambia niente. Ogni riga si controlla da sola: le buone
entrano anche se altre si scartano. Una chiave ripetuta nello stesso invio: vale la prima, le altre `scartato`. Risposta:

```json
{ "invio": "boss-20261216130501-a1b2c3", "prova": false, "entrati": 2, "invariati": 1, "scartati": 1,
  "righe": [ { "riga": 1, "esito": "entrato", "motivo": null, "id": 41 },
             { "riga": 2, "esito": "entrato", "motivo": "Sostituisce il dato di prima.", "id": 42 },
             { "riga": 3, "esito": "invariato", "motivo": "Già nell'archivio con lo stesso contenuto.", "id": 17 },
             { "riga": 4, "esito": "scartato", "motivo": "VIGORIA: il valore deve stare fra 1 e 10 (scala della pagina di controllo).", "id": null } ] }
```

Errori: 401 token mancante o scaduto; 403 token senza `mappe.archivio` o persona non interna; 400 invio vuoto o troppo grande;
429 oltre `LimiteAlMinuto`. Un vigneto si riconosce dallo snapshot dell'indice: se non è pronto, le righe col vigneto si
scartano con «riprova fra qualche minuto».

### La pagina Satta del boss

Come scrivere le sue collezioni (fonte `pagina_satta`):

| Collezione | parametro | periodo | valore / testo |
|---|---|---|---|
| stress per settimana | `REGIME IDRICO` | `S27`… | il valore della settimana (si conserva, l'indice no) |
| VIGORIA / MORFOLOGIA per anno | `VIGORIA` / `MORFOLOGIA` | vuoto | nella scala della pagina: corregge l'indice |
| sfe della stagione | `SFE` | vuoto | m²: corregge l'indice |
| uvaSana, pulizia, macchina, perdita, kgForzato | così come sono | vuoto | numero |
| certificato | `certificato` | vuoto | `testo` |

Tipo: `rilevato` per le misure, `ricostruito`/`forzato` con il motivo per le correzioni, `da_confermare` per le conferme ancora
aperte con l'azienda (le conferme fatte: lo stesso dato con il tipo vero).

### Esempio

```bash
TOKEN=$(curl -s "$MAPPE/connect/token" \
  -d grant_type=client_credentials -d client_id=boss -d "scope=mappe.lettura mappe.archivio" \
  --data-urlencode client_secret@<(tr -d '\n' < ~/segreti/mappe-boss.txt) | python3 -c "import json,sys;print(json.load(sys.stdin)['access_token'])")

# Prima in prova, poi davvero (stesso file: la seconda volta torna tutto «invariato»).
curl -s -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" "$MAPPE/api/app/archivio?prova=true" --data @- <<'EOF'
{ "fonte": "pagina_satta",
  "dati": [
    { "idEnte": 2023, "idVigneto": 16001, "anno": 2026, "parametro": "VIGORIA", "valore": 6, "tipo": "forzato", "motivo": "vista in campo il 10/09" },
    { "idEnte": 2023, "idVigneto": 16001, "anno": 2026, "parametro": "REGIME IDRICO", "periodo": "S31", "valore": 3, "tipo": "rilevato" },
    { "idEnte": 2023, "idVigneto": 16001, "anno": 2026, "parametro": "uvaSana", "valore": 85, "tipo": "rilevato" },
    { "idEnte": 2023, "idVigneto": 16001, "anno": 2026, "parametro": "certificato", "testo": "SQNPI", "tipo": "da_confermare" }
  ] }
EOF

# Cosa c'è (con la storia).
curl -s -H "Authorization: Bearer $TOKEN" "$MAPPE/api/app/archivio?azienda=2023&anno=2026&storia=true"
```

(Id d'esempio: quelli veri dal `GET /api-boss/aziende` e dall'indice.)

## Codice

Archivio (task #511): `Contracts/ArchivioDatiDto` (regole in `ArchivioDati.Controlla`), `Infrastructure/Reportistica/
ArchivioReportistica.Dati` (tabella `archivio_dati`; le correzioni della pagina salvate prima in `correzioni_indice` fanno parte
dello storico con Id 0), `AccessoUnicoController.Archivio`, scopo `OidcPerleuve.ScopoArchivio`, `AppEsternaOptions.ScriveArchivio`.
Test `ArchivioDatiTests`.

Api: `AppEsternaOptions.AgisceCome`, `RegistrazioneApp.Descrittore`, `OidcController.TokenServizioAsync`,
`OidcPerleuve.PrincipalServizio`, `AccessoUnicoController.Servizio` (verifica per il Web), `ControlloChiaveApi`
(`X-Mappe-Via`). Web: `Accesso/AccessoServizio` (schema «Servizio», rotte ammesse, `X-Mappe-Via`),
`ApiBoss/RotteBoss`. Test `ApiBossTests`.
