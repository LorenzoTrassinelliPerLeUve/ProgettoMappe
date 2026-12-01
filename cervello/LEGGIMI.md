# Programmi del cervello per la produzione su Coolify (task #437)

Dal 01/12/2026 Mappe e l'accesso unico girano su Coolify (77.42.19.27, risorsa `mappe-nuovo`, uuid
`plne5tambc1xnaab9rlxbua9`, dati in `/home/agente/mappe-dati` = `/dati`). Sul cervello (37.27.212.47) restano i lavori
che servono alla produzione. Qui ci sono i loro sorgenti; **li installa il boss** (gli agenti non toccano la produzione).
Piano generale: `docs/mappe/trasloco-coolify.md` §4.

| File | Cosa fa | Dove gira |
|---|---|---|
| `rilascia_coolify.py` | Rilascio dopo il ✅ sul bot: test del commit sul cervello, commit fissato nella risorsa di Coolify, deploy, controllo di mappe.4grapes.it e accesso.4grapes.it, ritorno al commit di prima se non risponde. Esito in `/srv/mappe-esiti` come prima. | servizio di sistema `mappe-rilascio` (utente `mappe`), copiato in `/opt/mappe-rilascio/rilascia.py` |
| `copie_produzione.py verso` | 3:40: `rfs.sqlite`, `indice-bigot.db` **e `ndvi.db`** → `/dati` di produzione. | timer utente `mappe-copia-produzione` |
| `copie_produzione.py da` | 5:00 e 6:50: `api/avvisi.json` → `/srv/mappe-avvisi/avvisi.json` (per `mappe-avvisi-notifica` delle 7:00 e `salute.py`); backup di `api/` e `accesso/` in `~/mappe-backup-produzione/AAAA-MM-GG` (14 giorni). | timer utente `mappe-copia-da-produzione` (nuovo) |
| `controllo_produzione.py` | Ogni 5 minuti: salute, pagina di accesso, issuer e chiave di firma (`kid`) dell'accesso unico. | timer utente `mappe-controllo` (cambia solo il servizio) |
| `systemd/` | I file dei servizi e dei timer. | |

Test senza rete: `cd cervello && python3 -m unittest discover -s tests`.

## Perché il commit fissato e non il ramo `produzione`

Il piano diceva «ramo `produzione`». Con il commit fissato (`git_commit_sha` della risorsa, campo «Git Commit SHA» nel
pannello) Coolify resta su `main` ma costruisce solo il commit approvato, anche con un «Redeploy» a mano; l'esecutore ha
bisogno solo del token di Coolify, non di una chiave di GitHub che scrive. Il deploy automatico va spento lo stesso.
Il token deve poter **scrivere** (fissare il commit) e fare il **deploy**: un token dedicato, non quello del boss.

## Installazione

### In Coolify (pannello, proprietario o boss)
1. Risorsa `mappe-nuovo` → **Auto Deploy spento** (oggi un push su `main` arriverebbe in produzione senza ✅).
2. Campo «Git Commit SHA» = il commit acceso oggi (`8c093ef9a44e293a2675ed18e2d619f65ee84c3e`, se è ancora quello):
   così il primo rilascio sa a cosa tornare.
3. Keys & Tokens → token nuovo `mappe-rilascio` con permessi `write` e `deploy` (non `root`, non `read:sensitive`).
   Il proprietario lo scrive da SSH in `~/segreti/coolify-rilascio.txt`.
4. L'indirizzo dell'API di Coolify deve rispondere dal cervello (es. `http://77.42.19.27:8000/api/v1`, o il dominio
   del pannello).

### Sul cervello (sudo, uno alla volta, con il sì del proprietario)
```
sudo install -d -m 755 /etc/mappe-rilascio
printf '%s\n' '{"api": "INDIRIZZO-API-COOLIFY/api/v1", "app": "plne5tambc1xnaab9rlxbua9"}' | sudo tee /etc/mappe-rilascio/coolify.json
sudo install -m 600 -o root -g root ~/segreti/coolify-rilascio.txt /etc/mappe-rilascio/coolify-token
sudo cp /opt/mappe-rilascio/rilascia.py /opt/mappe-rilascio/rilascia-cervello.py
sudo install -m 644 ~/progetti/mappe/codice/cervello/rilascia_coolify.py /opt/mappe-rilascio/rilascia.py
sudo install -m 644 ~/progetti/mappe/codice/cervello/systemd/mappe-rilascio.service /etc/systemd/system/mappe-rilascio.service
sudo systemctl daemon-reload
ls /srv/mappe-approvati        # deve essere vuota: un file vecchio partirebbe subito
sudo systemctl enable --now mappe-rilascio.path
```
`/srv/mappe-avvisi` oggi è di `mappe` (la scriveva l'Api del cervello): perché la copia di `agente` ci scriva,
`sudo chown agente:mappe /srv/mappe-avvisi /srv/mappe-avvisi/avvisi.json` (l'Api vecchia, se si torna indietro, la legge
ancora; per riscriverla serve rifare il chown al contrario). In alternativa `MAPPE_AVVISI` nel servizio verso un altro file,
cambiando anche `avvisi_notifica.py --file` e `salute.py`.

### Timer dell'utente (senza sudo)
```
cd ~/progetti/mappe/codice && git pull
cp cervello/systemd/mappe-copia-produzione.* cervello/systemd/mappe-copia-da-produzione.* cervello/systemd/mappe-controllo.service ~/.config/systemd/user/
systemctl --user daemon-reload
systemctl --user enable --now mappe-copia-da-produzione.timer
systemctl --user start mappe-copia-da-produzione.service && journalctl --user -u mappe-copia-da-produzione -n 20
systemctl --user start mappe-copia-produzione.service && journalctl --user -u mappe-copia-produzione -n 20
python3 cervello/controllo_produzione.py --prova
```
Prima di sovrascrivere `mappe-copia-produzione.service` guardare quello di oggi: se copia altro oltre a `rfs.sqlite` e
`indice-bigot.db`, aggiungerlo a `VERSO` in `copie_produzione.py` (l'agente non può leggere `~/.config/systemd/user`).

## Il primo rilascio
Con un commit piccolo: `bacheca.py rilascio …` → ✅ → l'esito arriva sul bot dopo i test e la build (15–30 minuti).
Da guardare la prima volta: che Coolify costruisca davvero il commit fissato (log del deploy: «Checking out …»).
Tornare al rilascio del cervello: rimettere `rilascia-cervello.py` al posto di `rilascia.py` e il servizio di
`server/mappe-rilascio.service`.

## Backup
`~/mappe-backup-produzione` contiene la chiave di firma dell'accesso unico e i segreti delle app (700/600). Tutti gli
agenti girano come `agente`: se va tenuta fuori dalla loro vista, `MAPPE_BACKUP=%h/segreti/mappe-backup-produzione`
nel servizio (i recinti non leggono `~/segreti`). Ripristino: `docs/mappe/trasloco-coolify.md`, «Tornare indietro».
