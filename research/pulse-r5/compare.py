import datetime as dt,csv,sys,random,json,collections
from pathlib import Path
src=Path(sys.argv[1])
days=(src/'days.txt').read_text().splitlines()
rows=[]; daily={}
for name,descr in [('Struktur','125 $ · 5 MNQ'),('75-5-0','75 $ · 5 MNQ'),('100-5-0','100 $ · 5 MNQ'),('150-5-0','150 $ · 5 MNQ'),('125-3-0','125 $ · 3 MNQ'),('125-5-1','125 → 75 $'),('Guard-125','Guard 125 $ · 5 MNQ'),('Guard-150','Guard 150 $ · 5 MNQ')]:
 for slip in (1,2,3):
  f=f'{name}-{slip}.json' if name.startswith('Guard') else f'V-{name}-{slip}.json'
  trades=json.loads((src/f).read_text())
  if name=='Struktur' and len(sys.argv)>2:assert (src/f).read_bytes()==(Path(sys.argv[2])/f).read_bytes()
  d={day:0 for day in days}
  high=dd=eq=0
  for t in trades:
   d[t['Day']]+=t['Net']
   eq+=t['Net'];high=max(high,eq);dd=max(dd,high-eq)
  daily[f[:-5]]=d
  a=sum(v for k,v in d.items() if k<'2026-09')
  r=dict(model=descr,slip=slip,n=len(trades),net=eq,dd=dd,worst=min(d.values()),early=a,late=eq-a,no5=sum(sorted(d.values())[:-5]),goal=sum(x>=350 for x in d.values()),loss=sum(x<=-250 for x in d.values()),both=sum(t['Both'] for t in trades),active=len(set(t['Day'] for t in trades)),maxLoss=min(t['Net'] for t in trades),low=None,top=None)
  if slip==2:
   blocks=collections.defaultdict(float)
   for day,v in d.items():blocks[dt.date.fromisoformat(day).strftime('%G-%V')]+=v-daily['V-Struktur-2'][day]
   rng=random.Random(20261221)
   sample=sorted(sum(rng.choices(list(blocks.values()),k=len(blocks))) for _ in range(10000))
   r.update(low=sample[249],top=sample[9749])
  rows.append(r);print(*r.values())
with (src/'metrics.csv').open('w',newline='',encoding='utf-8-sig') as h:
 w=csv.DictWriter(h,fieldnames=rows[0]);w.writeheader();w.writerows(rows)
with (src/'daily.csv').open('w',newline='') as h:
 w=csv.writer(h);w.writerow(['date',*daily])
 for day in days:w.writerow([day,*[d[day] for d in daily.values()]])
(src/'stats.json').write_text(json.dumps(dict(rows=rows,days=days,daily=daily)))

# Only aggregate stats and net USD curves belong in the public dashboard.
series={k:list(d.values()) for k,d in daily.items() if k.startswith(('V-Struktur','V-150'))}
if len(sys.argv)>3:
 rows_json=',\n'.join(json.dumps(r,ensure_ascii=False) for r in rows)
 series_json=',\n'.join(json.dumps(k)+':'+json.dumps(v) for k,v in series.items())
 Path(sys.argv[3]).write_text('// Aggregate simulation results. No tick or account data.\nconst STUDY={rows:[\n'+rows_json+'\n],daily:{\n'+series_json+'\n}};\n',encoding='utf-8')
