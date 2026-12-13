"""Fenologia, passo 3c: previsione aggiornata in stagione con l'ultimo rilievo fenologico (task #483).

Tre modi di prevedere la data di una fase il giorno t0, tutti con la somma termica GFV (base 0 °C dal 60° giorno, il
modello che ha vinto nel passo 3): meteo vero fino a t0, poi la media degli altri anni dello stesso punto.
  GDD+ML       la previsione del passo 3 (prova B), senza rilievi dell'anno;
  RILIEVO      dall'ultimo rilievo prima di t0: quanta somma termica manca dal suo BBCH (a gruppi di 5) alla fase;
  PRECEDENTE   dall'ultima fase già superata quest'anno e già confermata da un rilievo prima di t0 (es. fioritura →
               invaiatura): somma termica fra le due fasi, per vitigno se ci sono almeno 10 casi.
Quale usare si decide con ciò che si sa il giorno t0:
  A  rilievo recente (≤ 21 giorni) e vicino alla soglia (al massimo 10 punti BBCH sotto);
  B  c'è una fase precedente confermata;
  C  niente dei due.
Per ogni fase e situazione si sceglie il metodo con l'errore più basso negli ANNI DI ALLENAMENTO (lascia-fuori-un-anno):
è la previsione SCELTA. Le somme che mancano si calcolano anche loro solo sugli anni di allenamento.
Prove: per giorni di anticipo (7-75) come nella prova B del passo 3; confronto con la IA 2026 facendo la nostra
previsione nello stesso giorno della IA. Niente scritture sul database. Uscite in ../risultati/agg_*.
Uso (dalla cartella del lavoro): ~/progetti/analista/.venv/bin/python script/03_aggiornamento_rilievo.py
"""

from pathlib import Path

import numpy as np
import pandas as pd

CARTELLA = Path.home() / "progetti/lavori/2026-12-12-fenologia"
DATI, RIS = CARTELLA / "dati", CARTELLA / "risultati"
FASI = {"G09": 9, "F65": 65, "I81": 81, "M85": 85, "V89": 89}
ORDINE = list(FASI)
ANNI_PROVA = list(range(2017, 2027))
ANTICIPI = [7, 14, 30, 45, 75]
MAX_KM, BASE, INIZIO = 20, 0.0, 60
ETA_MAX, GAP_MAX = 21, 10                   # situazione A: rilievo di al massimo 21 giorni e 10 punti BBCH sotto
MIN_CASI, MIN_VITIGNO = 20, 10
METODI = ["GDD+ML", "RILIEVO", "PRECEDENTE"]

# ------------------------------------------------------------------ fasi, punti meteo, previsioni del passo 3
f = pd.read_csv(DATI / "fasi_vigneto_anno.csv", parse_dates=["DataRaggiunta", "DataPrimoDopo"])
f = f[(f["Emisfero"] == "nord") & f["Qualita"].isin(["buona", "media"]) & f["Fase"].isin(FASI)].copy()
f["Doy"] = f["GiornoAnno"].astype(int)
f["DoyNoto"] = f["DataPrimoDopo"].dt.dayofyear          # il giorno in cui un rilievo ha confermato la fase
cop = pd.read_csv(DATI / "copertura_meteo.csv")[["IdVigneto", "Anno", "IdPuntoMeteo", "DistanzaKm"]]
f = f.merge(cop, on=["IdVigneto", "Anno"], how="left")
f = f[f["IdPuntoMeteo"].notna() & (f["DistanzaKm"] <= MAX_KM)].copy()
f["IdPuntoMeteo"] = f["IdPuntoMeteo"].astype(int)
B = pd.read_csv(RIS / "gdd_previsioni_anticipo.csv.gz")[["IdVigneto", "Anno", "Fase", "Anticipo", "GDD+ML"]]
GDDML = B.set_index(["IdVigneto", "Anno", "Fase", "Anticipo"])["GDD+ML"]

# ------------------------------------------------------------------ meteo: incrementi GFV per punto, anni × 366
m = pd.read_csv(DATI / "meteo_giornaliero_punti.csv.gz", usecols=["IdPuntoMeteo", "Data", "Tmin", "Tmax", "Tmed"],
                parse_dates=["Data"])
