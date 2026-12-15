"""Automatisches Keyword-Screening (screen_method="auto").

WICHTIG: Ein automatisch gescreentes Abstract gilt NICHT als gelesen. access_level bleibt 2.
Liefert: relevance (0..100), family_tags (Keyword-basiert), data_class (A-F), testable_without_ticks.

Datenklassen:
 A echte MNQ-Einzeltrades / Tick / Orderbuch / Aggressor   B MNQ-Minutenkerzen (Intraday-Bars)
 C NQ-Daten (laengere Futures-Historie, Tages-/Overnight)  D ETF/Index-Proxy (Tagesdaten Index/ETF/Aktien)
 E Makro/Kontext (Ankuendigungen, VIX, Optionen/Gamma, Renditen)  F synthetisch / Methodik (Simulation, Statistik)
"""
from __future__ import annotations

import re

FAMILY_RX = {
    "momentum": r"momentum|trend[- ]follow|continuation|breakout|opening range|autocorrelat|serial correlation|persisten",
    "meanrev": r"mean[- ]revers|reversal|revert|overreact|gap|vwap|ornstein|price pressure|resilien|impact decay|transient impact",
    "vol": r"volatil|garch|\bhar\b|realized variance|realised|semivariance|jump|range[- ]based|parkinson|garman|seasonalit|periodicit",
    "micro": r"order flow|order[- ]flow|order book|limit order|microstructure|vpin|toxicit|hawkes|duration|queue|microprice|"
             r"price impact|kyle|aggress|signed volume|trade sign|informed trad|bid[- ]ask|spread|liquidity|iceberg|hidden order|tick",
    "amt": r"auction market|market profile|volume profile|initial balance|value area|point of control|volume at price|"
           r"support (and|&) resistance|round number|price cluster|psychological barrier",
    "regime": r"regime|markov|hidden markov|change[- ]point|structural break|hurst|variance ratio|entropy|fractal|"
              r"detrended fluctuation|efficien(t|cy) market|adaptive market",
    "calendar": r"turn[- ]of[- ](the[- ])?month|day[- ]of[- ]the[- ]week|weekend|holiday|january|expiration|expiry|"
                r"witching|roll(over)?\b|time[- ]of[- ]day|intraday pattern|overnight|month[- ]end|quarter[- ]end|daylight",
    "macro": r"announcement|fomc|federal reserve|monetary policy|cpi\b|inflation (news|surprise|release)|payroll|"
             r"employment report|macroeconomic news|macro news|news release|event study",
    "options": r"gamma|0dte|zero[- ]days?|option(s)? (market|expir|hedg)|pinning|dealer|leveraged etf|implied vol|vix|variance risk premium",
    "crossasset": r"lead[- ]lag|price discovery|cross[- ]asset|spillover|information transmission|treasury|yield|breadth|cointegrat|etf",
    "altfeat": r"fractional(ly)? differen|signature|extreme value|tail index|wavelet|permutation entropy|sample entropy|skewness",
    "ml": r"machine learning|deep learning|neural network|lstm|random forest|gradient boost|xgboost|reinforcement learning|"
          r"meta[- ]label|cross[- ]validation|transformer|support vector",
    "overfit": r"overfit|data[- ]snoop|data[- ]mining|multiple testing|false discover|deflated sharpe|reality check|"
               r"superior predictive|replicat|p[- ]hacking|publication bias|out[- ]of[- ]sample",
    "prop_risk": r"position siz|kelly|drawdown|risk of ruin|stop[- ]loss|money management|day trad|proprietary trad|"
                 r"risk management|bankroll|optimal f\b|growth[- ]optimal|leverage constraint",
    "index_futures": r"e-?mini|index futures|stock index future|s&p ?500 futures|nasdaq[- ]?100|\bnq\b|\bes\b futures|"
                     r"equity index futures|nikkei|dax futures|kospi 200 futures|ftse futures",
}
FAMILY_CRX = {k: re.compile(v, re.I) for k, v in FAMILY_RX.items()}

FIN = re.compile(r"stock|equit|futures|market|price|return|trad|volatil|asset|portfolio|invest|financ|liquidity|order|index|"
                 r"option|hedg|arbitrage|bond|currenc|exchange rate|commodit", re.I)
OFFTOPIC = re.compile(r"patient|clinical|disease|cancer|protein|gene|electricity market|power market|energy market|"
                      r"smart grid|carbon emission|agricultur|tourism|corporate governance|earnings management|audit|"
                      r"accounting|insurance|bank lending|real estate|housing|supply chain|marketing|consumer|"
                      r"education|student|covid|mortgage|crypto|bitcoin|ethereum|blockchain|esg\b|sustainab", re.I)
