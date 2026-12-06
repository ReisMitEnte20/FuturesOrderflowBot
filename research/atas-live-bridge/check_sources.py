# Quellenprüfung eines (auch noch laufenden) Bridge-Mitschnitts – NUR LESEND, liest je Datei nur den Kopf (hello) und das Ende.
# Für den Setup-Vergleich nötig, je Session:
#   Rohdaten   MNQ, Scale 1 (tickSize 0,25)           – Einzeltrades auf dem 0,25-Raster
#   1m         MNQ, TimeFrame M1, Scale 4 (tickSize 1) – Vergleich mit dem ATAS-1m-Chart, HVN-Profilverlauf
#   5m         MNQ, TimeFrame M5, Scale 6 (tickSize 1,5)
#   4RxV       MNQ, RangeXV 4, London Scale 2 (0,5) bzw. New York Scale 4 (1,0)
# „Verbunden“ allein reicht nicht: Läuft der Markt (die Rohquelle hat im Prüffenster Trades), muss jede Quelle im selben Fenster Trades
# liefern, und deren Preise müssen Trade für Trade Floor(roh/Raster)·Raster sein (gleiche Zeit, Volumen, Seite).
# Eine Bridge ohne Chart (instrument „UNKNOWN“, tickSize 0) wird eigens gemeldet: sie ist vom Chart getrennt und ersetzt keine Quelle.
# Aufruf:  python -I check_sources.py <artifacts/atas-capture> <Mitschnitt-Id> London|NewYork [--window-min 5] [--tail-mb 40]
# Rückgabe: 0 = alle Quellen in Ordnung, 2 = mindestens eine Quelle fehlt/stumm/abweichend, 3 = Markt ruhig (nicht prüfbar).
import json, math, os, re, sys
from datetime import datetime, timedelta, timezone

RAW_TICK = 0.25
NEEDS = {
    'London':  [('Rohdaten Scale 1', None, 0.25), ('1m Scale 4', 'M1', 1.0), ('5m Scale 6', 'M5', 1.5), ('4RxV Scale 2', 'RangeXV', 0.5)],
    'NewYork': [('Rohdaten Scale 1', None, 0.25), ('1m Scale 4', 'M1', 1.0), ('5m Scale 6', 'M5', 1.5), ('4RxV Scale 4', 'RangeXV', 1.0)],
}
HOWTO = {
    '1m Scale 4': 'ATAS: Chart „MNQ 1m Chart“ (MNQ, 1 Minute, Scale 4) → Indikatoren → „OF Live Bridge (read-only)“ hinzufügen (Port 5036). '
                  'Erfolg: hier erscheint eine Quelle „MNQ TimeFrame M1 · tickSize 1“ mit steigendem Tradezähler.',
    '5m Scale 6': 'ATAS: Chart „MNQ 5m Chart“ (Scale 6) → Indikatoren → „OF Live Bridge (read-only)“ hinzufügen.',
    '4RxV Scale 2': 'ATAS: Chart „MNQ 4RXV Chart“ auf Scale 2 (London) + „OF Live Bridge (read-only)“.',
    '4RxV Scale 4': 'ATAS: Chart „MNQ 4RXV Chart“ auf Scale 4 (New York) + „OF Live Bridge (read-only)“.',
    'Rohdaten Scale 1': 'ATAS: MNQ-Chart mit Scale 1 (z. B. „MNQZ6 1m Chart“) + „OF Live Bridge (read-only)“.',
}


def ts(s):
    s = s.rstrip('Z')
    if '.' in s:
        a, b = s.split('.'); s = a + '.' + b[:6]
    return datetime.fromisoformat(s).replace(tzinfo=timezone.utc)


def head_hello(path):
    with open(path, encoding='utf-8', errors='replace') as fh:
        for _ in range(200):
            line = fh.readline()
            if not line: break
            if line.startswith('{"type":"hello"'):
                try: return json.loads(line)
                except Exception: return None
    return None


