# Revisione di sicurezza del codice di Mappe — 15/12/2026

Task #497 (parte B di `lavori/2026-12-15-sicurezza-applicativi`). **Solo lettura**: nessuna modifica al codice,
nessun rilascio. Codice esaminato: `main` = `2b1619e`, cartella `src/` (Api, Web, Infrastructure, Contracts).

Aree: autenticazione e accesso unico, permessi per azienda, `/api-boss`, upload e file, query SQL, segreti nei file
versionati, dipendenze vulnerabili.

## In breve

| # | Gravità | Problema | Dove |
|---|---------|----------|------|
| 1 | **Alta** | Le scritture di Mappe (report, filari, bilancio idrico, obiettivi) accettano qualsiasi azienda del perimetro, non solo quelle dell'utente | Api, controller di Mappe |
| 2 | **Alta** | Dipendenze con vulnerabilità note (2 avvisi High, 1 Moderate) | `System.Security.Cryptography.Pkcs` 9.0.11, `Microsoft.Bcl.Cryptography` 10.0.2 |
| 3 | Alta *(scelta del proprietario)* | Ogni utente entrato legge i dati di tutte le aziende del perimetro (e il suolo di tutte) | Controller della mappa e dei report, rotte dei file del Web |
| 4 | Media | Rimando verso un sito esterno dopo il login, con un carattere tab | `OidcController.RitornoSicuro` |
| 5 | Media | Chi è in consulenza scarica il report settimanale dal vivo e i pubblicati di altre aziende | `Web/Program.cs` rotte pptx/pdf |
| 6 | Media | Uscita, cambio e reset della password non revocano i refresh token | `OidcController`, `PasswordDimenticataController` |
| 7 | Media | Limite dei tentativi di accesso solo per nome utente, non per IP | `OidcController`, `AccessoUnicoController`, `LimiteTentativi` |
| 8 | Media | Chi ha l'abilitazione UTENTI può cambiare password e login di un MasterUser | `PortaleAmministrazioneController` |
| 9 | Media *(ereditata)* | Password SHA-256 senza sale | `VerificaPassword` |
| 10 | Bassa | Galleria: indirizzi delle foto da 4Grapes usati senza controllo (`javascript:`) | `SezioneGalleria.razor` |
| 11 | Bassa | Coda dei PDF senza tetto: si può riempire memoria e LibreOffice | `Report/ConvertitorePdf` |
| 12 | Bassa | Nessuna protezione CSRF sui moduli Perleuve | `OidcController`, `PasswordDimenticataController` |
| 13 | Bassa | I tipi di token non si distinguono (id_token/logout_token accettati come token della persona) | `TokenAccesso.LeggiAsync` |
| 14 | Bassa | Impostazioni predefinite aperte (chiave Api vuota, `Accesso:Abilitato` false) | `ChiaveApi`, `AccessoOptions` |
| 15 | Bassa | Scritture senza `X-Mappe-Utente` saltano il controllo della consultazione | `ControlloConsultazione` |
| 16 | Bassa | Elenco delle rotte del portale per il boss scritto come «vietato», non «permesso» | `ApiBoss/RotteBoss` |
| 17 | Bassa | Token del boss non revocabile cambiando il segreto | `AccessoServizio` |
| 18 | Bassa | `.gitignore` non copre chiavi e database; dati personali in alcuni documenti | radice, `docs/` |
| 19 | Bassa | Varie minori (enumerazione per tempi, cookie Perleuve, cache per host, liste `IN` senza limite) | vedi sotto |

Nessun problema **critico**. **Nessuna SQL injection** trovata. **Nessun segreto** nei file versionati di oggi.

---

## Problemi

### 1. Alta — scritture di Mappe su aziende non proprie
**Dove.** `Api/Controllers/ReportisticaController.cs:163-177` (`ControllaAsync`/`AziendaAmmessaAsync`),
`FilariController.cs:94-145` e `:278-290`, `BilancioIdricoController.cs:43-51` e `:106-113`,
`BilancioIdricoRisultatiController.cs:68-75`, `ObiettiviBigotController.cs:78-89`.

**Perché.** L'Api controlla solo che l'azienda sia nel **perimetro** e che ci sia un autore. Non controlla che l'utente
sia abbinato all'azienda (`Utente_Ente`). `ControlloConsultazione` blocca solo chi è «in consulenza» o «fuori»: un
utente **abbonato** passa. Nel Web l'azienda arriva dalla query (`?azienda=`): la tendina mostra solo le sue aziende, ma
nessuno lo verifica. Il Portale invece fa il controllo giusto (`AziendeAbbinateAsync`/`AziendeModificabiliAsync`).

