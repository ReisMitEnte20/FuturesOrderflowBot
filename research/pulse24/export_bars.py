"""PULSE 24 - Bars fuer das C#-Lab exportieren (nur lesend, privat nach F:/FOB-Alpha/pulse24/data).

  python -I research/pulse24/export_bars.py kaggle            -> nq_1m_24h.csv  (Klasse D, Label Bar-Ende -> Start = ts_utc - 1 min)
  python -I research/pulse24/export_bars.py ticks 2026-12-03  -> mnq_ticks_1m_2026-12-03.csv (Klasse B, echte Kauf-/Verkaufsvolumen je Minute)

Daten ab 2026-12-14 sind Forward-Reserve: nur mit --function-check (klar gekennzeichnet im Dateinamen).
Format: start_utc,open,high,low,close,volume[,buy,sell]
"""
import csv, glob, os, sys
from datetime import datetime, timedelta, timezone
import pyarrow.parquet as pq

OUT = "F:/FOB-Alpha/pulse24/data"
KAGGLE = "F:/FOB-Alpha/alpha4/data/free/kaggle/tgtanalytics_nq_1m/NQ_1m_2022_2025.parquet"
TICKDB = "F:/ATAS_Data/TickDB/MNQ"
RESERVED = "2026-12-14"


def kaggle():
    t = pq.read_table(KAGGLE, columns=["ts_utc", "open", "high", "low", "close", "volume"])
    cols = {c: t.column(c).to_pylist() for c in t.column_names}
    path = os.path.join(OUT, "nq_1m_24h.csv")
    with open(path, "w", newline="") as f:
        w = csv.writer(f); w.writerow(["start_utc", "open", "high", "low", "close", "volume"])
        for i, ts in enumerate(cols["ts_utc"]):
            s = (ts - timedelta(minutes=1)).strftime("%Y-%m-%dT%H:%M:%SZ")
            w.writerow([s, cols["open"][i], cols["high"][i], cols["low"][i], cols["close"][i], cols["volume"][i]])
    print(path, len(cols["ts_utc"]))


def ticks(day, function_check):
    if day >= RESERVED and not function_check:
        sys.exit(f"{day} ist Forward-Reserve (ab {RESERVED}); nur mit --function-check")
    paths = glob.glob(f"{TICKDB}/*/*/{day}.parquet")
    if not paths: sys.exit(f"kein TickDB-Tag {day}")
    f = pq.ParquetFile(paths[0]); bars = {}
    for i in range(f.num_row_groups):
        t = f.read_row_group(i, columns=["timestamp_utc", "price", "volume", "aggressor_side"])
        ts = t.column("timestamp_utc").cast("int64").to_pylist(); px = t.column("price").to_pylist()
        q = t.column("volume").to_pylist(); sd = t.column("aggressor_side").to_pylist()
        for k in range(len(ts)):
            m = ts[k] // 60_000_000_000  # Minute seit Epoche (ns-genau, keine Rundung ueber Minutengrenzen)
            b = bars.get(m)
            if b is None: bars[m] = b = [px[k], px[k], px[k], px[k], 0, 0, 0]
            b[1] = max(b[1], px[k]); b[2] = min(b[2], px[k]); b[3] = px[k]; b[4] += q[k]
            if str(sd[k]).lower().startswith("b"): b[5] += q[k]
            elif str(sd[k]).lower().startswith("s"): b[6] += q[k]
    tag = "FUNKTIONSPRUEFUNG_" if day >= RESERVED else ""
    path = os.path.join(OUT, f"{tag}mnq_ticks_1m_{day}.csv")
    with open(path, "w", newline="") as fo:
        w = csv.writer(fo); w.writerow(["start_utc", "open", "high", "low", "close", "volume", "buy", "sell"])
        for m in sorted(bars):
            b = bars[m]; w.writerow([datetime.fromtimestamp(m * 60, tz=timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")] + b)
    print(path, len(bars))


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    if sys.argv[1] == "kaggle": kaggle()
    else: ticks(sys.argv[2], "--function-check" in sys.argv)
