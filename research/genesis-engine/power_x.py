"""Teststaerke-Simulation fuer N03X/K02X aus DEV-Tagesdateien (Block-Resampling, nur DEV)."""
import glob, json, math, os, pickle, sys
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import study7 as s7, batch1m as bm
TV, FEE = bm._cost()
R = os.environ.get("FOB_RESEARCH_STATE", "A:/FOB-Data/_state/research") + "/"
d7 = [pickle.load(open(f, "rb")) for f in sorted(glob.glob(R + "study7/days/*.pkl"))]
d7 = [d for d in d7 if not d["warmup"]]
grids = np.vstack([d["grid"] for d in d7])
# ---- K02 Tagesdatensaetze
K = []
for d in d7:
    h = d["hyp"]["K02"]; trs = []
    for t in h["S1"]:
        tm = s7.minute_index(d["day"], t["T"]); xm = s7.minute_index(d["day"], min(t["exit_plan"], d["flat"]))
        bl = s7.baseline_long(grids, tm, xm, 1, TV, FEE)
        trs.append((t["net"], t["side"], 0.0 if math.isnan(bl) else t["net"] - bl))
    s2 = sum(t["net"] for t in h["S2"])
    K.append({"trs": trs, "s2": s2, "dir": np.array([h["CTRL"]["dir"][s] for s in range(1, 21)]),
              "time": np.array([h["CTRL"]["time"][s] for s in range(1, 21)])})
gl_day = {d["day"]: d["grid"][389] - d["grid"][61] for d in d7}     # immer long 10:31 -> 15:59 (Ticks, ohne Stop)
# ---- N03/HI Tagesdatensaetze
N = []
for f in sorted(glob.glob(R + "study5/days/*.pkl")):
    d = pickle.load(open(f, "rb"))
    if d["warmup"] or "s5" not in d:
        continue
    v = d["s5"].get("N03/HI"); g = gl_day.get(d["day"], np.nan)
    if v:
        N.append({"trs": [(t[8], t[3], t[9], t[10]) for t in v["M0"]], "s2": sum(t[8] for t in v["S2"]),
                  "dir": np.array([v["CTRL"][s] for s in range(1, 21)]), "gl": g})
    else:
        N.append({"trs": [], "s2": 0.0, "dir": np.zeros(20), "gl": g})

def bboot(x, B=1000, L=5, rng=None):
    n = len(x); m = x.mean(); xc = x - m
    nb = math.ceil(n / L); idx = (rng.integers(0, n, size=(B, nb))[:, :, None] + np.arange(L)[None, None, :]) % n
    bm_ = xc[idx.reshape(B, -1)[:, :n]].mean(1)
    return float((bm_ >= m).mean())

def sample_idx(n_src, n, rng, L=5):
    st = rng.integers(0, n_src, size=math.ceil(n / L)); return ((st[:, None] + np.arange(L)) % n_src).ravel()[:n]

def pf(x):
    l = -x[x <= 0].sum(); return x[x > 0].sum() / l if l > 0 else np.inf

def sim_k02(n_days, split, frac, reps, seed=1):
    rng = np.random.default_rng(seed); mu = np.mean([t[0] for d in K for t in d["trs"]]); cut = (1 - frac) * mu
    out = []
    for _ in range(reps):
        ix = sample_idx(len(K), n_days, rng); S = [K[i] for i in ix]
        net = np.array([t[0] - cut for d in S for t in d["trs"]]); side = np.array([t[1] for d in S for t in d["trs"]])
        exc = np.array([t[2] - cut for d in S for t in d["trs"]])
        ntr = np.array([len(d["trs"]) for d in S])
        dn = np.array([sum(t[0] - cut for t in d["trs"]) for d in S]); s2 = sum(d["s2"] for d in S) - cut * len(net)
        exd = np.array([sum(t[2] - cut for t in d["trs"]) for d in S])
        real = net.sum(); cd = sum(d["dir"] for d in S); ct = sum(d["time"] for d in S)
        a = np.concatenate([[t[0] - cut for t in d["trs"]] for d in S[:split]] or [[]]); b = np.concatenate([[t[0] - cut for t in d["trs"]] for d in S[split:]] or [[]])
        c = {"K1": real > 0 and pf(net) >= 1.10 and s2 > 0, "K2": bboot(dn, rng=rng) < 0.10, "K3": exc.sum() > 0,
             "K4": net[side < 0].sum() >= 0, "K5": np.mean(cd >= real) < 0.10, "K6": pf(a) >= 0.90 and pf(b) >= 0.90,
             "K7": np.mean(ct >= real) < 0.10, "pBeta<0.10": bboot(exd, rng=rng) < 0.10}
        c["ALL"] = all(c[k] for k in ("K1", "K2", "K3", "K4", "K5", "K6", "K7")); c["n"] = len(net)
        out.append(c)
    return out

def sim_n03(n_days, split, frac, reps, seed=2):
    rng = np.random.default_rng(seed); mu = np.mean([t[0] for d in N for t in d["trs"]]); cut = (1 - frac) * mu
    out = []
    for _ in range(reps):
        ix = sample_idx(len(N), n_days, rng); S = [N[i] for i in ix]
        net = np.array([t[0] - cut for d in S for t in d["trs"]]); side = np.array([t[1] for d in S for t in d["trs"]])
        gl = np.nanmean([d["gl"] for d in S])
        adj = np.array([(t[2] - t[1] * gl) * TV - t[3] - cut for d in S for t in d["trs"]])
        dn = np.array([sum(t[0] - cut for t in d["trs"]) for d in S]); s2 = sum(d["s2"] for d in S) - cut * len(net)
        real = net.sum(); cd = sum(d["dir"] for d in S)
        a = np.array([t[0] - cut for d in S[:split] for t in d["trs"]]); b = np.array([t[0] - cut for d in S[split:] for t in d["trs"]])
        c = {"K1": real > 0 and pf(net) >= 1.10 and s2 > 0, "K2": bboot(dn, rng=rng) < 0.10, "K3": len(adj) > 0 and adj.mean() > 0,
             "K4": net[side < 0].sum() >= 0, "K5": np.mean(cd >= real) < 0.10,
             "K6": (pf(a) >= 0.90 if len(a) else False) and (pf(b) >= 0.90 if len(b) else False)}
        c["ALL"] = all(c[k] for k in ("K1", "K2", "K3", "K4", "K5", "K6")); c["n"] = len(net)
        out.append(c)
    return out

def summ(o):
    ks = [k for k in o[0] if k != "n"]
    return {"meanTrades": round(float(np.mean([x["n"] for x in o])), 1)} | {k: round(float(np.mean([x[k] for x in o])), 3) for k in ks}

reps = int(sys.argv[1]) if len(sys.argv) > 1 else 400
res = {"K02_DEV": {"trades": sum(len(d["trs"]) for d in K), "days": len(K)}, "N03_DEV": {"trades": sum(len(d["trs"]) for d in N), "days": len(N)}}
for frac in (1.0, 0.5, 0.0):
    res[f"K02X_edge{frac}"] = summ(sim_k02(123 + 255, 123, frac, reps))
    res[f"N03X_edge{frac}"] = summ(sim_n03(143 + 255, 143, frac, reps))
print(json.dumps(res, indent=1))
