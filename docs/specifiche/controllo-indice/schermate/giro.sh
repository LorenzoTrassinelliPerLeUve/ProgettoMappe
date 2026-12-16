#!/bin/bash
# Schermate per Giovanni della pagina «Analisi e controllo dell'indice» (task #501). Come reportistica/r6/giro.sh: Api senza
# 4Grapes e Web dalla build di Debug, COPIE degli snapshot veri (indice-bigot.db, rfs.sqlite) con Michele Satta (1173) sull'azienda
# di prova 1 e Cusumano Ficuzza (2253) sulla 2; login finto dal proxy di foto.mjs (utente di prova 9001 = Perleuve).
# Uso (dalla radice, dopo dotnet build): docs/specifiche/controllo-indice/schermate/giro.sh
T=${TMPDIR:-/tmp}/controllo-indice
mkdir -p "$T"
rm -f "$T/reportistica.db"
qui=$(cd "$(dirname "$0")" && pwd)
radice=$(cd "$qui/../../../.." && pwd)

for f in indice-bigot.db rfs.sqlite; do
  if [ ! -f "$T/$f" ]; then
    cp "/srv/mappe-indice/$f" "$T/$f"
    python3 "$qui/sposta.py" "$T/$f" 1173:1 2253:2
  fi
done

dotnet "$radice/src/ProgettoMappe.Api/bin/Debug/net10.0/ProgettoMappe.Api.dll" --contentRoot "$radice/src/ProgettoMappe.Api" \
  --urls http://127.0.0.1:5861 --Portale:UtenteDiProva=9001 --BilancioIdrico:RicalcoloNotturno=false \
  --Reportistica:Database="$T/reportistica.db" --ReportFineStagione:Snapshot="$T/rfs.sqlite" \
  --IndiceBigot:Database="$T/indice-bigot.db" --IndiceBigot:Esterno="$T/indice-bigot.db" > "$T/api.log" 2>&1 &
api=$!
dotnet "$radice/src/ProgettoMappe.Web/bin/Debug/net10.0/ProgettoMappe.Web.dll" --contentRoot "$radice/src/ProgettoMappe.Web" \
  --urls http://127.0.0.1:5860 --Api:BaseUrl=http://127.0.0.1:5862 --environment Development --Accesso:Abilitato=true \
  --Accesso:AccessoUnico:Abilitato=false --DataProtection:Cartella="$T/chiavi" > "$T/web.log" 2>&1 &
web=$!
for i in $(seq 1 90); do
  curl --noproxy '*' -s -o /dev/null http://127.0.0.1:5860/salute && curl --noproxy '*' -s -o /dev/null http://127.0.0.1:5861/salute && break
  sleep 1
done
# FOTO/USCITA: un altro script e un'altra cartella (le schermate «dopo» della task #505, ../ux/giro.sh).
node "${FOTO:-$qui/foto.mjs}" "${USCITA:-$qui}"
kill $api $web
