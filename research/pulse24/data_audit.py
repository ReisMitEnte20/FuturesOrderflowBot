"""PULSE 24 - Data Audit (Phase 3). Nur lesend, streamend.

Liest echte Datenbestaende und schreibt eine Tabelle
Datum | Kontrakt | Beginn | Ende | echte Ticks | Aggressor | Bid/Ask | L2 | Luecken | Qualitaet
nach F:/FOB-Alpha/pulse24/audit (privat, nie ins Repo).
Forward-reservierte Tage (MNQ/NQ ab 2026-12-14) werden NUR ueber ihre meta.json gezaehlt,
nicht inhaltlich ausgewertet.

Aufruf:  python -I research/pulse24/data_audit.py [--out F:/FOB-Alpha/pulse24/audit]
"""
import argparse, glob, gzip, json, os, sys
from datetime import datetime, timedelta, timezone

import pyarrow.parquet as pq

RESERVED_FROM = "2026-12-14"
TICKDB = "F:/ATAS_Data/TickDB"
FOB_TICKS = "D:/FOB-Ticks"
V1 = "F:/FOB-Alpha/data/v1"
KAGGLE = "F:/FOB-Alpha/alpha4/data/free/kaggle/tgtanalytics_nq_1m/NQ_1m_2022_2025.parquet"
CAPTURE = "A:/Projects/FOB-prop-ready/artifacts/atas-capture"

try:
    from zoneinfo import ZoneInfo
    CT = ZoneInfo("America/Chicago")
except Exception:  # pragma: no cover
    CT = None


def segment_ct(ts_utc):
    """CME-Segment in Boersenzeit (America/Chicago)."""
    t = ts_utc.astimezone(CT)
    m = t.hour * 60 + t.minute
    if m >= 17 * 60 or m < 2 * 60:
        return "Asia"            # 17:00-02:00 CT (Globex-Eroeffnung + Asien)
    if m < 7 * 60:
        return "London/EU"       # 02:00-07:00 CT
    if m < 8 * 60 + 30:
        return "US-Premarket"    # 07:00-08:30 CT
    if m < 15 * 60:
        return "NY-RTH"          # 08:30-15:00 CT
    if m < 16 * 60:
        return "Post-Close"      # 15:00-16:00 CT
    return "Wartung"             # 16:00-17:00 CT


def audit_tickdb(rows):
    for path in sorted(glob.glob(f"{TICKDB}/MNQ/*/*/*.parquet")):
        man = json.load(open(path.replace(".parquet", ".manifest.json"), encoding="utf-8"))
        day = man["tradingDay"]
        f = pq.ParquetFile(path)
        n = 0; agg_known = 0; bidask = 0; seg = {}; prev = None; gaps30 = 0; maxgap = 0.0
        dup = 0; last_key = None
        for i in range(f.num_row_groups):
            t = f.read_row_group(i, columns=["timestamp_utc", "price", "volume", "aggressor_side", "bid", "ask"])
            ts = t.column("timestamp_utc").to_pylist(); px = t.column("price").to_pylist()
            vol = t.column("volume").to_pylist(); side = t.column("aggressor_side").to_pylist()
            bid = t.column("bid").to_pylist(); ask = t.column("ask").to_pylist()
            for k in range(len(ts)):
                n += 1
                if side[k] in ("Buy", "Sell", "B", "S", "buy", "sell"):
                    agg_known += 1
                if bid[k] is not None and ask[k] is not None and bid[k] == bid[k] and ask[k] == ask[k] and bid[k] > 0:
                    bidask += 1
                s = segment_ct(ts[k]); seg[s] = seg.get(s, 0) + 1
                if prev is not None:
                    g = (ts[k] - prev).total_seconds()
                    if g > maxgap: maxgap = g
                    if g > 30: gaps30 += 1
                prev = ts[k]
                key = (ts[k], px[k], vol[k], side[k])
                if key == last_key: dup += 1
                last_key = key
        rows.append(dict(
            datum=day, kontrakt=man["contract"], instrument="MNQ", klasse="B (historisch echte Einzeltrades, ATAS-Replay Tick-Modus)",
            beginn=man["firstTradeUtc"][:19] + "Z", ende=man["lastTradeUtc"][:19] + "Z", echte_ticks=n,
            aggressor=f"{100.0*agg_known/max(n,1):.1f} %", bidask=f"{100.0*bidask/max(n,1):.1f} % (generiert: TradesAndGeneratedBestPrices)",
            l2="nein", luecken=f"max {maxgap:.1f} s, {gaps30} Luecken > 30 s, Ende fehlt {man.get('endGapSeconds',0)/60:.0f} min",
            qualitaet=f"{man['status']}; aufeinanderfolgende identische (t,p,q,Seite): {dup}",
            segmente=seg, forward_reserviert=day >= RESERVED_FROM, forschung=day < RESERVED_FROM))


