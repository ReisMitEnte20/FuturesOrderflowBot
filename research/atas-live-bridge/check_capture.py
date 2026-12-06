# Prüft einen Bridge-Mitschnitt (artifacts/atas-capture/<id>) NUR LESEND und streamend gegen die Voraussetzungen des Setup-Vergleichs:
#  - belegte Einzeltrades auf dem 0,25-Raster (Quelle mit tickSize 0.25 = Chart-Scale 1; gruppierte Charts liefern gruppierte Preise)
#  - 4RxV-Quelle mit der Session-Scale (London 2 → Raster 0,5, New York 4 → Raster 1,0) und offenen Zwischenständen (Start C)
#  - Lücken (Abstand zwischen Heartbeats/Trades) und Drops nach dem Verbindungsaufbau
#  - Vorgeschichte: Heavy Absorption braucht 100 vollständige 1m-Kerzen, HVN (m30) vollständige Profile; „HVN nicht erfüllt“ braucht nach
#    der geltenden Regel 2530 vollständige 1m-Kerzen seit Datenbeginn.
# Quellen je Session (Rohdaten Scale 1, 1m Scale 4, 5m Scale 6, 4RxV): check_sources.py, am Ende mit ausgegeben.
# Aufruf:  python -I check_capture.py <Pfad zu artifacts/atas-capture> <Mitschnitt-Id> [London|NewYork] [YYYY-MM-DD]
import json, os, sys, math
from datetime import datetime, timedelta, timezone

def ts(s):
    s = s.rstrip('Z')
    if '.' in s:
        a, b = s.split('.'); s = a + '.' + b[:6]
    return datetime.fromisoformat(s).replace(tzinfo=timezone.utc)

SESS = {'London': ('08:00', '11:00', 2), 'NewYork': ('14:30', '17:00', 4)}   # UTC im Dezember (Sessionplan, Winterzeit)

def scan(path):
    hello = None; n = 0; first = last = None; fr = set(); drops = {}; first_hb = None; max_gap = 0.0; gap_at = None; prev = None
    snaps = 0; hist = 0; live = 0; bad = 0; hist_first = None
    with open(path, encoding='utf-8') as fh:
        for line in fh:
            try: o = json.loads(line)
            except Exception: bad += 1; continue
            t = o.get('type')
            if t == 'hello' and hello is None: hello = o
            elif t == 'trade':
                n += 1; mt = ts(o['t']); first = first or mt; last = mt
                fr.add(round(float(o['p']) % 1, 2))
                if prev is not None and (mt - prev).total_seconds() > max_gap: max_gap = (mt - prev).total_seconds(); gap_at = prev
                prev = mt
            elif t == 'hb':
                first_hb = first_hb or o.get('r') or o.get('t')
                if isinstance(o.get('drops'), dict): drops = o['drops']
            elif t == 'bar':
                if o.get('hist'):
                    hist += 1
                    if o.get('t'): hist_first = min(hist_first, ts(o['t'])) if hist_first else ts(o['t'])
                elif o.get('closed') is False: snaps += 1
                else: live += 1
    return dict(hello=hello or {}, trades=n, first=first, last=last, fractions=sorted(fr), drops=drops, max_gap=max_gap, gap_at=gap_at,
                snaps=snaps, hist=hist, live=live, bad=bad, hist_first=hist_first,
                connected=ts(hello['startedUtc']) if hello and hello.get('startedUtc') else None)

