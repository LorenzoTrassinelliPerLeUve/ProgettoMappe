"""Fenologia, passo 3: somma termica per vitigno (GDD, GFV), gradient boosting sul residuo, lascia-fuori-un-anno.

Task #481. Dati (dba): ../dati/fasi_vigneto_anno.csv, copertura_meteo.csv (vigneto → punto meteo per anno),
meteo_giornaliero_punti.csv.gz (Tmin/Tmax/Tmed/pioggia per punto e giorno, 2012-2026), anagrafica, ml_2026 (IA).
Modelli per fase (G09, F65, I81, M85, V89):
  GDD5, GDD10  somma di max(0, Tmed − base) dal 1° gennaio; la fase arriva quando la somma passa la soglia del vitigno;
  GFV          Parker 2011: somma di Tmed (base 0 °C) dal 60° giorno dell'anno;
  GDD          la migliore delle tre, scelta ogni volta sugli anni di allenamento;
  GDD+ML       GDD più LightGBM sul residuo (luogo, quota, età, vitigno, distanza del punto meteo, Tmed gen-feb,
               pioggia nov-mar, anticipo/ritardo dello stesso vigneto l'anno prima).
Soglia del vitigno = mediana della somma alla data osservata negli anni di allenamento (≥ 5 date, altrimenti tutti).
Prova A, «meteo vero»: si usa il meteo osservato fino alla fase (il limite superiore della bravura).
Prova B, «come in campo»: alla data di previsione (7-75 giorni prima della fase vera) si usa il meteo osservato fino a
quel giorno e dopo la media degli altri anni dello stesso punto (climatologia); serve per il confronto con la IA 2026.
Niente scritture sul database. Uscite in ../risultati/.
Uso (dalla cartella del lavoro): ~/progetti/analista/.venv/bin/python script/02_modelli_gdd.py
"""

from pathlib import Path

import lightgbm as lgb
import numpy as np
import pandas as pd

CARTELLA = Path.home() / "progetti/lavori/2026-12-12-fenologia"
DATI, RIS = CARTELLA / "dati", CARTELLA / "risultati"
FASI = ["G09", "F65", "I81", "M85", "V89"]
ANNI_PROVA = list(range(2017, 2027))
MAX_KM = 20                                   # vigneti con il punto meteo più lontano: esclusi
MIN_VITIGNO = 5
TOP_VITIGNI = 60
CONFIG = {"GDD5": (5.0, 1), "GDD10": (10.0, 1), "GFV": (0.0, 60)}     # base °C, giorno di partenza
ANTICIPI = [7, 14, 30, 45, 75]

# ------------------------------------------------------------------ fasi
f = pd.read_csv(DATI / "fasi_vigneto_anno.csv", parse_dates=["DataRaggiunta"])
f = f[(f["Emisfero"] == "nord") & f["Qualita"].isin(["buona", "media"]) & f["Fase"].isin(FASI)].copy()
f["Doy"] = f["GiornoAnno"].astype(int)
cop = pd.read_csv(DATI / "copertura_meteo.csv")[["IdVigneto", "Anno", "IdPuntoMeteo", "DistanzaKm"]]
f = f.merge(cop, on=["IdVigneto", "Anno"], how="left")
an = pd.read_csv(DATI / "anagrafica.csv.gz")[["IdVigneto", "AnnoImpianto"]]
f = f.merge(an, on="IdVigneto", how="left")
f["Eta"] = (f["Anno"] - f["AnnoImpianto"]).where(lambda e: (e >= 0) & (e < 150))
esclusi = {"senza punto meteo": int(f["IdPuntoMeteo"].isna().sum()),
           f"punto oltre {MAX_KM} km": int((f["DistanzaKm"] > MAX_KM).sum())}
f = f[f["IdPuntoMeteo"].notna() & (f["DistanzaKm"] <= MAX_KM)].copy()
f["IdPuntoMeteo"] = f["IdPuntoMeteo"].astype(int)

