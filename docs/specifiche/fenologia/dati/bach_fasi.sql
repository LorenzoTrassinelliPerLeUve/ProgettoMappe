SELECT m.IdVigneto, YEAR(m.Data) AS Anno,
  MIN(CASE WHEN m.IdBBCH_UltimaSettimana >= 9 THEN m.Data END) AS Bach_9,
  MIN(CASE WHEN m.IdBBCH_UltimaSettimana >= 65 THEN m.Data END) AS Bach_65,
  MIN(CASE WHEN m.IdBBCH_UltimaSettimana >= 81 THEN m.Data END) AS Bach_81,
  MIN(CASE WHEN m.IdBBCH_UltimaSettimana >= 85 THEN m.Data END) AS Bach_85,
  MIN(CASE WHEN m.IdBBCH_UltimaSettimana >= 89 THEN m.Data END) AS Bach_89,
  SUM(CASE WHEN m.IdBBCH_RecuperatoDa = 'VIGNETO' THEN 1 ELSE 0 END) AS GiorniDaVigneto, COUNT(*) AS Giorni
FROM dbo.ModelloBBCH m
WHERE m.Data >= '2024-01-01' AND m.IdVigneto IN (SELECT DISTINCT Vigneto_IdVigneto FROM dbo.Rilievo WHERE BBCH > 0 AND Vigneto_IdVigneto > 0 AND InizioRilievo >= '2013-01-01' AND InizioRilievo < '2027-01-01')
GROUP BY m.IdVigneto, YEAR(m.Data)
