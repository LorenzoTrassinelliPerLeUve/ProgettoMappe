# Trasloco di Mappe e dell'accesso unico su Coolify

Task #428. Contenitori, volume, variabili e lavori notturni: `docs/mappe/contenitori.md`. Questa pagina è l'ordine dei
passi. Tutto quello che tocca la produzione di oggi o il server nuovo lo fa il proprietario o il boss (sudo, token di
Coolify, DNS); l'agente di Mappe prepara il repository e controlla.

- **Oggi**: cervello 37.27.212.47, servizi `mappe-api`/`mappe-web` (utente `mappe`), Caddy, dati in `/var/lib/mappe`;
  domini `mappe.4grapes.it`, `accesso.4grapes.it` e `mappe.37-27-212-47.sslip.io` puntano qui.
- **Dal 01/12/2026 ~15:50** (cambio fatto): server 77.42.19.27 con Coolify, progetto «Perleuve», risorsa **Docker
  Compose** `mappe-nuovo` (uuid `plne5tambc1xnaab9rlxbua9`, `docker-compose.coolify.yml`, ramo `main` con il commit
  fissato: vedi §4.2), dati in `/home/agente/mappe-dati` montata su `/dati`, `MAPPE_SCRITTURE=vere`, `MAPPE_POSTA=prova`,
  `MAPPE_APT_MIRROR` Hetzner. Sul cervello `mappe-web`/`mappe-api` fermi e disabilitati, `mappe-rilascio.path` spento,
  Caddy rimanda `mappe.37-27-212-47.sslip.io` (308) a `mappe.4grapes.it`.

## 0. Prima di cominciare

1. Inventario vero (boss, sudo sul cervello): `sudo ls -laR /var/lib/mappe/dati /var/lib/mappe/segreti`, confrontato con la
   tabella «Inventario» di `contenitori.md`. Un file che non c'è nella tabella: chiedere a Mappe prima di andare avanti.
2. Variabili di oggi: `systemctl show mappe-api -p Environment` e `/opt/mappe-rilascio/avvia.sh` (senza stampare password):
   in particolare `Portale__Scritture__Modo` (oggi `vere`) e `Posta__Modo`.
3. Le app di Jan devono usare l'authority `https://accesso.4grapes.it` (`docs/specifiche/sso/PER-JAN.md`). Chi usa ancora
   l'indirizzo `mappe.37-27-212-47.sslip.io` (OIDC o `/api/accesso/token`) dopo il cambio arriva sul cervello: vedi punto 4.4.
4. 4Grapes dai contenitori: oggi passa dal tunnel `tunnel-4grapes.service` (cervello → `10.0.1.1,1433` su produzione).
   Se nel frattempo la porta 1433 del 4Grapes si apre verso 77.42.19.27, la stringa punta direttamente al server SQL e il
   tunnel si spegne. Il tunnel dipende dal cervello acceso: finché c'è, un riavvio del cervello ferma anche la produzione nuova.
5. TTL dei record DNS di `mappe.4grapes.it` e `accesso.4grapes.it` abbassato a 5 minuti almeno un giorno prima del cambio.

## 1. Prova in parallelo (la produzione di oggi non si tocca)

