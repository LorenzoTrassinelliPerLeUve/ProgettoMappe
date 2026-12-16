# Mappe nei contenitori (Coolify)

Task #210 (tappa 1), aggiornato con la task #428 (accesso unico, bilancio idrico, reportistica, scritture su 4Grapes,
posta). Il portale e l'accesso unico girano in **due contenitori di un solo compose** sul server di produzione con
Coolify (77.42.19.27); questa macchina (il «cervello», 37.27.212.47) resta per agenti e snapshot notturni.
Il piano del cambio è in `docs/mappe/trasloco-coolify.md`.

| File | Cosa fa |
|---|---|
| `Dockerfile.api` | Api (.NET 10) con l'accesso unico OIDC. Build con `sdk:10.0`, esecuzione con `aspnet:10.0`, utente non root (`app`, UID 1654), porta 8080. |
| `Dockerfile.web` | Web (Blazor) + LibreOffice senza interfaccia (solo Impress), `pdfunite`, i caratteri dei report. Stessa base, stesso utente, porta 8080. |
| `docker-compose.yml` | Il compose unico: `api` e `web` sulla stessa rete, volume su `/dati`, controllo di salute, limiti di memoria. Nessuna porta pubblicata (la apre Traefik di Coolify). |
| `docker-compose.coolify.yml` | **Quello che usa Coolify** (task #430): uguale a `docker-compose.yml` (lo controlla `ContenitoriTests`), ma con `/home/agente/mappe-dati:/dati` scritto per esteso e `MAPPE_UTENTE` predefinito 1000. Coolify **non sostituisce le variabili nei volumi**: con `${MAPPE_DATI:-dati}` creava un volume Docker vuoto e l'accesso unico partiva senza chiavi (chiave in memoria, `kid` diverso, `/.well-known/openid-configuration` e `/perleuve/accesso` 404). Se cambi uno dei due compose, cambia anche l'altro. |
| `docker-compose.locale.yml` | Solo in locale: pubblica la porta del Web (`MAPPE_PORTA`). |
| `.env.example` | Esempio di `.env` (valori finti). Il `.env` vero non entra mai nel repository. |
| `.dockerignore` | Fuori dal contesto di build: test, `ndvi/`, file dell'agente, `.env`. |

Le immagini si costruiscono **dalla radice del repository** (il Web include file di `docs/`):

```bash
docker build -f Dockerfile.api -t mappe-api .
docker build -f Dockerfile.web -t mappe-web .
docker compose -f docker-compose.yml -f docker-compose.locale.yml up --build   # in locale: http://localhost:8080
```

Sul server degli agenti Docker non c'è: la prima build vera è quella di Coolify. Il test `ContenitoriTests` controlla che
i Dockerfile copino tutti i progetti collegati e i file esterni inclusi nell'assembly (il bilancio idrico e i CSV del
settimanale mancavano), e che ogni variabile `MAPPE_*` del compose sia qui e in `.env.example`.

Salute: `GET /salute` risponde `ok` (200) su tutti e due, senza login e senza chiave; lo usano l'`HEALTHCHECK` delle
immagini e del compose (con `curl`) e Coolify. Il Web parte solo con l'Api sana.

## Inventario: lo stato di produzione e dove va

Oggi la produzione è sul cervello: servizi di sistema `mappe-api`/`mappe-web` (utente `mappe`, `/opt/mappe-rilascio/
avvia.sh`), dati in `/var/lib/mappe` (leggibili solo da `mappe`: l'elenco qui sotto viene dalla configurazione; prima del
trasloco va confrontato con `sudo ls -laR /var/lib/mappe/dati /var/lib/mappe/segreti`).

«Copia» = va copiato al trasloco, così com'è. «Rigenera» = si ricrea da solo (o si rifà di notte). Nessun file va nel
repository.

