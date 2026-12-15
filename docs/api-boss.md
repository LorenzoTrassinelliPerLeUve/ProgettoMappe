# API di Mappe per il boss (task #479)

Il boss (l'agente del proprietario, dal telefono) usa Mappe con un **client di servizio** dell'accesso unico:
chiede un token con `client_credentials` e chiama il Web **come il proprietario** (utente 4Grapes 10058), con i
suoi permessi di adesso. In questa tappa **solo lettura**: report e portale. Le scritture verranno dopo, sempre
con il ✅ del proprietario.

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
| Anteprima (cervello) | `/home/agente/progetti/mappe/dati/accesso-app.json`: l'anteprima legge anche `/var/lib/mappe/dati/accesso-app.json` (copia di produzione, solo lettura per lei) e scrive le chiavi nuove nel primo file scrivibile | `~/segreti/mappe-boss-anteprima.txt` |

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
python3 -c "import json,os;p=[f for f in ('/home/agente/progetti/mappe/dati/accesso-app.json','/var/lib/mappe/dati/accesso-app.json') if os.access(f,os.R_OK) and 'boss' in json.load(open(f))][0];os.umask(0o077);open(os.path.expanduser('~/segreti/mappe-boss-anteprima.txt'),'w').write(json.load(open(p))['boss']+'\n');print('copiato da',p)"
```

Se dice `IndexError`, l'anteprima non ha ancora creato il segreto (va riavviata con questa versione).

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

## Codice

Api: `AppEsternaOptions.AgisceCome`, `RegistrazioneApp.Descrittore`, `OidcController.TokenServizioAsync`,
`OidcPerleuve.PrincipalServizio`, `AccessoUnicoController.Servizio` (verifica per il Web), `ControlloChiaveApi`
(`X-Mappe-Via`). Web: `Accesso/AccessoServizio` (schema «Servizio», rotte ammesse, `X-Mappe-Via`),
`ApiBoss/RotteBoss`. Test `ApiBossTests`.
