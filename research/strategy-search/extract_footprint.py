"""1m-Footprints (Bid/Ask je Rohpreis) aus den ATAS-Collections – nur lesend, streamend, je Session+Tag genau der Job, den auch
extract_candles.py gewählt hat (days.json, used=true). Damit rechnen Kerzen- und Orderflow-Läufe auf denselben 448 Session-Tagen.

Herkunft: CandlesAndGeneratedBestPrices. Belegt (docs/SESSION_DATA_INVENTORY.md): Bid/Ask-Volumen je Preisstufe bleiben bei der
Generierung erhalten (5m-Footprint 35/35 identisch mit der ATAS-Serverhistorie); die Generierungseinheit ist die Minute
(Zeitmuster „erster Tick auf :00, gleiche Abstände“). NICHT original: Reihenfolge innerhalb der Minute → kein Max-/Min-Delta,
kein Intrabar-Verlauf, kein 4RxV. Diese Felder werden deshalb gar nicht erst geschrieben.

Aufruf: python -X utf8 extract_footprint.py <days.json> <out_dir>
Ausgabe: <out_dir>/<Session>_<Tag>.json.gz  {session, day, jobId, recordingId, start, end, minutes:[{t,o,h,l,c,v,ask,bid,n,first,lv:[[preis,bid,ask,trades],…]}]}
         <out_dir>/index.json (Zeilen, Minuten, Aggressor-Prüfung, Minutenraster-Beleg je Session)
"""
import glob, gzip, json, os, sys
from concurrent.futures import ProcessPoolExecutor
from datetime import datetime, timezone


def manifests():
    out = {}
    for root in ('F:/ATAS_Data/ATAS_Data Collection/Collections', 'F:/ATAS_Data/ATAS_Data Collection(London)/Collections'):
        for man in glob.glob(os.path.join(root, 'MNQ_*', 'collection_manifest.json')):
            col = os.path.basename(os.path.dirname(man))
            d = json.load(open(man, encoding='utf-8'))
            for jid, j in d['jobs'].items():
                out[(col, jid)] = (os.path.join(os.path.dirname(man), 'trades.csv'), j['byteOffsetBefore'], j['byteOffsetAfter'])
    return out


def extract(job):
    csv, a, b = job['csv'], job['a'], job['b']
    jid = job['jobId'].encode()
    start, end = job['start'][:16].replace('T', ' '), job['end'][:16].replace('T', ' ')
    mins = {}
    rows = other_side = 0
    with open(csv, 'rb') as f:
        f.seek(a)
        left = b - a
        buf = b''
        while left > 0:
            chunk = f.read(min(1 << 24, left)); left -= len(chunk)
            if not chunk: break
            buf += chunk
            lines = buf.split(b'\n'); buf = lines.pop()
            for ln in lines:
                p = ln.split(b',', 13)
                if len(p) < 13 or p[2] != jid: continue
                t = p[7].decode(); m = t[:16].replace('T', ' ')
                if m < start or m >= end: continue
                px = float(p[10]); v = int(float(p[11])); side = p[12]
                rows += 1
                mm = mins.get(m)
                if mm is None:
                    mm = mins[m] = dict(o=px, h=px, l=px, c=px, v=0, ask=0, bid=0, n=0, first=t[17:], lv={})
                if px > mm['h']: mm['h'] = px
                if px < mm['l']: mm['l'] = px
                mm['c'] = px; mm['v'] += v; mm['n'] += 1
                lv = mm['lv'].get(px)
                if lv is None: lv = mm['lv'][px] = [0, 0, 0]
                if side == b'Buy': lv[1] += v; mm['ask'] += v
                elif side == b'Sell': lv[0] += v; mm['bid'] += v
                else: other_side += 1
                lv[2] += 1
    out = []
    on00 = 0
    for m in sorted(mins):
        x = mins[m]
        if x['first'].startswith('00.0000000'): on00 += 1
        out.append(dict(t=m.replace(' ', 'T') + ':00Z', o=x['o'], h=x['h'], l=x['l'], c=x['c'], v=x['v'], ask=x['ask'], bid=x['bid'], n=x['n'],
                        first=x['first'][:10], lv=[[p, q[0], q[1], q[2]] for p, q in sorted(x['lv'].items())]))
    return job, out, rows, other_side, on00


def main():
    days_path, out_dir = sys.argv[1], sys.argv[2]
    os.makedirs(out_dir, exist_ok=True)
    days = json.load(open(days_path, encoding='utf-8'))['days']
    man = manifests()
    jobs = []
    for d in days:
        if not d['used']: continue
        csv, a, b = man[(d['collection'], d['jobId'])]
        jobs.append(dict(d, csv=csv, a=a, b=b))
    print(len(jobs), 'Session-Tage', flush=True)
    index = []
    with ProcessPoolExecutor(max_workers=6) as ex:
        for n, (job, mins, rows, other, on00) in enumerate(ex.map(extract, jobs, chunksize=1), 1):
            name = f"{job['session']}_{job['day']}.json.gz"
            with gzip.open(os.path.join(out_dir, name), 'wt', encoding='utf-8') as g:
                json.dump(dict(session=job['session'], day=job['day'], jobId=job['jobId'], recordingId=job['recordingId'], start=job['start'], end=job['end'],
                               minutes=mins), g, separators=(',', ':'))
            index.append(dict(session=job['session'], day=job['day'], jobId=job['jobId'], recordingId=job['recordingId'], file=name, rows=rows,
                              minutes=len(mins), aggressorUnknown=other, minutesFirstTickOn00=on00))
            if n % 25 == 0: print(f'  {n}/{len(jobs)}', flush=True)
    index.sort(key=lambda r: (r['session'], r['day']))
    json.dump(dict(created=datetime.now(timezone.utc).isoformat(), source=days_path, sessions=index), open(os.path.join(out_dir, 'index.json'), 'w', encoding='utf-8'),
              ensure_ascii=False, indent=1)
    print('fertig', len(index))


if __name__ == '__main__':
    main()
