# Modello previsionale di fenologia (progetto, dal 12/12/2026)
**A chi tocca adesso:** analista — passo c (ordine del proprietario a → c → b): uso della previsione, ECMWF 15 gg + climatologia → data ± forbice; poi b (soglie e basi per vitigno). Passo a fatto il 13/12 (task #486).

## Richiesta del proprietario
12/12/2026 16:01 (Telegram): «Che strategia proponi per arrivare ad avere un modello previsionale di fenologia
affidabile sulla base di quello che abbiamo oggi, rilievi, meteo ecc...». Strategia proposta dal boss, lui 16:02: «Vai sì».
Niente Qlik. Tutto in Python sul server, modelli nostri.

## Base (contata dal boss il 12/12)
Rilievi con BBCH > 0 in dbo.Rilievo: ~230.000 dal 2013 al 2026, ~2.500 vigneti/anno dal 2017, 311 vitigni.
Meteo: dbo.MeteoGiornaliero (Precipitazione = gerarchia di fonti) + storico 4g_Storico. Task collegate: #457 ECMWF,
#458 temperature con 4 fonti, #460 mappatura stazione stabile per vigneto.

## Strategia (5 passi)
1. Obiettivo: date di germogliamento (BBCH 07-09), fioritura (65), invaiatura (81-85), maturazione per vigneto-anno,
   più curva BBCH giornaliera. Metrica: errore medio in giorni per fase e vitigno (obiettivo indicativo:
   ≤5 gg fioritura, ≤7 invaiatura). Punto di partenza da battere: la previsione BBCH «IA» già nel DB.
2. Dati: tabella vigneto-anno-fase-data (interpolata fra rilievi, con censura e controlli degli strani);
   vitigni normalizzati; meteo per vigneto con stazione stabile e buchi riempiti.
3. Modelli: (a) somma termica / GDD e modello GFV per fioritura-invaiatura, calibrati per vitigno;
   (b) ML (gradient boosting) sul residuo con altitudine, zona, pioggia, radiazione, anno precedente;
   (c) aggiornamento in stagione con l'ultimo rilievo.
4. Prova: lascia-fuori-un-anno; errore per fase/vitigno; dire dove non è affidabile.
5. Uso: ECMWF 15 gg + climatologia → data ± forbice; in Mappe; pilota 2027 con i consulenti.

## Passo 1 (dba) — cosa consegnare in dati/
- fasi_vigneto_anno.csv: IdVigneto, Anno, Vitigno (anche normalizzato), Fase, DataRaggiunta (stima),
  DataUltimoPrima/DataPrimoDopo, n rilievi, flag qualità. Query in dati/*.sql. Solo SELECT.
- vitigni_normalizzazione.csv: nome nel DB → nome normalizzato (proposta), con n vigneti e n rilievi.
- previsione_attuale.md: dove sta la previsione BBCH «IA» nel DB (vista/tabella, come è calcolata se leggibile),
  e il suo errore in giorni sulle fasi del 2024-2026 contro i rilievi.
- copertura_meteo.md: per vigneto, quanti giorni di Tmin/Tmax/pioggia ci sono per anno (2013-2026) e da che fonte.
Poi aggiorna la riga «A chi tocca adesso» → analista (passo 2-3: modelli).

## Passo 2-3 (analista) — 12/12/2026
- Fatti i modelli di partenza senza meteo e la prova lascia-fuori-un-anno: risultati.md (provvisorio), script/01_modelli_base.py, risultati/base_*.csv.
- Bloccato: in dati/ manca il meteo giornaliero (Tmin/Tmax/pioggia per giorno e punto meteo). Richiesta precisa in risultati.md.
- 12/12 sera, dba (task #482): consegnato dati/meteo_giornaliero_punti.csv.gz, 528 punti, 01/09/2012 → 09/12/2026, solo giorni
  osservati. Sblocca i modelli a somma termica.
- 13/12, analista: passi 2-3 fatti con il meteo giornaliero. GFV + gradient boosting, lascia-fuori-un-anno 2017-2026: fioritura 5,3 gg, invaiatura 5,8, germogliamento 5,7, rammollimento 8,1, vendemmia 8,7. Oltre 30 gg di anticipo molto meglio della IA 2026; a 1-4 settimane la IA è migliore (usa i rilievi). Dettagli: risultati.md.
- 13/12, analista (task #483): passo 3c fatto. Previsione SCELTA (GDD+ML / ultimo rilievo / fase precedente, scelta per situazione sugli anni di allenamento): fioritura a 7 gg 4,6, germogliamento 4,4, invaiatura 4,8-5,0 fino a 45 gg. Nello stesso giorno della IA 2026 meglio in 10 fasce su 13 (IA migliore solo a 8-14 gg). risultati.md, sezione «Passo 3c».

## 13/12/2026 15:35 — ordine deciso dal proprietario: a → c → b
Task: #486 (a, analista), #487 (c, mappe, dopo a), #488 (b, analista, dopo c).
- 13/12, analista (task #486): passo a fatto. Gradient boosting in stagione con i rilievi (griglia a calendario, lascia-fuori-un-anno): a 1-7 gg fioritura 3,2, invaiatura 3,4, rammollimento 5,1. Contro la IA 2026 stesso giorno: meglio in 10 fasce su 13, una alla pari; a 8-14 gg la IA è ancora un po' davanti (invaiatura 3,5 contro 3,9). risultati.md, «Passo a».