| Oggi sul cervello | Nel contenitore | Chi lo scrive | Al trasloco |
|---|---|---|---|
| `/var/lib/mappe/dati/accesso-unico.pem` | `/dati/accesso/accesso-unico.pem` | Api (creata se manca) | **Copia, obbligatorio.** Chiave che firma token semplici e OIDC: le app di Jan verificano la firma con il `kid` di questa chiave. Una chiave nuova = tutti i token e le sessioni delle app rifiutati. |
| `/var/lib/mappe/dati/accesso-unico.cifratura.pem` | `/dati/accesso/accesso-unico.cifratura.pem` | Api (creata se manca) | **Copia, obbligatorio.** Cifra codici e refresh token OIDC: nuova = refresh token delle app non più validi. |
| `/var/lib/mappe/dati/accesso-app.json` | `/dati/accesso/accesso-app.json` | Api (aggiunge i segreti mancanti) | **Copia, obbligatorio.** Segreti delle app (client secret di `mappe`, `4sprayers`, `suite`, `potatura`, `gestionale`…): li hanno le app di Jan. Lo legge anche il Web (segreto del client `mappe`). Permessi 600. |
| `/var/lib/mappe/dati/accesso.db` | `/dati/accesso/accesso.db` | Api | **Copia.** Database OpenIddict (app registrate, autorizzazioni, refresh token) e `registro_accessi`. Le app si riscrivono da sole a ogni avvio; senza copia si perdono registro e refresh token (le app di Jan dovrebbero far rientrare tutti). |
| `/var/lib/mappe/dati/chiavi-accesso/` | `/dati/accesso/chiavi-accesso/` | Api | **Copia.** Chiavi del cookie `perleuve.accesso` (sta accanto ad `accesso.db`). Senza: tutti rientrano una volta. |
| `/var/lib/mappe/dati/chiavi-web/` | `/dati/chiavi-web/` | Web | Copia (consigliato). Cookie e antiforgery di Mappe: senza, tutti rientrano una volta. |
| `/var/lib/mappe/dati/filari.db` | `/dati/api/filari.db` | Api | **Copia, obbligatorio.** Filari disegnati: esistono solo qui. |
| `/var/lib/mappe/dati/reportistica.db` | `/dati/api/reportistica.db` | Api | **Copia, obbligatorio.** Scelte, commenti, pubblicazioni congelate dei report, obiettivi Bigot: esistono solo qui. |
| `/var/lib/mappe/dati/bilancio-idrico.db` | `/dati/api/bilancio-idrico.db` | Api | **Copia, obbligatorio** per la configurazione (voci con versioni: stili, calibrazioni, impianti, irrigazioni fatte). I risultati si rifanno da soli (calcolo notturno o a comando). |
| `/var/lib/mappe/dati/indice-bigot.db` | `/dati/api/indice-bigot.db` | Api (alle 3) | Rigenera. Si può copiare per non aspettare la prima notte. |
| `/var/lib/mappe/dati/bollettini/` | `/dati/api/bollettini/` | Api | Copia. Archivio dei bollettini inviati (le righe di LogOp restano comunque in 4Grapes). |
| `/var/lib/mappe/dati/pdf/` | `/dati/pdf/` | Web | Rigenera. Cache dei PDF (3 giorni): non serve copiarla. |
| `/srv/mappe-avvisi/avvisi.json` | `/dati/api/avvisi.json` | Api (ogni ora) | Rigenera. Si rifà al primo calcolo. |
| `/srv/mappe-indice/rfs.sqlite` | `/dati/rfs.sqlite` | da fuori: snapshot del dba (3:10) + copia (3:40) | Arriva già con la copia notturna. |
| `/srv/mappe-indice/indice-bigot.db` | `/dati/indice-bigot.db` | da fuori: `snapshot-indice-bigot.py` (2:40) + copia | Arriva già con la copia notturna. |
| `/srv/mappe-ndvi/ndvi.db` | `/dati/ndvi.db` | da fuori: `ndvi.py` (2:30) | Da aggiungere alla copia notturna. Assente = «NDVI non ancora calcolato». |
| `/var/lib/mappe/segreti/sqlserver.txt` | variabile `MAPPE_FOURGRAPES` | — | Segreto: va nelle variabili di Coolify (stringa intera), mai in un file del repository. |
| `/var/lib/mappe/segreti/sqlserver-scrittura.txt` | variabile `MAPPE_FOURGRAPES_SCRITTURA` | — | Come sopra (utente di scrittura del Portale). |
| `/var/lib/mappe/segreti/m365-invio.json` | `/dati/segreti/m365-invio.json` | — | Copia (600). Credenziali Graph per la posta Perleuve. |
| `/var/lib/mappe/segreti/firebase-4grapes.json` | `/dati/segreti/firebase-4grapes.json` | — | Copia (600). Account di servizio per le notifiche push. |
| chiave `ChiaveApi:Valore` di oggi | variabile `MAPPE_CHIAVE_API` | — | Nuova (è solo fra Web e Api dello stesso compose). |