**Scenario.** Un abbonato dell'azienda A apre `/report-settimanale/prepara?azienda=B` e pubblica o ritira il report di
B, nasconde sezioni o scrive commenti che il cliente B poi legge. Allo stesso modo cambia filari, configurazione del
bilancio idrico e obiettivi Bigot di B, e deposita una **proposta di scrittura in 4Grapes** (carico dei filari) su un
vigneto di B: il ✅ del proprietario mostra l'autore, non che l'autore è di un'altra azienda.

**Cosa fare.** Un controllo unico nell'Api (filtro o middleware) sulle rotte `api/aziende/{id}/…`,
`api/reportistica/…/aziende/{id}`, `api/bilancio-idrico/aziende/{id}` e sull'`IdEnte` degli obiettivi: se
l'esperienza non è «interno», ammettere solo le aziende abbinate (stessa logica del Portale, con una cache breve).
Rifiutare le scritture senza `X-Mappe-Utente` (vedi 15). Aggiungere l'azienda dell'autore alla proposta dei filari.

### 2. Alta — dipendenze con vulnerabilità note
**Dove.** `dotnet package list --vulnerable --include-transitive` (15/12/2026):

| Pacchetto (indiretto) | Versione | Avviso | Gravità | Lo porta (dal file di restore) |
|---|---|---|---|---|
| System.Security.Cryptography.Pkcs | 9.0.11 | GHSA-846f-f764-76mx | High | Microsoft.Data.SqlClient 6.1.6 (probabile) |
| System.Security.Cryptography.Pkcs | 9.0.11 | GHSA-2fmv-rv2c-59x7 | Moderate | idem |
| Microsoft.Bcl.Cryptography | 10.0.2 | GHSA-jhxf-6qff-p2jg | High | Microsoft.IdentityModel.Tokens 8.23.0 (probabile) |

Progetti toccati: Infrastructure, Api (in produzione), Api.Tests, BilancioIdrico.Parita, BilancioIdrico.Tests. Web,
Domain, Contracts, BilancioIdrico: puliti.

**Perché.** Sono librerie di crittografia usate dalla connessione a 4Grapes e dalla gestione dei token. Non ho
verificato se il codice di Mappe passa proprio dalle funzioni vulnerabili: va letto l'avviso.

**Cosa fare.** Aggiornare i pacchetti che li portano. Se non c'è ancora una versione nuova, aggiungere in
`ProgettoMappe.Infrastructure` e `ProgettoMappe.Api` un `PackageReference` esplicito alla versione corretta indicata
nell'avviso. Poi rilanciare il comando sopra e i test. Conviene mettere il controllo nei test o nella preparazione
dell'anteprima, così un avviso nuovo si vede subito.

### 3. Alta, ma per scelta del proprietario — letture di tutte le aziende
**Dove.** Tutti i controller della mappa e dei report (Vigneti, IndiciBigot, Statistiche, Fenologia, Rilievi, Difesa,
Dispositivi, Meteo, Ndvi, Sottovigneti, Esportazione, ReportFineStagione, ReportSettimanale con il dettaglio del rilievo
e le foto, IndiceBigotReport, PrevisioniFenologia, ReportAnalisiSuolo) e le rotte dei file in `Web/Program.cs` (export,
pptx, pdf, excel).

**Perché.** È la regola scritta nel `CLAUDE.md` («tutti gli utenti vedono tutte le aziende»). Ma oggi entrano anche
clienti esterni (abbonati, consulenza), e il menù dice «Le tue aziende». Cambiando `?azienda=` un cliente vede vigneti,
rese, Indice Bigot, trattamenti, foto e shapefile di altre aziende. Il report del suolo copre **tutte** le aziende con
analisi, anche fuori dal perimetro.

**Cosa fare.** È una decisione del proprietario (vedi in fondo). Se «tutti vedono tutto» deve valere solo per gli
interni, lo stesso filtro del punto 1 si applica anche alle letture.

### 4. Media — rimando verso un altro sito dopo il login
**Dove.** `Api/Controllers/OidcController.cs:314-317` (`RitornoSicuro`), usato a righe 153 e 162; il rimando è
`Redirect(dove)` a riga 204.

