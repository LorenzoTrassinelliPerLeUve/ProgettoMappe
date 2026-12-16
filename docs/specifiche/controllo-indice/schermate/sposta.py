"""Mette i dati di aziende vere sugli id delle aziende di prova (1, 2, …) in una COPIA di uno snapshot SQLite (come
reportistica/r6/sposta-azienda.py, più la tabella `ente` dello snapshot dell'indice, che ha la colonna `id`).
Uso: sposta.py FILE VERA:NUOVA [VERA:NUOVA …]"""
import sqlite3
import sys

c = sqlite3.connect(sys.argv[1])
coppie = [tuple(int(x) for x in a.split(":")) for a in sys.argv[2:]]
for (t,) in c.execute("select name from sqlite_master where type='table'").fetchall():
    colonne = [r[1] for r in c.execute(f"pragma table_info('{t}')")]
    nomi = [x for x in ("IdEnte", "IdAziendaDaApp", "id_ente", "IdAzienda", "Ente_IdEnte") if x in colonne]
    if t == "ente" and "id" in colonne:
        nomi.append("id")
    for col in nomi:
        for vera, nuova in coppie:
            c.execute(f'update "{t}" set "{col}" = ? where "{col}" = ?', (-1000000 - nuova, nuova))
            c.execute(f'update "{t}" set "{col}" = ? where "{col}" = ?', (nuova, vera))
c.commit()
