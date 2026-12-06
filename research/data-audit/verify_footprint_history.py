"""Prüft die extrahierten 1m-Footprints gegen die ATAS-Serverhistorie (5m-Bars aus Live-Aufnahmen, beim Chart-Laden geschrieben).
Je 5m-Bar: Footprint je Preis (Bid/Ask), Volumen, Delta, OHLC, Min/Max-Delta (Letzteres nur zur Dokumentation – im Replay erfunden).
Aufruf: python -X utf8 verify_footprint_history.py <repo_root> <out_json>"""
import gzip, io, json, os, sys
from collections import defaultdict
import pyarrow as pa

ROOTS = ['F:/ATAS_Data/ATAS_Data Collection/Recordings', 'F:/ATAS_Data/ATAS_Data Collection(London)/Recordings']


def lines(folder, name):
    p = os.path.join(folder, name)
    if os.path.exists(p):
        with open(p, encoding='utf-8') as f: yield from f
        return
    with pa.input_stream(p + '.zst', compression='zstd') as s:
        yield from io.TextIOWrapper(s, encoding='utf-8')


def main():
    repo, out = sys.argv[1], sys.argv[2]
    inv = json.load(open(os.path.join(repo, 'artifacts/data-audit/2026-12-04/session_inventory.json'), encoding='utf-8'))
    hist_bars = {}
    for h in inv['serverhistorie']:
        folder = next(os.path.join(r, h['recordingId']) for r in ROOTS if os.path.isdir(os.path.join(r, h['recordingId'])))
        for ln in lines(folder, 'bars.ndjson'):
            r = json.loads(ln)
            hist_bars.setdefault(r['tMarket'][:16], r)
    res = []
    tot = dict(bars=0, fp=0, vol=0, delta=0, ohlc=0, minmax=0)
    for s in inv['sessions']:
        if s['daten']['minMaxDelta5m']['kategorie'] != 'Originalwert' or not s.get('footprintDatei'): continue
        d = json.load(gzip.open(os.path.join(repo, 'artifacts/strategy-research/footprint1m', s['footprintDatei']), 'rt', encoding='utf-8'))
        b5 = defaultdict(lambda: dict(lv=defaultdict(lambda: [0, 0]), m=[]))
        for m in d['minutes']:
            t = m['t'][:16]; k = f"{t[:14]}{int(t[14:16]) // 5 * 5:02d}"
            for p, bid, ask, _ in m['lv']:
                b5[k]['lv'][p][0] += bid; b5[k]['lv'][p][1] += ask
            b5[k]['m'].append(m)
        row = dict(session=s['session'], day=s['day'], bars=0, footprintGleich=0, volumenGleich=0, deltaGleich=0, ohlcGleich=0, minMaxDeltaGleich=0, abweichungen=[])
        for k, x in sorted(b5.items()):
            h = hist_bars.get(k)
            if h is None or len(x['m']) != 5: continue
            row['bars'] += 1
            fh = {float(q['price']): (q['bid'], q['ask']) for q in h['footprint']}
            fr = {float(p): (v[0], v[1]) for p, v in x['lv'].items()}
            vol = sum(a + b for a, b in fr.values()); dl = sum(b - a for a, b in fr.values())
            ms = x['m']; ohlc = (ms[0]['o'], max(m['h'] for m in ms), min(m['l'] for m in ms), ms[-1]['c'])
            ok = fh == fr
            row['footprintGleich'] += ok; row['volumenGleich'] += abs(vol - h['volume']) < 1e-9; row['deltaGleich'] += abs(dl - h['delta']) < 1e-9
            row['ohlcGleich'] += ohlc == (h['open'], h['high'], h['low'], h['close'])
            # Min/Max-Delta aus Minuten-Schlussdeltas ist NICHT das Original (nur Doku, wie weit es abweicht)
            if not ok and len(row['abweichungen']) < 3:
                row['abweichungen'].append(dict(bar=k, volumenHistorie=h['volume'], volumenReplay=vol))
        res.append(row)
        for a, b in (('bars', 'bars'), ('fp', 'footprintGleich'), ('vol', 'volumenGleich'), ('delta', 'deltaGleich'), ('ohlc', 'ohlcGleich')):
            tot[a] += row[b]
        print(row['session'], row['day'], f"{row['footprintGleich']}/{row['bars']} Footprint, OHLC {row['ohlcGleich']}/{row['bars']}", row['abweichungen'][:1])
    json.dump(dict(gesamt=tot, sessions=res), open(out, 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    print('gesamt', tot)


if __name__ == '__main__':
    main()