1. Coolify: risorsa Docker Compose, repository pubblico, ramo `main`, «Docker Compose Location» =
   **`/docker-compose.coolify.yml`** (task #430: con `docker-compose.yml` Coolify non sostituisce `MAPPE_DATI` nel volume e
   monta un volume Docker vuoto, quindi niente chiavi dell'accesso unico). Il volume vuoto che resta
   (`…_dati`) si può cancellare dopo. Dominio del servizio
   **web**: `https://mappe-nuovo.77-42-19-27.sslip.io`, porta 8080. Nessun dominio all'api.
2. Variabili (`contenitori.md`, «Quelle del compose»): `MAPPE_CHIAVE_API` nuova, `MAPPE_FOURGRAPES` e
   `MAPPE_FOURGRAPES_SCRITTURA` sul tunnel, **`MAPPE_SCRITTURE=prova`**, **`MAPPE_POSTA=prova`**,
   `MAPPE_RETI_PROXY=10.0.0.0/8;172.16.0.0/12`, `MAPPE_INDIRIZZO=https://mappe-nuovo.77-42-19-27.sslip.io`,
   `MAPPE_UTENTE` = `id -u` di `agente` su produzione, `MAPPE_ACCESSO_INDIRIZZO` vuota.
3. Dati per la prova: una copia **di adesso** di `api/`, `accesso/`, `chiavi-web/`, `segreti/` (punto 3.3 senza fermare
   niente, con `sqlite3 .backup` per i `.db`). Così si prova il trasloco vero, chiavi comprese. Quello che si scrive nella
   prova (filari, commenti dei report, configurazione del bilancio) **si perde** alla copia finale: dirlo a chi prova.
4. Deploy, poi controlli (li può fare Mappe):
   - `curl -fsS https://mappe-nuovo.77-42-19-27.sslip.io/salute` → `ok`;
   - log dell'Api senza «chiave di firma in memoria» né «FileSegreti non utilizzabile» (se ci sono, `/dati` non è la
     cartella giusta o non è dell'utente `MAPPE_UTENTE`);
   - `https://mappe-nuovo…/.well-known/openid-configuration`: `issuer` = `https://mappe-nuovo.77-42-19-27.sslip.io/`
     (se è `http://` o `api:8080`, `MAPPE_RETI_PROXY` non va);
   - `https://mappe-nuovo…/api/accesso/chiavi`: **stesso `kid`** di `https://accesso.4grapes.it/api/accesso/chiavi`
     (chiave di firma copiata giusta);
   - login con un utente 4Grapes (ritorno su `/accesso/ritorno` dello stesso dominio), mappa di un'azienda, filari,
     Indice Bigot e report fine stagione (snapshot), PDF di un report (LibreOffice), bilancio idrico di un'azienda,
     una scrittura del Portale (in `prova`: annullata), un bollettino in anteprima;
   - il giorno dopo: log dei lavori notturni (snapshot Indice Bigot alle 3, bilancio alle 4) e `api/avvisi.json` aggiornato.
5. Il proprietario guarda la prova e dà l'ok al cambio (data e ora con poca gente collegata, es. sera).

## 2. Preparare il cambio

1. Deploy automatico spento in Coolify: si rilascia solo dopo il ✅ (§4.2). (Il ramo `produzione` previsto qui è stato
   sostituito dal commit fissato nella risorsa, task #437.)
2. In Coolify, dominio del servizio web: `https://mappe.4grapes.it,https://accesso.4grapes.it,https://mappe-nuovo.77-42-19-27.sslip.io`.
   Traefik chiede i certificati quando il DNS punta al server nuovo (fino ad allora resta senza: normale).
3. Variabili definitive: `MAPPE_SCRITTURE` e `MAPPE_POSTA` come oggi (punto 0.2), `MAPPE_INDIRIZZO=https://mappe.4grapes.it`.
   Non si riavvia ancora.

## 3. Il cambio (fermo di 15–30 minuti)

1. Avviso agli utenti (e a Jan).
2. Sul cervello si fermano i programmi, così nessuno scrive più (boss, sudo, uno alla volta):
   `sudo systemctl stop mappe-web.service`, `sudo systemctl stop mappe-api.service`. Al loro posto Caddy mostra la pagina
   «in manutenzione» o un errore 502: va bene per pochi minuti.
3. Copia finale (boss, sudo sul cervello), dalla cartella dei dati a una cartella di passaggio leggibile da `agente`:
   - `accesso-unico.pem`, `accesso-unico.cifratura.pem`, `accesso-app.json`, `accesso.db`, `chiavi-accesso/` → `accesso/`
   - `filari.db`, `reportistica.db`, `bilancio-idrico.db`, `indice-bigot.db`, `bollettini/` → `api/`
   - `chiavi-web/` → `chiavi-web/`
   - `m365-invio.json`, `firebase-4grapes.json` (da `/var/lib/mappe/segreti`) → `segreti/`
   
   (con gli eventuali `-wal`/`-shm` accanto ai `.db`; a programmi fermi la copia è coerente). Poi `rsync -a` verso
   `agente@77.42.19.27:/home/agente/mappe-dati/`, sostituendo quello della prova. Permessi: `chmod 600` su
   `accesso/*.pem`, `accesso/accesso-app.json`, `segreti/*`. `pdf/` e `avvisi.json` non si copiano.
4. Controllo dell'impronta: `sha256sum accesso/accesso-unico*.pem accesso/accesso-app.json` uguale sui due server.
5. Riavvio della risorsa in Coolify (Restart, non serve una build nuova se il commit è lo stesso).
6. DNS (proprietario, dal suo pannello): `mappe.4grapes.it` e `accesso.4grapes.it` → record A `77.42.19.27`.
7. Controlli come al punto 1.4, sui domini veri: `issuer` di `https://accesso.4grapes.it/.well-known/openid-configuration`
   = `https://accesso.4grapes.it/`, stesso `kid` di prima, login da mappe.4grapes.it, login di un'app di Jan (4Sprayers),
   una scrittura vera piccola se il proprietario vuole, un'email di prova.
8. Sul cervello: `sudo systemctl disable mappe-web.service mappe-api.service` (restano installati per tornare indietro),
   `mappe-rilascio.path` spento.

## 4. Dopo il cambio

Sorgenti e installazione in `cervello/LEGGIMI.md` (task #437): li prepara Mappe, li installa il boss.

1. Timer sul cervello: `mappe-copia-produzione` (3:40) con anche `ndvi.db`; nuovo `mappe-copia-da-produzione` (5:00 e
   6:50: `api/avvisi.json` in `/srv/mappe-avvisi/` per `mappe-avvisi-notifica` e per il boss, backup di `api/` e
   `accesso/` in `~/mappe-backup-produzione`, 14 giorni); `mappe-controllo` su `https://mappe.4grapes.it` e
   `https://accesso.4grapes.it` (avvisa anche se cambia la chiave di firma); `notifiche-avvisi` con i collegamenti a
   `https://mappe.4grapes.it`. Tutto in `cervello/copie_produzione.py` e `cervello/controllo_produzione.py`.
2. Rilasci: stesso flusso (richiesta → ✅ sul bot → `/srv/mappe-approvati` → `mappe-rilascio`), ma `rilascia.py` è
   `cervello/rilascia_coolify.py`: test sul cervello, commit fissato nella risorsa (`git_commit_sha` via API, token
   dedicato con `write` + `deploy` in `/etc/mappe-rilascio/coolify-token`), deploy, controllo dei due domini, ritorno al
   commit di prima se non risponde; esito in `/srv/mappe-esiti/` come prima (con `"dove": "coolify"`). Deploy automatico
   spento: anche un «Redeploy» a mano costruisce il commit fissato. **Finché non è installato un ✅ sul bot non arriva in
   produzione** (`mappe-rilascio.path` spento): il deploy lo fa il boss a mano dal pannello.
3. Anteprima: resta sul cervello (`prova-mappe.37-27-212-47.sslip.io`, utente `agente`), invariata.
4. Indirizzo sslip di produzione `mappe.37-27-212-47.sslip.io`: punta per forza al cervello. Per chi lo usa ancora (app di
   Jan non passate ad accesso.4grapes.it, segnalibri) Caddy sul cervello lo rimanda con un 308 a `https://mappe.4grapes.it`
   (pagine) — per le chiamate OIDC/token delle app il rimando non basta: queste vanno passate ad `accesso.4grapes.it`.
5. Recupero password dell'accesso unico: spento finché `AccessoUnico:Indirizzo` è vuoto. Si accende con
   `MAPPE_ACCESSO_RECUPERO=https://accesso.4grapes.it` (task #437: solo i collegamenti delle email, **non** fissa
   l'issuer, quindi non disturba le app ancora su sslip) **e** `MAPPE_POSTA=vere` (con `prova` la pagina dice «inviata»
   ma l'email non parte; `vere` manda davvero anche bollettini e notifiche). `MAPPE_ACCESSO_INDIRIZZO` (issuer fisso) solo
   quando nessuna app chiede più token a `mappe.37-27-212-47.sslip.io` (log di Caddy del cervello: richieste a
   `/connect/`, `/api/accesso/`, `/.well-known/` su quel nome).
6. Dopo due settimane senza problemi: si cancellano `/var/lib/mappe/versioni`, i servizi vecchi e `mappe-dati` di prova;
   la cartella `/var/lib/mappe/dati` resta come copia ferma finché il proprietario non dice di toglierla.

## Tornare indietro

Possibile finché i servizi del cervello non sono cancellati (punto 4.6). I dati del cervello restano **com'erano al
momento del cambio**: quello che si è scritto dopo sul server nuovo va riportato indietro.

1. In Coolify: Stop della risorsa (nessuno scrive più sul nuovo).
2. Dati scritti dopo il cambio: rsync **da** produzione di `api/filari.db`, `api/reportistica.db`, `api/bilancio-idrico.db`,
   `accesso/accesso.db` (e `accesso-app.json` se un'app nuova ha avuto un segreto) in una cartella di passaggio; il boss li
   rimette in `/var/lib/mappe/dati` con `sudo` e li ridà all'utente `mappe`. Le chiavi sono le stesse: non si toccano.
3. `sudo systemctl enable --now mappe-api.service`, poi `mappe-web.service`; `mappe-rilascio.path` riacceso.
4. DNS di `mappe.4grapes.it` e `accesso.4grapes.it` di nuovo sul cervello (37.27.212.47). Con il TTL basso, pochi minuti.
5. Controlli: salute, login, `kid` delle chiavi, login di un'app di Jan.

Perché funzioni senza sorprese: la chiave di firma, quella di cifratura e i segreti delle app sono gli stessi sui due
server, quindi i token emessi da uno valgono sull'altro (stesso `kid`); l'issuer dipende dal dominio, non dal server.
