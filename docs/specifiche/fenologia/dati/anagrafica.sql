SELECT v.IdVigneto, g.Ente_IdEnte AS IdEnte, v.Vitigno_idVitigno AS IdVitigno, v.Latitudine, v.Longitudine,
  v.QuotaSLM, v.AnnoImpianto, CAST(v.Estirpo AS int) AS Estirpo, CAST(v.ElaboraMeteo AS int) AS ElaboraMeteo,
  CASE WHEN EXISTS (SELECT 1 FROM dbo.Componente c WHERE c.Ente_IdEnte = g.Ente_IdEnte AND c.StatoEntita = 1
                    AND c.Gruppo_IdGruppo IN (1, 3, 4)) THEN 1 ELSE 0 END AS Consulenza
FROM dbo.Vigneto v JOIN dbo.Vigna g ON g.IdVigna = v.Vigna_IdVigna
WHERE v.IdVigneto IN (SELECT DISTINCT Vigneto_IdVigneto FROM dbo.Rilievo WHERE BBCH > 0 AND Vigneto_IdVigneto > 0 AND InizioRilievo >= '2013-01-01' AND InizioRilievo < '2027-01-01') OR v.ElaboraMeteo = 1