# ------------------------------------------------------------------ meteo: una matrice anni × 366 giorni per punto
m = pd.read_csv(DATI / "meteo_giornaliero_punti.csv.gz", usecols=["IdPuntoMeteo", "Data", "Tmin", "Tmax", "Tmed", "Pioggia"],
                parse_dates=["Data"])
m["Tmed"] = m["Tmed"].fillna((m["Tmin"] + m["Tmax"]) / 2)
ANNI = list(range(2012, 2027))
TMED, PIOG = {}, {}
for punto, d in m.groupby("IdPuntoMeteo"):
    d = d.set_index("Data").sort_index()
    giorni = pd.date_range("2012-01-01", "2026-12-31")
    t = d["Tmed"].reindex(giorni).interpolate(limit=10, limit_area="inside")
    p = d["Pioggia"].reindex(giorni)
    clima = t.groupby(t.index.dayofyear).transform("mean")          # buchi lunghi: media del giorno nel punto
    t = t.fillna(clima)
    mt, mp = np.full((len(ANNI), 366), np.nan), np.full((len(ANNI), 366), np.nan)
    for i, a in enumerate(ANNI):
        ta, pa = t[str(a)], p[str(a)]
        mt[i, :len(ta)], mp[i, :len(pa)] = ta.values, pa.values
    TMED[punto], PIOG[punto] = mt, mp
IA = {a: i for i, a in enumerate(ANNI)}


def incrementi(punto, config):
    base, inizio = CONFIG[config]
    inc = np.clip(TMED[punto] - base, 0, None)
    inc[:, :inizio - 1] = 0
    return inc                                             # anni × 366, NaN dove il meteo manca del tutto


def somma(punto, anno, config):
    return np.nancumsum(incrementi(punto, config)[IA[anno]])


def giorno_soglia(cum, soglia):
    k = np.searchsorted(cum, soglia)                       # primo giorno con somma ≥ soglia (giorno = indice + 1)
    return float(k + 1) if k < 366 and np.isfinite(soglia) else np.nan


# somma termica alla data osservata, per ogni configurazione
for cfg in CONFIG:
    f[f"S_{cfg}"] = [somma(p, a, cfg)[d - 1] for p, a, d in zip(f["IdPuntoMeteo"], f["Anno"], f["Doy"])]

# ------------------------------------------------------------------ variabili per il gradient boosting
def media_periodo(mat, anno, da, a):
    return np.nanmean(mat[IA[anno], da - 1:a]) if anno in IA else np.nan


f["Tmed_genfeb"] = [media_periodo(TMED[p], a, 1, 59) for p, a in zip(f["IdPuntoMeteo"], f["Anno"])]
f["Pioggia_novmar"] = [np.nansum(PIOG[p][IA[a - 1], 304:]) + np.nansum(PIOG[p][IA[a], :90]) if a - 1 in IA else np.nan
                       for p, a in zip(f["IdPuntoMeteo"], f["Anno"])]
media_fase_anno = f.groupby(["Fase", "Anno"])["Doy"].transform("mean")
f["Anomalia"] = f["Doy"] - media_fase_anno
prec = f[["IdVigneto", "Fase", "Anno", "Anomalia"]].assign(Anno=lambda d: d["Anno"] + 1) \
    .rename(columns={"Anomalia": "AnomaliaAnnoPrima"})
f = f.merge(prec, on=["IdVigneto", "Fase", "Anno"], how="left")
NUM = ["Latitudine", "Longitudine", "QuotaSLM", "Eta", "DistanzaKm", "Tmed_genfeb", "Pioggia_novmar", "AnomaliaAnnoPrima"]


def soglie(train, cfg):
    glob = train[f"S_{cfg}"].median()
    per_v = train.groupby("VitignoNormalizzato")[f"S_{cfg}"].agg(["median", "size"])
    return glob, per_v[per_v["size"] >= MIN_VITIGNO]["median"]


def prevedi(righe, cfg, glob, per_v, cum_fn=None):
    s = righe["VitignoNormalizzato"].map(per_v).fillna(glob)
    out = []
    for (p, a, d), sg in zip(zip(righe["IdPuntoMeteo"], righe["Anno"], righe["Doy"]), s):
        cum = cum_fn(p, a, d) if cum_fn else somma(p, a, cfg)
        out.append(giorno_soglia(cum, sg))
    return np.array(out)


