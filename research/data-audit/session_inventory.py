"""Inventar der Session-Tage (London/New York) für Kerzen- und Orderflow-Läufe – nur lesend, streamend, keine Rohdaten im Ergebnis.

Grundlage der Sessionliste ist days.json der Kerzenextraktion (dieselbe Jobauswahl wie Strategiesuche V2 → 448 genutzte Session-Tage).
Je Session werden Aufnahmeordner, Herkunft, Recorder-Ströme, Serverhistorie und echte Tickmitschnitte zugeordnet und die verfügbaren
Datenarten mit einer von vier Kategorien belegt:
  Originalwert | aus belegten Originaldaten berechnet | nur näherungsweise rekonstruierbar | fehlt
Fehlende Werte sind nie 0/null, sondern „fehlt“ mit Grund.

Aufruf: python -X utf8 session_inventory.py <repo_root> <out_json>
"""
import io, json, os, re, sys
from datetime import datetime, timedelta, timezone
import pyarrow as pa

ROOTS = {'NY-Ordner': 'F:/ATAS_Data/ATAS_Data Collection/Recordings', 'London-Ordner': 'F:/ATAS_Data/ATAS_Data Collection(London)/Recordings'}
ORIG, CALC, APPROX, MISSING = 'Originalwert', 'aus belegten Originaldaten berechnet', 'nur näherungsweise rekonstruierbar', 'fehlt'


def lines(folder, name):
    p = os.path.join(folder, name)
    if os.path.exists(p):
        with open(p, encoding='utf-8') as f:
            yield from f
        return
    z = p + '.zst'
    if not os.path.exists(z):
        return
    with pa.input_stream(z, compression='zstd') as s:
        yield from io.TextIOWrapper(s, encoding='utf-8')


def has(folder, name):
    return os.path.exists(os.path.join(folder, name)) or os.path.exists(os.path.join(folder, name + '.zst'))


def find_rec(rid):
    for label, root in ROOTS.items():
        p = os.path.join(root, rid)
        if os.path.isdir(p):
            return label, p
    return None, None


def parse(s):
    m = re.match(r'(\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d)(?:\.(\d+))?(Z|[+-]\d\d:\d\d)?$', s.strip())
    frac = (m.group(2) or '0')[:6].ljust(6, '0')
    return datetime.fromisoformat(f'{m.group(1)}.{frac}+00:00') if m.group(3) in (None, 'Z', '+00:00') else datetime.fromisoformat(f'{m.group(1)}.{frac}{m.group(3)}')


