#!/usr/bin/env python3
"""Controllo della produzione di mappe su Coolify, ogni 5 minuti (timer utente mappe-controllo; task #437).

Prende il posto di `strumenti/controllo.py`, che guardava le porte 5200/5201 del cervello (spente dal trasloco).
Guarda da fuori, come un utente:
- https://mappe.4grapes.it/salute risponde `ok`;
- https://mappe.4grapes.it/salute/dati risponde 200: il Web ottiene le aziende dall'Api (task #462);
- https://mappe.4grapes.it/_framework/blazor.web.js risponde 200 con lo script (task #462: senza, niente interattività);
- https://mappe.4grapes.it/ porta alla pagina di accesso (certificato valido compreso);
- https://accesso.4grapes.it/.well-known/openid-configuration ha l'issuer di accesso.4grapes.it;
- la chiave di firma dell'accesso unico (`kid` di /api/accesso/chiavi) è sempre la stessa: se cambia, le app di Jan
  rifiutano tutti i token (chiave rigenerata = cartella `accesso/` persa o non montata). Avvisa subito, una volta.

Avvisa il proprietario sul bot Telegram principale dopo due controlli falliti di fila e quando torna a posto.
Durante un rilascio (servizio mappe-rilascio attivo) non controlla.

    controllo_produzione.py [--prova]     (--prova: stampa senza avvisare e senza salvare lo stato)
"""

import json
import subprocess
import sys
import urllib.error
import urllib.parse
import urllib.request
from pathlib import Path

MAPPE = "https://mappe.4grapes.it/"
ACCESSO = "https://accesso.4grapes.it/"
STATO = Path.home() / "progetti/mappe/.controllo.json"
GUASTI_PRIMA_DI_AVVISARE = 2


def leggi(url):
    """(codice, indirizzo finale, testo) seguendo i rimandi; il codice è il nome dell'errore se non risponde."""
    try:
        with urllib.request.urlopen(url, timeout=30) as risposta:
            return risposta.status, risposta.url, risposta.read(200_000).decode(errors="replace")
    except urllib.error.HTTPError as errore:
        try:
            testo = errore.read(2_000).decode(errors="replace")
        except Exception:
            testo = ""
        return errore.code, url, testo
    except Exception as errore:
        return type(errore).__name__, url, ""


def controlla(leggi=leggi):
    """L'elenco dei problemi (vuoto = tutto bene) e il kid della chiave di firma (None se non letto)."""
    problemi = []
    codice, _, testo = leggi(MAPPE + "salute")
    if codice != 200 or testo.strip() != "ok":
        problemi.append(f"salute di mappe.4grapes.it: {codice}")
    # La catena dei dati Web → Api → 4Grapes (task #462): /salute dice «ok» anche con l'Api che non dà dati.
    # 404 = versione di prima, senza l'indirizzo: non è un guasto.
    codice, _, testo = leggi(MAPPE + "salute/dati")
    if codice not in (200, 404):
        problemi.append(f"dati di mappe.4grapes.it: {codice} {testo.strip()[:200]}".rstrip())
    # Lo script di Blazor (task #462, 12/12): senza, le pagine si vedono ma filtri e dati non partono.
    codice, dove, testo = leggi(MAPPE + "_framework/blazor.web.js")
    if codice != 200 or "/accesso" in dove or len(testo) < 10_000:
        problemi.append(f"script di Blazor di mappe.4grapes.it: {codice} su {dove} (le pagine non diventano interattive)")
    codice, dove, _ = leggi(MAPPE)
    if codice != 200 or "/accesso" not in dove:
        problemi.append(f"mappe.4grapes.it: {codice} su {dove} (atteso 200 sulla pagina di accesso)")
    codice, _, testo = leggi(ACCESSO + ".well-known/openid-configuration")
    try:
        issuer = json.loads(testo).get("issuer", "") if codice == 200 else ""
    except ValueError:
        issuer = ""
    if not issuer.startswith(ACCESSO.rstrip("/")):
        problemi.append(f"accesso unico: {codice}, issuer «{issuer}» (atteso {ACCESSO})")
    codice, _, testo = leggi(ACCESSO + "api/accesso/chiavi")
    try:
        kid = sorted(k.get("kid", "") for k in json.loads(testo).get("keys", [])) if codice == 200 else None
    except ValueError:
        kid = None
    if not kid:
        problemi.append(f"chiavi dell'accesso unico: {codice}")
    return problemi, ",".join(kid) if kid else None


def avvisa(testo):
    token = (Path.home() / "segreti/telegram.txt").read_text().strip()
    chat = (Path.home() / "progetti/telegram/utente.txt").read_text().strip()
    dati = urllib.parse.urlencode({"chat_id": chat, "text": testo}).encode()
    urllib.request.urlopen(f"https://api.telegram.org/bot{token}/sendMessage", data=dati, timeout=30)


def aggiorna(stato, problemi, kid):
    """Nuovo stato e messaggi da mandare (logica pura, testata)."""
    stato = {"guasti": 0, "avvisato": False, **stato}
    messaggi = []
    if kid:
        if stato.get("kid") and kid != stato["kid"]:
            messaggi.append(f"🔴 La chiave di firma dell'accesso unico è CAMBIATA ({stato['kid']} → {kid}): le app di Jan "
                            "rifiutano i token. Probabile cartella accesso/ persa o non montata in Coolify. "
                            "Chiedi all'agente mappe di guardare (docs/mappe/trasloco-coolify.md).")
        stato["kid"] = kid
    if problemi:
        stato["guasti"] += 1
        if stato["guasti"] >= GUASTI_PRIMA_DI_AVVISARE and not stato["avvisato"]:
            messaggi.append("🔴 mappe in produzione non funziona da 10 minuti:\n- " + "\n- ".join(problemi)
                            + "\n\nChiedi all'agente mappe di guardare.")
            stato["avvisato"] = True
    else:
        if stato["avvisato"]:
            messaggi.append(f"🟢 mappe in produzione è tornata a funzionare.\n{MAPPE}")
        stato["guasti"], stato["avvisato"] = 0, False
    return stato, messaggi


def main(argomenti):
    prova = "--prova" in argomenti
    rilascio = subprocess.run(["systemctl", "is-active", "mappe-rilascio.service"],
                              capture_output=True, text=True).stdout.strip()
    if rilascio in ("active", "activating") and not prova:
        print("rilascio in corso: salto il controllo")
        return
    problemi, kid = controlla()
    try:
        stato = json.loads(STATO.read_text())
    except (FileNotFoundError, ValueError):
        stato = {}
    stato, messaggi = aggiorna(stato, problemi, kid)
    print("problemi:" if problemi else "tutto ok", *problemi, f"(kid {kid})")
    for messaggio in messaggi:
        print(messaggio) if prova else avvisa(messaggio)
    if not prova:
        STATO.write_text(json.dumps(stato))


if __name__ == "__main__":
    main(sys.argv[1:])
