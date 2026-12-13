SELECT p.DataAsOf, p.IdVigneto, p.FaseBBCH, p.GiornoAnnoPrevisione, p.GiornoAnnoPrevisioneBasso, p.GiornoAnnoPrevisioneAlto,
  p.ErroreAssolutoStimatoP50Giorni, p.BBCHOsservatoUltimo, p.NumeroRilieviAnno, p.TipoSorgenteMeteo, p.DistanzaSorgenteMeteoKm
FROM dbo.ModelloPrevisioneIAFenologia p
WHERE p.AnnoAgricolo = 2026 AND p.FaseTargetGiaRaggiunta = 0 AND p.FaseBBCH IN (9, 65, 81, 85)
  AND p.IdVigneto IN (SELECT DISTINCT Vigneto_IdVigneto FROM dbo.Rilievo WHERE BBCH > 0 AND Vigneto_IdVigneto > 0 AND InizioRilievo >= '2013-01-01' AND InizioRilievo < '2027-01-01')
