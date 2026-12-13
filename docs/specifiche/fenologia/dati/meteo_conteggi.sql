SELECT IdVigneto, YEAR(Data) AS Anno, COUNT(*) AS Giorni,
  SUM(CASE WHEN TemperaturaMin IS NOT NULL AND NOT (TemperaturaMin = 0 AND TemperaturaMax = 0) THEN 1 ELSE 0 END) AS GiorniTmin,
  SUM(CASE WHEN TemperaturaMax IS NOT NULL AND NOT (TemperaturaMin = 0 AND TemperaturaMax = 0) THEN 1 ELSE 0 END) AS GiorniTmax,
  SUM(CASE WHEN Precipitazione IS NOT NULL THEN 1 ELSE 0 END) AS GiorniPioggia,
  SUM(CASE WHEN Precipitazione_Utente IS NOT NULL THEN 1 ELSE 0 END) AS P_Utente,
  SUM(CASE WHEN Precipitazione_StazioneMeteoPrivata IS NOT NULL THEN 1 ELSE 0 END) AS P_Privata,
  SUM(CASE WHEN Precipitazione_StazioneMeteoPubblica IS NOT NULL THEN 1 ELSE 0 END) AS P_Pubblica,
  SUM(CASE WHEN Precipitazione_ECMWF IS NOT NULL THEN 1 ELSE 0 END) AS P_ECMWF,
  SUM(CASE WHEN Precipitazione_MeteoBlue IS NOT NULL THEN 1 ELSE 0 END) AS P_MeteoBlue,
  AVG(CAST(Latitudine AS float)) AS Lat, AVG(CAST(Longitudine AS float)) AS Lon, 'storico' AS Tabella
FROM [4g_Storico].dbo.MeteoGiornaliero_Storico WHERE Data >= '2013-01-01' AND Previsione = 0
GROUP BY IdVigneto, YEAR(Data)
UNION ALL
SELECT IdVigneto, YEAR(Data), COUNT(*),
  SUM(CASE WHEN TemperaturaMin IS NOT NULL AND NOT (TemperaturaMin = 0 AND TemperaturaMax = 0) THEN 1 ELSE 0 END),
  SUM(CASE WHEN TemperaturaMax IS NOT NULL AND NOT (TemperaturaMin = 0 AND TemperaturaMax = 0) THEN 1 ELSE 0 END),
  SUM(CASE WHEN Precipitazione IS NOT NULL THEN 1 ELSE 0 END),
  SUM(CASE WHEN Precipitazione_Utente IS NOT NULL THEN 1 ELSE 0 END),
  SUM(CASE WHEN Precipitazione_StazioneMeteoPrivata IS NOT NULL THEN 1 ELSE 0 END),
  SUM(CASE WHEN Precipitazione_StazioneMeteoPubblica IS NOT NULL THEN 1 ELSE 0 END),
  SUM(CASE WHEN Precipitazione_ECMWF IS NOT NULL THEN 1 ELSE 0 END),
  SUM(CASE WHEN Precipitazione_MeteoBlue IS NOT NULL THEN 1 ELSE 0 END),
  AVG(CAST(Latitudine AS float)), AVG(CAST(Longitudine AS float)), 'corrente'
FROM dbo.MeteoGiornaliero WHERE Previsione = 0 GROUP BY IdVigneto, YEAR(Data)
