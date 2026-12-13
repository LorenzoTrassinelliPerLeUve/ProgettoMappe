"""Fenologia in Mappe (task #487): allena i modelli finali e scrive il pacchetto che Mappe legge ogni notte.

Gira dove girano gli script dell'analista (stessi dati del lavoro, stesso ambiente Python con lightgbm), una volta
all'anno a stagione finita, DOPO script/02_modelli_gdd.py e script/04_ml_stagione.py (usa le loro uscite):
    ~/progetti/analista/.venv/bin/python esporta_modello.py [--lavoro CARTELLA] [--uscita modello-fenologia.json]

Mappe non allena niente: legge il pacchetto (C#, `Infrastructure/Fenologia/PacchettoFenologia`) e fa solo la previsione.
Cosa c'è nel pacchetto (formato in docs/specifiche/fenologia/MAPPE.md):
  - per fase: soglie GFV (globale e per vitigno), somme che mancano (dal rilievo, dalla fase precedente), regola SCELTO
    per situazione (A/B/C, colonna dell'ultimo anno), modello del residuo (passo 3) e modello «ML in stagione»
    (passo a) come alberi di LightGBM (`dump_model`), forbice per fascia (80° percentile dell'errore del ML, prova
    lascia-fuori-un-anno);
  - media del giorno della fase per anno (serve all'«anticipo dell'anno prima»);
  - climatologia per punto meteo: media per giorno dell'anno di incrementi GFV, Tmed e pioggia;
  - vitigni: nome nel DB → nome normalizzato;
  - esempi (caratteristiche → previsione di LightGBM) per controllare in C# che gli alberi si leggano giusti.
Allenamento finale: stessi iperparametri degli script, su tutti gli anni (residuo: tutte le fasi datate; ML in
stagione: tutte le righe a calendario di 04, `risultati/mls_righe_calendario.csv.gz`).
"""

import argparse
import json
from datetime import datetime
from pathlib import Path

import lightgbm as lgb
import numpy as np
import pandas as pd

FASI = {"G09": 9, "F65": 65, "I81": 81, "M85": 85, "V89": 89}
ORDINE = list(FASI)
MAX_KM, BASE, INIZIO = 20, 0.0, 60
MIN_CASI, MIN_VITIGNO, MIN_SOGLIA = 20, 10, 5
TOP_VITIGNI = 60
NUM_RESIDUO = ["Latitudine", "Longitudine", "QuotaSLM", "Eta", "DistanzaKm", "Tmed_genfeb", "Pioggia_novmar",
               "AnomaliaAnnoPrima"]
NUM_STAGIONE = ["t0", "cum_t0", "cum_su_soglia", "gdd_mancano", "gddml_mancano", "bbch", "eta_ril", "gap", "ril_mancano",
                "n_ril", "prec", "eta_prec", "prec_mancano", "scelto_mancano", "Lat", "Quota", "Km"]
FASCE = [(1, 7), (8, 14), (15, 30), (31, 60), (61, 400)]

arg = argparse.ArgumentParser()
arg.add_argument("--lavoro", default=str(Path.home() / "progetti/lavori/2026-12-12-fenologia"))
arg.add_argument("--uscita", default="modello-fenologia.json")
arg = arg.parse_args()
DATI, RIS = Path(arg.lavoro) / "dati", Path(arg.lavoro) / "risultati"

# ------------------------------------------------------------------ fasi (come 02)
f = pd.read_csv(DATI / "fasi_vigneto_anno.csv", parse_dates=["DataRaggiunta", "DataPrimoDopo"])
vitigni = f.dropna(subset=["Vitigno", "VitignoNormalizzato"]).groupby("Vitigno")["VitignoNormalizzato"].first()
f = f[(f["Emisfero"] == "nord") & f["Qualita"].isin(["buona", "media"]) & f["Fase"].isin(FASI)].copy()
f["Doy"] = f["GiornoAnno"].astype(int)
cop = pd.read_csv(DATI / "copertura_meteo.csv")[["IdVigneto", "Anno", "IdPuntoMeteo", "DistanzaKm"]]
f = f.merge(cop, on=["IdVigneto", "Anno"], how="left")
an = pd.read_csv(DATI / "anagrafica.csv.gz")[["IdVigneto", "AnnoImpianto"]]
f = f.merge(an, on="IdVigneto", how="left")
f["Eta"] = (f["Anno"] - f["AnnoImpianto"]).where(lambda e: (e >= 0) & (e < 150))
f = f[f["IdPuntoMeteo"].notna() & (f["DistanzaKm"] <= MAX_KM)].copy()
f["IdPuntoMeteo"] = f["IdPuntoMeteo"].astype(int)

# ------------------------------------------------------------------ meteo per punto (come 02 e 04)
m = pd.read_csv(DATI / "meteo_giornaliero_punti.csv.gz", usecols=["IdPuntoMeteo", "Data", "Tmin", "Tmax", "Tmed", "Pioggia"],
                parse_dates=["Data"])