**Perché.** Il controllo scarta `//`, `/\`, `\r` e `\n`, ma non il **tab**. `ritorno=%2F%09%2Fsito-falso.it` passa; il
browser toglie il tab dall'indirizzo e `/\t/sito-falso.it` diventa `//sito-falso.it`, cioè un altro sito. (Verificato
nel codice; non provato nel browser.)

**Scenario.** Un link `https://…/perleuve/accesso?ritorno=…` arriva per email. La persona entra con la password vera
sulla pagina vera, poi finisce su una pagina finta che le chiede di nuovo la password.

**Cosa fare.** Usare la regola del Web (`Web/Accesso/UrlRitorno.Sicuro`, che rifiuta ogni `char.IsControl`) oppure
`Url.IsLocalUrl` + `LocalRedirect`. Aggiungere un test con il tab.

### 5. Media — consulenza: report dal vivo e pubblicati di altre aziende
**Dove.** `Web/Program.cs:481-515` (`/report-settimanale/powerpoint|pdf`) e `:535` (`/report/pubblicato/powerpoint`).

**Perché.** La pagina forza «solo pubblicati» per chi è in consulenza (`ReportSettimanale.razor:634`), la rotta del
file no: genera il PowerPoint/PDF dal vivo, con la bozza, per qualsiasi azienda. E `/report/pubblicato/powerpoint` dà le
pubblicazioni di qualsiasi azienda.

**Cosa fare.** Nelle rotte dei file leggere l'esperienza come la pagina: in consulenza solo la versione pubblicata e
solo delle aziende abbinate.

### 6. Media — token non revocati all'uscita e al cambio password
**Dove.** `OidcController.cs:278-293` (`UscitaAsync`), `:83-101` (rinnovo), `PasswordDimenticataController.cs:124-169`.

**Perché.** L'uscita chiude il cookie e avvisa le app; il reset cambia solo l'hash. I refresh token (OpenIddict, 14
giorni di norma) restano validi e il rinnovo controlla solo che l'utente sia attivo, non la sessione chiusa. Il token
semplice (`TokenAccesso`, fino a 24 ore) non si revoca. Scenario: account rubato, la persona reimposta la password, ma
l'app dell'attaccante continua a ottenere token.

**Cosa fare.** All'uscita e al reset revocare autorizzazioni e token dell'utente (`IOpenIddictTokenManager`,
`IOpenIddictAuthorizationManager`); nel rinnovo scartare i `sid` chiusi. Verificare quali app chiedono `offline_access`.

### 7. Media — tentativi di accesso limitati solo per nome utente
**Dove.** `OidcController.cs:168-183`, `AccessoUnicoController.cs:67-76`, `Web/Accesso/LimiteTentativi.cs`.

**Perché.** (a) Una password comune provata su migliaia di utenze, 4 volte ciascuna, non fa mai scattare il blocco.
(b) Chi conosce un nome utente lo blocca per 15 minuti con 5 errori, all'infinito. La tabella dei tentativi in memoria
non ha un tetto rigido.

