using ProgettoMappe.Contracts;

namespace ProgettoMappe.Web.ReportFineStagione2;

/// <summary>
/// I vigneti esclusi dal report dal consulente (scheda Conferma della pagina di controllo, prototipo v15 di Giovanni, task #513;
/// parametro <c>ESCLUSO_REPORT</c> dell'archivio): si tolgono da **tutti** i dati del report prima di fare le slide, così non
/// compaiono in nessun grafico, nell'indice e nei conteggi, e le medie aziendali si ricalcolano senza di loro. Restano nel 4g e nella
/// pagina di controllo. Il meteo resta com'è (è dell'azienda, non dei vigneti del report).
/// </summary>
public static class EsclusiReport2
{
    public static ReportFineStagione2.DatiCaricati Togli(ReportFineStagione2.DatiCaricati c, IReadOnlyCollection<int> esclusi)
    {
        if (esclusi.Count == 0)
            return c;
        var fuori = esclusi.ToHashSet();
        bool Tiene(int id) => !fuori.Contains(id);
        var campo = c.Dati.Campo is { } x ? x with
        {
            Superfici = x.Superfici.Where(s => Tiene(s.Key)).ToDictionary(s => s.Key, s => s.Value),
            Suolo = x.Suolo.Where(s => Tiene(s.IdVigneto)).ToList(),
            ScottatureVista = x.ScottatureVista.Where(s => Tiene(s.IdVigneto)).ToList(),
            ScottatureRilievi = x.ScottatureRilievi.Where(s => Tiene(s.IdVigneto)).ToList(),
            Vigoria = x.Vigoria.Where(v => Tiene(v.IdVigneto)).ToList(),
            Vigneti = x.Vigneti.Where(v => Tiene(v.IdVigneto)).ToList(),
            Produzione = x.Produzione.Where(p => Tiene(p.IdVigneto)).ToList(),
            Rilievi = x.Rilievi?.Where(r => Tiene(r.IdVigneto)).ToList(),
            Collezione = x.Collezione?.Where(r => Tiene(r.IdVigneto)).ToList(),
            Parametri = x.Parametri?.Where(p => Tiene(p.IdVigneto)).ToList(),
            Sanita = x.Sanita is { } s ? s with
            {
                Conteggi = s.Conteggi.Where(k => k.IdVigneto is not { } id || Tiene(id)).ToList(),
                Fasi = s.Fasi.Where(f => Tiene(f.IdVigneto)).ToList(),
            } : null,
        } : null;
        var indice = c.Dati.Indice is { } i ? i with
        {
            Vigneti = i.Vigneti.Where(v => Tiene(v.Id)).ToList(),
            Sottovigneti = i.Sottovigneti.Where(v => Tiene(v.IdVigneto)).ToList(),
            Righe = i.Righe.Where(r => Tiene(r.IdVigneto)).ToList(),
        } : null;
        if (indice is not null)
            indice = indice with
            {
                Vigne = indice.Vigne.Where(g => indice.Vigneti.Any(v => v.IdVigna == g.Id)).ToList(),
                Vitigni = indice.Vitigni.Where(t => indice.Vigneti.Any(v => v.IdVitigno == t.Id)).ToList(),
            };
        var difesa = c.Difesa is { } d ? d with
        {
            Trattamenti = d.Trattamenti.Where(t => Tiene(t.IdVigneto)).ToList(),
            Rame = d.Rame.Where(r => Tiene(r.IdVigneto)).ToList(),
        } : null;
        return c with
        {
            Dati = c.Dati with { Campo = campo, Indice = indice },
            Censimenti = c.Censimenti?.Where(e => Tiene(e.IdVigneto)).ToList(),
            Difesa = difesa,
        };
    }
}
