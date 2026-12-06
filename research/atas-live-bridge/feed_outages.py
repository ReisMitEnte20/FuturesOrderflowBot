# Belegte Ausfälle des ATAS-Datenanschlusses aus dem ATAS-Log (NUR LESEND) für einen Mitschnitt – Grundlage, um eine Datenlücke als
# „Feed-Ausfall (durch Verbindungsdaten belegt)“ von einer Börsenpause bzw. einer unbelegten Lücke zu unterscheiden.
# Ausgegeben werden nur Zeiten (UTC), Log-Datei und Zeilennummern – keine Connector-Kennungen, Konten oder Logtexte.
#   python -I feed_outages.py <artifacts/atas-capture> <Mitschnitt-Id> <ATAS-Log> [<ATAS-Log> …]
#   → artifacts/atas-capture-feed/<Mitschnitt-Id>.json (der Mitschnitt selbst bleibt unverändert)
# Erkannt: „Connectors : Disconnecting …“ / „… disconnected.“ bis „Connectors : … connected.“ sowie „Connection lost“ bis „Connected.“.
# Die Logzeiten sind Ortszeit dieses Rechners; Umrechnung nach UTC mit der lokalen Zeitzone (inkl. Sommerzeit).
import json, os, re, sys
from datetime import datetime, timezone

LINE = re.compile(r'^(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d,\d{3}) .*?(INFO|WARN|ERROR)\s+(\S.*?)\s*:\s(.*)$')


def utc(s):
    return datetime.strptime(s, '%Y-%m-%d %H:%M:%S,%f').astimezone(timezone.utc)


def outages(paths):
    res = []; open_at = None
    for path in paths:
        name = os.path.basename(path)
        with open(path, encoding='utf-8', errors='replace') as fh:
            for no, line in enumerate(fh, 1):
                m = LINE.match(line)
                if not m: continue
                t, _, logger, msg = m.groups()
                conn = re.search(r'ic\[[^\]]*\]$', logger) is not None          # Logger des Rithmic-Connectors (Name gekürzt)
                down = (logger == 'Connectors' and msg.startswith('Disconnecting Rithmic')) or (conn and 'Connection lost' in msg)
                up = (logger == 'Connectors' and re.search(r'^Rithmic\[[^\]]*\] connected\.', msg.strip()) is not None)                     or (conn and (msg.strip() == 'Connected.' or msg.startswith('Alert LoginComplete @ (TradingSystem)')))
                if down and open_at is None: open_at = (utc(t), name, no)
                elif up and open_at is not None:
                    a, an, ano = open_at
                    res.append({'fromUtc': a.isoformat().replace('+00:00', 'Z'), 'toUtc': utc(t).isoformat().replace('+00:00', 'Z'),
                                'evidence': f'{an} Zeile {ano} (getrennt) → {name} Zeile {no} (verbunden)'})
                    open_at = None
    return res


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    root, cap, logs = sys.argv[1], sys.argv[2], sys.argv[3:]
    # nur Ausfälle, die den Mitschnitt berühren (Verbindung der Bridge bis letzter Heartbeat)
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    from check_sources import head_hello, tail, ts
    files = [os.path.join(root, cap, f) for f in os.listdir(os.path.join(root, cap)) if f.startswith('source-')]
    c0 = min(ts(h['startedUtc']) for h in (head_hello(f) for f in files) if h and h.get('startedUtc'))
    c1 = max(ts(hb['r']) for hb in (tail(f, 1)[1] for f in files) if hb and hb.get('r'))
    out = [o for o in outages(logs) if ts(o['fromUtc']) < c1 and ts(o['toUtc']) > c0]
    d = os.path.join(os.path.dirname(os.path.abspath(root)), 'atas-capture-feed'); os.makedirs(d, exist_ok=True)
    f = os.path.join(d, cap + '.json')
    json.dump({'capture': cap, 'source': 'ATAS-Log', 'outages': out}, open(f, 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    for o in out: print(o['fromUtc'], '→', o['toUtc'], '|', o['evidence'])
    print(f'{len(out)} Ausfälle → {f}')