m["Tmed"] = m["Tmed"].fillna((m["Tmin"] + m["Tmax"]) / 2)
ANNI = list(range(2012, 2027))
IA = {a: i for i, a in enumerate(ANNI)}
INC, CUM, CLIMA = {}, {}, {}
for punto, d in m.groupby("IdPuntoMeteo"):
    giorni = pd.date_range("2012-01-01", "2026-12-31")
    t = d.set_index("Data")["Tmed"].reindex(giorni).interpolate(limit=10, limit_area="inside")
    t = t.fillna(t.groupby(t.index.dayofyear).transform("mean"))
    mat = np.full((len(ANNI), 366), np.nan)
    for i, a in enumerate(ANNI):
        ta = t[str(a)]
        mat[i, :len(ta)] = np.clip(ta.values - BASE, 0, None)
    mat[:, :INIZIO - 1] = 0
    INC[punto] = mat


def cum_osservata(punto, anno):
    k = (punto, anno)
    if k not in CUM:
        CUM[k] = np.nancumsum(INC[punto][IA[anno]])
    return CUM[k]


def clima(punto, anno):
    k = (punto, anno)
    if k not in CLIMA:
        CLIMA[k] = np.nanmean(np.delete(INC[punto], IA[anno], axis=0), axis=0)
    return CLIMA[k]


def giorno_arrivo(punto, anno, da, t0, serve):
    """Primo giorno in cui la somma dal giorno dopo «da» raggiunge «serve»: meteo vero fino a t0, poi clima."""
    inc = np.where(np.arange(366) < t0, INC[punto][IA[anno]], clima(punto, anno))
    cum = np.nancumsum(inc[da:])
    j = np.searchsorted(cum, serve)
    return float(da + j + 1) if j < len(cum) and np.isfinite(serve) else np.nan


# ------------------------------------------------------------------ rilievi: BBCH massimo progressivo per vigneto e giorno
r = pd.read_csv(DATI / "rilievi_bbch.csv.gz", parse_dates=["Data"])
r = r[(r["Data"] <= "2026-12-13") & r["BBCH"].notna()]                   # c'è un rilievo datato 2027: escluso
r["Anno"], r["Doy"] = r["Data"].dt.year, r["Data"].dt.dayofyear
r = r.groupby(["IdVigneto", "Anno", "Doy"], as_index=False)["BBCH"].max().sort_values(["IdVigneto", "Anno", "Doy"])
r["BBCH"] = r.groupby(["IdVigneto", "Anno"])["BBCH"].cummax()
RIL = {k: (g["Doy"].to_numpy(), g["BBCH"].to_numpy()) for k, g in r.groupby(["IdVigneto", "Anno"])}
FASI_VA = {k: g.set_index("Fase")[["Doy", "DoyNoto"]].to_dict("index") for k, g in f.groupby(["IdVigneto", "Anno"])}