I file SQLite si copiano **a programmi fermi** (o con `sqlite3 FILE ".backup COPIA"`), insieme agli eventuali `-wal`/`-shm`.
Dopo la copia la cartella deve essere dell'utente dei contenitori (`MAPPE_UTENTE`, vedi sotto).

## Il volume `/dati`

Un solo volume (`MAPPE_DATI`), condiviso dai due contenitori. Su produzione è la cartella `/home/agente/mappe-dati`
(dove arriva già la copia notturna), scritta per esteso in `docker-compose.coolify.yml` perché Coolify non legge
`MAPPE_DATI` nei volumi. Controllo dopo il deploy: nel log dell'Api **non** deve comparire «chiave di firma in memoria». I contenitori la devono poter scrivere: con `MAPPE_UTENTE=1000` (l'UID di `agente`
su produzione: verificarlo con `id -u`) girano con lo stesso utente che fa le copie, così rsync e i programmi non si
pestano i permessi senza bisogno di sudo. Con un volume Docker nominato basta il valore predefinito (1654).

```
/dati/
  rfs.sqlite, indice-bigot.db, ndvi.db       da fuori (copia notturna dal cervello, sola lettura per l'Api)
  api/        filari.db, reportistica.db, bilancio-idrico.db, indice-bigot.db, avvisi.json, bollettini/
  accesso/    accesso-unico.pem, accesso-unico.cifratura.pem, accesso-app.json, accesso.db, chiavi-accesso/
  segreti/    m365-invio.json, firebase-4grapes.json   (600)
  chiavi-web/ pdf/                                     del Web
```

La copia da fuori va fatta su un file temporaneo e poi rinominata (rsync lo fa da sé), così l'Api non legge mai un file
a metà.

## Variabili d'ambiente

ASP.NET legge ogni chiave di `appsettings.json` anche da una variabile: `:` diventa `__`
(`Report:Soffice` → `Report__Soffice`), gli elenchi hanno l'indice (`Perimetro__Gruppi__0=1`).
Tutti i valori qui sotto sono **esempi**. I segreti si scrivono solo nelle variabili di Coolify o nel `.env`.

### Quelle del compose (`MAPPE_*`, da dare in Coolify)