def tail(path, mb):
    """Trades, letzter Heartbeat und ein eventuell erneutes hello aus dem Dateiende (ohne die ganze Datei zu lesen)."""
    size = os.path.getsize(path); trades = []; hb = None; hello = None
    with open(path, 'rb') as fh:
        if size > mb * 1_048_576:
            fh.seek(size - mb * 1_048_576); fh.readline()       # angeschnittene Zeile verwerfen
        for raw in fh:
            if raw.startswith(b'{"type":"trade"'):
                try: o = json.loads(raw)
                except Exception: continue                     # letzte Zeile kann noch geschrieben werden
                trades.append((o['t'], o['v'], o.get('d'), float(o['p'])))
            elif raw.startswith(b'{"type":"hb"'):
                try: hb = json.loads(raw)
                except Exception: pass
            elif raw.startswith(b'{"type":"hello"'):
                try: hello = json.loads(raw)
                except Exception: pass
    return trades, hb, hello


def role(h):
    inst = (h or {}).get('instrument') or ''
    tick = float((h or {}).get('tickSize') or 0)
    if inst == 'UNKNOWN' or tick == 0: return 'getrennt'
    if not re.match(r'^MNQ([FGHJKMNQUVXZ][0-9]{1,2})?$', inst): return 'anderes Instrument'
    ct = ((h.get('chartType') or '') + ' ' + (h.get('timeFrame') or '')).strip()
    if abs(tick - RAW_TICK) < 1e-9: return 'Rohdaten Scale 1'
    if 'RangeXV' in ct: return f'4RxV Scale {tick / RAW_TICK:g}'
    tf = (h.get('timeFrame') or '').upper()
    return f'{"1m" if tf == "M1" else "5m" if tf == "M5" else tf} Scale {tick / RAW_TICK:g}'


def compare(raw, grp, grid):
    """Trade für Trade ab dem ersten gemeinsamen Trade: gleiche Zeit/Volumen/Seite, Preis = Floor(roh/Raster)·Raster."""
    if not raw or not grp: return 0, 0, None
    key = {}
    for i, a in enumerate(raw): key.setdefault(a[:3], i)
    j0 = next((j for j, b in enumerate(grp) if b[:3] in key), None)
    if j0 is None: return 0, 0, 'kein gemeinsamer Trade im Prüffenster'
    i = key[grp[j0][:3]]; n = ok = 0; bad = None
    for a, b in zip(raw[i:], grp[j0:]):
        n += 1
        if a[:3] == b[:3] and abs(math.floor(a[3] / grid + 1e-9) * grid - b[3]) < 1e-9: ok += 1
        elif bad is None: bad = f'Trade {n}: roh {a} ↔ {b}'
    return n, ok, bad