def audit_fob_ticks(rows):
    for meta in sorted(glob.glob(f"{FOB_TICKS}/*/*.meta.json")):
        m = json.load(open(meta, encoding="utf-8"))
        day = m["Day"]
        rows.append(dict(
            datum=day, kontrakt=m["Contract"], instrument="MNQ", klasse="A (live Einzeltrades, FOB Tick-Recorder)",
            beginn=m["FirstUtc"][:19] + "Z", ende=m["LastUtc"][:19] + "Z", echte_ticks=m["Count"],
            aggressor=f"{100.0*(1-m['UnknownQty']/max(m['BuyQty']+m['SellQty']+m['UnknownQty'],1)):.1f} %",
            bidask="nein (Recorder schreibt nur Trades)", l2="nein",
            luecken=f"{len(m['Gaps'])} Luecken; Abdeckung {m['CoveragePct']}",
            qualitaet=f"{m['Status']}; Duplikate {m['Duplicates']}, Konflikte {m['Conflicts']}",
            segmente=None, forward_reserviert=day >= RESERVED_FROM, forschung=day < RESERVED_FROM,
            hinweis="nur meta.json gelesen (Forward-Reserve)" if day >= RESERVED_FROM else ""))
    # live parts (laufend)
    for d in sorted(glob.glob(f"{FOB_TICKS}/*/parts/*")):
        size = sum(os.path.getsize(p) for p in glob.glob(d + "/*"))
        rows.append(dict(datum=os.path.basename(d), kontrakt=d.replace("\\", "/").split("/")[-3], instrument="MNQ",
                         klasse="A (live Teildateien, laufend)", beginn="-", ende="-", echte_ticks=None,
                         aggressor="-", bidask="-", l2="nein", luecken="-", qualitaet=f"{size/1e6:.1f} MB Teildateien, nicht gemergt",
                         segmente=None, forward_reserviert=True, forschung=False, hinweis="nicht geoeffnet (Forward-Reserve)"))


def audit_capture(rows):
    for d in sorted(glob.glob(f"{CAPTURE}/*")):
        files = glob.glob(d + "/*.ndjson"); size = sum(os.path.getsize(p) for p in files)
        stamp = os.path.basename(d)
        rows.append(dict(datum=f"{stamp[:4]}-{stamp[4:6]}-{stamp[6:8]}", kontrakt="MNQH7 (laut Recorder-Status)", instrument="MNQ",
                         klasse="A (OF-Live-Bridge-Mitschnitt)", beginn=stamp, ende="-", echte_ticks=None,
                         aggressor="?", bidask="? (Bridge)", l2="?", luecken="-",
                         qualitaet=f"{len(files)} Quellen, {size/1e9:.2f} GB", segmente=None,
                         forward_reserviert=True, forschung=False, hinweis="nicht geoeffnet (Forward-Reserve, nur Groesse)"))


