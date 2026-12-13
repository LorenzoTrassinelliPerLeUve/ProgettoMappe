SELECT r.Vigneto_IdVigneto AS IdVigneto, r.IdSubVigneto, r.TipoRilievo_idTipoRilievo AS IdTipoRilievo,
  CAST(CASE WHEN r.BBCH = 89 AND r.DataDiVendemmia IS NOT NULL THEN r.DataDiVendemmia ELSE r.InizioRilievo END AS date) AS Data,
  CAST(r.BBCH AS int) AS BBCH, r.IdUtente
FROM dbo.Rilievo r
WHERE r.BBCH > 0 AND r.Vigneto_IdVigneto > 0 AND r.InizioRilievo >= '2013-01-01' AND r.InizioRilievo < '2027-01-01'
