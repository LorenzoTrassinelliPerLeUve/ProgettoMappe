# Single sign-on (task #403)

Entrando una volta nell'accesso unico Perleuve, Mappe e le altre app non chiedono più la password.

## Come funziona
- **Mappe Web è client OpenID Connect** dell'accesso unico (`Web/Accesso/AccessoUnicoClient`, codice + PKCE, client
  `mappe` di tipo «server»: il segreto lo legge dal file dei segreti dell'Api, `Accesso:AccessoUnico:FileSegreti`).
  Una pagina protetta → `/accesso` (ora solo un rimando) → `/accesso/entra` → `/connect/authorize`. Se la sessione
  dell'accesso unico c'è già, si torna subito a `/accesso/ritorno` con il codice: nessuna domanda.
- `Accesso:AccessoUnico:Autorita` vuota = l'accesso unico sullo stesso dominio di Mappe (l'Api è inoltrata dal Web):
  funziona con ogni indirizzo (mappe e prova-mappe su sslip, domani mappe.4grapes.it). Le chiamate fra server
  (discovery, chiavi, token) vanno direttamente all'Api con gli stessi X-Forwarded-Proto/Host (`InoltroAllApi`).
  **Domini nuovi** (Caddy attivo dal 27/11: mappe.4grapes.it e accesso.4grapes.it → stesso Web): `AutoritaPerSito` manda
  mappe.4grapes.it e l'sslip di produzione a `https://accesso.4grapes.it`; l'anteprima (prova-mappe) resta sul suo sito e sulla
  sua Api. In produzione l'issuer **non** è fisso (`AccessoUnico:Indirizzo` vuoto): chi passa da accesso.4grapes.it riceve
  `iss = https://accesso.4grapes.it/`, e le app di Jan ancora sull'sslip continuano a funzionare finché non cambiano
  authority (`PER-JAN.md`). Quando lo avranno fatto tutte si può fissare `AccessoUnico:Indirizzo = https://accesso.4grapes.it`
  (serve anche al recupero password).
- Il cookie di Mappe resta `mappe.accesso` con le stesse claim di prima (Id 4Grapes per il Portale) più `sid`.
- Spento (`Accesso:AccessoUnico:Abilitato = false`) torna il login di Mappe di prima.

## Regole della sessione (Api, sezione `AccessoUnico`)
| Regola | Valore | Dove |
|---|---|---|
| Durata massima dall'accesso | `SessioneOreMassime` 10 h | `SessioneAccesso.Valida` a ogni richiesta |
| Inattività | `InattivitaMinuti` 60 | cookie scorrevole |
| Cookie `perleuve.accesso` | HttpOnly, SameSite=Lax, Secure dietro Caddy, solo sull'host (`CookieDominio` vuoto) | `OidcPerleuve.Aggiungi` |
| Codice di autorizzazione | 5 minuti | `AccessoUnicoOptions.DurataCodice` |
| Access e id token | al massimo 60 minuti | `DurataOidc()` |
| Redirect | solo indirizzi registrati (OpenIddict); i ritorni locali solo percorsi del sito | |
| Secondo fattore | predisposto, **spento** (`SecondoFattore:Attivo`, categorie `interno`); i token hanno `amr = pwd` | |

## Uscita unica
«Esci» in Mappe (o `/perleuve/esci`, o `/connect/logout` di un'altra app) chiude la sessione dell'accesso unico e
avvisa le app che lo dichiarano (`FrontChannelLogoutUri`, `BackChannelLogoutUri` in `AccessoUnico:App:{app}`; un
percorso «/…» vale sullo stesso sito dell'accesso):
- canale server: POST di un `logout_token` firmato (sub, sid, evento di logout) → Mappe `/accesso/uscita-retro`;
- canale browser: riquadri nascosti nella pagina «Sei uscito» → Mappe `/accesso/uscita-frontale?iss=&sid=`.
Mappe ricorda i sid chiusi (`SessioniChiuse`, in memoria 24 h) e non accetta più quei cookie.
Le app di Jan possono aggiungere i loro indirizzi d'uscita quando vogliono: chi non li ha esce alla scadenza del token.

## Cookie temporanei del login (task #431, errore 431)
Ogni partenza verso l'accesso unico lascia due cookie (`.AspNetCore.Correlation.*`, `.AspNetCore.OpenIdConnect.Nonce.*`,
~400 byte, 15 minuti). A sessione scaduta la riconnessione di Blazor (`/_blazor/negotiate`) ripartiva da sola verso il
login e li accumulava sul ritorno fino al 431 di Kestrel (32 KB). Ora (`Web/Accesso/CookieTemporanei`):
- solo le **navigazioni** partono verso l'accesso unico (`Sec-Fetch-Mode: navigate`, o navigazione «enhanced» di Blazor,
  o intestazione assente); le richieste in background ricevono 401 (`SessioneScaduta.RimandoAlLogin`, `/accesso/entra`);
