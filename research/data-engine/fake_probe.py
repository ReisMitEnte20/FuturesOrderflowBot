"""Test-Doppel fuer AtasReplayProbe 'collect' (nur fuer test_data_engine.py). Verhalten per Umgebungsvariable FAKE_PROBE_MODE:
ok (Aufnahme + job_result), contract (rc=9 systematisch), transient (rc=6). Schreibt KEINE Marktdaten ausser synthetischen Testtrades."""
import json, os, sys
from datetime import datetime, timedelta, timezone

cfg = json.load(open(sys.argv[2], encoding="utf-8")); log = sys.argv[3]
mode = os.environ.get("FAKE_PROBE_MODE", "ok")
if mode == "contract":
    open(log, "w").write("BLOCKER (systematisch): ATAS spielt den ENDLOSKONTRAKT '#MNQH7@CME' ab\n"); sys.exit(9)
if mode == "transient":
    open(log, "w").write("BLOCKER: keine neue Recorder-Instanz nach LOAD\n"); sys.exit(6)
w = cfg["windows"][0]
s = datetime.strptime(w["startUtc"], "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc)
e = datetime.strptime(w["endUtc"], "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc)
rec = os.path.join(cfg["collectionDir"], "rec_" + cfg["expectContract"])
os.makedirs(rec, exist_ok=True)
json.dump({"recorder": "fake", "instrument": cfg["expectContract"], "tickSize": 0.25}, open(os.path.join(rec, "meta.json"), "w"))
json.dump({"runId": "fake", "clean": True, "totalDrops": 0}, open(os.path.join(rec, "summary.json"), "w"))
with open(os.path.join(rec, "ticks.ndjson"), "w") as f:
    t = s + timedelta(seconds=1); i = 0
    while t < e:
        i += 1; f.write(json.dumps({"seq": i, "tMarket": t.strftime("%Y-%m-%dT%H:%M:%S.0000000Z"), "dataType": "Trade", "price": 27000.0, "volume": 1, "direction": "Sell"}) + "\n")
        t += timedelta(seconds=30)   # dichter als die NY-Kernzeit-Lueckenregel (60 s)
for fn in ("dom.ndjson", "bbo.ndjson"):
    open(os.path.join(rec, fn), "w").write("{}\n")
jid = "fake_job"
json.dump({"jobId": jid, "recordingDir": rec, "recording": os.path.basename(rec), "contractVerified": True, "dataTypeVerified": True,
           "replayEndProven": True, "replaySecurity": cfg["expectContract"], "atasDataType": "TradesAndGeneratedBestPrices",
           "speedRequested": cfg["speed"], "speedChosen": "100x", "runId": "fake", "probe": "fake"},
          open(os.path.join(cfg["collectionDir"], f"job_result_{jid}.json"), "w"))
open(log, "w").write("GESAMT-PASS\n")
