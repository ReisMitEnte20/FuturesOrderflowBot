# Vergleicht TickStore (Tagesdatei .jsonl.gz + Teildateien) mit dem Bridge-Mitschnitt in einem Zeitfenster.
# Aufruf: python -I recover_compare.py <contractDir> <day yyyy-mm-dd> <bridge.ndjson> <fromIso> <toIso>
# Nur lesend. Ausgabe: Summen, Minuten mit Abweichung, exakte Uebereinstimmung (ms, Preis, Menge, Seite).
import sys, gzip, json, os, glob, collections

cdir, day, bridge, t0, t1 = sys.argv[1:6]

def norm_t(t):  # -> 'YYYY-MM-DDTHH:MM:SS.mmm'
    t = t.rstrip('Z')
    if '.' in t:
        a, b = t.split('.', 1)
        return a + '.' + (b + '000')[:3]
    return t + '.000'

lo, hi = norm_t(t0), norm_t(t1)
store = collections.Counter(); store_min = collections.defaultdict(lambda: [0, 0.0])
def add_store(line):
    if not line.startswith('{"t":"'): return
    try: d = json.loads(line)
    except Exception: return
    t = norm_t(d['t'])
    if not (lo <= t < hi): return
    store[(t, float(d['p']), float(d['q']), d['a'])] += 1
    m = store_min[t[:16]]; m[0] += 1; m[1] += float(d['q'])

files = []
if cdir.endswith('.jsonl'):
    files = [cdir]
gz = os.path.join(os.path.dirname(cdir) if cdir.endswith('.jsonl') else cdir, day + '.jsonl.gz')
if not files and os.path.exists(gz): files.append(gz)
if not cdir.endswith('.jsonl'): files += sorted(glob.glob(os.path.join(cdir, 'parts', day, '*.jsonl')))
for f in files:
    op = gzip.open if f.endswith('.gz') else open
    with op(f, 'rt', encoding='utf-8', errors='replace') as h:
        for line in h: add_store(line.strip())

br = collections.Counter(); br_min = collections.defaultdict(lambda: [0, 0.0])
with open(bridge, 'r', encoding='utf-8', errors='replace') as h:
    for line in h:
        if not line.startswith('{"type":"trade"'): continue
        try: d = json.loads(line)
        except Exception: continue
        t = norm_t(d['t'])
        if not (lo <= t < hi): continue
        side = {'Buy': 'B', 'Sell': 'S'}.get(d.get('d'), 'U')
        br[(t, float(d['p']), float(d['v']), side)] += 1
        m = br_min[t[:16]]; m[0] += 1; m[1] += float(d['v'])

ns, nb = sum(store.values()), sum(br.values())
common = sum((store & br).values())
print('files', len(files), [os.path.basename(f) for f in files][:6])
print('window', lo, '->', hi)
print('store ticks', ns, 'qty', sum(v[1] for v in store_min.values()))
print('bridge ticks', nb, 'qty', sum(v[1] for v in br_min.values()))
print('exact match (ms,price,qty,side)', common, f'= {100*common/max(nb,1):.2f}% of bridge')
mins = sorted(set(store_min) | set(br_min))
diff = [(m, store_min[m][0] if m in store_min else 0, br_min[m][0] if m in br_min else 0) for m in mins
        if (store_min[m][0] if m in store_min else 0) != (br_min[m][0] if m in br_min else 0)]
print('minutes', len(mins), 'with count difference', len(diff))
for m, a, b in diff[:25]: print('  ', m, 'store', a, 'bridge', b)
missing = [m for m in mins if m not in store_min]
print('minutes only in bridge (store empty):', len(missing), missing[:5], '...' if len(missing) > 5 else '')