def gruppo(bbch):
    return int(bbch // 5 * 5)


# coppie di allenamento: (rilievo → fase) e (fase precedente → fase), con la somma termica fra le due
c_ril, c_prec = [], []
for row in f.itertuples():
    cum = cum_osservata(row.IdPuntoMeteo, row.Anno)
    k = (row.IdVigneto, row.Anno)
    if k in RIL:
        doys, bb = RIL[k]
        sel = (doys < row.Doy) & (bb < FASI[row.Fase])
        for dr, b in zip(doys[sel], bb[sel]):
            c_ril.append((row.Fase, row.Anno, gruppo(b), cum[row.Doy - 1] - cum[dr - 1]))
    for prec in ORDINE[:ORDINE.index(row.Fase)]:
        if prec in FASI_VA.get(k, {}):
            dp = FASI_VA[k][prec]["Doy"]
            c_prec.append((row.Fase, prec, row.VitignoNormalizzato, row.Anno, cum[row.Doy - 1] - cum[dp - 1]))
c_ril = pd.DataFrame(c_ril, columns=["Fase", "Anno", "Gruppo", "Manca"])
c_prec = pd.DataFrame(c_prec, columns=["Fase", "Prec", "Vitigno", "Anno", "Manca"])


def tabelle(anni):
    t1 = c_ril[c_ril["Anno"].isin(anni)].groupby(["Fase", "Gruppo"])["Manca"].agg(["median", "size"])
    t1 = t1[t1["size"] >= MIN_CASI]["median"]
    cp = c_prec[c_prec["Anno"].isin(anni)]
    t2 = cp.groupby(["Fase", "Prec"])["Manca"].median()
    t3 = cp.groupby(["Fase", "Prec", "Vitigno"])["Manca"].agg(["median", "size"])
    t3 = t3[t3["size"] >= MIN_VITIGNO]["median"]
    return t1, t2, t3


def manca_rilievo(t1, fase, g):
    if fase not in t1.index.get_level_values(0):
        return np.nan
    t = t1.loc[fase]
    if g in t.index:
        return t.loc[g]
    vicino = t.index[np.argmin(np.abs(t.index - g))]
    return t.loc[vicino] if abs(vicino - g) <= 10 else np.nan


def previsioni(punto, anno, idv, fase, vitigno, t0, tab):
    """Le previsioni RILIEVO e PRECEDENTE fatte il giorno t0, e la situazione (A, B, C) di quel giorno."""
    t1, t2, t3 = tab
    p_ril = p_prec = np.nan
    vicino = False
    k = (idv, anno)
    if k in RIL:
        doys, bb = RIL[k]
        sel = doys <= t0
        if sel.any():
            dr, b = doys[sel][-1], bb[sel][-1]
            if b >= FASI[fase]:
                return None                                   # la fase è già stata vista: non è più una previsione
            p_ril = giorno_arrivo(punto, anno, dr, t0, manca_rilievo(t1, fase, gruppo(b)))
            vicino = (t0 - dr <= ETA_MAX) and (FASI[fase] - b <= GAP_MAX)
    fasi_anno = FASI_VA.get(k, {})
    for prec in reversed(ORDINE[:ORDINE.index(fase)]):
        info = fasi_anno.get(prec)
        if info and np.isfinite(info["DoyNoto"]) and info["DoyNoto"] <= t0:
            serve = t3.get((fase, prec, vitigno), t2.get((fase, prec), np.nan))
            p_prec = giorno_arrivo(punto, anno, int(info["Doy"]), t0, serve)
            break
    situazione = "A" if vicino and np.isfinite(p_ril) else ("B" if np.isfinite(p_prec) else "C")
    return p_ril, p_prec, situazione


# ------------------------------------------------------------------ prova per anticipo, lascia-fuori-un-anno
righe = []
for anno in ANNI_PROVA:
    tab = tabelle([a for a in ANNI if a != anno])
    for row in f[f["Anno"] == anno].itertuples():
        for a in ANTICIPI:
            out = previsioni(row.IdPuntoMeteo, anno, row.IdVigneto, row.Fase, row.VitignoNormalizzato, row.Doy - a, tab)
            if out is None:
                continue
            righe.append((row.IdVigneto, anno, row.Fase, row.VitignoNormalizzato, row.Doy, a, *out))
    print(anno, "fatto")
P = pd.DataFrame(righe, columns=["IdVigneto", "Anno", "Fase", "VitignoNormalizzato", "Doy", "Anticipo",
                                 "RILIEVO", "PRECEDENTE", "Situazione"])
P = P.merge(B, on=["IdVigneto", "Anno", "Fase", "Anticipo"], how="left").dropna(subset=["GDD+ML"])
for c in ("RILIEVO", "PRECEDENTE"):
    P[c] = P[c].fillna(P["GDD+ML"])                          # dove il metodo non si può usare, resta GDD+ML


def scelta(train):
    """Per fase e situazione, il metodo con l'errore medio più basso negli anni di allenamento."""
    err = train.groupby(["Fase", "Situazione"]).apply(
        lambda g: pd.Series({mt: (g[mt] - g["Doy"]).abs().mean() for mt in METODI}), include_groups=False)
    return err.idxmin(axis=1)


P["SCELTO"], P["Metodo"] = np.nan, ""
regole = {}
for anno in ANNI_PROVA:
    regola = scelta(P[P["Anno"] != anno])
    regole[anno] = regola
    sel = P["Anno"] == anno
    metodo = [regola.get((fa, si), "GDD+ML") for fa, si in zip(P.loc[sel, "Fase"], P.loc[sel, "Situazione"])]
    P.loc[sel, "Metodo"] = metodo
    P.loc[sel, "SCELTO"] = [P.at[i, mt] for i, mt in zip(P.index[sel], metodo)]
P.to_csv(RIS / "agg_previsioni_anticipo.csv.gz", index=False)
pd.DataFrame(regole).to_csv(RIS / "agg_regola_scelta_per_anno.csv")


def mae(g, col):
    return (g[col] - g["Doy"]).abs().mean()


per_anticipo = P.groupby(["Fase", "Anticipo"]).apply(lambda g: pd.Series({
    "n": len(g), "Situazione A (%)": (g["Situazione"] == "A").mean() * 100,
    "Situazione B (%)": (g["Situazione"] == "B").mean() * 100,
    "GDD+ML": mae(g, "GDD+ML"), "SCELTO": mae(g, "SCELTO"),
    "SCELTO entro 7 gg (%)": ((g["SCELTO"] - g["Doy"]).abs() <= 7).mean() * 100}), include_groups=False).round(1)
per_anticipo.to_csv(RIS / "agg_errore_per_anticipo.csv")
per_situazione = P.groupby(["Fase", "Situazione"]).apply(lambda g: pd.Series(
    {"n": len(g)} | {mt: mae(g, mt) for mt in METODI}), include_groups=False).round(1)
per_situazione.to_csv(RIS / "agg_errore_per_situazione.csv")
top = P[P["Fase"] == "F65"]["VitignoNormalizzato"].value_counts().index[:15]
per_vit = P[P["VitignoNormalizzato"].isin(top) & (P["Anticipo"] == 14)].groupby(["Fase", "VitignoNormalizzato"]).apply(
    lambda g: pd.Series({"n": len(g), "GDD+ML": mae(g, "GDD+ML"), "SCELTO": mae(g, "SCELTO")}),
    include_groups=False).round(1)
per_vit.to_csv(RIS / "agg_errore_per_vitigno_14gg.csv")

# ------------------------------------------------------------------ IA 2026: la nostra previsione nello stesso giorno
tab26, regola26 = tabelle([a for a in ANNI if a != 2026]), regole[2026]
ia = pd.read_csv(DATI / "ml_2026.csv.gz", parse_dates=["DataAsOf"])
mappa = {65: "F65", 81: "I81", 85: "M85"}
ia = ia[ia["FaseBBCH"].isin(mappa)].assign(Fase=lambda d: d["FaseBBCH"].map(mappa))
vere = f[f["Anno"] == 2026][["IdVigneto", "Fase", "DataRaggiunta", "Doy", "IdPuntoMeteo", "VitignoNormalizzato"]]
ia = ia.merge(vere, on=["IdVigneto", "Fase"])
ia["Anticipo"] = (ia["DataRaggiunta"] - ia["DataAsOf"]).dt.days
fasce = [(1, 7, "1-7 gg", 7), (8, 14, "8-14 gg", 14), (15, 30, "15-30 gg", 30), (31, 60, "31-60 gg", 45),
         (61, 400, "oltre 60 gg", 75)]
righe = []
for fase in mappa.values():
    for a, b, nome, rif in fasce:
        s = ia[(ia["Fase"] == fase) & ia["Anticipo"].between(a, b)].sort_values("DataAsOf").groupby("IdVigneto").tail(1)
        nostro = []
        for row in s.itertuples():
            g_ml = GDDML.get((row.IdVigneto, 2026, fase, rif), np.nan)
            out = previsioni(row.IdPuntoMeteo, 2026, row.IdVigneto, fase, row.VitignoNormalizzato,
                             row.DataAsOf.dayofyear, tab26)
            if out is None:
                nostro.append(np.nan)
                continue
            p_ril, p_prec, sit = out
            scelte = {"GDD+ML": g_ml, "RILIEVO": p_ril, "PRECEDENTE": p_prec}
            v = scelte[regola26.get((fase, sit), "GDD+ML")]
            nostro.append(v if np.isfinite(v) else g_ml)
        s = s.assign(Nostro=nostro).dropna(subset=["Nostro"])
        if len(s) < 10:
            continue
        righe.append({"Fase": fase, "Anticipo IA": nome, "n": len(s),
                      "MAE IA": (s["GiornoAnnoPrevisione"] - s["Doy"]).abs().mean(),
                      "MAE nostro (SCELTO, stesso giorno)": (s["Nostro"] - s["Doy"]).abs().mean(),
                      "Distorsione IA": (s["GiornoAnnoPrevisione"] - s["Doy"]).mean(),
                      "Distorsione nostro": (s["Nostro"] - s["Doy"]).mean()})
conf = pd.DataFrame(righe).round(2)
conf.to_csv(RIS / "agg_confronto_IA_2026.csv", index=False)

print(per_anticipo.to_string())
print(per_situazione.to_string())
print(regola26.to_string())
print(conf.to_string())
