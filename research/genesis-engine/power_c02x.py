"""Teststaerke-Simulation fuer den Entwurf C02X aus DEV-Daten (Block-Resampling, nur DEV, keine reservierten Daten).

Flat-Varianten:
  --flat 1659  Studie-11-Tagesdateien wie geloggt (Day11.flat = Sitzungsende - 1 min, Implementierungsabweichung)
  --flat 1559  wie Protokoll/Paper: Netto je Trade aus den Audit-Tagesdateien (flat1559), Zufallsrichtung exakt in
               geschlossener Form aus denselben Seeds wie study11.controls (Gegenseite = -gross - 4 Ticks Slippage, gleiche Gebuehr;
               gegen die geloggten 16:59-Werte auf 1e-13 USD geprueft), Beta-Basis mit Ausstieg min(Plan, 15:59).
  K7 (kausales Placebo a'', halten bis Flat 15:59) nur mit --flat 1559 und vorhandenem fixedexit-Ergebnis (Unterbefehl fx1559,
  liest nur DEV-1m-Balken je Tag ueber den Resource-Guard)."""
import argparse, glob, json, math, os, pickle, sys
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(HERE, "..", "data-engine"))
import batch1m as b6, study11 as s11
TV, FEE = b6._cost()
ST = os.environ.get("FOB_RESEARCH_STATE", "A:/FOB-Data/_state/research")
S11 = os.path.join(ST, "study11", "days")
AUD = os.path.join(ST, "audit_c02", "days")
FX = os.path.join(ST, "audit_c02", "fixedexit1559_days.json")


def flip_net(t):
    return (-t["gross"] - 4) * TV - t["fees"]