- i cookie stanno su `/accesso` (non più su `/accesso/ritorno`): «Entra» e il ritorno riuscito cancellano i vecchi se sono
  più di 4 (due login aperti in due schede restano validi);
- oltre 12 cookie temporanei o 8 KB, prima dell'autenticazione, una pagina li cancella (su `/accesso` e `/accesso/ritorno`)
  e riprova: la stessa pagina, o «Entra» se era il ritorno;
- Kestrel accetta 64 KB di intestazioni nell'Api e **1 MB nel Web** (task #435; anche il singolo campo in HTTP/2), come
  Caddy e Traefik di Coolify (1 MB, il predefinito di Go): più di quanto un browser possa mandare (Chrome: 180 cookie da 4 KB).
Test `Task431_*` in `SingleSignOnTests`.

**Cookie enormi** (task #435: chi aveva ancora i cookie di prima della #432, l'id_token con 2.332 aziende, vedeva il 431 di
Kestrel prima di qualsiasi pulizia). Nel Web, prima di tutto (anche del proxy verso l'accesso unico): intestazione Cookie
oltre 32 KB (`CookieTemporanei.SogliaCookieEnormi`, il vecchio limite di Kestrel) → pagina «Un momento» che cancella **tutti**
i cookie arrivati (su `/`, `/accesso`, `/accesso/ritorno`) più `Clear-Site-Data: "cookies"` (anche `perleuve.accesso` sul
dominio comune) e riprova dopo un secondo con `pulizia-cookie=1` (dal ritorno o da un POST: «Entra»). Bisogna rientrare.
Se tornano con il segno già presente la pagina non riprova da sola e dice di cancellarli a mano: niente giro infinito.
Test `Task435_*` (anche con un Kestrel vero e un cookie da 300 KB, che col limite di 64 KB dava 431).

## Utenti con migliaia di aziende (task #432, 502 dopo il login)
Il proprietario è collegato a 2.332 aziende. L'id_token conteneva `aziende` e `abilitazioni_azienda` (~120 KB di JSON) e
Mappe lo tiene nel suo cookie (serve come `id_token_hint` all'uscita): cookie di oltre 200 KB, Kestrel chiude, Caddy 502.
Ora:
- `aziende` e `abilitazioni_azienda` **mai nell'id_token** (`OidcPerleuve.Principal`, destinazioni): restano nell'access
  token, in `/connect/userinfo` e nel token semplice `/api/accesso/token`. Ruoli, abilitazioni, `tutte_le_aziende` e
  `permessi_ridotti` restano anche nell'id_token con lo scopo `perleuve`;
- il **codice** dell'authorize non porta le aziende (`conAziende: false`): oltre ~250 KB OpenIddict lo rifiuta («authorization
  code is invalid»); al cambio del codice il profilo si rilegge da 4Grapes e l'access token le ha come prima;
- il cookie `perleuve.accesso` porta solo sub, nome, sid e inizio: non dipende dalle aziende;
- «Entra» da un host di `Accesso:AccessoUnico:RimandaSito` (accesso.4grapes.it → https://mappe.4grapes.it) rimanda allo
  stesso «Entra» su Mappe: da lì il redirect_uri `https://accesso.4grapes.it/accesso/ritorno` non è registrato (400).
Ancora aperto: l'**access token** di chi ha migliaia di aziende resta enorme (centinaia di KB): un'app che lo manda come
Bearer supera i limiti delle intestazioni. Mappe non lo usa. Test `Task432_*` in `SingleSignOnTests` (2.500 aziende:
intestazione Cookie < 8 KB su Mappe e sull'accesso unico) e `OidcPerleuveTests`.

## Registro degli accessi
Tabella `registro_accessi` nel database SQLite dell'accesso unico (`AccessoUnico:Database`): accesso, accesso
negato/bloccato (con l'email scritta), app (entrato in un'app, con il sid), app negata, uscita, sessione scaduta. Mai password.

## «I tuoi servizi»
`/perleuve/servizi` (e `/perleuve/ingresso`, la pagina dopo l'accesso): Mappe più le app con un `Indirizzo`, a cui
l'utente è abilitato e, se l'app ha `Categorie`, della sua categoria in `app.UtenteCategoria` (dba #404: interno,
consulenza, abbonato, academy_progetti, dormiente; nessuna riga = dormiente; non leggibile = conta solo l'abilitazione).

Test: `SingleSignOnTests` (giro completo con l'Api e il Web veri in memoria e un client finto «browser» come le app di Jan).
