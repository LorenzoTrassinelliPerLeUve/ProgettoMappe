#!/usr/bin/env python3
"""Copie fra il cervello e la produzione su Coolify (task #437, dopo il trasloco del 01/12/2026).

Gira come utente `agente` sul cervello, con la stessa chiave SSH della copia notturna di oggi verso
`agente@77.42.19.27:/home/agente/mappe-dati` (la cartella montata come /dati nei contenitori).

    copie_produzione.py verso      3:40  rfs.sqlite, indice-bigot.db, ndvi.db  → /dati       (timer mappe-copia-produzione)
    copie_produzione.py da         5:00 e 6:50  api/avvisi.json → /srv/mappe-avvisi;  api/ e accesso/ → backup
                                                                                           (timer mappe-copia-da-produzione)
    copie_produzione.py avvisi     solo avvisi.json
    copie_produzione.py backup     solo il backup

- I database SQLite si copiano con l'API di backup di SQLite (copia coerente anche mentre l'Api scrive) in una
  cartella provvisoria, poi rsync (che scrive su un file temporaneo e rinomina: l'Api non legge mai un file a metà).
- Backup: una cartella al giorno in BACKUP (`AAAA-MM-GG`, file uguali a ieri come hard link), ultimi GIORNI_TENUTI.
  Dentro ci sono la chiave di firma dell'accesso unico e i segreti delle app: cartella 700, file 600.
- Una copia che non riesce fa finire il programma con errore (systemd lo segna «failed»); le altre si fanno lo stesso.

Variabili (facoltative): MAPPE_PRODUZIONE_SSH (agente@77.42.19.27), MAPPE_PRODUZIONE_DATI (/home/agente/mappe-dati),
MAPPE_BACKUP (~/mappe-backup-produzione), MAPPE_AVVISI (/srv/mappe-avvisi/avvisi.json).
"""

import os
import shutil
import sqlite3
import subprocess
import sys
import tempfile
from datetime import date
from pathlib import Path

PRODUZIONE = os.environ.get("MAPPE_PRODUZIONE_SSH", "agente@77.42.19.27")
DATI = os.environ.get("MAPPE_PRODUZIONE_DATI", "/home/agente/mappe-dati")
BACKUP = Path(os.environ.get("MAPPE_BACKUP", Path.home() / "mappe-backup-produzione"))
AVVISI = Path(os.environ.get("MAPPE_AVVISI", "/srv/mappe-avvisi/avvisi.json"))
VERSO = {  # file sul cervello → nome in /dati
    Path("/srv/mappe-indice/rfs.sqlite"): "rfs.sqlite",
    Path("/srv/mappe-indice/indice-bigot.db"): "indice-bigot.db",
    Path("/srv/mappe-ndvi/ndvi.db"): "ndvi.db",
}
CARTELLE_BACKUP = ("api", "accesso")
GIORNI_TENUTI = 14
SSH = ["ssh", "-o", "BatchMode=yes", "-o", "ConnectTimeout=30"]

# Gira sulla produzione (python3 di Ubuntu): copia coerente dei .db di api/ e accesso/ in una cartella provvisoria.
REMOTO = r'''
import os, shutil, sqlite3, sys
dati, prov = sys.argv[1], sys.argv[2]
shutil.rmtree(prov, ignore_errors=True)
for cartella in sys.argv[3:]:
    for radice, _, file in os.walk(os.path.join(dati, cartella)):
        for nome in file:
            if not nome.endswith(".db"):
                continue
            origine = os.path.join(radice, nome)
            arrivo = os.path.join(prov, os.path.relpath(origine, dati))
            os.makedirs(os.path.dirname(arrivo), mode=0o700, exist_ok=True)
            sorgente = sqlite3.connect(f"file:{origine}?mode=ro", uri=True)
            copia = sqlite3.connect(arrivo)
            with copia:
                sorgente.backup(copia)
            sorgente.close(); copia.close()
            os.chmod(arrivo, 0o600)
'''


def log(*parti):
    print(*parti, flush=True)


