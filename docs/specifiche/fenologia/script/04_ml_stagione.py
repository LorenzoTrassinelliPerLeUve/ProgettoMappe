"""Fenologia, passo a (strategia 3c): gradient boosting «in stagione» che corregge la previsione con i rilievi (task #486).

Il giorno della previsione t0 si sa: l'ultimo BBCH osservato e quanti giorni ha il rilievo, quanto manca alla soglia
della fase, la somma termica GFV già accumulata e il suo rapporto con la soglia del vitigno, l'ultima fase già superata,
e le tre previsioni del passo 3c (GDD+ML, RILIEVO, PRECEDENTE) riportate a «giorni che mancano». Un LightGBM per fase
impara dai rilievi degli altri anni quanti giorni mancano davvero alla fase: previsione = t0 + giorni stimati.
Giorni di previsione: su una griglia fissa del calendario, ogni 7 giorni dal 1° marzo (1/3, 8/3, ...), negli
ultimi 90 giorni prima della fase e fino al giorno prima
della fase, solo se la fase non è ancora stata vista nei rilievi. A calendario e non a distanze fisse dalla data vera,
perché il modello non deve poter «indovinare» la distanza.
Prova: lascia-fuori-un-anno 2017-2026; errore per anticipo vero (1-7, 8-14, 15-30, 31-60, oltre 60 gg) per
GDD+ML, SCELTO (regola del passo 3c) e ML-STAGIONE; confronto con la IA 2026 nello stesso giorno.
Niente scritture sul database. Uscite in ../risultati/mls_*.
Uso (dalla cartella del lavoro): ~/progetti/analista/.venv/bin/python script/04_ml_stagione.py
"""

from pathlib import Path

import lightgbm as lgb
import numpy as np
import pandas as pd

CARTELLA = Path.home() / "progetti/lavori/2026-12-12-fenologia"
DATI, RIS = CARTELLA / "dati", CARTELLA / "risultati"
FASI = {"G09": 9, "F65": 65, "I81": 81, "M85": 85, "V89": 89}
ORDINE = list(FASI)
ANNI_PROVA = list(range(2017, 2027))
MAX_KM, BASE, INIZIO = 20, 0.0, 60
PASSO, FINESTRA = 7, 90
ETA_MAX, GAP_MAX, MIN_CASI, MIN_VITIGNO = 21, 10, 20, 10
TOP_VITIGNI = 60
FASCE = [(1, 7, "1-7 gg"), (8, 14, "8-14 gg"), (15, 30, "15-30 gg"), (31, 60, "31-60 gg"), (61, 400, "oltre 60 gg")]

# ------------------------------------------------------------------ dati
f = pd.read_csv(DATI / "fasi_vigneto_anno.csv", parse_dates=["DataRaggiunta", "DataPrimoDopo"])
f = f[(f["Emisfero"] == "nord") & f["Qualita"].isin(["buona", "media"]) & f["Fase"].isin(FASI)].copy()
f["Doy"] = f["GiornoAnno"].astype(int)
f["DoyNoto"] = f["DataPrimoDopo"].dt.dayofyear
cop = pd.read_csv(DATI / "copertura_meteo.csv")[["IdVigneto", "Anno", "IdPuntoMeteo", "DistanzaKm"]]
f = f.merge(cop, on=["IdVigneto", "Anno"], how="left")
f = f[f["IdPuntoMeteo"].notna() & (f["DistanzaKm"] <= MAX_KM)].copy()
f["IdPuntoMeteo"] = f["IdPuntoMeteo"].astype(int)
B = pd.read_csv(RIS / "gdd_previsioni_anticipo.csv.gz")
CORR = (B["GDD+ML"] - B["GDD"]).groupby([B["IdVigneto"], B["Anno"], B["Fase"]]).first().to_dict()  # parte ML del passo 3
REGOLE = pd.read_csv(RIS / "agg_regola_scelta_per_anno.csv").set_index(["Fase", "Situazione"])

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


def cum_oss(p, a):
    if (p, a) not in CUM:
        CUM[(p, a)] = np.nancumsum(INC[p][IA[a]])
    return CUM[(p, a)]


def clima(p, a):
    if (p, a) not in CLIMA:
        with np.errstate(all="ignore"):
            CLIMA[(p, a)] = np.nanmean(np.delete(INC[p], IA[a], axis=0), axis=0)
    return CLIMA[(p, a)]