| Variabile | Esempio | Obbligatoria | Diventa | Cosa fa |
|---|---|---|---|---|
| `MAPPE_CHIAVE_API` | `stringa-lunga-a-caso` | **sì** | `ChiaveApi__Valore` (Api e Web) | **Segreto.** Chiave fra Web e Api. Senza, il compose non parte. |
| `MAPPE_CHIAVE_CLAUDE` | `/dati/accesso/anthropic.txt` | no | `ReportFineStagione2__Chat__FileChiave` (Web) | **Percorso** del file con la chiave di Claude per «Parla con la slide» e «Scrivi tutti i testi» del report 2.0 (task #513). Vuota = chat spenta. Il file si scrive a mano, mai nel repository. |
| `MAPPE_SEGRETO_BACCA` | `/dati/accesso/bacca.txt` | no | `Bacca__FileToken` (Web) | **Percorso** del file con il token di Bacca (Evoseed): documenti e chat delle tenute per le slide del consulente (task #513, pezzo F), sola lettura. Vuota o file assente = fonte spenta. Il token non si scrive mai nel repository né nei log. |
| `MAPPE_FOURGRAPES` | `Server=10.0.1.1,1433;Database=4g;User Id=…;Password=…;Encrypt=True;TrustServerCertificate=True;Application Name=mappe` | sì in produzione | `ConnectionStrings__FourGrapes` | **Segreto.** 4Grapes in lettura. Vuota = dati di esempio. Da produzione 4Grapes si raggiunge col tunnel `10.0.1.1,1433` (vedi trasloco). |
| `MAPPE_FOURGRAPES_SCRITTURA` | come sopra, con l'utente di scrittura | sì in produzione | `ConnectionStrings__FourGrapesScrittura` | **Segreto.** Scritture del Portale, delle app e della posta in LogOp. |
| `MAPPE_SCRITTURE` | `vere` | no (`spente`) | `Portale__Scritture__Modo` | `spente` / `prova` (transazione sempre annullata) / `vere`. Oggi in produzione `vere`; nella prova in parallelo `prova`. |
| `MAPPE_RETI_PROXY` | `10.0.0.0/8;172.16.0.0/12` | sì su Coolify | `ProxyInverso__Reti` (Api e Web) | Reti da cui si accettano `X-Forwarded-Proto/For/Host`: il Web da Traefik, l'Api dal Web. Senza, rimandi del login in http e issuer OIDC sbagliato (`http://api:8080`). Il loopback vale sempre. |
| `MAPPE_ACCESSO` | `true` | no (`true`) | `Accesso__Abilitato` (Web) | Login. `false` solo in locale. |
| `MAPPE_ACCESSO_INDIRIZZO` | `https://accesso.4grapes.it` | no (vuota) | `AccessoUnico__Indirizzo` (Api) | Issuer fisso. Vuoto = quello del dominio da cui arriva la richiesta (come oggi: le app su sslip e su accesso.4grapes.it funzionano insieme). Si fissa quando tutte le app di Jan usano accesso.4grapes.it. |
| `MAPPE_ACCESSO_RECUPERO` | `https://accesso.4grapes.it` | no (vuota) | `AccessoUnico__IndirizzoRecupero` (Api) | Task #437: dominio dei collegamenti di «Password dimenticata» (`/perleuve/password-dimenticata`, `/perleuve/reimposta`). Vuota = `MAPPE_ACCESSO_INDIRIZZO`; vuote tutte e due = recupero spento («Password dimenticata?» porta al portale 4Grapes). Non tocca l'issuer, quindi si accende anche con le app ancora su sslip. Le email partono davvero solo con `MAPPE_POSTA=vere` e scritture `vere`: con `prova` la pagina dice «inviata» ma la mail non parte. |
| `MAPPE_ACCESSO_LOCALHOST` | `false` | no (`false`) | `AccessoUnico__PermettiLocalhost` | Registra gli indirizzi `localhost` di prova delle app. In produzione `false`. |
| `MAPPE_INDIRIZZO` | `https://mappe.4grapes.it` | sì in produzione | `Avvisi__IndirizzoMappa` | Indirizzo pubblico, nei collegamenti degli avvisi. |
| `MAPPE_POSTA` | `vere` | no (`prova`) | `Posta__Modo` | Posta Perleuve (bollettini, notifiche email). `vere` solo con `segreti/m365-invio.json` e scritture `vere`; nella prova in parallelo `prova`. |
| `MAPPE_PORTALE_VIGNETO` | `https://portale.esempio.it/vigneti/{id}` | no | `PortaleFourGrapes__IndirizzoVigneto` | «Apri in 4Grapes». Vuoto = nascosto (oggi vuoto). |
| `MAPPE_CARTELLA_PROPOSTE` | `/dati/proposte` | no | `Disegni__CartellaProposte` | «Carica in 4Grapes» dei filari. Vuota = spento (oggi spento). |
| `MAPPE_RILIEVI_SENZA_PERSONA_4SPRAYERS` | `true` | no (`false`) | `AccessoUnico__App__4sprayers__RilieviSenzaPersona` (Api) | Task #442 (seguito della #275): 4Sprayers invia le prove irroratrice **senza il token della persona**, con chiave e segreto dell'app e `idUtenteAutore` nel corpo (`docs/api-app.md`). `false` = 401 come prima. In anteprima è acceso. |
| `MAPPE_RILIEVI_SENZA_PERSONA_POTATURA` | `true` | no (`false`) | `AccessoUnico__App__potatura__RilieviSenzaPersona` (Api) | Come sopra, per i riassunti della potatura dell'app Potatura. |
| `MAPPE_DATI` | `/home/agente/mappe-dati` | no | volume `/dati` | Solo per `docker-compose.yml` in locale: cartella del server o nome di un volume Docker (predefinito `dati`). Coolify la ignora: usa `docker-compose.coolify.yml`. |
| `MAPPE_UTENTE` | `1000` | no (`1654`) | `user:` dei due servizi | UID con cui girano: quello padrone di `MAPPE_DATI`. |
| `MAPPE_MEMORIA_API` | `1g` | no (`1g`) | `mem_limit` | Limite di memoria dell'Api. |
| `MAPPE_MEMORIA_WEB` | `2g` | no (`2g`) | `mem_limit` | Limite del Web: LibreOffice arriva a 1,9 GB sulle tabelle larghe. |
| `MAPPE_APT_MIRROR` | `http://mirror.hetzner.com/ubuntu` | no (vuota) | argomento `APT_MIRROR` della build (Api e Web) | Task #436: quando archive.ubuntu.com/security.ubuntu.com non rispondono, l'`apt-get` della build fallisce. Valorizzata, i Dockerfile riscrivono `/etc/apt/sources.list.d/ubuntu.sources` (formato deb822 di noble): archive → `{valore}/packages`, security → `{valore}/security` (la struttura del mirror Hetzner, raggiungibile dai server Hetzner). Vuota = archivi di Ubuntu di sempre. In Coolify va fra le variabili come **build variable** (serve alla costruzione, non all'avvio); poi rilancia il deploy. |
| `MAPPE_PORTA` | `8080` | no | porta del Web | Solo `docker-compose.locale.yml`. |

### Già nelle immagini (si cambiano con la stessa variabile)

| Variabile | Valore nell'immagine | Servizio | Cosa |
|---|---|---|---|
| `ASPNETCORE_HTTP_PORTS` | `8080` | tutti e due | Porta in ascolto. |
| `TZ` | `Europe/Rome` | tutti e due | Ora italiana (`tzdata` installato): lavori notturni e date dei report. |
| `IndiceBigot__Database` | `/dati/api/indice-bigot.db` | Api | Snapshot dell'Indice Bigot scritto dall'Api. |
| `IndiceBigot__Esterno` | `/dati/indice-bigot.db` | Api | Snapshot preparato fuori (più percorsi con `;`): si usa il più recente. |
| `ReportFineStagione__Snapshot` | `/dati/rfs.sqlite` | Api | Snapshot del dba (fine stagione, settimanale, LAORE, R3). |
| `Ndvi__Database` | `/dati/ndvi.db` | Api | NDVI, solo lettura. |
| `Disegni__Database` | `/dati/api/filari.db` | Api | Filari disegnati. |
| `Reportistica__Database` | `/dati/api/reportistica.db` | Api | Reportistica e obiettivi Bigot. |
| `BilancioIdrico__Database` | `/dati/api/bilancio-idrico.db` | Api | Configurazione e risultati del bilancio idrico. |
| `Fenologia__Database` | `/dati/api/fenologia.db` | Api | Previsioni delle fasi, una per giorno (task #487). |
| `Fenologia__Modello` | `/dati/api/modello-fenologia.json` | Api | Pacchetto del modello di fenologia, scritto una volta all'anno dall'analista (`fenologia/esporta_modello.py`); senza, nessuna previsione. |
| `Avvisi__File` | `/dati/api/avvisi.json` | Api | Avvisi per il boss. |
| `Posta__Archivio` | `/dati/api/bollettini` | Api | Copia dei bollettini inviati. |
| `Posta__FileSegreti` | `/dati/segreti/m365-invio.json` | Api | Credenziali Graph. Senza = posta simulata. |
| `Notifiche__Firebase__File` | `/dati/segreti/firebase-4grapes.json` | Api | Push FCM. Senza = push spente. |
| `AccessoUnico__Database` | `/dati/accesso/accesso.db` | Api | OpenIddict e registro accessi (chiavi del cookie in `chiavi-accesso/` accanto). |
| `AccessoUnico__ChiavePrivata` | `/dati/accesso/accesso-unico.pem` | Api | Chiave di firma (quella di cifratura accanto, `.cifratura.pem`). |
| `AccessoUnico__FileSegreti` | `/dati/accesso/accesso-app.json` | Api | Segreti delle app. |
| `Accesso__AccessoUnico__FileSegreti` | `/dati/accesso/accesso-app.json` | Web | Lo stesso file: segreto del client `mappe`. |
| `Report__Soffice` | `soffice` | Web | LibreOffice. Vuoto = PDF spento. |
| `Report__Pdfunite` | `pdfunite` | Web | Unisce i PDF a pezzi. |
| `Report__Chromium` | `chromium --no-sandbox` | Web | Chrome for Testing senza interfaccia (build arg `CHROME_VERSIONE`) per il PDF del report fine stagione 2.0. Vuoto = PDF spento. |
| `Report__CartellaPdf` | `/dati/pdf` | Web | Cache dei PDF. |
| `Report__VociVisibili__0` | (da appsettings: `/indice-bigot`, `/report/prepara?report=ib`, `/report-fine-stagione-2`) | Web | Report visibili nei menù (task #502). `*` = tutti di nuovo visibili. Le pagine restano raggiungibili dall'indirizzo. |
| `DataProtection__Cartella` | `/dati/chiavi-web` | Web | Chiavi di cookie e antiforgery. |
| `IndiceBigot__VeritaQlik` | (vuota) | Web | La verità di Qlik della pagina di parità non c'è in produzione. |

### Restano quelle di `appsettings.json` (nessuna variabile da dare)

`AccessoUnico:App` (le app e i loro indirizzi di ritorno registrati), `AccessoUnico:Emittente` (`mappe`, l'`iss` del token
semplice: **non cambiarlo**), `AccessoUnico:CookieDominio` (vuoto), durate della sessione, `Accesso:AccessoUnico:
AutoritaPerSito` del Web (mappe.4grapes.it → accesso.4grapes.it), `Perimetro:Gruppi`, `QualitaGeometrie`, `Avvisi:Regole`,
`BilancioIdrico:Preset`/`OraNotturna` (4), `IndiceBigot:OraNotturna` (3), `Posta:Mittente`, `Notifiche:Firebase:ProgettoId`,
`Map`, `Tematismi`. `Portale:UtenteDiProva` non si dà mai in produzione.

## Domini, Traefik e accesso unico

- Traefik di Coolify fa l'https e manda tutto al servizio **web** (porta 8080) per **tutti** i domini: `mappe.4grapes.it`,
  `accesso.4grapes.it` e, nella prova, `mappe-nuovo.77-42-19-27.sslip.io`. In Coolify: dominio del servizio web =
  `https://mappe.4grapes.it,https://accesso.4grapes.it` (separati da virgola). L'Api non ha domini.
- Traefik passa l'Host originale e `X-Forwarded-Proto/For`; il Web li accetta dalle reti di `ProxyInverso:Reti`.
  Le rotte dell'accesso unico (`/connect/*`, `/perleuve/*`, `/.well-known/*`, `/api/accesso/*`, `/api/app/*`) il Web le
  inoltra all'Api con `X-Forwarded-Proto/Host/For`, che l'Api accetta dalle stesse reti (`ProxyInversoApi`, task #428:
  prima solo dal loopback, e nel contenitore l'issuer sarebbe diventato `http://api:8080`).
- Issuer: con `MAPPE_ACCESSO_INDIRIZZO` vuoto è il dominio della richiesta (`https://accesso.4grapes.it/` per chi arriva
  da lì). `AutoritaPerSito` del Web manda il login di `mappe.4grapes.it` ad `accesso.4grapes.it`; un dominio non elencato
  (la prova su sslip) usa sé stesso come autorità.
- Indirizzi di ritorno registrati per il client `mappe`: `https://mappe.4grapes.it/accesso/ritorno|uscito`, quelli sslip di
  oggi e, per la prova, `https://mappe-nuovo.77-42-19-27.sslip.io/accesso/ritorno|uscito` (in `appsettings.json`).
  Le app di Jan hanno già i loro (tabella in `docs/accesso-unico.md`); i domini delle app non cambiano.
- Cookie `perleuve.accesso`: solo sull'host (`CookieDominio` vuoto), Secure perché la richiesta arriva come https.
- `UseHttpsRedirection` non fa nulla nei contenitori (nessuna porta https): l'https lo fa Traefik.

## Lavori notturni e periodici

| Lavoro | Oggi | Nel nuovo assetto |
|---|---|---|
| Snapshot Indice Bigot dell'Api (3:00) | servizio ospitato nell'Api | uguale, dentro il contenitore Api (`AggiornamentoSnapshotIndice`, ora italiana). |
| Ricalcolo bilancio idrico (4:00) | servizio ospitato nell'Api | uguale (`RicalcoloBilancioIdrico`). |
| Avvisi (ogni ora), copie in memoria (12 h) | servizi ospitati nell'Api | uguali. |
| Coda dei PDF, pulizia della cache | nel Web | uguale. |
| `mappe-ndvi.timer` (2:30) | cervello, credenziali Copernicus | resta sul cervello; `ndvi.db` entra nella copia notturna. |
| `mappe-snapshot-indice.timer` (2:40) | cervello, legge 4Grapes | resta sul cervello. |
| `mappe-snapshot-rfs.timer` (3:10) | cervello, script del dba | resta sul cervello. |
| `mappe-copia-produzione.timer` (3:40) | rsync verso `/home/agente/mappe-dati` | resta, con anche `ndvi.db` (`cervello/copie_produzione.py verso`, task #437). |
| `mappe-avvisi-notifica.timer` (7:00) | legge `/srv/mappe-avvisi/avvisi.json` | resta sul cervello; prima (6:50) la copia **da** produzione di `api/avvisi.json` (timer nuovo `mappe-copia-da-produzione`, `cervello/copie_produzione.py da`). |
| Salvataggio dei dati che esistono solo in produzione | (sul cervello sono già lì) | timer nuovo `mappe-copia-da-produzione` (5:00 e 6:50): `api/` e `accesso/` in `~/mappe-backup-produzione/AAAA-MM-GG` (14 giorni, `.db` copiati con il backup di SQLite). |
| `mappe-controllo.timer` (5 min) | controlla `mappe.37-27-212-47.sslip.io` | `cervello/controllo_produzione.py`: `mappe.4grapes.it`, `accesso.4grapes.it`, issuer e `kid` della chiave di firma. |
| `mappe-rilascio.path` + `rilascia.py` | pubblica in `/var/lib/mappe/versioni` | stesso servizio, script `cervello/rilascia_coolify.py`: commit fissato nella risorsa e deploy via API di Coolify (trasloco §4.2). |

Le **scheduled task di Coolify non servono**: i lavori che toccano solo i dati dell'app sono già servizi ospitati
nell'Api (girano finché gira il contenitore, ora italiana da `TZ`); quelli che leggono 4Grapes con altri programmi o
usano credenziali esterne restano sul cervello e consegnano un file nel volume.

## Note

- LibreOffice vuole `/tmp` scrivibile e una home: nel contenitore ci sono (il convertitore usa una sua cartella
  temporanea come `HOME`). Con molti PDF insieme la memoria del Web sale verso 1–2 GB: per questo `mem_limit` 2 GB.
- Il primo avvio con una cartella `accesso/` vuota crea chiavi e segreti **nuovi**: va bene solo nella prova, mai al cambio.