def check(root, cap, session, window_min=5, tail_mb=40, out=print):
    d = os.path.join(root, cap)
    files = sorted((f for f in os.listdir(d) if f.startswith('source-')), key=lambda x: int(x.split('-')[1].split('.')[0]))
    src = {}
    for f in files:
        p = os.path.join(d, f)
        h0 = head_hello(p); tr, hb, h1 = tail(p, tail_mb)
        h = h1 or h0
        src[f] = dict(hello=h, role=role(h), trades=tr, hb=hb)
    ends = [ts(s['hb']['r']) for s in src.values() if s['hb'] and s['hb'].get('r')]
    if not ends: out('Quellenprüfung: noch keine Heartbeats – Bridges nicht verbunden.'); return 2
    t1 = max(ends); t0 = t1 - timedelta(minutes=window_min)
    win = lambda tr: [x for x in tr if t0 <= ts(x[0]) <= t1]
    out(f'Quellenprüfung {cap} · {session} · Prüffenster {t0:%d.%m. %H:%M:%S}–{t1:%H:%M:%S} UTC ({window_min} min, je Datei nur das Ende)')
    for f, s in src.items():
        h = s['hello'] or {}
        drops = {k: v for k, v in ((s['hb'] or {}).get('drops') or {}).items() if not k.startswith('offline')}
        out(f'  {f}: {s["role"]:<18} | {h.get("instrument")} {h.get("chartType")} {h.get("timeFrame") or ""} tickSize {h.get("tickSize")} '
            f'| Trades im Fenster {len(win(s["trades"]))} | Drops nach Verbindung {drops or 0} | Sitzung {str(h.get("sessionId"))[:8]}')
    raws = [f for f, s in src.items() if s['role'] == 'Rohdaten Scale 1']
    raw_w = max((win(src[f]['trades']) for f in raws), key=len, default=[])   # Rohquelle mit den meisten Trades im Fenster
    market = len(raw_w) > 0
    worst = 0
    for name, tf, grid in NEEDS[session]:
        cand = [f for f, s in src.items() if s['role'] == name]
        if not cand:
            out(f'  ✗ {name}: FEHLT. {HOWTO.get(name, "")}'); worst = 2; continue
        f = max(cand, key=lambda x: len(win(src[x]['trades'])))
        w = win(src[f]['trades'])
        if name.startswith('Rohdaten'):
            frac = sorted({round(x[3] % 1, 2) for x in w})
            if not w: out(f'  ? {name}: {f} verbunden, aber keine Trades im Fenster (Markt ruhig oder Feed weg)'); worst = max(worst, 3)
            else: out(f'  ✓ {name}: {f} · {len(w)} Einzeltrades · Nachkomma {frac}')
            continue
        if not market:
            out(f'  ? {name}: {f} verbunden · nicht prüfbar, die Rohquelle hat im Fenster keine Trades'); worst = max(worst, 3); continue
        if not w:
            out(f'  ✗ {name}: {f} verbunden, aber STUMM – 0 Trades bei {len(raw_w)} Rohtrades im selben Fenster. {HOWTO.get(name, "")}'); worst = 2; continue
        # gegen die Rohquelle mit der größten zeitlichen Überdeckung (nach Neuverbindungen kann es mehrere geben)
        n, ok, bad, rf = max((compare(win(src[r]['trades']), w, grid) + (r,) for r in raws), key=lambda x: x[0])
        if n == 0:
            out(f'  ? {name}: {f} · {len(w)} Trades, aber keine zeitliche Überdeckung mit einer Rohquelle im Fenster – Preise nicht prüfbar'); worst = max(worst, 3)
        elif ok == n: out(f'  ✓ {name}: {f} · {len(w)} Trades · {ok}/{n} Trade für Trade = Floor(roh/{grid:g})·{grid:g} (gegen {rf})')
        else: out(f'  ✗ {name}: {f} · Preise passen nicht zur Rohquelle ({ok}/{n}; {bad})'); worst = 2
    det = [f for f, s in src.items() if s['role'] == 'getrennt']
    if det:
        ids = sorted({str((src[f]['hello'] or {}).get('sessionId'))[:8] for f in det})
        out(f'  ! {len(det)} Bridge-Verbindung(en) ohne Chart ({", ".join(det)}; Instanz {", ".join(ids)}): instrument UNKNOWN, tickSize 0, keine Trades. '
            'Das ist eine vom Chart getrennte Bridge-Instanz (z. B. nach Entfernen aus einem Chart weiterlaufender Sender). Sie ersetzt keine Quelle; '
            'ATAS-Neustart beendet sie.')
    out('  → Ergebnis: ' + {0: 'alle Quellen in Ordnung', 2: 'QUELLE FEHLT/STUMM/ABWEICHEND – vor Sessionbeginn beheben', 3: 'nicht vollständig prüfbar (Markt ruhig oder keine zeitliche Überdeckung mit der Rohquelle) – erneut prüfen, wenn gehandelt wird'}[worst])
    return worst


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    a = sys.argv[1:]
    opt = lambda k, dflt: int(a[a.index(k) + 1]) if k in a else dflt
    sys.exit(check(a[0], a[1], a[2], opt('--window-min', 5), opt('--tail-mb', 40)))
