"""Test senza rete degli script del cervello (task #437): Coolify, siti e rsync sostituiti da finti.

    cd cervello && python3 -m unittest discover -s tests
"""

import json
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import controllo_produzione as cp  # noqa: E402
import copie_produzione as co  # noqa: E402
import rilascia_coolify as rc  # noqa: E402

NUOVO = "a" * 40
VECCHIO = "b" * 40


class CoolifyFinto:
    """La risorsa di Coolify: commit fissato, deploy con lo stato deciso dal test, orologio finto."""

    def __init__(self, stati, risponde=lambda commit: True, prende=True):
        self.commit, self.stati, self.prende, self.risponde_se = "HEAD", list(stati), prende, risponde
        self.chiamate, self.deploy, self.ora = [], [], 0.0

    def http(self, metodo, url, token, corpo=None):
        self.chiamate.append((metodo, url.split("/api/v1")[-1], corpo))
        if metodo == "PATCH":
            if self.prende:
                self.commit = corpo["git_commit_sha"]
            return {}
        if "/applications/" in url:
            return {"git_commit_sha": self.commit}
        if "/deploy?" in url:
            self.deploy.append(self.commit)
            return {"deployments": [{"deployment_uuid": f"d{len(self.deploy)}"}]}
        return {"status": self.stati.pop(0)}

    def dorme(self, secondi):
        self.ora += secondi


class RilascioTests(unittest.TestCase):
    def prepara(self, coolify, precedente=VECCHIO):
        cartella = Path(tempfile.mkdtemp())
        self.esiti = cartella
        sostituzioni = {
            "ESITI": cartella, "prova": lambda commit: None, "configurazione": lambda: ("https://c/api/v1", "app1", "t"),
            "http": coolify.http, "dorme": coolify.dorme,
            "risponde": lambda url: coolify.risponde_se(coolify.deploy[-1] if coolify.deploy else None),
        }
        for nome, valore in sostituzioni.items():
            vecchio = getattr(rc, nome)
            setattr(rc, nome, valore)
            self.addCleanup(setattr, rc, nome, vecchio)
        vecchio_tempo = rc.time.monotonic
        rc.time.monotonic = lambda: coolify.ora
        self.addCleanup(setattr, rc.time, "monotonic", vecchio_tempo)
        if precedente:
            (cartella / "attuale.json").write_text(json.dumps({"commit": precedente, "dove": "coolify"}))

    def esito(self):
        return json.loads((self.esiti / "r1.json").read_text())

    def attuale(self):
        return json.loads((self.esiti / "attuale.json").read_text())["commit"]

    def test_deploy_riuscito_fissa_il_commit_e_lo_scrive(self):
        coolify = CoolifyFinto(["in_progress", "finished"])
        self.prepara(coolify)
        rc.rilascia("r1", NUOVO)
        self.assertEqual("in produzione", self.esito()["esito"])
        self.assertEqual(VECCHIO, self.esito()["precedente"])
        self.assertEqual(NUOVO, self.attuale())
        self.assertEqual([NUOVO], coolify.deploy)
        self.assertIn(("PATCH", "/applications/app1", {"git_commit_sha": NUOVO}), coolify.chiamate)

    def test_build_fallita_rimette_il_commit_di_prima_senza_deploy(self):
        coolify = CoolifyFinto(["failed"])
        self.prepara(coolify)
        rc.rilascia("r1", NUOVO)
        self.assertEqual("errore", self.esito()["esito"])
        self.assertIn("risponde ancora", self.esito()["messaggio"])
        self.assertEqual(VECCHIO, coolify.commit)
        self.assertEqual(VECCHIO, self.attuale())
        self.assertEqual([NUOVO], coolify.deploy)

    def test_versione_che_non_risponde_torna_indietro_con_un_altro_deploy(self):
        coolify = CoolifyFinto(["finished", "finished"], risponde=lambda commit: commit == VECCHIO)
        self.prepara(coolify)
        rc.rilascia("r1", NUOVO)
        self.assertEqual("tornato indietro", self.esito()["esito"])
        self.assertTrue(self.esito()["messaggio"].endswith("che risponde."))
        self.assertEqual([NUOVO, VECCHIO], coolify.deploy)
        self.assertEqual(VECCHIO, self.attuale())

    def test_coolify_non_prende_il_commit_niente_deploy(self):
        coolify = CoolifyFinto([], prende=False)
        self.prepara(coolify)
        rc.rilascia("r1", NUOVO)
        self.assertEqual("errore", self.esito()["esito"])
        self.assertIn("La produzione non è cambiata", self.esito()["messaggio"])
        self.assertEqual([], coolify.deploy)

    def test_precedente_dal_commit_fissato_in_coolify_non_dal_cervello_di_prima(self):
        coolify = CoolifyFinto(["finished"])
        coolify.commit = VECCHIO
        self.prepara(coolify, precedente=None)
        (self.esiti / "attuale.json").write_text(json.dumps({"commit": "c" * 40}))  # esito del cervello
        rc.rilascia("r1", NUOVO)
        self.assertEqual(VECCHIO, self.esito()["precedente"])
        self.assertEqual("coolify", json.loads((self.esiti / "attuale.json").read_text())["dove"])

    def test_commit_non_valido_e_primo_rilascio_senza_precedente(self):
        coolify = CoolifyFinto(["finished"])
        self.prepara(coolify, precedente=None)
        rc.rilascia("r1", "main")
        self.assertEqual("errore", self.esito()["esito"])
        self.assertFalse((self.esiti / "attuale.json").exists())
        rc.rilascia("r1", NUOVO)
        self.assertEqual("in produzione", self.esito()["esito"])
        self.assertIsNone(self.esito()["precedente"])


