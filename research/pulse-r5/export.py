"""Convert the two ALPHA parquet tables to ordered minutes. No look-ahead levels."""
import sys,duckdb
from pathlib import Path
src=Path(sys.argv[1])
bars=duckdb.read_parquet(str(src/'bars_1m.parquet'))
levels=duckdb.read_parquet(str(src/'footprint_levels.parquet'))
duckdb.sql("set threads=3")
q=duckdb.sql("""
with px as (
 select t_open_utc, cast(price*4 as int) p, bid_volume b, ask_volume a from levels
), grouped as (
 select t_open_utc, sum(a+b) v, sum(a-b) d, min(p) lowest,max(p) highest,
 string_agg(concat(p,':',b,':',a),'|' order by p) tape
 from px group by 1
)
select day,session,epoch(t_open_utc)::bigint ts,
cast(open*4 as int) o,cast(high*4 as int) h,cast(low*4 as int) l,cast(close*4 as int) c,
tape
from bars join grouped using(t_open_utc)
where v=fp_volume and d=fp_delta and lowest=low*4 and highest=high*4
order by ts
""")
q.write_csv(sys.argv[2],header=True)
n=sum(1 for _ in open(sys.argv[2]))-1
expected=bars.count('*').fetchall()[0][0]
print(n,expected)
if n!=expected:raise ValueError("Footprint mismatch, do not use output")