m["Tmed"] = m["Tmed"].fillna((m["Tmin"] + m["Tmax"]) / 2)
ANNO_MAX = int(m["Data"].dt.year.max())
ANNI = list(range(2012, ANNO_MAX + 1))
IA = {a: i for i, a in enumerate(ANNI)}
TMED, PIOG, INC = {}, {}, {}
for punto, d in m.groupby("IdPuntoMeteo"):
    d = d.set_index("Data").sort_index()
    giorni = pd.date_range("2012-01-01", f"{ANNO_MAX}-12-31")
    t = d["Tmed"].reindex(giorni).interpolate(limit=10, limit_area="inside")
    t = t.fillna(t.groupby(t.index.dayofyear).transform("mean"))
    p = d["Pioggia"].reindex(giorni)
    mt, mp = np.full((len(ANNI), 366), np.nan), np.full((len(ANNI), 366), np.nan)
    for i, a in enumerate(ANNI):
        ta, pa = t[str(a)], p[str(a)]
        mt[i, :len(ta)], mp[i, :len(pa)] = ta.values, pa.values
    inc = np.clip(mt - BASE, 0, None)
    inc[:, :INIZIO - 1] = 0
    TMED[punto], PIOG[punto], INC[punto] = mt, mp, inc


def cum(p, a):
    return np.nancumsum(INC[p][IA[a]])


f["S"] = [cum(p, a)[d - 1] for p, a, d in zip(f["IdPuntoMeteo"], f["Anno"], f["Doy"])]
f["Tmed_genfeb"] = [np.nanmean(TMED[p][IA[a], :59]) for p, a in zip(f["IdPuntoMeteo"], f["Anno"])]
f["Pioggia_novmar"] = [np.nansum(PIOG[p][IA[a - 1], 304:]) + np.nansum(PIOG[p][IA[a], :90]) if a - 1 in IA else np.nan
                       for p, a in zip(f["IdPuntoMeteo"], f["Anno"])]
media_fase_anno = f.groupby(["Fase", "Anno"])["Doy"].mean()
f["Anomalia"] = f["Doy"] - f.groupby(["Fase", "Anno"])["Doy"].transform("mean")
prec = f[["IdVigneto", "Fase", "Anno", "Anomalia"]].assign(Anno=lambda d: d["Anno"] + 1) \
    .rename(columns={"Anomalia": "AnomaliaAnnoPrima"})
f = f.merge(prec, on=["IdVigneto", "Fase", "Anno"], how="left")


def cat(serie, tops):
    return pd.Categorical(serie.where(serie.isin(tops), "ALTRO"), categories=list(tops) + ["ALTRO"])


def alberi(gbm, tops, X, n_esempi=25):
    dump = gbm.booster_.dump_model()
    esempi = X.sample(min(n_esempi, len(X)), random_state=1)
    pred = gbm.predict(esempi)
    righe = []
    for (_, r), y in zip(esempi.iterrows(), pred):
        v = [None if pd.isna(x) else float(x) for x in r.drop("Vitigno")]
        righe.append({"valori": v, "vitigno": str(r["Vitigno"]), "previsione": float(y)})
    return {"caratteristiche": dump["feature_names"], "vitigni": list(map(str, tops)),
            "alberi": [t["tree_structure"] for t in dump["tree_info"]], "esempi": righe}


# ------------------------------------------------------------------ righe a calendario di 04 (per il ML in stagione)
R = pd.read_csv(RIS / "mls_righe_calendario.csv.gz")
REGOLE = pd.read_csv(RIS / "agg_regola_scelta_per_anno.csv").set_index(["Fase", "Situazione"])
ultimo_anno = REGOLE.columns[-1]

