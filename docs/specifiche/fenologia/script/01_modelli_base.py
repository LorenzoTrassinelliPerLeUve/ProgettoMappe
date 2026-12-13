"""Fenologia, passo 3 (prima parte): modelli di partenza SENZA meteo e prova lascia-fuori-un-anno (task #481).

Servono come riferimento per i modelli a somma termica (GDD/GFV), che arrivano quando c'è il meteo giornaliero.
Dati: ../dati/fasi_vigneto_anno.csv (dba, passo 1), ../dati/anagrafica.csv.gz, ../dati/ml_2026.csv.gz (previsione IA).
Modelli, per fase:
  M0  media generale del giorno dell'anno;
  M1  media per vitigno normalizzato (se nel training ci sono almeno 5 date, altrimenti M0);
  M2  gradient boosting (LightGBM) senza meteo: vitigno, latitudine, longitudine, quota, età del vigneto.
Prova: per ogni anno 2017-2026 il modello impara sugli altri anni e prevede quello lasciato fuori.
Uscite in ../risultati/. Niente scritture sul database.
Uso (dalla cartella del lavoro): ~/progetti/analista/.venv/bin/python script/01_modelli_base.py
"""

from pathlib import Path

import lightgbm as lgb
import numpy as np
import pandas as pd

CARTELLA = Path.home() / "progetti/lavori/2026-12-12-fenologia"
DATI, RIS = CARTELLA / "dati", CARTELLA / "risultati"
RIS.mkdir(exist_ok=True)
FASI = ["G09", "F65", "I81", "M85", "V89"]
ANNI_PROVA = list(range(2017, 2027))
MIN_VITIGNO = 5          # date minime nel training per usare la media del vitigno
TOP_VITIGNI = 60         # per il gradient boosting: gli altri vitigni diventano «ALTRO»

# ------------------------------------------------------------------ dati
f = pd.read_csv(DATI / "fasi_vigneto_anno.csv", parse_dates=["DataRaggiunta"])
f = f[(f["Emisfero"] == "nord") & f["Qualita"].isin(["buona", "media"]) & f["Fase"].isin(FASI)].copy()
an = pd.read_csv(DATI / "anagrafica.csv.gz")[["IdVigneto", "AnnoImpianto"]]
f = f.merge(an, on="IdVigneto", how="left")
f["Eta"] = (f["Anno"] - f["AnnoImpianto"]).where(lambda e: (e >= 0) & (e < 150))
f["Doy"] = f["GiornoAnno"].astype(float)
print("date usate:", len(f), f.groupby("Fase").size().to_dict())


def m1_previsione(train, test):
    media = train["Doy"].mean()
    per_v = train.groupby("VitignoNormalizzato")["Doy"].agg(["mean", "size"])
    per_v = per_v[per_v["size"] >= MIN_VITIGNO]["mean"]
    return test["VitignoNormalizzato"].map(per_v).fillna(media)


def m2_previsione(train, test):
    tops = train["VitignoNormalizzato"].value_counts().index[:TOP_VITIGNI]

    def x(d):
        out = d[["Latitudine", "Longitudine", "QuotaSLM", "Eta"]].astype(float).copy()
        out["Vitigno"] = pd.Categorical(d["VitignoNormalizzato"].where(d["VitignoNormalizzato"].isin(tops), "ALTRO"),
                                        categories=list(tops) + ["ALTRO"])
        return out
    modello = lgb.LGBMRegressor(n_estimators=400, learning_rate=0.03, num_leaves=31, min_child_samples=20,
                                subsample=0.8, subsample_freq=1, colsample_bytree=0.9, verbose=-1)
    modello.fit(x(train), train["Doy"])
    return modello.predict(x(test))


righe = []
for fase in FASI:
    d = f[f["Fase"] == fase]
    for anno in ANNI_PROVA:
        train, test = d[d["Anno"] != anno], d[d["Anno"] == anno]
        if len(test) < 20:
            continue
        out = test[["IdVigneto", "Anno", "Fase", "VitignoNormalizzato", "Doy"]].copy()
        out["M0"] = train["Doy"].mean()
        out["M1"] = m1_previsione(train, test).values
        out["M2"] = m2_previsione(train, test)
        righe.append(out)
