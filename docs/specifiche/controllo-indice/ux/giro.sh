#!/bin/bash
# Schermate «dopo» della pagina rifatta (task #505): lo stesso giro di ../schermate/giro.sh con foto.mjs di questa cartella.
# Uso (dalla radice, dopo dotnet build): bash docs/specifiche/controllo-indice/ux/giro.sh
qui=$(cd "$(dirname "$0")" && pwd)
FOTO="$qui/foto.mjs" USCITA="$qui/dopo" bash "$qui/../schermate/giro.sh"
