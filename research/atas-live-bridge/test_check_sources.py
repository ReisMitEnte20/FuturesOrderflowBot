# Selbsttest der Quellenprüfung mit synthetischen Mitschnitten (keine Marktdaten): python -I test_check_sources.py
import json, os, sys, tempfile, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from check_sources import check

T0 = '2026-12-04T08:00:{:02d}.{:06d}Z'


def write(d, n, hello, prices, grid=None, hb_at='2026-12-04T08:00:59.000000Z'):
    with open(os.path.join(d, f'source-{n}.ndjson'), 'w', encoding='utf-8') as fh:
        fh.write(json.dumps(dict(type='hello', **hello), separators=(',', ':')) + '\n')
        for i, p in enumerate(prices):
            q = p if grid is None else math.floor(p / grid + 1e-9) * grid
            fh.write(json.dumps(dict(type='trade', seq=i, t=T0.format(i // 10, (i % 10) * 1000), p=q, v=1, d='Buy' if i % 2 else 'Sell'), separators=(',', ':')) + '\n')
        fh.write(json.dumps(dict(type='hb', r=hb_at, drops={}), separators=(',', ':')) + '\n')


H = lambda inst, ct, tf, tick, sid: dict(instrument=inst, chartType=ct, timeFrame=tf, tickSize=tick, sessionId=sid)
RAW = [27500 + 0.25 * (i % 9) for i in range(300)]


def case(one_m='ok'):
    d = tempfile.mkdtemp(); root, cap = os.path.split(d)
    write(d, 1, H('MNQZ6', 'TimeFrame', 'M1', 0.25, 'a'), RAW)
    if one_m == 'ok': write(d, 2, H('MNQ', 'TimeFrame', 'M1', 1, 'b'), RAW, 1.0)
    if one_m == 'stumm': write(d, 2, H('MNQ', 'TimeFrame', 'M1', 1, 'b'), [])
    if one_m == 'falsch': write(d, 2, H('MNQ', 'TimeFrame', 'M1', 1, 'b'), [p + 1 for p in RAW], 1.0)
    write(d, 3, H('MNQ', 'TimeFrame', 'M5', 1.5, 'c'), RAW, 1.5)
    write(d, 4, H('MNQ', 'RangeXV', '4', 0.5, 'e'), RAW, 0.5)
    write(d, 5, H('UNKNOWN', '', '', 0, 'z'), [])                 # vom Chart getrennte Instanz
    lines = []
    return check(root, cap, 'London', window_min=5, out=lines.append), '\n'.join(lines)


rc, txt = case('ok');      assert rc == 0, txt; assert '! 1 Bridge-Verbindung(en) ohne Chart' in txt, txt
rc, txt = case('fehlt');   assert rc == 2 and '✗ 1m Scale 4: FEHLT' in txt, txt
rc, txt = case('stumm');   assert rc == 2 and 'STUMM' in txt, txt
rc, txt = case('falsch');  assert rc == 2 and 'Preise passen nicht' in txt, txt
print('ok: 4 Fälle (vollständig, 1m fehlt, 1m stumm, 1m mit falschen Preisen)')