**Cosa fare.** Aggiungere un contatore per IP (l'IP vero arriva già dal proxy), un ritardo crescente al posto del blocco
netto e un tetto alle voci in memoria.

### 8. Media — UTENTI può prendersi l'account di un MasterUser
**Dove.** `Api/Controllers/PortaleAmministrazioneController.cs:114-181`.

**Perché.** Con l'abilitazione UTENTI (senza essere MasterUser) si cambiano login e password di **qualsiasi** utente,
anche MasterUser, e poi si entra come lui; con ABILITAZIONI ci si dà `IsMasterUser` da soli. Il vecchio portale fa lo
stesso, ma ora lo stesso account apre anche le app esterne tramite l'accesso unico.

**Cosa fare.** Vietare a chi non è MasterUser di modificare un MasterUser/SysAdmin o di dare `IsMasterUser`. Valutare
di togliere il cambio di password altrui a favore di «password dimenticata».

### 9. Media (ereditata) — password SHA-256 senza sale
**Dove.** `Infrastructure/Repositories/VerificaPassword.cs:16-26`; le nuove password in
`PortaleAmministrazioneController.HashPassword`.

**Perché.** È il formato di 4Grapes. Se esce una copia di `dbo.Utente`, quasi tutte le password si ricavano subito. Il
confronto è a tempo costante (bene).

**Cosa fare.** Pianificare col dba un hash lento (PBKDF2/Argon2 con prefisso di versione), aggiornato al primo accesso
riuscito, quando il vecchio portale non servirà più o saprà leggerlo.

### 10. Bassa — Galleria: indirizzi delle foto non controllati
**Dove.** `Web/Components/Portale/Sezioni/SezioneGalleria.razor:74-75`.

**Perché.** `UrlMedium`/`UrlThumbnail` arrivano da 4Grapes e vanno in `href`/`src` così come sono. Blazor non blocca
`javascript:`. Un URL così, scritto da un'app o dal vecchio portale, diventa uno script sul sito di Mappe al clic.
`PannelloOrigine.razor` invece accetta solo `https://`.

**Cosa fare.** Stesso controllo di `PannelloOrigine` (meglio un aiuto comune).

### 11. Bassa — coda dei PDF senza tetto
**Dove.** `Web/Report/ConvertitorePdf.cs:117-173`.

**Perché.** Ogni combinazione diversa (azienda × annata × lingua × giorno) prepara subito il PowerPoint dentro la
richiesta e mette in coda un lavoro con i byte in memoria. Chi è entrato (anche il token del boss) può chiedere tutte le
combinazioni: memoria piena e ore di LibreOffice in fila.

**Cosa fare.** Tetto alla coda (es. 5–10 lavori, oltre «riprova più tardi») e un limite per utente.

### 12. Bassa — niente protezione CSRF sui moduli Perleuve
**Dove.** `POST /perleuve/accesso`, `/perleuve/esci`, `/perleuve/password-dimenticata`; anche `GET /connect/logout`.

**Perché.** Un sito esterno può far entrare la vittima con l'account dell'attaccante (i dati che inserisce finiscono a
nome dell'attaccante) o farla uscire. Il cookie `SameSite=Lax` limita il danno.

**Cosa fare.** Token antiforgery nei moduli, oppure controllo di `Origin`/`Sec-Fetch-Site`.

### 13. Bassa — tipi di token non distinti
**Dove.** `Api/AccessoUnico/TokenAccesso.cs:89-103`.

**Perché.** Una sola chiave firma token semplice, access token, id_token e logout_token, e `LeggiAsync` non controlla
`typ`: un id_token con `aud` = app vale come token della persona. Serve comunque il segreto dell'app.

**Cosa fare.** `ValidTypes` (`JWT`, `at+jwt`) e rifiutare i token con `nonce` o `events`.

### 14. Bassa — impostazioni predefinite aperte
**Dove.** `Api/Servizi/ChiaveApi.cs:36-62` (chiave vuota = controllo spento), `Web/Accesso/AccessoOptions.cs:12`
(`Abilitato` false = tutte le pagine pubbliche); `OidcPerleuve.cs:81` (cookie `SameAsRequest`).

**Perché.** I compose impongono chiave e accesso, quindi oggi va bene. Ma basta una variabile dimenticata: con la chiave
vuota chiunque raggiunga l'Api si dichiara MasterUser con `X-Mappe-Utente` e scrive in 4Grapes.

**Cosa fare.** Fuori da Development fermare l'avvio se la chiave è vuota; `Abilitato` vero di predefinito;
`SecurePolicy.Always` per il cookie Perleuve e `AccessoUnico:Indirizzo` sempre valorizzato in produzione.

### 15. Bassa — scritture senza `X-Mappe-Utente`
**Dove.** `Api/Portale/ControlloConsultazione.cs:20-27`, `RichiestaConUtente.cs:14-19`.

**Perché.** Senza intestazione «la richiesta passa». Una sessione senza il claim `mappe:id_utente` scrive filari,
bilancio e reportistica anche se è in consulenza. Da verificare quando succede.

**Cosa fare.** Rifiutare nell'Api le scritture non del Portale senza `X-Mappe-Utente`.

### 16. Bassa — rotte del portale per il boss
**Dove.** `Web/ApiBoss/RotteBoss.cs:21-28`.

**Perché.** L'ultimo ramo della regex accetta ogni segmento di `api/portale/` tranne alcuni nomi vietati. Un GET
sensibile aggiunto domani diventa leggibile dal boss (che agisce come il proprietario) senza che nessuno lo decida.

**Cosa fare.** Elenco esplicito delle rotte permesse, `\z` al posto di `$`, e un test che lo confronti con le rotte GET
del portale. Ammettere `/report-fine-stagione-2/` solo per i file del report, non per la pagina `prepara`.

### 17. Bassa — revoca del token del boss
**Dove.** `Web/Accesso/AccessoServizio.cs:136,149`.

**Perché.** Spegnere l'app revoca entro un minuto, ma **cambiare il segreto non invalida** i token già emessi (fino a
60 minuti). `X-Mappe-Emittente` viene dall'host della richiesta e allarga l'elenco degli emittenti validi.

**Cosa fare.** Scrivere in `docs/api-boss.md` che per una revoca urgente si spegne l'app; accorciare i token di servizio
(es. 10 minuti); confrontare l'emittente con un elenco configurato. Mettere `X-Mappe-Via` solo sui client verso l'Api.

### 18. Bassa — `.gitignore` e dati personali
**Dove.** `.gitignore`; `docs/portale/RILASCIO.md`, `docs/specifiche/bilancio-idrico/PIANO.md`,
`docs/specifiche/report-analisi-suolo/qlik-script.qvs`, `docs/specifiche/portale/sorgenti/BollettiniTrattamentiController.cs`
(commenti), `docs/specifiche/report-analisi-suolo/qlik-automazione.json`.

**Perché.** `.gitignore` copre `*.env` e `appsettings.*.local.json`, non `*.pem`, `*.key`, `*.pfx`, `*.p12`,
`accesso-app.json`, `secrets.json`, `*.db`, `*.sqlite`: una copia di una chiave dentro il repo finirebbe in un commit. Nei
documenti ci sono email di persone vere (anche private, nei sorgenti copiati del vecchio portale) e un id Qlik.

**Cosa fare.** Aggiungere quei modelli a `.gitignore`. Se il repository sarà condiviso fuori da Perleuve, togliere o
generalizzare le email personali.

### 19. Bassa / Info — varie
- **Enumerazione per tempi** nel recupero password (`PasswordDimenticataController.cs:73-99`): con un'utenza valida si
  scrive nel DB e si manda la mail, quindi risponde più lentamente. → Mandare la mail in coda e rispondere subito.
- **Cache OIDC per host** senza limite (`Web/Accesso/AccessoUnicoClient.cs:381-383`). → Solo host conosciuti.
- **Liste `IN` senza limite** nelle notifiche (`FourGrapesLettureAmministrazionePortale.cs:127-148`): oltre 2.100
  destinatari SQL Server dà errore. → Limite nel controller.
- **Proposte SQL dei filari** (`Api/Filari/PropostaFourGrapes.cs:92-103`): oggi solo interi. → Commento o test che vieti
  stringhe nel campo `sql`.
- **Nessuna intestazione di sicurezza** nel Web (CSP, `X-Content-Type-Options`, `frame-ancestors`); il report 2.0 è HTML
  con script inline sull'origine di Mappe. → Almeno `nosniff` e `frame-ancestors`.
- **Accesso unico**: consenso implicito e tutte le app OIDC hanno gli scopi `portale.irroratrici`/`portale.rilievi`
  (`OidcPerleuve.cs:296-299`); `prompt=login`/`max_age` ignorati; secondo fattore solo predisposto.
- **Segnaposto dei bollettini** sostituiti in sequenza (`GeneratoreBollettini.cs:141-148`): al massimo testo sbagliato,
  non HTML.
- **`Portale:UtenteDiProva`**: tutti i permessi a un Id, ma solo senza connessione a 4Grapes. Non va mai impostata in
  produzione.
- Inserimento di trattamenti senza `AggiornamentiAbilitati` (`PortaleScrittureTrattamentiController.cs:445`): come il
  vecchio portale; confermare che sia voluto.

---

## Controllato e a posto
- **SQL**: circa 90 query composte con `$"…"` controllate. Le parti variabili sono costanti, liste ammesse
  (lingue, tabelle in `TabelleScrivibili`, regex sui nomi di colonna) o segnaposto generati (`@E0…`); i valori sono
  sempre parametri. `LIKE` con `ESCAPE`. SQLite: solo parametri. La connessione di scrittura non riceve mai nomi di
  tabella dalla richiesta.
- **Segreti**: `appsettings*.json` con stringhe di connessione vuote e solo percorsi di file; compose con variabili
  obbligatorie; `.env.example` con segnaposto; nessuna chiave privata nei file tracciati (quella nei test è creata al
  momento); nessun file `*.pem`, `*.pfx`, `*.key`, `.env`, `secrets.json`, `accesso-app.json` mai aggiunto alla storia
  (ricerca per nome).
- **JWT**: RS256 fisso, firma, `exp`, `aud`, `iss` obbligatori. **OIDC**: PKCE obbligatorio, codice 5 minuti e usabile
  una volta, `redirect_uri` confrontati in modo esatto, `client_credentials` solo per i client con `AgisceCome`.
- **Confronti a tempo costante** per segreti delle app, chiave Api, hash delle password.
- **Reset password**: codice firmato, un'ora, una volta sola, collegamento mai costruito dall'host della richiesta.
- **Sessione**: cookie nuovo a ogni accesso; cookie del Web HttpOnly, Secure, Lax; «Esci» del Web con antiforgery.
- **Intestazioni inoltrate** accettate solo dal loopback o dalle reti configurate.
- **`X-Mappe-Utente` non falsificabile dal browser**: il proxy del Web inoltra solo le rotte dell'accesso unico e
  `/api/app/*`, che non lo leggono.
- **Portale e API delle app**: permessi per azienda controllati nell'Api; nelle modifiche l'azienda si rilegge dal DB.
- **/api-boss**: token solo sulle rotte ammesse, solo GET/HEAD (Web e Api), claim `via` solo dopo la verifica dell'Api.
- **Upload**: l'unico è «Carica layout» della stampa (limite di dimensione, JSON validato). Nessun `IFormFile`.
- **LibreOffice**: argomenti con `ArgumentList`, nomi di file fissi, nessuna injection; cache dei PDF con chiave
  ripulita; nessun XXE né zip slip.
- **HTML**: bollettini con `HtmlEncode` e anteprima in `iframe sandbox`; dati del report 2.0 con `JavaScriptEncoder`
  (`</script>` non chiude lo script); `MarkupString` solo nella Guida (Markdig senza HTML).

## Limiti di questa revisione
- **Storia git**: le ricerche per **contenuto** (password, chiavi private nei vecchi commit) sono bloccate dal recinto.
  Ho controllato solo i nomi dei file. Da fare fuori dal recinto, per esempio con `gitleaks` o
  `git log --all --oneline -G 'PRIVATE KEY-----'`.
- **Catena delle dipendenze**: `dotnet nuget why` è bloccato dal recinto; chi porta i pacchetti vulnerabili è dedotto
  da `project.assets.json`.
- Nessuna prova dal vivo (browser, anteprima): i punti 4 e 15 vanno confermati con una prova.
- Configurazione reale di produzione (Coolify) e anteprima non letta: i punti 14 e 19 dipendono da lì.

## Correzioni (task #499, 15/12/2026)
- **1 e 3** — chiusi. `Api/Portale/ControlloAziende` (middleware) + `AziendeUtenti`: interni tutto il perimetro, clienti solo le
  aziende di `Utente_Ente`, fuori nessuna; rotte con l'azienda → 404, rotte di tutte le aziende (ricariche, ricalcoli generali,
  LAORE) → 403 ai clienti; elenchi (aziende, riepilogo, meteo, dispositivi, avvisi, gruppi, suolo) filtrati; obiettivi con
  l'azienda nel corpo controllati nel controller; tabelle comuni del modello del bilancio idrico solo interni. Il Web manda
  l'utente su ogni chiamata (`Web/Esperienze/UtenteVersoApi`). Test `AziendeUtentiTests`.