class ControlloTests(unittest.TestCase):
    @staticmethod
    def sito(chiavi=("k1",), issuer="https://accesso.4grapes.it/", salute=200, dove="https://accesso.4grapes.it/perleuve/accesso",
             dati=(200, "ok (0.3 s)"), script=(200, "https://mappe.4grapes.it/_framework/blazor.web.js", "x" * 200_000)):
        risposte = {
            cp.MAPPE + "salute": (salute, cp.MAPPE + "salute", "ok"),
            cp.MAPPE + "_framework/blazor.web.js": script,
            cp.MAPPE + "salute/dati": (dati[0], cp.MAPPE + "salute/dati", dati[1]),
            cp.MAPPE: (200, dove, "<html>"),
            cp.ACCESSO + ".well-known/openid-configuration": (200, "", json.dumps({"issuer": issuer})),
            cp.ACCESSO + "api/accesso/chiavi": (200, "", json.dumps({"keys": [{"kid": k} for k in chiavi]})),
        }
        return lambda url: risposte[url]

    def test_tutto_bene(self):
        self.assertEqual(([], "k1"), cp.controlla(self.sito()))

    def test_issuer_sbagliato_e_sito_giu(self):
        problemi, _ = cp.controlla(self.sito(issuer="http://api:8080/", salute=502))
        self.assertEqual(2, len(problemi))

    def test_dati_che_non_arrivano_sono_un_guasto_versione_vecchia_no(self):
        problemi, _ = cp.controlla(self.sito(dati=(503, "api: 403, chiave rifiutata")))
        self.assertEqual(["dati di mappe.4grapes.it: 503 api: 403, chiave rifiutata"], problemi)
        self.assertEqual([], cp.controlla(self.sito(dati=(404, "")))[0])

    def test_script_di_blazor_che_porta_al_login_e_un_guasto(self):
        problemi, _ = cp.controlla(self.sito(script=(200, "https://mappe.4grapes.it/accesso?ReturnUrl=/_framework/blazor.web.js", "<html>")))
        self.assertEqual(1, len(problemi))
        self.assertIn("script di Blazor", problemi[0])

    def test_avvisa_dopo_due_guasti_una_volta_e_al_ritorno(self):
        stato, messaggi = cp.aggiorna({}, ["giù"], "k1")
        self.assertEqual([], messaggi)
        stato, messaggi = cp.aggiorna(stato, ["giù"], "k1")
        self.assertEqual(1, len(messaggi))
        stato, messaggi = cp.aggiorna(stato, ["giù"], "k1")
        self.assertEqual([], messaggi)
        stato, messaggi = cp.aggiorna(stato, [], "k1")
        self.assertIn("tornata a funzionare", messaggi[0])

    def test_chiave_di_firma_cambiata_avvisa_subito_una_volta(self):
        stato, _ = cp.aggiorna({}, [], "k1")
        stato, messaggi = cp.aggiorna(stato, [], "k2")
        self.assertIn("CAMBIATA", messaggi[0])
        _, messaggi = cp.aggiorna(stato, [], "k2")
        self.assertEqual([], messaggi)


class CopieTests(unittest.TestCase):
    def test_backup_collega_ieri_per_cartella_e_tiene_14_giorni(self):
        cartella = Path(tempfile.mkdtemp())
        for giorno in range(1, 17):
            (cartella / f"2026-11-{giorno:02d}").mkdir()
        comandi = []
        vecchi = co.BACKUP, co.esegui
        co.BACKUP, co.esegui = cartella, lambda comando, entrata=None: comandi.append(comando)
        try:
            self.assertEqual([], co.backup("2026-12-01"))
        finally:
            co.BACKUP, co.esegui = vecchi
        rsync = [c for c in comandi if c[0] == "rsync"]
        self.assertIn(f"--link-dest={cartella / '2026-11-16' / 'api'}", rsync[0])
        self.assertIn(f"--link-dest={cartella / '2026-11-16' / 'accesso'}", rsync[1])
        self.assertIn(f"--link-dest={cartella / '2026-11-16'}", rsync[2])
        self.assertTrue(all("--chmod=D700,F600" in c for c in rsync))
        self.assertEqual(0o700, cartella.stat().st_mode & 0o777)
        # 16 vecchi + oggi (creato da rsync, qui no): restano gli ultimi 14.
        self.assertEqual(14, len(list(cartella.iterdir())))

    def test_argomento_sconosciuto(self):
        with self.assertRaises(SystemExit):
            co.main(["tutto"])


if __name__ == "__main__":
    unittest.main()
