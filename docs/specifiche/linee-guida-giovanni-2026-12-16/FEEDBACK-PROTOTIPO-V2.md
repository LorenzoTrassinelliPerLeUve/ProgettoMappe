# Feedback di Giovanni sul prototipo a matrici di Satta (16/12/2026 pomeriggio, registrazione Granola girata dal proprietario)

Recepito nella versione 3 del prototipo (`prototipo-matrici-satta.html`, dati in `prototipo-dati-satta.json`; la pagina
vera è https://claude.ai/artifact/T6r5d11f9XEt5Dbwximxn2). Mappe deve fare come la versione 3.

## Filtri e selezione
- «Seleziona tutti» e poi deseleziona i singoli; filtro per vitigno (menu), separato dalla spunta per vigna/vigneto.
- Anni prima uno per uno (2025, 2024, …), non una mediana: si vede cosa è entrato negli anni prima.

## Vigna → vigneto → sotto-vigneto
- Righe raggruppate per vigna; in fondo a ogni vigna una riga «media vigna» costruita dai rilievi sopra.
- Sotto-vigneti (DA FARE anche nel prototipo): sigla «sub» sul vigneto, clic → si aprono le righe dei sotto-vigneti
  con rilievi (es. Merlot Botro: SFE molto diversa fra zona di bassa e alta vigoria), stessi dati e Indice Bigot
  ricalcolato per sotto-vigneto. Chiudibili.

## Stress idrico
- «Entra nell'indice» = la classe più alta raggiunta fino alla vendemmia, come il DB (logica da rivedere in futuro):
  senza correzioni deve coincidere con «Nel DB» (caso Cerreta: severo nel DB, il prototipo v2 diceva medio).
- Settimana di vendemmia segnata, poi grigio.
- «Completa fino alla vendemmia» deve funzionare e prende la logica dalla media della vigna, poi dal meteo; il
  consulente corregge cella per cella.
- (DA FARE) colonna AWC del suolo iniziale.

## Sanità
- Filtro per causa (peronospora, oidio, tignole, botrite, marciume acido, scottatura…; «solo scottature»), dettaglio
  per causa su ogni cella; anni prima.
- Lo scarto in vendemmia deve tornare con il danno rilevato: se lo scarto è più grande, avviso (mancano scottature o
  disidratazione?).

## Produzione
- Spiegazione (pop-up) su ogni colonna: «cantina kg/vite = uva pesata in cantina all'arrivo (BBCH 89) / viti produttive».
- Colonna dell'uva pesata in cantina (kg totali); produzione degli anni prima (kg/vite) sempre visibile.
- Colonne «a macchina» solo se si dichiara la vendemmia a macchina.
- Scarto in vendemmia «dichiarato dal produttore», distinto dalla stima in pianta.
- Fallanze: anno del rilievo e se è attendibile.

## Vigoria e morfologia
- Scala con legenda e colori (vigoria 1 molto bassa verde chiaro … 10 eccessiva rosso; morfologia 6 molto spargolo … 1
  molto compatto).
- La proposta in una colonna «2026 proposta» separata, accetta/scarta anche tutte con un clic; celle modificate a righe.
- Ultimi 10 anni con dati (togliere gli anni senza dati), i più vecchi in una media; stacco netto fra anni prima
  (corsivo, più piccoli) e anno in corso (doppia linea).

## SFE
- Proposta mai sotto l'ultima misura né sotto l'anno prima: il caso Sangiovese Castagni Pali alti (2,19 il 22/6, proposto
  1,67) era sbagliato; con 77 giorni alla vendemmia la chioma cresce ancora → circa il valore dell'anno prima (2,6).
- Cimature vere (Cabernet Franc / Sauvignon Poderini 2,24 → 1,68): la misura resta.
- Data di vendemmia in colonna; tutte le celle apribili.

## SFE/kg e riepilogo
- «Nel DB» = prima delle correzioni; «corretto» = con le correzioni delle schede prima, con la spiegazione di quanto e
  perché è cambiato.
- Riepilogo delle celle corrette leggibile, per parametro; conferma finale esplicita «metti tutto nel report».

## Meteo
- Date delle fasi (germogliamento, fioritura, invaiatura, vendemmia bianchi/rossi) per anno, verificabili e modificabili.