# ------------------------------------------------------------------ somme che mancano (come 04, tutti gli anni)
r = pd.read_csv(DATI / "rilievi_bbch.csv.gz", parse_dates=["Data"])
r = r[r["BBCH"].notna()]
r["Anno"], r["Doy"] = r["Data"].dt.year, r["Data"].dt.dayofyear
r = r.groupby(["IdVigneto", "Anno", "Doy"], as_index=False)["BBCH"].max().sort_values(["IdVigneto", "Anno", "Doy"])
r["BBCH"] = r.groupby(["IdVigneto", "Anno"])["BBCH"].cummax()
RIL = {k: (g["Doy"].to_numpy(), g["BBCH"].to_numpy()) for k, g in r.groupby(["IdVigneto", "Anno"])}
FASI_VA = {k: g.set_index("Fase")["Doy"].to_dict() for k, g in f.groupby(["IdVigneto", "Anno"])}
c_ril, c_prec = [], []
for row in f.itertuples():
    c = cum(row.IdPuntoMeteo, row.Anno)
    k = (row.IdVigneto, row.Anno)
    if k in RIL:
        doys, bb = RIL[k]
        sel = (doys < row.Doy) & (bb < FASI[row.Fase])
        for dr, b in zip(doys[sel], bb[sel]):
            c_ril.append((row.Fase, int(b // 5 * 5), c[row.Doy - 1] - c[dr - 1]))
    for p in ORDINE[:ORDINE.index(row.Fase)]:
        if p in FASI_VA.get(k, {}):
            c_prec.append((row.Fase, p, row.VitignoNormalizzato, c[row.Doy - 1] - c[FASI_VA[k][p] - 1]))
c_ril = pd.DataFrame(c_ril, columns=["Fase", "Gruppo", "Manca"])
c_prec = pd.DataFrame(c_prec, columns=["Fase", "Prec", "Vitigno", "Manca"])

pacchetto = {"versione": 1, "creatoIl": datetime.now().isoformat(timespec="minutes"),
             "anni": [int(f["Anno"].min()), int(f["Anno"].max())], "baseGfv": BASE, "inizioGfv": INIZIO,
             "maxKm": MAX_KM, "etaRilievoMax": 21, "gapMax": 10, "fasi": {},
             "mediaFaseAnno": {f"{fa}|{a}": round(float(v), 3) for (fa, a), v in media_fase_anno.items()},
             "vitigni": {str(k): str(v) for k, v in vitigni.items()}, "punti": {}}

for fase, bbch in FASI.items():
    d = f[f["Fase"] == fase].copy()
    sg = float(d["S"].median())
    sv = d.groupby("VitignoNormalizzato")["S"].agg(["median", "size"])
    sv = sv[sv["size"] >= MIN_SOGLIA]["median"]
    # residuo del passo 3 (GFV), su tutti gli anni
    d["P"] = [np.searchsorted(cum(p, a), sv.get(v, sg)) + 1.0 for p, a, v in
              zip(d["IdPuntoMeteo"], d["Anno"], d["VitignoNormalizzato"])]
    d.loc[d["P"] > 366, "P"] = np.nan
    ok = d["P"].notna()
    tops = d["VitignoNormalizzato"].value_counts().index[:TOP_VITIGNI]
    X = d.loc[ok, NUM_RESIDUO].astype(float).assign(Vitigno=cat(d.loc[ok, "VitignoNormalizzato"], tops))
    res = lgb.LGBMRegressor(n_estimators=300, learning_rate=0.03, num_leaves=15, min_child_samples=30,
                            subsample=0.8, subsample_freq=1, colsample_bytree=0.9, verbose=-1)
    res.fit(X, (d["Doy"] - d["P"])[ok])
    # ML in stagione (passo a), su tutte le righe a calendario
    rf = R[R["Fase"] == fase]
    tops2 = rf["Vitigno"].value_counts().index[:TOP_VITIGNI]
    X2 = rf[NUM_STAGIONE].astype(float).assign(Vitigno=cat(rf["Vitigno"], tops2))
    ml = lgb.LGBMRegressor(n_estimators=500, learning_rate=0.03, num_leaves=31, min_child_samples=40,
                           subsample=0.8, subsample_freq=1, colsample_bytree=0.8, objective="l1", verbose=-1)
    ml.fit(X2, rf["Mancano"])
    forbice = []
    for a, b in FASCE:
        e = (rf["ml_mancano"] - rf["Mancano"]).abs()[rf["Mancano"].between(a, b)]
        forbice.append({"da": a, "a": b, "giorni": round(float(e.quantile(0.8)), 1) if len(e) else None,
                        "errore": round(float(e.mean()), 2) if len(e) else None, "n": int(len(e))})
    t1 = c_ril[c_ril["Fase"] == fase].groupby("Gruppo")["Manca"].agg(["median", "size"])
    t1 = t1[t1["size"] >= MIN_CASI]["median"]
    cp = c_prec[c_prec["Fase"] == fase]
    t2 = cp.groupby("Prec")["Manca"].median()
    t3 = cp.groupby(["Prec", "Vitigno"])["Manca"].agg(["median", "size"])
    t3 = t3[t3["size"] >= MIN_VITIGNO]["median"]
    regole = {s: REGOLE.loc[(fase, s), ultimo_anno] for s in "ABC" if (fase, s) in REGOLE.index}
    pacchetto["fasi"][fase] = {
        "bbch": bbch, "sogliaGlobale": sg, "sogliaVitigno": {str(k): float(v) for k, v in sv.items()},
        "mancaRilievo": {str(int(k)): float(v) for k, v in t1.items()},
        "mancaPrecedente": {str(k): float(v) for k, v in t2.items()},
        "mancaPrecedenteVitigno": {f"{p}|{v}": float(x) for (p, v), x in t3.items()},
        "regole": regole, "residuo": alberi(res, tops, X), "stagione": alberi(ml, tops2, X2), "forbice": forbice}
    print(fase, "fatto")

with np.errstate(all="ignore"):
    for p in INC:
        pacchetto["punti"][str(p)] = {k: [None if not np.isfinite(x) else round(float(x), 2) for x in np.nanmean(v, axis=0)]
                                      for k, v in (("gfv", INC[p]), ("tmed", TMED[p]), ("pioggia", PIOG[p]))}
Path(arg.uscita).write_text(json.dumps(pacchetto, ensure_ascii=False), encoding="utf-8")
print("scritto", arg.uscita, len(pacchetto["punti"]), "punti")