def dir_seeds(d, trades):
    (h0, m0), (h1, m1) = s11.PLACEBO_ET["C02"]
    A, B = b6.et_ns(d["day"], h0, m0), b6.et_ns(d["day"], h1, m1); nmin = max(1, (B - A) // b6.MIN_NS); out = []
    for s in b6.SEEDS:
        rng = np.random.default_rng([s, int(d["day"].replace("-", "")), 200 + s11.HYPS.index("C02")]); sd = 0.0
        for t, t15 in trades:
            sg = int(rng.choice((-1, 1))); rng.integers(0, nmin)
            sd += t15["net"] if sg == t["side"] else flip_net(t15)
        out.append(sd)
    return np.array(out)


def load(flat):
    D = [pickle.load(open(f, "rb")) for f in sorted(glob.glob(os.path.join(S11, "*.pkl")))]
    D = [d for d in D if not d["warmup"]]
    grids = np.vstack([d["grid"] for d in D]); fx = json.load(open(FX)) if (flat == 1559 and os.path.exists(FX)) else None; X = []
    for d in D:
        h = d["hyp"]["C02"]
        if flat == 1559:
            a = pickle.load(open(os.path.join(AUD, d["day"] + ".pkl"), "rb")); assert len(a["flat1559"]) == len(h["S1"])
            pairs = list(zip(h["S1"], a["flat1559"])); f15 = b6.flat_ns(d["day"])
            dirs = dir_seeds(d, pairs); s2 = sum(t15["net"] - TV * 2 for _, t15 in pairs)  # S2 = 1 Tick mehr je Seite
        else:
            pairs = [(t, t) for t in h["S1"]]; f15 = d["flat"]
            dirs = np.array([h["CTRL"]["dir"][s] for s in b6.SEEDS]); s2 = sum(t["net"] for t in h["S2"])
        trs = []
        for t, t15 in pairs:
            tm = int((t["T"] - d["s0"]) // b6.MIN_NS); xm = int((min(t["exit_plan"], d["flat"], f15) - d["s0"]) // b6.MIN_NS)
            bl = s11.baseline(grids, tm, xm, 1, TV, FEE)
            trs.append((t15["net"], t["side"], 0.0 if math.isnan(bl) else t15["net"] - bl))
        x = {"day": d["day"], "trs": trs, "s2": s2, "dir": dirs}
        if fx is not None:
            v = fx.get(d["day"]); x["fxr"] = v["real"] if v else 0.0
            x["fxp"] = np.array([v["placebo"][str(s)] for s in b6.SEEDS]) if v else np.zeros(len(b6.SEEDS))
        X.append(x)
    return X


def bboot(x, rng, B=1000, L=5):
    n = len(x); m = x.mean(); xc = x - m; nb = math.ceil(n / L)
    idx = (rng.integers(0, n, size=(B, nb))[:, :, None] + np.arange(L)[None, None, :]) % n
    return float((xc[idx.reshape(B, -1)[:, :n]].mean(1) >= m).mean())


def pf(x):
    l = -x[x <= 0].sum(); return x[x > 0].sum() / l if l > 0 else np.inf


def pneg(x):
    if len(x) < 3 or x.std(ddof=1) == 0: return float("nan")
    t = x.mean() / (x.std(ddof=1) / math.sqrt(len(x))); return 0.5 * (1 + math.erf(t / math.sqrt(2)))


def dev_ref(X):
    net = np.array([t[0] for d in X for t in d["trs"]]); side = np.array([t[1] for d in X for t in d["trs"]])
    real = net.sum(); cd = sum(d["dir"] for d in X); out = {
        "trades": len(net), "net": round(real, 2), "pf": round(float(pf(net)), 3), "s2": round(sum(d["s2"] for d in X), 2),
        "long": round(float(net[side > 0].sum()), 2), "short": round(float(net[side < 0].sum()), 2),
        "betaExcess": round(sum(t[2] for d in X for t in d["trs"]), 2), "pDir": float(np.mean(cd >= real)),
        "dirMean": round(float(cd.mean()), 2)}
    if "fxr" in X[0]:
        r = sum(d["fxr"] for d in X); p = sum(d["fxp"] for d in X)
        out |= {"a2RealHoldToFlat": round(r, 2), "a2PlaceboMean": round(float(p.mean()), 2), "a2PlaceboMax": round(float(p.max()), 2),
                "a2P": float(np.mean(p >= r))}
    return out


def sim(X, frac, reps=400, n_days=378, split=123, seed=1):
    rng = np.random.default_rng(seed); mu = np.mean([t[0] for d in X for t in d["trs"]]); cut = (1 - frac) * mu; out = []
    k7 = "fxr" in X[0]
    for _ in range(reps):
        st = rng.integers(0, len(X), size=math.ceil(n_days / 5)); ix = ((st[:, None] + np.arange(5)) % len(X)).ravel()[:n_days]
        S = [X[i] for i in ix]
        net = np.array([t[0] - cut for d in S for t in d["trs"]]); side = np.array([t[1] for d in S for t in d["trs"]])
        exc = np.array([t[2] - cut for d in S for t in d["trs"]]); dn = np.array([sum(t[0] - cut for t in d["trs"]) for d in S])
        s2 = sum(d["s2"] for d in S) - cut * len(net); real = net.sum(); cd = sum(d["dir"] for d in S)
        a = np.array([t[0] - cut for d in S[:split] for t in d["trs"]]); b = np.array([t[0] - cut for d in S[split:] for t in d["trs"]])
        sh = net[side < 0]
        c = {"K1": bool(real > 0 and pf(net) >= 1.10 and s2 > 0), "K2": bboot(dn, rng) < 0.10, "K3": bool(exc.sum() > 0),
             "K4": bool(pf(a) >= 0.90 and pf(b) >= 0.90), "K5": not (sh.sum() < 0 and pneg(sh) < 0.10),
             "K6": float(np.mean(cd >= real)) < 0.10}
        c["K1-K6"] = all(c.values())
        if k7:
            r7 = sum(d["fxr"] for d in S) - cut * len(net); p7 = sum(d["fxp"] for d in S)
            c["K7"] = float(np.mean(p7 >= r7)) < 0.10; c["K1-K7"] = c["K1-K6"] and c["K7"]
        c["n"] = len(net); out.append(c)
    ks = [k for k in out[0] if k != "n"]
    return {"meanTrades": round(float(np.mean([o["n"] for o in out])), 1)} | {k: round(float(np.mean([o[k] for o in out])), 3) for k in ks}


def cmd_fx1559():
    """(a'') wie audit_c02.fixed_exit_pair, aber Flat = 15:59 (Protokoll/Paper). Nur DEV, 1m-Balken je Tag."""
    import bars1m, research_register as rr, resource_guard as rgd, audit_c02 as au
    rr.check_use(b6.DEV[0], b6.DEV[1], "development"); res = {}
    with rgd.ResearchGuard("power-c02x-fx1559", "C02X Teststaerke: Placebo a'' mit Flat 15:59") as g:
        for fn in sorted(os.listdir(AUD)):
            a = pickle.load(open(os.path.join(AUD, fn), "rb"))
            if not a["trades"]["S1"]:
                continue
            g.check(); dv = s11.Day11(a["day"], bars1m.load_bars(a["day"])); dv.flat = b6.flat_ns(a["day"])
            res[a["day"]] = au.fixed_exit_pair(dv, a["trades"]["S1"], TV, FEE)
    with open(FX, "w", encoding="utf-8") as fh:
        json.dump(res, fh)
    print(json.dumps({"days": len(res)}))


if __name__ == "__main__":
    ap = argparse.ArgumentParser(); ap.add_argument("cmd", nargs="?", default="power", choices=["power", "fx1559"])
    ap.add_argument("--flat", type=int, default=1559, choices=[1559, 1659]); ap.add_argument("--reps", type=int, default=400)
    a = ap.parse_args()
    if a.cmd == "fx1559":
        cmd_fx1559(); sys.exit(0)
    X = load(a.flat)
    print(json.dumps({"flat": a.flat, "DEV": dev_ref(X), **{f"edge{f}": sim(X, f, a.reps) for f in (1.0, 0.5, 0.0)}}, indent=1))