def x_ml(d, tops):
    out = d[NUM].astype(float).copy()
    out["Vitigno"] = pd.Categorical(d["VitignoNormalizzato"].where(d["VitignoNormalizzato"].isin(tops), "ALTRO"),
                                    categories=list(tops) + ["ALTRO"])
    return out


righe_a, righe_b = [], []
for fase in FASI:
    d = f[f["Fase"] == fase]
    for anno in ANNI_PROVA:
        train = d[d["Anno"] != anno].copy()
        test = d[d["Anno"] == anno].copy()
        if len(test) < 20:
            continue
        train.loc[train["Anno"] == anno + 1, "AnomaliaAnnoPrima"] = np.nan      # niente informazioni dall'anno di prova
        out = test[["IdVigneto", "Anno", "Fase", "VitignoNormalizzato", "Doy", "DistanzaKm"]].copy()
        mae_train = {}
        for cfg in CONFIG:
            glob, per_v = soglie(train, cfg)
            out[cfg] = prevedi(test, cfg, glob, per_v)
            p_tr = prevedi(train, cfg, glob, per_v)
            mae_train[cfg] = np.nanmean(np.abs(p_tr - train["Doy"].values))
            train[f"P_{cfg}"] = p_tr
        migliore = min(mae_train, key=mae_train.get)
        out["GDD"], out["Config"] = out[migliore], migliore
        # gradient boosting sul residuo della migliore
        tops = train["VitignoNormalizzato"].value_counts().index[:TOP_VITIGNI]
        ok = train[f"P_{migliore}"].notna()
        gbm = lgb.LGBMRegressor(n_estimators=300, learning_rate=0.03, num_leaves=15, min_child_samples=30,
                                subsample=0.8, subsample_freq=1, colsample_bytree=0.9, verbose=-1)
        gbm.fit(x_ml(train[ok], tops), (train["Doy"] - train[f"P_{migliore}"])[ok])
        corr = gbm.predict(x_ml(test, tops))
        out["GDD+ML"] = out["GDD"] + corr
        righe_a.append(out)

        # prova B: meteo vero fino alla data di previsione, poi climatologia degli altri anni
        glob, per_v = soglie(train, migliore)
        for anticipo in ANTICIPI:
            def cum_campo(p, a, doy_vero, anticipo=anticipo):
                inc = incrementi(p, migliore)
                altri = np.delete(inc, IA[a], axis=0)
                clima = np.nanmean(altri, axis=0)
                t0 = max(doy_vero - anticipo, 1)
                serie = np.where(np.arange(366) < t0, inc[IA[a]], clima)
                return np.nancumsum(serie)
            pb = prevedi(test, migliore, glob, per_v, cum_fn=cum_campo)
            b = out[["IdVigneto", "Anno", "Fase", "VitignoNormalizzato", "Doy"]].copy()
            b["Anticipo"], b["GDD"], b["GDD+ML"] = anticipo, pb, pb + corr
            righe_b.append(b)
        print(fase, anno, migliore, f"{len(test)} date")

A = pd.concat(righe_a, ignore_index=True)
B = pd.concat(righe_b, ignore_index=True)
base = pd.read_csv(RIS / "base_previsioni_loyo.csv.gz")[["IdVigneto", "Anno", "Fase", "M1", "M2"]]
A = A.merge(base, on=["IdVigneto", "Anno", "Fase"], how="left")
A.to_csv(RIS / "gdd_previsioni_loyo.csv.gz", index=False)
B.to_csv(RIS / "gdd_previsioni_anticipo.csv.gz", index=False)

MODELLI = ["M1", "M2", "GDD5", "GDD10", "GFV", "GDD", "GDD+ML"]


def misure(g, col):
    e = (g[col] - g["Doy"]).dropna()
    return pd.Series({"n": len(e), "MAE": e.abs().mean(), "Distorsione": e.mean(),
                      "Entro 5 gg": (e.abs() <= 5).mean(), "Entro 7 gg": (e.abs() <= 7).mean()})


