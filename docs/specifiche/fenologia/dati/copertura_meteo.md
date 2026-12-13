# Copertura meteo per i vigneti con rilievi BBCH, 2013-2026 (task #480, dba, 12/12/2026, sola lettura)

File per vigneto e anno: `copertura_meteo.csv` (IdVigneto, Anno, IdPuntoMeteo, Diretta, DistanzaKm, giorni con Tmin/Tmax/pioggia,
giorni di pioggia per fonte). Query: `meteo_conteggi.sql` (storico 2013-2025 da `4g_Storico.MeteoGiornaliero_Storico`, 2026 da
`MeteoGiornaliero`, solo giorni osservati: `Previsione = 0`).

## Come
Il meteo non c'è per ogni vigneto: c'è per i «punti meteo» (vigneti con `ElaboraMeteo = 1`, 307 fino al 2019, 571 nel 2026).
A ogni vigneto con rilievi, anno per anno, ho assegnato il punto con dati **in quell'anno**: se stesso se c'è (Diretta = 1),
altrimenti il più vicino (distanza sulla sfera). È la regola della procedura `AggiornaModelloFenologiaAssociazioneMeteo`, ma
rifatta per anno perché i punti cambiano (la sua tabella non esiste più).
Un giorno con Tmin = Tmax = 0 l'ho contato come mancante (oggi non ce ne sono).

## Per anno
| Anno | vigneti | con meteo proprio | km mediana | km 90° perc. | oltre 20 km | punti meteo | giorni Tmax (mediana) | pioggia per fonte |
|---|---|---|---|---|---|---|---|---|
| 2013 | 516 | 15 | 6,8 | 12,0 | 20 | 307 | 365 | solo MeteoBlue |
| 2016 | 1.598 | 40 | 7,7 | 15,1 | 55 | 307 | 366 | solo MeteoBlue |
| 2017 | 2.872 | 57 | 7,9 | 17,0 | 178 | 307 | 365 | solo MeteoBlue |
| 2018 | 2.792 | 62 | 7,8 | 17,0 | 128 | 307 | 365 | solo MeteoBlue |
| 2019 | 3.043 | 70 | 7,5 | 16,4 | 128 | 307 | 365 | solo MeteoBlue |
| 2020 | 3.253 | 111 | 1,8 | 9,2 | 76 | 389 | 366 | ECMWF |
| 2021 | 2.618 | 146 | 0,9 | 19,2 | 253 | 449 | 365 | ECMWF |
| 2022 | 2.561 | 155 | 0,8 | 11,5 | 127 | 469 | 365 | ECMWF |
| 2023 | 2.663 | 171 | 0,7 | 7,6 | 120 | 511 | 365 | ECMWF (+ 1 stazione privata) |
| 2024 | 2.703 | 185 | 0,8 | 10,3 | 187 | 540 | 366 | ECMWF (+ 1 stazione privata) |
| 2025 | 2.294 | 201 | 0,5 | 9,0 | 88 | 568 | 365 | ECMWF fino al 31/03, poi MeteoBlue |
| 2026 | 2.104 | 178 | 0,6 | 9,1 | 98 | 571 | 342 (al 09/12) | ECMWF fino al 05/08, stazioni pubbliche e private, MeteoBlue |
(2014-2015: 42 e 134 vigneti, punto a 8-9 km.)

## Cosa vuol dire per il modello
- **Temperature e pioggia ci sono tutti i giorni** per il punto assegnato: il problema non sono i buchi ma la **distanza** e la
  **fonte**.
- Fino al 2019 il punto è in mediana a **7-8 km** (solo 307 punti); dal 2020 sotto il km. Ogni anno 75-250 vigneti sono a più
  di 20 km, fino a 531 km (vigneti fuori Italia o isolati): da escludere o segnalare (colonna DistanzaKm).
- **Le temperature hanno una sola fonte** (MeteoBlue, task #458): non c'è modo di sapere se un giorno viene da stazione.
- **La pioggia cambia fonte negli anni**: solo MeteoBlue fino al 2019, ECMWF (ERA5) 2020 → 31/03/2025 e 01/01 → 05/08/2026, MeteoBlue
  in mezzo e dopo, dove non c'è stazione. Per un modello sulla pioggia serve una fonte omogenea: ERA5 per tutti gli anni (task #457).
- Nel 2026 le stazioni entrano per la pioggia (privata 45.664 giorni-vigneto, pubblica 77.632), non per la temperatura.
- 2025: l'ECMWF nello storico arriva solo al 31/03/2025 (545 punti); il resto del 2025 è MeteoBlue. Nel 2026 riparte dal
  01/01 fino al 05/08: c'è un buco ECMWF aprile-dicembre 2025.