- **2** — chiuso. `System.Security.Cryptography.Pkcs` e `Microsoft.Bcl.Cryptography` 10.0.16 fissati in Infrastructure.
- **4** — chiuso. `RitornoSicuro` rifiuta ogni carattere di controllo (test con il tab).
- **5** — chiuso. `/report-settimanale/powerpoint|pdf` risponde 403 a chi è in consulenza; i pubblicati di altre aziende li
  ferma l'Api (punto 1).
- **8** — chiuso. Un MasterUser o SysAdmin lo cambia o lo elimina solo un MasterUser/SysAdmin; il ruolo MasterUser lo dà solo
  lui. Resta: chi ha ABILITAZIONI può ancora dare `IsUtentePerleuve` (che rende «interno»), come il vecchio portale.
- **15** — in parte: `ControlloAziende:UtenteObbligatorio` (spento di predefinito) rifiuta le scritture senza utente.

## Da decidere (proprietario)
1. **Letture fra aziende (punto 3)**: i clienti esterni (abbonati, consulenza) devono vedere solo le loro aziende anche
   nella mappa e nei report? Se sì, lo stesso filtro chiude anche il punto 1.
2. **Ordine dei lavori** proposto: 1 → 2 → 4 → 5 → 8 → 6/7, ognuno come task a parte con test.