def main():
    sys.stdout.reconfigure(encoding="utf-8")
    root, cap = sys.argv[1], sys.argv[2]
    sess = sys.argv[3] if len(sys.argv) > 3 else None
    d = os.path.join(root, cap)
    files = sorted((f for f in os.listdir(d) if f.startswith('source-')), key=lambda x: int(x.split('-')[1].split('.')[0]))
    res = {}
    for f in files:
        r = scan(os.path.join(d, f)); res[f] = r; h = r['hello']
        runtime_drops = {k: v for k, v in r['drops'].items() if not k.startswith('offline')}
        print(f"{f}: {h.get('chartType')} {h.get('timeFrame') or ''} tickSize {h.get('tickSize')} | Trades {r['trades']} "
              f"{r['first'] and r['first'].strftime('%d.%m. %H:%M:%S')} → {r['last'] and r['last'].strftime('%H:%M:%S')} UTC | Nachkomma {r['fractions'][:4]} | "
              f"größte Trade-Lücke {r['max_gap']:.1f} s | Drops nach Verbindung {runtime_drops or 0} (vor Verbindung {r['drops'] or 0}) | "
              f"Zwischenstände {r['snaps']} · Hist {r['hist']} (ab {r['hist_first'] and r['hist_first'].strftime('%d.%m. %H:%M')}) · Live-Kerzen {r['live']} | "
              f"verbunden {r['connected'] and r['connected'].strftime('%d.%m. %H:%M:%S')} | Kontrakt {h.get('instrument')} | defekte Zeilen {r['bad']}")
    raw = [f for f, r in res.items() if r['hello'].get('tickSize') == 0.25 and r['trades'] > 0]
    print('\nRohquelle (tickSize 0,25, Einzeltrades):', raw or 'FEHLT – gruppierte Charts liefern gruppierte Preise; MNQ-Chart mit Scale 1 + Bridge nötig')
    for name, (a, b, scale) in SESS.items():
        if sess and name != sess: continue
        rx = [f for f, r in res.items() if (r['hello'].get('chartType') or '').lower().startswith('rangexv') and abs((r['hello'].get('tickSize') or 0) - 0.25 * scale) < 1e-9]
        print(f"4RxV Scale {scale} ({name}):", rx or 'FEHLT', '| Zwischenstände', [res[f]['snaps'] for f in rx])
    src = raw[0] if raw else max(res, key=lambda f: res[f]['trades'])
    r = res[src]
    if not r['first']: print('\nKeine Trades.'); return
    start = r['first'].replace(second=0, microsecond=0) + timedelta(minutes=1)          # erste vollständige 1m-Kerze
    ha = start + timedelta(minutes=100)
    hvn_prof = start.replace(minute=0 if start.minute == 0 else (30 if start.minute <= 30 else 0)) + (timedelta(hours=1) if start.minute > 30 else timedelta(0))
    if hvn_prof < start: hvn_prof += timedelta(minutes=30)
    hvn_full = start + timedelta(minutes=2530)
    print(f"\nAuswertbar ab (Quelle {src}, erste vollständige 1m-Kerze {start:%d.%m. %H:%M} UTC):")
    print(f"  5m-Level: ab {(start + timedelta(minutes=(5 - start.minute % 5) % 5 + 5)):%d.%m. %H:%M} UTC (erste vollständige 5m-Kerze geschlossen)")
    print(f"  Heavy Absorption: ab {ha:%d.%m. %H:%M} UTC (100 vollständige 1m-Kerzen)")
    print(f"  HVN „erfüllt“: Zonen aus Profilen ab {hvn_prof:%d.%m. %H:%M} UTC (Profilbeginn nach Datenbeginn)")
    print(f"  HVN „nicht erfüllt“: ab {hvn_full:%d.%m. %H:%M} UTC rechnerisch (2530 vollständige 1m-Kerzen; Handelspausen verschieben das nach hinten)")
    print(f"  Datenende: {r['last']:%d.%m. %H:%M:%S} UTC")
    obs = min(x for x in [r['connected'], r['first']] if x)
    for f, x in res.items():
        hh = x['hello']
        if (hh.get('timeFrame') or '').upper() == 'M1' and hh.get('tickSize') == 1 and x['hist_first']:
            ok = x['hist_first'] >= obs
            print(f"  HVN-Profilverlauf ({f}, 1m Scale 4, verbunden {x['connected']:%d.%m. %H:%M}): Chart geladen ab {x['hist_first']:%d.%m. %H:%M} UTC, "
                  f"Footprint ab {obs:%d.%m. %H:%M:%S} → {'vollständig – „nicht erfüllt“ belegbar' if ok else 'Kerzen ohne Footprint – fehlender Treffer bleibt „nicht auswertbar“'}")
    if len(sys.argv) > 5:
        planned = ts(sys.argv[5])
        print(f"\nGeplanter Beginn {planned:%d.%m. %H:%M} UTC · tatsächlich beobachtet ab {obs:%d.%m. %H:%M:%S} UTC"
              + (f" · FEHLENDER VORLAUF {(obs - planned).total_seconds() / 60:.0f} min" if obs > planned + timedelta(minutes=2) else " · Vorlauf vollständig"))
    if sess:
        a_, b_, _ = SESS[sess]
        day = sys.argv[4] if len(sys.argv) > 4 else r['last'].strftime('%Y-%m-%d')
        s0 = ts(f"{day}T{a_}:00"); s1 = ts(f"{day}T{b_}:00")
        print(f"\nSession {sess} {day} {a_}–{b_} UTC: Daten decken ab {'JA' if r['first'] <= s0 and r['last'] >= s1 else 'NEIN'} "
              f"(Daten {r['first']:%d.%m. %H:%M} → {r['last']:%d.%m. %H:%M})")

if __name__ == '__main__':
    main()
    # Quellenprüfung (alle vier Quellen, Trade für Trade gegen die Rohquelle am Ende des Mitschnitts)
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    from check_sources import check
    print()
    check(sys.argv[1], sys.argv[2], sys.argv[3] if len(sys.argv) > 3 else 'London')