def arrivo(p, a, da, t0, serve):
    if not np.isfinite(serve):
        return np.nan
    inc = np.where(np.arange(366) < t0, INC[p][IA[a]], clima(p, a))
    cum = np.nancumsum(inc[da:])
    j = np.searchsorted(cum, serve)
    return float(da + j + 1) if j < len(cum) else np.nan


f["S"] = [cum_oss(p, a)[d - 1] for p, a, d in zip(f["IdPuntoMeteo"], f["Anno"], f["Doy"])]

r = pd.read_csv(DATI / "rilievi_bbch.csv.gz", parse_dates=["Data"])
r = r[(r["Data"] <= "2026-12-13") & r["BBCH"].notna()]
r["Anno"], r["Doy"] = r["Data"].dt.year, r["Data"].dt.dayofyear
r = r.groupby(["IdVigneto", "Anno", "Doy"], as_index=False)["BBCH"].max().sort_values(["IdVigneto", "Anno", "Doy"])
r["BBCH"] = r.groupby(["IdVigneto", "Anno"])["BBCH"].cummax()
RIL = {k: (g["Doy"].to_numpy(), g["BBCH"].to_numpy()) for k, g in r.groupby(["IdVigneto", "Anno"])}
FASI_VA = {k: g.set_index("Fase")[["Doy", "DoyNoto"]].to_dict("index") for k, g in f.groupby(["IdVigneto", "Anno"])}