prev = pd.concat(righe, ignore_index=True)
prev.to_csv(RIS / "base_previsioni_loyo.csv.gz", index=False)


def misure(g, col):
    e = g[col] - g["Doy"]
    return pd.Series({"n": len(g), "MAE": e.abs().mean(), "Distorsione": e.mean(),
                      "Entro 5 gg": (e.abs() <= 5).mean(), "Entro 7 gg": (e.abs() <= 7).mean()})


tab = []
for col in ("M0", "M1", "M2"):
    t = prev.groupby("Fase").apply(misure, col, include_groups=False)
    t["Modello"] = col
    tab.append(t.reset_index())
per_fase = pd.concat(tab).set_index(["Fase", "Modello"]).sort_index().round(2)
per_fase.to_csv(RIS / "base_errore_per_fase.csv")
per_anno = prev.groupby(["Fase", "Anno"]).apply(lambda g: pd.Series(
    {c: (g[c] - g["Doy"]).abs().mean() for c in ("M0", "M1", "M2")} | {"n": len(g)}), include_groups=False).round(2)
per_anno.to_csv(RIS / "base_errore_per_fase_anno.csv")
top = prev[prev["Fase"] == "F65"]["VitignoNormalizzato"].value_counts().index[:20]
per_vit = prev[prev["VitignoNormalizzato"].isin(top)].groupby(["Fase", "VitignoNormalizzato"]).apply(
    lambda g: pd.Series({c: (g[c] - g["Doy"]).abs().mean() for c in ("M1", "M2")} | {"n": len(g)}),
    include_groups=False).round(2)
per_vit.to_csv(RIS / "base_errore_per_vitigno.csv")

# ------------------------------------------------------------------ confronto con la previsione IA 2026
ia = pd.read_csv(DATI / "ml_2026.csv.gz", parse_dates=["DataAsOf"])
mappa = {65: "F65", 81: "I81", 85: "M85"}
ia = ia[ia["FaseBBCH"].isin(mappa)].assign(Fase=lambda d: d["FaseBBCH"].map(mappa))
vere = f[(f["Anno"] == 2026)][["IdVigneto", "Fase", "DataRaggiunta", "Doy"]]
ia = ia.merge(vere, on=["IdVigneto", "Fase"])
ia["Anticipo"] = (ia["DataRaggiunta"] - ia["DataAsOf"]).dt.days
ia = ia[ia["Anticipo"] >= 1]
fasce = [(1, 7, "1-7 gg"), (8, 14, "8-14 gg"), (15, 30, "15-30 gg"), (31, 60, "31-60 gg"), (61, 400, "oltre 60 gg")]
nostro = prev[prev["Anno"] == 2026].set_index(["IdVigneto", "Fase"])
righe = []
for fase in ("F65", "I81", "M85"):
    for a, b, nome in fasce:
        s = ia[(ia["Fase"] == fase) & ia["Anticipo"].between(a, b)].sort_values("DataAsOf") \
            .groupby("IdVigneto").tail(1).set_index(["IdVigneto", "Fase"])
        s = s.join(nostro[["M1", "M2"]], how="inner")
        if s.empty:
            continue
        righe.append({"Fase": fase, "Anticipo": nome, "n": len(s),
                      "MAE previsione IA": (s["GiornoAnnoPrevisione"] - s["Doy"]).abs().mean(),
                      "MAE M1 (vitigno)": (s["M1"] - s["Doy"]).abs().mean(),
                      "MAE M2 (vitigno + luogo)": (s["M2"] - s["Doy"]).abs().mean()})
conf = pd.DataFrame(righe).round(2)
conf.to_csv(RIS / "base_confronto_IA_2026.csv", index=False)

print(per_fase.to_string())
print(conf.to_string())