per_fase = pd.concat({c: A.groupby("Fase").apply(misure, c, include_groups=False) for c in MODELLI}, names=["Modello"]) \
    .swaplevel().sort_index().round(2)
per_fase.to_csv(RIS / "gdd_errore_per_fase.csv")
per_anno = A.groupby(["Fase", "Anno"]).apply(lambda g: pd.Series({c: (g[c] - g["Doy"]).abs().mean() for c in MODELLI}
                                                                  | {"n": len(g)}), include_groups=False).round(2)
per_anno.to_csv(RIS / "gdd_errore_per_fase_anno.csv")
top = A[A["Fase"] == "F65"]["VitignoNormalizzato"].value_counts().index[:20]
per_vit = A[A["VitignoNormalizzato"].isin(top)].groupby(["Fase", "VitignoNormalizzato"]).apply(
    lambda g: pd.Series({c: (g[c] - g["Doy"]).abs().mean() for c in ("M2", "GDD", "GDD+ML")} | {"n": len(g)}),
    include_groups=False).round(2)
per_vit.to_csv(RIS / "gdd_errore_per_vitigno.csv")
per_anticipo = B.groupby(["Fase", "Anticipo"]).apply(
    lambda g: pd.Series({c: (g[c] - g["Doy"]).abs().mean() for c in ("GDD", "GDD+ML")} | {"n": len(g)}),
    include_groups=False).round(2)
per_anticipo.to_csv(RIS / "gdd_errore_per_anticipo.csv")
config = A.groupby(["Fase", "Anno"])["Config"].first().unstack()
config.to_csv(RIS / "gdd_configurazione_scelta.csv")

# ------------------------------------------------------------------ confronto con la IA 2026, a parità di anticipo
ia = pd.read_csv(DATI / "ml_2026.csv.gz", parse_dates=["DataAsOf"])
mappa = {65: "F65", 81: "I81", 85: "M85"}
ia = ia[ia["FaseBBCH"].isin(mappa)].assign(Fase=lambda d: d["FaseBBCH"].map(mappa))
vere = f[f["Anno"] == 2026][["IdVigneto", "Fase", "DataRaggiunta", "Doy"]]
ia = ia.merge(vere, on=["IdVigneto", "Fase"])
ia["Anticipo"] = (ia["DataRaggiunta"] - ia["DataAsOf"]).dt.days
fasce = [(1, 7, "1-7 gg", 7), (8, 14, "8-14 gg", 14), (15, 30, "15-30 gg", 30), (31, 60, "31-60 gg", 45),
         (61, 400, "oltre 60 gg", 75)]
B26 = B[B["Anno"] == 2026].set_index(["IdVigneto", "Fase", "Anticipo"])
righe = []
for fase in ("F65", "I81", "M85"):
    for a, b, nome, nostro in fasce:
        s = ia[(ia["Fase"] == fase) & ia["Anticipo"].between(a, b)].sort_values("DataAsOf").groupby("IdVigneto").tail(1)
        s = s.set_index(["IdVigneto", "Fase"]).join(B26.xs(nostro, level="Anticipo")[["GDD", "GDD+ML"]], how="inner")
        if len(s) < 10:
            continue
        righe.append({"Fase": fase, "Anticipo IA": nome, "Anticipo nostro": f"{nostro} gg", "n": len(s),
                      "MAE IA": (s["GiornoAnnoPrevisione"] - s["Doy"]).abs().mean(),
                      "MAE GDD": (s["GDD"] - s["Doy"]).abs().mean(),
                      "MAE GDD+ML": (s["GDD+ML"] - s["Doy"]).abs().mean()})
conf = pd.DataFrame(righe).round(2)
conf.to_csv(RIS / "gdd_confronto_IA_2026.csv", index=False)
pd.Series(esclusi).to_csv(RIS / "gdd_esclusi.csv")

print(esclusi)
print(per_fase.to_string())
print(per_anticipo.to_string())
print(conf.to_string())