def bars_stats(folder):
    """bars.ndjson: Anzahl, Zeitrahmen (Median-Abstand), Zeitraum, Historien-Schnappschuss (alle cbAtFlush gleich), Felder."""
    n = 0; times = []; cbs = set(); fields = set(); fp = 0
    for ln in lines(folder, 'bars.ndjson'):
        try: r = json.loads(ln)
        except Exception: continue
        n += 1
        times.append(r['tMarket'][:19]); cbs.add(r.get('cbAtFlush'))
        if n <= 3: fields |= set(r.keys())
        if r.get('footprint'): fp += 1
    if n == 0:
        return None
    ts_ = sorted(times)
    gaps = sorted((datetime.fromisoformat(b) - datetime.fromisoformat(a)).total_seconds() / 60 for a, b in zip(ts_, ts_[1:]))
    tf = gaps[len(gaps) // 2] if gaps else None
    return dict(bars=n, timeframeMin=tf, first=ts_[0], last=ts_[-1], historySnapshot=len(cbs) == 1 and n > 50, withFootprint=fp,
                hasMinMaxDelta='minDelta' in fields and 'maxDelta' in fields)


def main():
    repo, out = sys.argv[1], sys.argv[2]
    days = json.load(open(os.path.join(repo, 'artifacts/strategy-research/candles/days.json'), encoding='utf-8'))
    origin = {r['recordingId']: r for r in json.load(open(os.path.join(repo, 'artifacts/data-audit/2026-11-30/herkunft_inventar.json'), encoding='utf-8'))['rows']}
    fp_idx_p = os.path.join(repo, 'artifacts/strategy-research/footprint1m/index.json')
    fp_idx = {(r['session'], r['day']): r for r in json.load(open(fp_idx_p, encoding='utf-8'))['sessions']} if os.path.exists(fp_idx_p) else {}

    # ---- Live-Aufnahmen: Serverhistorie (bars.ndjson-Schnappschuss) und echte Einzeltrades (Zeitraum) ----
    history = []; live_spans = []
    for rid, o in origin.items():
        if not o.get('live'): continue
        label, folder = find_rec(rid)
        if not folder: continue
        st = bars_stats(folder) if has(folder, 'bars.ndjson') else None
        if st and st['historySnapshot']:
            history.append(dict(recordingId=rid, ordner=label, **st))
        if o.get('firstMarketUtc') and o.get('durationSec'):
            t0 = parse(o['firstMarketUtc'])
            live_spans.append((rid, t0, t0 + timedelta(seconds=o['durationSec']), o.get('drops') or 0))
    print('Serverhistorie-Schnappschüsse:', len(history), ' Live-Tickspannen:', len(live_spans), flush=True)

    sessions = []
    for d in days['days']:
        rid = d['recordingId']; label, folder = find_rec(rid)
        o = origin.get(rid, {})
        start, end = parse(d['start']), parse(d['end'])
        rec = dict(recordingId=rid, ordner=label, gefunden=folder is not None)
        if folder:
            meta = json.load(open(os.path.join(folder, 'meta.json'), encoding='utf-8')) if has(folder, 'meta.json') and os.path.exists(os.path.join(folder, 'meta.json')) else {}
            summ = json.load(open(os.path.join(folder, 'summary.json'), encoding='utf-8')) if os.path.exists(os.path.join(folder, 'summary.json')) else {}
            rec.update(recorder=meta.get('recorder'), streams=meta.get('streams'), summaryClean=summ.get('clean'), totalDrops=summ.get('totalDrops'),
                       archiviert=not os.path.exists(os.path.join(folder, 'ticks.ndjson')) and os.path.exists(os.path.join(folder, 'ticks.ndjson.zst')))
            bs = bars_stats(folder) if has(folder, 'bars.ndjson') else None
            rec['barsNdjson'] = bs
        gen = o.get('origin') == 'Generierte Replay-Ticks'
        # Serverhistorie (Original-5m mit Min/Max-Delta) für dieses Fenster?
        hist = [h for h in history if h['timeframeMin'] == 5 and h['first'] <= d['start'][:19] and h['last'] >= (end - timedelta(minutes=5)).strftime('%Y-%m-%dT%H:%M:%S')]
        # echte Einzeltrades (Live) im Fenster?
        live = [(r, a, b) for (r, a, b, dr) in live_spans if a < end and b > start]
        live_min = sum((min(b, end) - max(a, start)).total_seconds() / 60 for (_, a, b) in live)
        fpi = fp_idx.get((d['session'], d['day']))
        exp = d['minutesExpected']; have = d['minutes']

        def cap(cat, quelle, notiz=None, **kw):
            return dict(kategorie=cat, quelle=quelle, notiz=notiz, **kw)

        caps = {}
        if not d['used']:
            caps['grund'] = d['reason']
        caps['ohlc1m'] = cap(CALC if gen else MISSING, '1m-Kerze aus den generierten Replay-Ticks (je Minute erster/höchster/tiefster/letzter Preis)',
                             'Generierung je Minute aus der Original-1m-Kerze; 5m-OHLC gegen ATAS-Serverhistorie geprüft (siehe Doku).' if gen else 'Herkunft unbekannt')
        caps['volumen1m'] = cap(CALC if gen else MISSING, 'Summe der Tradevolumen je Minute')
        caps['delta1m'] = cap(CALC if gen else MISSING, 'Ask-Volumen (Aggressor Buy) − Bid-Volumen (Sell) je Minute, Schlusswert der Minute',
                              'Bid/Ask je Preisstufe original erhalten (5m: 35/35 identisch mit Serverhistorie).')
        caps['footprint1m'] = cap(CALC if gen else MISSING, 'Bid×Ask je Rohpreis (Auflösung 1 Tick = 0,25; Scale 1); Chart-Zeilen (1m Scale 4 = 1,00) durch Gruppieren',
                                  'Zeilen der Minute original; Reihenfolge innerhalb der Minute erfunden.', aufloesung='0,25 (1 Tick)', skala='roh 1, Chart 1m Scale 4')
        caps['minMaxDelta1m'] = cap(MISSING, 'würde die Tradefolge innerhalb der Minute brauchen',
                                    'Replay-Werte entstehen aus der erfundenen Reihenfolge (Serverhistorie vs. Replay 0/35 gleich) → nicht verwendet; nie aus dem Schlussdelta abgeleitet.')
        caps['minMaxDelta5m'] = (cap(ORIG, f'ATAS-Serverhistorie {hist[0]["recordingId"]} (5m-Chart)') if hist
                                 else cap(MISSING, 'nur in Serverhistorie-Schnappschüssen von Live-Aufnahmen', 'kein Schnappschuss deckt dieses Fenster'))
        caps['cvd'] = cap(CALC if gen else MISSING, 'kumuliertes 1m-Delta ab Sessionbeginn (Reset je Session)', 'nur auf 1m-Schlüssen, nicht intrabar')
        caps['vwapPocVaHvn'] = cap(CALC if gen else MISSING, 'aus Volumen je Preisstufe (Footprint) der bereits geschlossenen 1m-Kerzen',
                                   'Profilfenster je Variante dokumentiert; Historie nur ab Sessionbeginn (kein Overnight) → HVN „nicht erfüllt“ nie belegbar (2530 Kerzen nötig).')
        caps['heavyAbsorption'] = cap(CALC if gen else MISSING, 'Regel HeavyAbsorptionRule (privates Modul; Lookback 100, Faktor 2,0, nur Docht) auf geschlossenen 1m-Footprints',
                                      'erst ab der 100. 1m-Kerze der Session auswertbar; Intrabar-Erscheinen nicht belegbar (nur Zustand am 1m-Schluss).')
        caps['indikatorAusgaben'] = cap(MISSING, 'keine Indikator-Ausgaben in den Collections/Aufnahmen gespeichert')
        caps['rangeXv4Nativ'] = cap(MISSING, 'Aufnahmen enthalten keine 4RxV-Kerzen (Recorder lief auf dem 5m-Chart)')
        caps['rangeXv4Intrabar'] = (cap(APPROX, 'aus generierten Ticks baubar, Pfad innerhalb der Minute erfunden', 'nicht für Einstiege verwendet')
                                    if gen else cap(MISSING, 'Herkunft unbekannt'))
        caps['echteTradefolge'] = (cap(ORIG, 'Live-Mitschnitt', f'{live_min:.0f} von {exp} Sessionminuten', aufnahmen=[r for (r, _, _) in live])
                                   if live_min > 0 else cap(MISSING, 'nur generierte Ticks (CandlesAndGeneratedBestPrices)'))
        caps['historie'] = dict(kategorie=CALC if gen else MISSING, quelle='nur Sessionfenster', vorlaufMinuten=0,
                                notiz='Keine Kerzen vor Sessionbeginn; Lücken = fehlende Minuten im Fenster.')
        sessions.append(dict(session=d['session'], day=d['day'], start=d['start'], end=d['end'], jobId=d['jobId'], collection=d['collection'],
                             used=d['used'], reason=d['reason'], minutes=have, minutesExpected=exp, fehlendeMinuten=exp - have,
                             herkunft=o.get('origin', 'Herkunft unbekannt'), herkunftBeleg=o.get('evidence'), aufnahme=rec,
                             footprintDatei=(fpi or {}).get('file'), footprintZeilen=(fpi or {}).get('rows'),
                             aggressorUnbekannt=(fpi or {}).get('aggressorUnknown'), minutenErsterTickAuf00=(fpi or {}).get('minutesFirstTickOn00'),
                             daten=caps))

    used = [s for s in sessions if s['used']]
    def n(pred): return sum(1 for s in used if pred(s))
    summary = dict(
        sessionTage=len(used), london=n(lambda s: s['session'] == 'London'), newYork=n(lambda s: s['session'] == 'NewYork'),
        kalendertage=len({s['day'] for s in used}),
        kerzen=n(lambda s: s['daten']['ohlc1m']['kategorie'] != MISSING),
        orderflow1m=n(lambda s: s['daten']['footprint1m']['kategorie'] != MISSING and s.get('footprintDatei')),
        echter4RxV=n(lambda s: s['daten']['echteTradefolge']['kategorie'] == ORIG and s['daten']['echteTradefolge']['notiz'].startswith(str(s['minutesExpected']))),
        echteTradesTeilweise=n(lambda s: s['daten']['echteTradefolge']['kategorie'] == ORIG),
        serverhistorie5m=n(lambda s: s['daten']['minMaxDelta5m']['kategorie'] == ORIG),
        nichtGenutzt=[dict(session=s['session'], day=s['day'], grund=s['reason']) for s in sessions if not s['used']],
    )
    res = dict(schema='session-inventory-1', erstellt=datetime.now(timezone.utc).isoformat(),
               grundlage='artifacts/strategy-research/candles/days.json (Jobauswahl der Strategiesuche V2), herkunft_inventar.json 2026-11-30, Aufnahmeordner beider Collections',
               kategorien=[ORIG, CALC, APPROX, MISSING], zusammenfassung=summary, serverhistorie=history, sessions=sessions)
    os.makedirs(os.path.dirname(out), exist_ok=True)
    json.dump(res, open(out, 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    print(json.dumps(summary, ensure_ascii=False, indent=1))


if __name__ == '__main__':
    main()
