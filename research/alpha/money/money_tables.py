"""ALPHA3-MONEY-01 -> Markdown-Tabellen (nur lesen). Aufruf: python -I money_tables.py <money.json>"""
import json, sys
sys.stdout.reconfigure(encoding="utf-8")

def f(x):
    return "–" if x is None else (f"{x:,.0f}".replace(",", ".") if abs(x) >= 100 else f"{x:.2f}".replace(".", ","))

def pct(x):
    return "–" if x is None else f"{100*x:.0f} %"

d = json.load(open(sys.argv[1], encoding="utf-8"))
for sc in d["scenarios"]:
    print(f"\n### {sc['key']} – {sc['text']}\n")
    for persp in ("eval", "funded", "fundedFair60"):
        p = sc.get(persp)
        if not p:
            continue
        print(f"**Perspektive {persp}** · Konten {p.get('accounts')} · verschiedene Funded-Pfade {p.get('uniqueFundedPaths', '–')}\n")
        print("| Horizont | beobachtbar | verschiedene Pfade | Handelsgewinn Median | Kontostand Median | auszahlbar Median | beantragt Median | Eingang brutto Median | **Eingang nach Split Median** | Mittel | P5 | P25 | P75 | P95 | pfadgewichtet Median | ohne Auszahlung | verloren |")
        print("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|")
        for h in p["horizons"]:
            r = h.get("receivedTrader") or {}
            if not h.get("observable"):
                print(f"| {h['h']} | 0 | – | nicht beobachtbar | | | | | | | | | | | | | |")
                continue
            g = lambda k: (h.get(k) or {}).get("median")
            print(f"| {h['h']} | {h['observable']} | {h.get('uniquePaths')} | {f(g('trading'))} | {f(g('balance'))} | {f(g('payable'))} | {f(g('requested'))} | {f(g('receivedGross'))} | **{f(r.get('median'))}** | {f(r.get('mean'))} | {f(r.get('p5'))} | {f(r.get('p25'))} | {f(r.get('p75'))} | {f(r.get('p95'))} | {f((h.get('receivedTraderPathWeighted') or {}).get('median'))} | {pct(h.get('shareNoPayout'))} | {pct(h.get('shareLost'))} |")
        pt = p.get("paymentTimes") or []
        if pt:
            print("\nZeit bis Auszahlung k (Tage ab Kauf bzw. Funded-Start, nur Konten mit Zahlung): " + "; ".join(
                f"{x['k']}. Zahlung {x['accountsWithPayment']}/{x['of']} Konten, Median {f((x.get('days') or {}).get('median'))} T" for x in pt))
        b = p.get("blocks30")
        if b:
            al = ", ".join(f"≥{x['th']}: {pct(x['share'])}" for x in b.get("atLeast", []))
            names = {"twoConsecutivePaidShare": "2 Monate in Folge mit Eingang", "threeConsecutivePaidShare": "3 Monate in Folge mit Eingang",
                     "twoConsecutiveProfitShare": "2 Monate in Folge mit Handelsgewinn", "threeConsecutiveProfitShare": "3 Monate in Folge mit Handelsgewinn"}
            extra = ", ".join(f"{names.get(k, k)}: {pct(v)}" if not k.endswith("Of") else f"{k}: {v} Fenster" for k, v in b.items()
                              if k not in ("n", "received", "zeroShare", "atLeast") and isinstance(v, (int, float)))
            print(f"\n30-Tage-Blöcke: n={b['n']}, Median {f(b['received']['median'])}, Mittel {f(b['received']['mean'])}, ohne Eingang {pct(b['zeroShare'])}, {al}" + (f", {extra}" if extra else ""))
        print()
