"""Kleine Testabrufe je Quelle (ohne Key, ohne Login). Ergebnis: free/probe_sources.json.

Nur oeffentliche, unauthentifizierte Endpunkte. Keine Umgehung von Bot-Schutz/Captcha.
"""
from __future__ import annotations

import json
import sys
from pathlib import Path

import requests

sys.path.insert(0, str(Path(__file__).resolve().parent))
from common import FREE_ROOT, USER_AGENT, now_utc_iso  # noqa: E402

H = {"User-Agent": USER_AGENT}
PROBES = {
    "stooq_nq_daily": "https://stooq.com/q/d/l/?s=nq.f&i=d",
    "stooq_nq_5m": "https://stooq.com/q/d/l/?s=nq.f&i=5",
    "fred_csv": "https://fred.stlouisfed.org/graph/fredgraph.csv?id=VIXCLS",
    "fred_api_nokey": "https://api.stlouisfed.org/fred/series?series_id=VIXCLS&file_type=json",
    "alfred_vintage_csv": "https://alfred.stlouisfed.org/graph/alfredgraph.csv?id=PAYEMS&vintage_date=2020-01-03",
    "cboe_vix_csv": "https://cdn-api.cboe.com/api/global/us_indices/daily_prices/VIX_History.csv",
    "fed_fomc_calendar": "https://www.federalreserve.gov/monetarypolicy/fomccalendars.htm",
    "fed_calendar_json": "https://www.federalreserve.gov/json/calendar.json",
    "bls_cpi_schedule": "https://www.bls.gov/schedule/news_release/cpi.htm",
    "bls_api_v1": "https://api.bls.gov/publicAPI/v1/timeseries/data/CUUR0000SA0",
    "fred_release_calendar_cpi": "https://fred.stlouisfed.org/releases/calendar?rid=10&y=2026",
    "nasdaq_data_link_chris": "https://data.nasdaq.com/api/v3/datasets/CHRIS/CME_NQ1.csv",
    "alphavantage_demo": "https://www.alphavantage.co/query?function=TIME_SERIES_DAILY&symbol=QQQ&apikey=demo",
    "twelvedata_demo": "https://api.twelvedata.com/time_series?symbol=QQQ&interval=1day&apikey=demo",
    "fmp_nokey": "https://financialmodelingprep.com/api/v3/historical-price-full/QQQ",
    "polygon_nokey": "https://api.polygon.io/v2/aggs/ticker/QQQ/range/1/day/2024-01-01/2024-01-10",
    "databento_nokey": "https://hist.databento.com/v0/metadata.list_datasets",
    "quantconnect_data": "https://www.quantconnect.com/data",
    "hf_search_futures": "https://huggingface.co/api/datasets?search=futures&limit=50",
    "hf_search_nasdaq": "https://huggingface.co/api/datasets?search=nasdaq&limit=50",
    "hf_search_options": "https://huggingface.co/api/datasets?search=options%20chain&limit=50",
    "kaggle_list_nq": "https://www.kaggle.com/api/v1/datasets/list?search=nq%20futures",
    "cboe_datashop": "https://datashop.cboe.com/",
}


def main() -> None:
    out = {"retrieved_at_utc": now_utc_iso(), "user_agent": USER_AGENT, "results": {}}
    for k, u in PROBES.items():
        try:
            r = requests.get(u, headers=H, timeout=60, allow_redirects=True)
            body = r.content[:400].decode("utf-8", "replace")
            out["results"][k] = {"url": u, "status": r.status_code, "bytes": len(r.content),
                                 "content_type": r.headers.get("content-type"), "head": body[:300]}
            if k.startswith("hf_search"):
                try:
                    out["results"][k]["datasets"] = [
                        {"id": d.get("id"), "tags": [t for t in d.get("tags", []) if t.startswith("license:")]}
                        for d in r.json()]
                except Exception:
                    pass
            if k == "kaggle_list_nq":
                try:
                    lst = r.json()
                    out["results"][k]["datasets"] = [
                        {"ref": d.get("refNullable") or d.get("ref"), "license": d.get("licenseNameNullable") or d.get("licenseName"),
                         "title": d.get("titleNullable") or d.get("title")} for d in lst[:20]]
                    ref = out["results"][k]["datasets"][0]["ref"] if lst else None
                    if ref:  # Download ohne Login testen (erwartet: 401/403)
                        rd = requests.get(f"https://www.kaggle.com/api/v1/datasets/download/{ref}", headers=H,
                                          timeout=60, stream=True)
                        out["results"]["kaggle_download_nokey"] = {"ref": ref, "status": rd.status_code}
                        rd.close()
                except Exception as e:
                    out["results"][k]["parse_error"] = str(e)[:200]
        except Exception as e:
            out["results"][k] = {"url": u, "error": f"{type(e).__name__}: {str(e)[:200]}"}
        print(k, out["results"][k].get("status"), out["results"][k].get("bytes"))
    # pandas-datareader
    try:
        import pandas_datareader.data as web
        try:
            d = web.DataReader("DGS10", "fred", start="1960-01-01")
            out["results"]["pandas_datareader_fred"] = {"rows": len(d), "first": str(d.index.min())}
        except Exception as e:
            out["results"]["pandas_datareader_fred"] = {"error": str(e)[:200]}
        try:
            d = web.DataReader("NQ.F", "stooq")
            out["results"]["pandas_datareader_stooq"] = {"rows": len(d)}
        except Exception as e:
            out["results"]["pandas_datareader_stooq"] = {"error": f"{type(e).__name__}: {str(e)[:200]}"}
    except Exception as e:
        out["results"]["pandas_datareader"] = {"error": str(e)[:200]}
    FREE_ROOT.mkdir(parents=True, exist_ok=True)
    with open(FREE_ROOT / "probe_sources.json", "w", encoding="utf-8") as f:
        json.dump(out, f, indent=2, ensure_ascii=False)


if __name__ == "__main__":
    main()