# coppie per le «somme che mancano» (come nel passo 3c)
c_ril, c_prec = [], []
for row in f.itertuples():
    cum = cum_oss(row.IdPuntoMeteo, row.Anno)
    k = (row.IdVigneto, row.Anno)
    if k in RIL:
        doys, bb = RIL[k]
        sel = (doys < row.Doy) & (bb < FASI[row.Fase])
        for dr, b in zip(doys[sel], bb[sel]):
            c_ril.append((row.Fase, row.Anno, int(b // 5 * 5), cum[row.Doy - 1] - cum[dr - 1]))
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
    ft = f[f["Anno"].isin(anni)]
    sg = ft.groupby("Fase")["S"].median()
    sv = ft.groupby(["Fase", "VitignoNormalizzato"])["S"].agg(["median", "size"])
    sv = sv[sv["size"] >= 5]["median"]
    return t1, t2, t3, sg, sv


def manca_ril(t1, fase, g):
    if fase not in t1.index.get_level_values(0):
        return np.nan
    t = t1.loc[fase]
    if g in t.index:
        return t.loc[g]
    v = t.index[np.argmin(np.abs(t.index - g))]
    return t.loc[v] if abs(v - g) <= 10 else np.nan


def caratteristiche(p, a, idv, fase, vitigno, t0, tab):
    """Tutto quello che si sa il giorno t0. None se la fase è già stata vista nei rilievi."""
    t1, t2, t3, sg, sv = tab
    soglia = sv.get((fase, vitigno), sg.get(fase, np.nan))
    cum_t0 = cum_oss(p, a)[t0 - 1]
    gdd = arrivo(p, a, 0, t0, soglia)
    x = {"t0": t0, "cum_t0": cum_t0, "cum_su_soglia": cum_t0 / soglia if soglia else np.nan,
         "gdd_mancano": gdd - t0, "gddml_mancano": gdd + CORR.get((idv, a, fase), 0.0) - t0,
         "bbch": np.nan, "eta_ril": np.nan, "gap": np.nan, "ril_mancano": np.nan, "n_ril": 0,
         "prec": -1, "eta_prec": np.nan, "prec_mancano": np.nan}
    vicino = False
    k = (idv, a)
    if k in RIL:
        doys, bb = RIL[k]
        sel = doys <= t0
        if sel.any():
            dr, b = doys[sel][-1], bb[sel][-1]
            if b >= FASI[fase]:
                return None
            x.update(bbch=b, eta_ril=t0 - dr, gap=FASI[fase] - b, n_ril=int(sel.sum()),
                     ril_mancano=arrivo(p, a, dr, t0, manca_ril(t1, fase, int(b // 5 * 5))) - t0)
            vicino = (t0 - dr <= ETA_MAX) and (FASI[fase] - b <= GAP_MAX)
    fa = FASI_VA.get(k, {})
    for prec in reversed(ORDINE[:ORDINE.index(fase)]):
        info = fa.get(prec)
        if info and np.isfinite(info["DoyNoto"]) and info["DoyNoto"] <= t0:
            serve = t3.get((fase, prec, vitigno), t2.get((fase, prec), np.nan))
            x.update(prec=ORDINE.index(prec), eta_prec=t0 - info["Doy"],
                     prec_mancano=arrivo(p, a, int(info["Doy"]), t0, serve) - t0)
            break
    x["situazione"] = "A" if vicino and np.isfinite(x["ril_mancano"]) else ("B" if np.isfinite(x["prec_mancano"]) else "C")
    return x


def scelto(x, fase, anno):
    metodo = REGOLE.loc[(fase, x["situazione"]), str(anno)] if (fase, x["situazione"]) in REGOLE.index else "GDD+ML"
    v = {"GDD+ML": x["gddml_mancano"], "RILIEVO": x["ril_mancano"], "PRECEDENTE": x["prec_mancano"]}[metodo]
    return v if np.isfinite(v) else x["gddml_mancano"]


# ------------------------------------------------------------------ righe a calendario per tutti gli anni (tabelle LOYO)
righe = []
for anno in ANNI_PROVA:
    tab = tabelle([a for a in ANNI if a != anno])
    for row in f[f["Anno"] == anno].itertuples():
        # griglia fissa sul calendario (1/3, 8/3, ...), uguale per tutti: i giorni che mancano non sono «a passo fisso»
        for t0 in range(INIZIO, row.Doy, PASSO):
            if t0 < row.Doy - FINESTRA:
                continue
            x = caratteristiche(row.IdPuntoMeteo, anno, row.IdVigneto, row.Fase, row.VitignoNormalizzato, t0, tab)
            if x is None:
                break
            x.update(IdVigneto=row.IdVigneto, Anno=anno, Fase=row.Fase, Vitigno=row.VitignoNormalizzato,
                     Lat=row.Latitudine, Quota=row.QuotaSLM, Km=row.DistanzaKm, Doy=row.Doy, Mancano=row.Doy - t0)
            x["scelto_mancano"] = scelto(x, row.Fase, anno)
            righe.append(x)
    print(anno, "righe", len(righe))
R = pd.DataFrame(righe)
NUM = ["t0", "cum_t0", "cum_su_soglia", "gdd_mancano", "gddml_mancano", "bbch", "eta_ril", "gap", "ril_mancano", "n_ril",
       "prec", "eta_prec", "prec_mancano", "scelto_mancano", "Lat", "Quota", "Km"]


def x_ml(d, tops):
    out = d[NUM].astype(float).copy()
    out["Vitigno"] = pd.Categorical(d["Vitigno"].where(d["Vitigno"].isin(tops), "ALTRO"), categories=list(tops) + ["ALTRO"])
    return out


MODELLI = {}
R["ml_mancano"] = np.nan
for fase in FASI:
    for anno in ANNI_PROVA:
        tr = R[(R["Fase"] == fase) & (R["Anno"] != anno)]
        te = (R["Fase"] == fase) & (R["Anno"] == anno)
        if te.sum() == 0:
            continue
        tops = tr["Vitigno"].value_counts().index[:TOP_VITIGNI]
        gbm = lgb.LGBMRegressor(n_estimators=500, learning_rate=0.03, num_leaves=31, min_child_samples=40,
                                subsample=0.8, subsample_freq=1, colsample_bytree=0.8, objective="l1", verbose=-1)
        gbm.fit(x_ml(tr, tops), tr["Mancano"])
        R.loc[te, "ml_mancano"] = gbm.predict(x_ml(R[te], tops))
        if anno == 2026:
            MODELLI[fase] = (gbm, tops)
    print(fase, "modelli fatti")
R["media_mancano"] = (R["ml_mancano"] + R["scelto_mancano"]) / 2      # media di ML in stagione e SCELTO (3c)
for c in ("gddml", "scelto", "ml", "media"):
    R[f"err_{c}"] = (R[f"{c}_mancano"] - R["Mancano"]).abs()
R["Fascia"] = pd.cut(R["Mancano"], [0, 7, 14, 30, 60, 400], labels=[n for _, _, n in FASCE])
R.to_csv(RIS / "mls_righe_calendario.csv.gz", index=False)

per_fascia = R.groupby(["Fase", "Fascia"], observed=True).agg(
    n=("Mancano", "size"), **{"GDD+ML": ("err_gddml", "mean"), "SCELTO (3c)": ("err_scelto", "mean"),
                              "ML in stagione": ("err_ml", "mean"), "MEDIA ML+SCELTO": ("err_media", "mean")}).round(2)
per_fascia["ML entro 7 gg (%)"] = R.assign(ok=R["err_ml"] <= 7).groupby(["Fase", "Fascia"], observed=True)["ok"].mean() \
    .mul(100).round(1)
per_fascia.to_csv(RIS / "mls_errore_per_fascia.csv")
top = R[R["Fase"] == "F65"]["Vitigno"].value_counts().index[:15]
per_vit = R[R["Vitigno"].isin(top) & (R["Mancano"] <= 30)].groupby(["Fase", "Vitigno"]).agg(
    n=("Mancano", "size"), SCELTO=("err_scelto", "mean"), ML=("err_ml", "mean")).round(2)
per_vit.to_csv(RIS / "mls_errore_per_vitigno_entro30.csv")

# ------------------------------------------------------------------ IA 2026, stesso giorno
tab26 = tabelle([a for a in ANNI if a != 2026])
ia = pd.read_csv(DATI / "ml_2026.csv.gz", parse_dates=["DataAsOf"])
mappa = {65: "F65", 81: "I81", 85: "M85"}
ia = ia[ia["FaseBBCH"].isin(mappa)].assign(Fase=lambda d: d["FaseBBCH"].map(mappa))
vere = f[f["Anno"] == 2026][["IdVigneto", "Fase", "DataRaggiunta", "Doy", "IdPuntoMeteo", "VitignoNormalizzato",
                             "Latitudine", "QuotaSLM", "DistanzaKm"]]
ia = ia.merge(vere, on=["IdVigneto", "Fase"])
ia["Anticipo"] = (ia["DataRaggiunta"] - ia["DataAsOf"]).dt.days
righe, tutte_ia = [], []
for fase in mappa.values():
    gbm, tops = MODELLI[fase]
    for a, b, nome in FASCE:
        s = ia[(ia["Fase"] == fase) & ia["Anticipo"].between(a, b)].sort_values("DataAsOf").groupby("IdVigneto").tail(1)
        xs, keep = [], []
        for row in s.itertuples():
            t0 = row.DataAsOf.dayofyear
            x = caratteristiche(row.IdPuntoMeteo, 2026, row.IdVigneto, fase, row.VitignoNormalizzato, t0, tab26)
            if x is None:
                continue
            x.update(Vitigno=row.VitignoNormalizzato, Lat=row.Latitudine, Quota=row.QuotaSLM, Km=row.DistanzaKm)
            x["scelto_mancano"] = scelto(x, fase, 2026)
            xs.append(x)
            keep.append(row.Index)
        if len(xs) < 10:
            continue
        X = pd.DataFrame(xs)
        s = s.loc[keep].assign(ML=X["t0"].values + gbm.predict(x_ml(X, tops)),
                               SCELTO=X["t0"].values + X["scelto_mancano"].values)
        s["MEDIA"] = (s["ML"] + s["SCELTO"]) / 2
        tutte_ia.append(s.assign(Fascia=nome)[["IdVigneto", "Fase", "Fascia", "DataAsOf", "Doy", "GiornoAnnoPrevisione",
                                               "SCELTO", "ML", "MEDIA"]])
        righe.append({"Fase": fase, "Anticipo IA": nome, "n": len(s),
                      "MAE IA": (s["GiornoAnnoPrevisione"] - s["Doy"]).abs().mean(),
                      "MAE SCELTO (3c)": (s["SCELTO"] - s["Doy"]).abs().mean(),
                      "MAE ML in stagione": (s["ML"] - s["Doy"]).abs().mean(),
                      "MAE MEDIA ML+SCELTO": (s["MEDIA"] - s["Doy"]).abs().mean(),
                      "Distorsione IA": (s["GiornoAnnoPrevisione"] - s["Doy"]).mean(),
                      "Distorsione ML": (s["ML"] - s["Doy"]).mean()})
conf = pd.DataFrame(righe).round(2)
conf.to_csv(RIS / "mls_confronto_IA_2026.csv", index=False)
pd.concat(tutte_ia).to_csv(RIS / "mls_previsioni_giorni_IA_2026.csv.gz", index=False)
imp = pd.Series(MODELLI["I81"][0].feature_importances_, index=NUM + ["Vitigno"]).sort_values(ascending=False)
imp.to_csv(RIS / "mls_importanza_invaiatura.csv")

print(per_fascia.to_string())
print(conf.to_string())
print(imp.head(10).to_string())
