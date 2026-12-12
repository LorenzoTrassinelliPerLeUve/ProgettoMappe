#!/usr/bin/env python3
"""Rilascio in produzione di mappe su Coolify (task #437, dopo il trasloco del 01/12/2026).

Prende il posto di `server/rilascia.py` (che pubblicava sul cervello): stesso servizio `mappe-rilascio`,
stessa cartella degli approvati, stesso formato degli esiti. Gira come utente `mappe`, installato in
/opt/mappe-rilascio (non modificabile dagli agenti). Lo lancia `mappe-rilascio.path` quando l'esecutore
deposita in /srv/mappe-approvati un rilascio approvato dal proprietario sul bot.

Per ogni approvazione:
1. scarica da GitHub esattamente quel commit, che deve stare su main, e rilancia i test;
2. fissa il commit nella risorsa di Coolify (`git_commit_sha`) e controlla che sia stato preso;
3. chiede il deploy a Coolify e aspetta che finisca (la build delle immagini dura vari minuti);
4. controlla che mappe.4grapes.it e accesso.4grapes.it rispondano entro tre minuti;
5. se la build non riesce, rimette nella risorsa il commit di prima (i contenitori vecchi restano accesi);
   se la versione nuova non risponde, rimette il commit di prima e rifà il deploy;
6. scrive l'esito in /srv/mappe-esiti (lo legge l'esecutore e lo manda sul bot).

Perché il commit fissato e non un ramo `produzione`: così l'esecutore non ha bisogno di una chiave di GitHub
con scrittura, e anche un «Redeploy» a mano dal pannello rifà il commit approvato, non l'ultimo di main.
Nella risorsa il deploy automatico va spento.

Configurazione (del proprietario, fuori dal repository):
- /etc/mappe-rilascio/coolify.json: {"api": "https://INDIRIZZO-DI-COOLIFY/api/v1", "app": "UUID della risorsa"};
- il token di Coolify arriva come credenziale di systemd (`LoadCredential=coolify-token:…`): mai nel file.
"""

import json
import os
import re
import shutil
import subprocess
import time
import urllib.error
import urllib.parse
import urllib.request
from datetime import datetime
from pathlib import Path

REPO = "https://github.com/LorenzoTrassinelliPerLeUve/ProgettoMappe.git"
CASA = Path("/var/lib/mappe")
APPROVATI = Path("/srv/mappe-approvati")
ESITI = Path("/srv/mappe-esiti")
SORGENTE = CASA / "sorgente"
CONSUMATI = CASA / "rilasci"
CONFIGURAZIONE = Path("/etc/mappe-rilascio/coolify.json")
# Lo script di Blazor (task #462): se manca, il Web rimanda al login e le pagine non diventano interattive.
PROVE = ["https://mappe.4grapes.it/salute", "https://accesso.4grapes.it/.well-known/openid-configuration",
         "https://mappe.4grapes.it/_framework/blazor.web.js"]
ATTESA_DEPLOY = 45 * 60     # build di Api e Web (LibreOffice compreso) con margine
ATTESA_RISPOSTA = 180       # dopo il deploy: i contenitori partono e passano il controllo di salute
PAUSA = 15
STATI_FINALI = {"finished", "failed", "cancelled-by-user", "cancelled"}

