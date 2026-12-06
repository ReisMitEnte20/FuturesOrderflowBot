# Liest eine KOPIE eines ATAS-Workspaces (*.ws, JSON) nur lesend und listet je Chart-Panel Kontrakt-Id, Charttyp/Periode
# (TimeFrame), Sessionvorlage und jede Indikatorinstanz (Panel, Typ, Name, sichtbar, fachliche Parameter ohne Farben/Schriften).
# Konten, Connector-Kennungen und Logger-IDs werden NICHT ausgegeben. Nie die Originaldatei in %APPDATA% bearbeiten.
#   python -I -X utf8 parse_workspace.py <Kopie.ws> [full] > inventar.json
import json, sys

ws = json.load(open(sys.argv[1], encoding='utf-8-sig'))
mode = sys.argv[2] if len(sys.argv) > 2 else 'summary'

def loads(x):
    if isinstance(x, str):
        try: return json.loads(x)
        except Exception: return x
    return x

def short_type(t):
    return t.split(',')[0] if isinstance(t, str) else t

charts = []
for p in ws['Panels']:
    par = p.get('Parameter') or {}
    if 'ChartSettings' not in str(par.get('$type', '')):
        charts.append({'id': p['Id'], 'title': p.get('Title'), 'kind': short_type(par.get('$type')), 'keys': sorted(k for k in par.keys() if k != '$type')})
        continue
    tpl = par.get('Template') or {}
    secret = ('account', 'connector', 'logger', 'trader')
    top = {k: v for k, v in par.items() if k not in ('Template', 'DrawingObjectses', '$type') and not isinstance(v, (dict, list))
           and not any(x in k.lower() for x in secret)}
    tf = par.get('TimeFrame') or {}
    pp = tf.get('PeriodParameters') or {}
    top['TimeFrame'] = {'ChartType': tf.get('Period'), 'Period': pp.get('Period', pp.get('TimeFrame')), 'DefaultDaysToLoad': pp.get('DefaultDaysToLoad')}
    top['TradingSessionId'] = (par.get('TradingSession') or {}).get('Id')
    tpl_top = {k: v for k, v in tpl.items() if k not in ('Panels', '$type') and not isinstance(v, (list,))}
    inds = []
    for pi, panel in enumerate(tpl.get('Panels') or []):
        for si in panel.get('SerializedIndicators') or []:
            o = loads(si)
            if not isinstance(o, dict): continue
            s = loads(o.get('Settings')) or {}
            inds.append({'panel': pi, 'type': short_type(o.get('Type')), 'name': s.get('Name') if isinstance(s, dict) else None,
                         'visible': s.get('Visible') if isinstance(s, dict) else None, 'source': o.get('SourceType'),
                         'settings': s if mode == 'full' else {k: v for k, v in (s.items() if isinstance(s, dict) else [])
                             if not any(x in k.lower() for x in ('color', 'font', 'width', 'style', 'brush', 'pen', 'alert', 'sound', 'background', 'textcolor', 'opacity', 'transparency'))
                             and not isinstance(v, (dict, list)) and k not in ('DenyToChangePanel', 'Locked', 'AllowedInteraction', 'FullScreenMode', 'ShowDescription', 'IsVerticalIndicator', 'DenyCalculationTimeFrameChange')}})
    charts.append({'id': p['Id'], 'title': p.get('Title'), 'chart': top, 'template': {k: (v if not isinstance(v, dict) else {kk: vv for kk, vv in v.items() if not isinstance(vv, (dict, list))}) for k, v in tpl_top.items()}, 'indicators': inds})
json.dump(charts, sys.stdout, ensure_ascii=False, indent=1)