def esegui(comando, entrata=None):
    risultato = subprocess.run(comando, input=entrata, capture_output=True, text=True)
    if risultato.returncode != 0:
        raise RuntimeError(f"{' '.join(comando[:4])}…: {(risultato.stdout + risultato.stderr).strip()[-800:]}")
    return risultato.stdout


def rsync(*argomenti):
    esegui(["rsync", "-a", "-e", " ".join(SSH), *argomenti])


def copia_sqlite(origine, arrivo):
    sorgente = sqlite3.connect(f"file:{origine}?mode=ro", uri=True)
    copia = sqlite3.connect(arrivo)
    try:
        with copia:
            sorgente.backup(copia)
    finally:
        sorgente.close()
        copia.close()


def verso():
    """Snapshot e NDVI del cervello → /dati di produzione. Un file che non c'è si salta (NDVI fermo: normale)."""
    errori = []
    with tempfile.TemporaryDirectory() as prov:
        for origine, nome in VERSO.items():
            if not origine.exists():
                log(f"{origine}: non c'è, salto")
                continue
            try:
                copia_sqlite(origine, Path(prov) / nome)
                rsync("--chmod=F644", str(Path(prov) / nome), f"{PRODUZIONE}:{DATI}/{nome}")
                log(f"{nome}: copiato")
            except Exception as errore:
                errori.append(f"{nome}: {errore}")
    return errori


def avvisi():
    """avvisi.json della produzione → /srv/mappe-avvisi (lo leggono mappe-avvisi-notifica e salute.py del boss)."""
    try:
        rsync(f"{PRODUZIONE}:{DATI}/api/avvisi.json", str(AVVISI))
        log(f"avvisi.json → {AVVISI}")
        return []
    except Exception as errore:
        return [f"avvisi.json: {errore}"]


def giorni_di_backup():
    return sorted(c for c in BACKUP.iterdir() if c.is_dir() and len(c.name) == 10 and c.name[4] == "-")


def backup(oggi=None):
    """api/ e accesso/ della produzione → BACKUP/AAAA-MM-GG (i .db copiati coerenti, il resto con rsync)."""
    oggi = oggi or date.today().isoformat()
    BACKUP.mkdir(mode=0o700, parents=True, exist_ok=True)
    os.chmod(BACKUP, 0o700)
    precedenti = [c for c in giorni_di_backup() if c.name != oggi]
    arrivo = BACKUP / oggi
    ieri = precedenti[-1] if precedenti else None
    collega = lambda sotto="": [f"--link-dest={ieri / sotto}"] if ieri else []  # noqa: E731
    provvisoria = f"{DATI}/../.mappe-copia-db"
    try:
        esegui([*SSH, PRODUZIONE, "python3", "-", DATI, provvisoria, *CARTELLE_BACKUP], entrata=REMOTO)
        for cartella in CARTELLE_BACKUP:
            # Prima tutto tranne i .db (chiavi, segreti delle app, bollettini, avvisi), poi i .db coerenti sopra.
            rsync("--delete", "--chmod=D700,F600", "--exclude=*.db", "--exclude=*.db-wal", "--exclude=*.db-shm",
                  *collega(cartella), f"{PRODUZIONE}:{DATI}/{cartella}/", str(arrivo / cartella) + "/")
        rsync("--chmod=D700,F600", *collega(), f"{PRODUZIONE}:{provvisoria}/", str(arrivo) + "/")
    except Exception as errore:
        return [f"backup: {errore}"]
    for vecchia in giorni_di_backup()[:-GIORNI_TENUTI]:
        shutil.rmtree(vecchia, ignore_errors=True)
    log(f"backup → {arrivo}")
    return []


def main(argomenti):
    lavori = {"verso": [verso], "da": [avvisi, backup], "avvisi": [avvisi], "backup": [backup]}
    if len(argomenti) != 1 or argomenti[0] not in lavori:
        sys.exit(__doc__)
    errori = [e for lavoro in lavori[argomenti[0]] for e in lavoro()]
    for errore in errori:
        log("ERRORE", errore)
    return 1 if errori else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