os.environ.update(DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1", HOME=str(CASA))


class Errore(Exception):
    pass


def log(*parti):
    print(*parti, flush=True)


def dorme(secondi):
    time.sleep(secondi)


def esegui(*comando, cartella=None):
    risultato = subprocess.run(comando, cwd=cartella, capture_output=True, text=True)
    if risultato.returncode != 0:
        uscita = (risultato.stdout + risultato.stderr).strip()
        raise Errore(f"«{' '.join(comando[:3])}» non riuscito:\n{uscita[-1500:]}")
    return risultato.stdout.strip()


# --- Coolify ---------------------------------------------------------------------------------------

def configurazione():
    dati = json.loads(CONFIGURAZIONE.read_text())
    cartella = os.environ.get("CREDENTIALS_DIRECTORY")
    if not cartella:
        raise Errore("manca il token di Coolify (LoadCredential=coolify-token nel servizio).")
    token = (Path(cartella) / "coolify-token").read_text().strip()
    return dati["api"].rstrip("/"), dati["app"], token


def http(metodo, url, token, corpo=None):
    """Una chiamata all'API di Coolify: il JSON della risposta. Errori HTTP → Errore con il testo di Coolify."""
    dati = json.dumps(corpo).encode() if corpo is not None else None
    richiesta = urllib.request.Request(url, data=dati, method=metodo, headers={
        "Authorization": f"Bearer {token}", "Accept": "application/json", "Content-Type": "application/json"})
    try:
        with urllib.request.urlopen(richiesta, timeout=60) as risposta:
            testo = risposta.read().decode()
    except urllib.error.HTTPError as errore:
        raise Errore(f"Coolify ha risposto {errore.code} a {metodo} {url.split('/api/v1')[-1]}: "
                     f"{errore.read().decode(errors='replace')[:500]}")
    except OSError as errore:
        raise Errore(f"Coolify non risponde ({type(errore).__name__}: {errore}).")
    return json.loads(testo) if testo.strip() else {}


def fissa_commit(api, app, token, commit):
    http("PATCH", f"{api}/applications/{app}", token, {"git_commit_sha": commit})
    preso = http("GET", f"{api}/applications/{app}", token).get("git_commit_sha")
    if preso != commit:
        raise Errore(f"Coolify non ha preso il commit (nella risorsa c'è «{preso}»).")


def avvia_deploy(api, app, token):
    risposta = http("GET", f"{api}/deploy?uuid={app}&force=false", token)
    deploy = [d.get("deployment_uuid") for d in risposta.get("deployments") or [] if d.get("deployment_uuid")]
    if not deploy:
        raise Errore(f"Coolify non ha avviato il deploy: {json.dumps(risposta)[:500]}")
    return deploy[0]


def aspetta_deploy(api, token, deploy):
    """Lo stato finale del deploy («finished», «failed»…), o «tempo scaduto»."""
    limite = time.monotonic() + ATTESA_DEPLOY
    while time.monotonic() < limite:
        dorme(PAUSA)
        try:
            stato = str(http("GET", f"{api}/deployments/{deploy}", token).get("status", ""))
        except Errore as errore:  # un errore di rete in mezzo a una build lunga non la ferma
            log("lettura dello stato non riuscita:", errore)
            continue
        if stato in STATI_FINALI:
            return stato
    return "tempo scaduto"


def risponde(url):
    try:
        with urllib.request.urlopen(url, timeout=30) as risposta:
            # Un rimando alla pagina di accesso risponde 200, ma il file non c'è (task #462).
            return risposta.status == 200 and "/accesso" not in urllib.parse.urlparse(risposta.url).path
    except Exception:
        return False


def accesa():
    limite = time.monotonic() + ATTESA_RISPOSTA
    while time.monotonic() < limite:
        if all(risponde(u) for u in PROVE):
            return True
        dorme(10)
    return False


# --- Prova del commit ------------------------------------------------------------------------------

def prova(commit):
    """Il commit è su main e i suoi test passano (sul cervello, prima di toccare la produzione)."""
    if not (SORGENTE / ".git").exists():
        esegui("git", "clone", "--quiet", REPO, str(SORGENTE))
    esegui("git", "fetch", "--quiet", "origin", "main", cartella=SORGENTE)
    try:
        esegui("git", "merge-base", "--is-ancestor", commit, "origin/main", cartella=SORGENTE)
    except Errore:
        raise Errore(f"il commit {commit[:7]} non è su main di GitHub: non lo rilascio.")
    esegui("git", "checkout", "--quiet", "--force", "--detach", commit, cartella=SORGENTE)
    esegui("git", "clean", "-qfdx", cartella=SORGENTE)
    log("test...")
    esegui("dotnet", "test", "-v", "q", cartella=SORGENTE)


# --- Esiti -----------------------------------------------------------------------------------------

def scrivi_json(percorso, dati):
    provvisorio = percorso.with_name(f".{percorso.name}.tmp")
    provvisorio.write_text(json.dumps(dati, ensure_ascii=False, indent=1))
    provvisorio.rename(percorso)


def sha(valore):
    return valore if isinstance(valore, str) and re.fullmatch(r"[0-9a-f]{40}", valore) else None


def versione_attuale():
    """Il commit in produzione secondo l'ultimo esito su Coolify (quelli del cervello di prima non valgono)."""
    try:
        dati = json.loads((ESITI / "attuale.json").read_text())
    except (FileNotFoundError, ValueError):
        return None
    return sha(dati.get("commit")) if dati.get("dove") == "coolify" else None


def esito(id_, commit, risultato, messaggio, precedente, attuale, deploy=None):
    ora = datetime.now().isoformat(timespec="seconds")
    scrivi_json(ESITI / f"{id_}.json", {"id": id_, "commit": commit, "esito": risultato, "messaggio": messaggio,
                                         "precedente": precedente, "ora": ora, "dove": "coolify", "deploy": deploy})
    if attuale:
        scrivi_json(ESITI / "attuale.json", {"commit": attuale, "aggiornato": ora, "dove": "coolify"})
    log(id_, risultato, messaggio)


def breve(commit):
    return commit[:7] if commit else "di prima"


def rilascia(id_, commit):
    precedente = versione_attuale()
    if not sha(commit):
        return esito(id_, commit, "errore", "Commit non valido. La produzione non è cambiata.", precedente, None)
    try:
        api, app, token = configurazione()
        # Il commit fissato nella risorsa è quello acceso (deploy automatico spento); «HEAD» = non si sa.
        precedente = sha(http("GET", f"{api}/applications/{app}", token).get("git_commit_sha")) or precedente
        log(f"rilascio {id_}: {commit} (in produzione prima: {precedente})")
        prova(commit)
        fissa_commit(api, app, token, commit)
    except Errore as errore:
        return esito(id_, commit, "errore", f"La produzione non è cambiata. {errore}", precedente, None)

    try:
        deploy = avvia_deploy(api, app, token)
    except Errore as errore:
        rimetti(api, app, token, precedente)
        return esito(id_, commit, "errore", f"La produzione non è cambiata. {errore}", precedente, None)
    log("deploy", deploy)
    stato = aspetta_deploy(api, token, deploy)

    if stato == "finished" and accesa():
        return esito(id_, commit, "in produzione", f"La versione {commit[:7]} è su Coolify e risponde.",
                     precedente, commit, deploy)

    if stato != "finished":
        # Build non riuscita: Coolify lascia accesi i contenitori di prima. Si rimette il loro commit nella risorsa,
        # così un «Redeploy» a mano non riprova quello rotto.
        rimetti(api, app, token, precedente)
        risponde_ancora = accesa()
        return esito(id_, commit, "errore",
                     f"Il deploy su Coolify è finito con «{stato}»: la versione {commit[:7]} non è andata in produzione. "
                     + (f"La produzione risponde ancora (versione {breve(precedente)})." if risponde_ancora
                        else "ATTENZIONE: la produzione NON risponde: guardare il deploy nel pannello di Coolify."),
                     precedente, None, deploy)

    # Deploy finito ma il sito non risponde: si torna al commit di prima con un altro deploy.
    if not precedente:
        return esito(id_, commit, "errore", f"La versione {commit[:7]} non risponde e non si sa quale fosse quella "
                     "di prima: guardare subito il pannello di Coolify.", precedente, commit, deploy)
    try:
        rimetti(api, app, token, precedente)
        ritorno = avvia_deploy(api, app, token)
        ripresa = aspetta_deploy(api, token, ritorno) == "finished" and accesa()
    except Errore as errore:
        log("ritorno non riuscito:", errore)
        ripresa = False
    return esito(id_, commit, "tornato indietro",
                 f"La versione {commit[:7]} non rispondeva entro {ATTESA_RISPOSTA} secondi: rimessa la {precedente[:7]}"
                 + (", che risponde." if ripresa else ", che però NON risponde neanche lei: guardare Coolify."),
                 precedente, precedente if ripresa else commit, deploy)


def rimetti(api, app, token, precedente):
    if not precedente:
        return
    try:
        fissa_commit(api, app, token, precedente)
    except Errore as errore:
        log("non sono riuscito a rimettere il commit di prima:", errore)


def main():
    CONSUMATI.mkdir(exist_ok=True)
    for file in sorted(APPROVATI.glob("*.json")):
        try:
            approvazione = json.loads(file.read_text())
        except ValueError:
            approvazione = {}
        shutil.move(file, CONSUMATI / file.name)  # consumata subito: non si ripete
        commit = str(approvazione.get("commit", ""))
        try:
            rilascia(file.stem, commit)
        except Exception as errore:  # l'esito deve arrivare comunque al proprietario
            esito(file.stem, commit, "errore", f"Errore imprevisto: {errore!r}"[:1500], None, None)


if __name__ == "__main__":
    main()