FUT = re.compile(r"futures|e-?mini|index future|nasdaq|s&p ?500|stock index|equity index|\bspy\b|\bqqq\b|\bes\b|\bnq\b|mnq", re.I)
INTRA = re.compile(r"intraday|intra-day|high[- ]frequency|minute|tick|half[- ]hour|hourly|opening|closing|overnight|session|"
                   r"order flow|order book|microstructure|transaction data|trade[- ]by[- ]trade|millisecond|second", re.I)
TRADE = re.compile(r"trading (strategy|strategies|rule|signal|system)|profit|sharpe|backtest|transaction cost|predict|"
                   r"forecast|abnormal return|excess return|anomal|alpha|out[- ]of[- ]sample|net of cost|after cost", re.I)
METHOD = re.compile(r"overfit|data[- ]snoop|multiple testing|deflated|reality check|superior predictive|kelly|drawdown|"
                    r"risk of ruin|position siz|purged|meta[- ]label|cross[- ]validation", re.I)
NEG = re.compile(r"do(es)? not (survive|persist|hold)|no evidence|fail(s|ed)? to|disappear|vanish|not profitable|"
                 r"insignificant|cannot be exploited|spurious|weak(er)? evidence|no longer", re.I)

TICK_NEED = re.compile(r"limit order book|order book|queue|microprice|level[- ]?(2|ii)|depth|message data|tick[- ]by[- ]tick|"
                       r"trade[- ]by[- ]trade|millisecond|nanosecond|vpin|order flow imbalance|aggress|signed (trade|volume)|"
                       r"trade classification|lee[- ]and[- ]ready|bulk volume|hawkes|trade duration|iceberg|hidden liquidity", re.I)
MINUTE = re.compile(r"intraday|minute|5-min|30-min|half[- ]hour|hourly|high[- ]frequency|opening range|first hour|last hour|"
                    r"realized volatility|realised volatility|intraday momentum|overnight", re.I)
MACRO = re.compile(r"announcement|fomc|cpi\b|payroll|macroeconomic|monetary policy|vix|implied volatility|gamma|option|"
                   r"treasury|yield|news", re.I)
SYNTH = re.compile(r"simulat|synthetic|monte carlo|theoretical model|we prove|closed[- ]form|optimal (control|stopping)|"
                   r"overfit|multiple testing|deflated|reality check|kelly|risk of ruin|sharpe ratio", re.I)
DAILY_INDEX = re.compile(r"daily|monthly|weekly|stock market index|stock returns|s&p ?500|index returns|etf|dow jones|cross[- ]section", re.I)


def screen(title: str | None, abstract: str | None, venue: str | None = None) -> dict:
    t = (title or "")
    a = (abstract or "")
    txt = f"{t} {a}"
    tags = sorted(k for k, rx in FAMILY_CRX.items() if rx.search(txt))
    fin = len(FIN.findall(txt))
    off = len(OFFTOPIC.findall(txt))
    score = 0.0
    if fin == 0:
        score = 0
    else:
        score += min(fin, 8) * 2.5                    # Finanzbezug (max 20)
        score += 22 if FUT.search(txt) else 0         # Futures/Index
        score += 18 if INTRA.search(txt) else 0       # Intraday/Mikrostruktur
        score += 15 if TRADE.search(txt) else 0       # Handelbarkeit/Prognose
        score += 10 if METHOD.search(txt) else 0      # Methodik (Overfitting/Risk)
        score += min(len(tags), 4) * 3                # Familienabdeckung (max 12)
        score += 3 if FUT.search(t) else 0
        score += 3 if INTRA.search(t) else 0
        score -= off * 12
        if not a:
            score *= 0.8                              # nur Titel: unsicher
    score = max(0.0, min(100.0, score))

    if TICK_NEED.search(txt):
        dc = "A"
    elif SYNTH.search(txt) and not MINUTE.search(txt):
        dc = "F"
    elif MINUTE.search(txt) and FUT.search(txt):
        dc = "B"
    elif MACRO.search(txt):
        dc = "E"
    elif FUT.search(txt) and not DAILY_INDEX.search(txt):
        dc = "C"
    elif MINUTE.search(txt):
        dc = "B"
    else:
        dc = "D"
    return {
        "relevance": round(score, 1),
        "auto_tags": tags,
        "data_class": dc,
        "testable_without_ticks": dc != "A",
        "negative_result_hint": bool(NEG.search(a)),
        "screen_method": "auto" if a else "auto_title_only",
    }


if __name__ == "__main__":
    import sys
    print(screen(sys.argv[1] if len(sys.argv) > 1 else "Intraday momentum in NQ futures", sys.argv[2] if len(sys.argv) > 2 else ""))