def audit_v1(rows, summary):
    days = json.load(open(f"{V1}/candles/days.json", encoding="utf-8"))["days"]
    fp = glob.glob(f"{V1}/footprint1m/*.json.gz")
    by = {}
    for d in days:
        by.setdefault(d["session"], []).append(d)
    for sess, lst in by.items():
        ds = sorted(x["day"] for x in lst)
        summary[f"v1_{sess}"] = dict(tage=len(ds), von=ds[0], bis=ds[-1])
    summary["v1_footprint_files"] = len(fp)
    rows.append(dict(datum=f"{min(d['day'] for d in days)} .. {max(d['day'] for d in days)}", kontrakt="MNQ Front (H6/M6/U6/Z6)",
                     instrument="MNQ", klasse="C (echte 1m-Kerzen + Minuten-Footprint Bid/Ask je Preis; Intra-Minuten-Reihenfolge generiert)",
                     beginn="London 08-11 UTC / NY 09:30-12:00 ET", ende="-", echte_ticks=0,
                     aggressor="je Minute+Preis (Bid/Ask-Volumen)", bidask="nein (generiert)", l2="nein",
                     luecken="NY 11 Tage mit 1-6 fehlenden Minuten (ALPHA IV)",
                     qualitaet=f"{len(days)} Sessions, {len(fp)} Footprint-Dateien; beide Haelften verbraucht (N>=18.500)",
                     segmente=None, forward_reserviert=False, forschung=True))


def audit_kaggle(rows, summary):
    f = pq.ParquetFile(KAGGLE)
    t = f.read(columns=["ts_utc", "volume"])
    ts = t.column("ts_utc").to_pylist()
    per_day = {}
    for x in ts:
        start = x - timedelta(minutes=1)  # Label = Bar-Ende
        ct = start.astimezone(CT)
        td = (ct + timedelta(hours=7)).date()   # CME-Handelstag beginnt 17:00 CT
        per_day[td] = per_day.get(td, 0) + 1
    full = sum(1 for v in per_day.values() if v >= 1300)
    summary["kaggle"] = dict(rows=len(ts), von=str(ts[0]), bis=str(ts[-1]), handelstage=len(per_day),
                             tage_ge_1300_min=full, median_min=sorted(per_day.values())[len(per_day)//2])
    rows.append(dict(datum=f"{min(per_day)} .. {max(per_day)}", kontrakt="NQ Front, rueckwaerts additiv rolladjustiert",
                     instrument="NQ", klasse="D (OHLCV-Minuten, 24h Globex)", beginn=str(ts[0]), ende=str(ts[-1]), echte_ticks=0,
                     aggressor="nein", bidask="nein", l2="nein",
                     luecken=f"{len(per_day)} Handelstage, davon {full} mit >= 1300 Minuten; Median {summary['kaggle']['median_min']} min/Tag",
                     qualitaet="Herkunft Kaggle (tgtanalytics), Tabellenlimit 1.048.575 Zeilen; Ende 2025-12-11; ALPHA IV Phase 2 auditiert",
                     segmente=None, forward_reserviert=False, forschung=True))


def main():
    ap = argparse.ArgumentParser(); ap.add_argument("--out", default="F:/FOB-Alpha/pulse24/audit"); a = ap.parse_args()
    os.makedirs(a.out, exist_ok=True)
    rows, summary = [], {}
    audit_tickdb(rows); audit_fob_ticks(rows); audit_capture(rows); audit_v1(rows, summary); audit_kaggle(rows, summary)
    res = dict(created=datetime.now(timezone.utc).isoformat(), reserved_from=RESERVED_FROM, rows=rows, summary=summary)
    json.dump(res, open(os.path.join(a.out, "data_audit.json"), "w", encoding="utf-8"), indent=1, default=str, ensure_ascii=False)
    hdr = "| Datum | Kontrakt | Klasse | Beginn | Ende | echte Ticks | Aggressor | Bid/Ask | L2 | Luecken | Qualitaet | Forschung erlaubt |"
    lines = [hdr, "|" + "---|" * 12]
    for r in rows:
        lines.append("| " + " | ".join(str(x) for x in [r["datum"], r["kontrakt"], r["klasse"], r["beginn"], r["ende"],
                     r["echte_ticks"] if r["echte_ticks"] is not None else "-", r["aggressor"], r["bidask"], r["l2"], r["luecken"],
                     r["qualitaet"], "ja" if r["forschung"] else "NEIN (Forward-Reserve)"]) + " |")
    open(os.path.join(a.out, "data_audit.md"), "w", encoding="utf-8").write("\n".join(lines) + "\n\n" + json.dumps(summary, indent=1, default=str))
    print("\n".join(lines)); print(json.dumps(summary, indent=1, default=str))
    for r in rows:
        if r.get("segmente"): print(r["datum"], r["segmente"])


if __name__ == "__main__":
    sys.exit(main())
