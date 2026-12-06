"""1m-Kerzen aus den ATAS-Collections (London/New York) – nur lesend, streamend, je Session+Tag genau ein Collection-Job.

Die Collections stammen aus dem ATAS-Replay-Typ CandlesAndGeneratedBestPrices: die Zeilen sind aus 1m-Kerzen GENERIERT.
Verwertbar ist deshalb nur die 1m-Kerze selbst (erster/höchster/tiefster/letzter Preis + Volumen je Minute) – keine Tick-Reihenfolge,
kein Delta. Gelesen wird je gewähltem Job nur sein Byte-Bereich laut collection_manifest.json (byteOffsetBefore..After).

Aufruf: python -X utf8 extract_candles.py <out_dir> <collections_root> [<collections_root> ...]
Ausgabe: <out_dir>/MNQ_1m_London.csv, MNQ_1m_NewYork.csv (timestamp=Kerzen-Open UTC,open,high,low,close,volume), days.json (Inventar).
"""
import json, os, sys, glob
from concurrent.futures import ProcessPoolExecutor
from datetime import datetime, timedelta, timezone

MIN_COVERAGE = 0.95


def jobs_of(roots):
    rows = []
    for root in roots:
        for man in sorted(glob.glob(os.path.join(root, 'MNQ_*', 'collection_manifest.json'))):
            col = os.path.basename(os.path.dirname(man))
            d = json.load(open(man, encoding='utf-8'))
            sess = d.get('session')
            if sess not in ('London', 'NewYork'):
                continue
            csv = os.path.join(os.path.dirname(man), 'trades.csv')
            for jid, j in d['jobs'].items():
                rec = j.get('reconciliation') or {}
                drops = (rec.get('tick_drops') or {}).get('total', 0)
                clean = j.get('status') == 'committed' and j.get('coverageStatus') == 'complete' and rec.get('summary_clean', False) and not drops
                ws = j['window']['start']
                rows.append(dict(session=sess, day=ws[:10], jobId=jid, collection=col, csv=csv, start=ws[:19] + 'Z', end=j['window']['end'][:19] + 'Z',
                                 a=j['byteOffsetBefore'], b=j['byteOffsetAfter'], clean=clean, coverage=j.get('coverageStatus'), drops=drops,
                                 recordingId=j.get('recordingId'), rows=j.get('rowsAppended')))
    return rows


def aggregate(job):
    """Liest genau den Byte-Bereich eines Jobs und bildet 1m-Kerzen (nur Zeilen dieses Jobs, nur im Sessionfenster)."""
    jid = job['jobId'].encode()
    start, end = job['start'][:16].replace('T', ' '), job['end'][:16].replace('T', ' ')
    bars = {}
    with open(job['csv'], 'rb') as f:
        f.seek(job['a'])
        left = job['b'] - job['a']
        buf = b''
        while left > 0:
            chunk = f.read(min(1 << 24, left)); left -= len(chunk)
            if not chunk: break
            buf += chunk
            lines = buf.split(b'\n'); buf = lines.pop()
            for ln in lines:
                p = ln.split(b',', 12)
                if len(p) < 12 or p[2] != jid: continue
                t = p[7]; m = t[:16].decode().replace('T', ' ')
                if m < start or m >= end: continue
                px = float(p[10]); v = float(p[11])
                b = bars.get(m)
                if b is None: bars[m] = [px, px, px, px, v]
                else:
                    if px > b[1]: b[1] = px
                    if px < b[2]: b[2] = px
                    b[3] = px; b[4] += v
        if buf:
            pass  # Restzeile ohne Zeilenende gehört zum Bereichsende (byteOffsetAfter endet auf Zeilenende)
    return job['jobId'], bars


def main():
    out, roots = sys.argv[1], sys.argv[2:]
    os.makedirs(out, exist_ok=True)
    rows = jobs_of(roots)
    # je Session+Tag genau ein Job: sauber vor unsauber, dann zuerst angelegte Collection (Name), dann Job-Id
    best = {}
    for r in sorted(rows, key=lambda r: (not r['clean'], r['collection'], r['jobId'])):
        best.setdefault((r['session'], r['day']), r)
    chosen = list(best.values())
    dupes = len(rows) - len(chosen)
    print(f'{len(rows)} Jobs, {len(chosen)} Session-Tage, {dupes} Doppelaufnahmen verworfen', flush=True)
    results = {}
    with ProcessPoolExecutor(max_workers=6) as ex:
        for n, (jid, bars) in enumerate(ex.map(aggregate, chosen, chunksize=1), 1):
            results[jid] = bars
            if n % 20 == 0: print(f'  {n}/{len(chosen)}', flush=True)
    inv = []
    per = {'London': [], 'NewYork': []}
    for r in sorted(chosen, key=lambda r: (r['session'], r['day'])):
        bars = results[r['jobId']]
        t0 = datetime.fromisoformat(r['start'].replace('Z', '+00:00')); t1 = datetime.fromisoformat(r['end'].replace('Z', '+00:00'))
        need = int((t1 - t0).total_seconds() // 60)
        cov = len(bars) / need if need else 0
        ok = r['clean'] and cov >= MIN_COVERAGE
        inv.append({k: r[k] for k in ('session', 'day', 'jobId', 'collection', 'recordingId', 'clean', 'coverage', 'drops', 'start', 'end')}
                   | dict(minutes=len(bars), minutesExpected=need, used=ok,
                          reason=None if ok else ('Job nicht sauber (Coverage/Drops)' if not r['clean'] else f'nur {cov:.0%} der Sessionminuten')))
        if ok:
            for m in sorted(bars):
                o, h, l, c, v = bars[m]
                per[r['session']].append(f'{m.replace(" ", "T")}:00Z,{o:.2f},{h:.2f},{l:.2f},{c:.2f},{v:.0f}')
    for s, lines in per.items():
        with open(os.path.join(out, f'MNQ_1m_{s}.csv'), 'w', encoding='utf-8', newline='\n') as f:
            f.write('timestamp,open,high,low,close,volume\n'); f.write('\n'.join(lines)); f.write('\n')
    json.dump(dict(created=datetime.now(timezone.utc).isoformat(), roots=roots, jobsSeen=len(rows), duplicatesDropped=dupes,
                   minCoverage=MIN_COVERAGE, note='Kerzen aus CandlesAndGeneratedBestPrices: nur 1m-OHLC belegt, keine Tick-Reihenfolge/kein Delta.',
                   days=inv), open(os.path.join(out, 'days.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    for s in ('London', 'NewYork'):
        u = [x for x in inv if x['session'] == s and x['used']]
        print(s, 'genutzt', len(u), 'von', sum(1 for x in inv if x['session'] == s), (u[0]['day'], u[-1]['day']) if u else '')


if __name__ == '__main__':
    main()
