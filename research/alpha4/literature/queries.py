"""Systematische Suchanfragen fuer den ALPHA-IV-Literatur-Harvester.

Jede Familie hat einen Tag (family_tags in der Datenbank) und eine Liste von Suchbegriffen.
CORE markiert die Begriffe, die zusaetzlich gegen die kostenpflichtige OpenAlex-Suche laufen
(OpenAlex ohne Key: 0,10 USD/Tag = 100 Suchen; Filter-Listen kosten 1/10 davon).
"""

FAMILIES = {
    "momentum": [
        "intraday momentum", "intraday time series momentum", "market intraday momentum",
        "first half hour return predicts last half hour", "opening return predictability",
        "overnight return intraday return", "closing auction momentum", "return autocorrelation intraday",
        "time series momentum futures", "trend following futures", "opening range breakout",
        "intraday trend persistence", "short-term return continuation futures", "momentum index futures",
        "end of day momentum", "intraday return predictability index futures",
    ],
    "meanrev": [
        "intraday reversal", "intraday mean reversion futures", "overnight gap reversal", "gap fill",
        "VWAP deviation", "liquidity shock reversal", "price impact decay", "Ornstein-Uhlenbeck trading",
        "short-term reversal futures", "overreaction intraday", "price pressure reversal",
        "transient price impact", "temporary price impact resilience", "intraday reversal index futures",
    ],
    "vol": [
        "heterogeneous autoregressive realized volatility", "HAR-RV forecasting", "GARCH intraday",
        "range-based volatility estimator", "Parkinson Garman-Klass volatility", "jumps high frequency",
        "intraday volatility seasonality", "intraday periodicity volatility", "volatility breakout strategy",
        "volatility targeting", "volatility managed portfolios", "realized semivariance",
        "signed jump variation", "volatility clustering intraday", "realized volatility forecasting futures",
        "volume volatility relation futures",
    ],
    "micro": [
        "order flow imbalance", "signed volume price impact", "VPIN flow toxicity", "Hawkes process order flow",
        "trade duration", "queue imbalance", "microprice", "absorption limit order book", "information bars",
        "volume clock", "Kyle lambda", "trade classification algorithm", "aggressor side", "order book imbalance prediction",
        "limit order book mid price prediction", "price impact futures", "informed trading futures",
        "iceberg orders", "market depth E-mini", "liquidity provision high frequency", "cumulative volume delta",
        "order flow toxicity futures", "long memory order flow", "square root impact law",
    ],
    "amt": [
        "auction market theory", "market profile", "volume profile", "initial balance", "value area",
        "point of control", "volume at price", "support and resistance", "price levels clustering",
        "round number effect", "technical analysis support resistance",
    ],
    "regime": [
        "hidden Markov model trading", "Markov switching stock returns", "change point detection financial",
        "Hurst exponent", "variance ratio test", "entropy financial time series", "regime detection volatility",
        "market efficiency time varying", "fractal market hypothesis", "detrended fluctuation analysis",
        "efficiency ratio trend", "structural breaks volatility",
    ],
    "calendar": [
        "turn of the month effect", "pre-FOMC announcement drift", "option expiration effect",
        "futures roll effect", "holiday effect stock returns", "time of day effect",
        "overnight anomaly", "day of the week effect", "intraday seasonality returns", "triple witching",
        "month end rebalancing", "weekend effect futures", "daylight saving anomaly", "quarter end effect",
    ],
    "macro": [
        "macroeconomic announcements intraday", "CPI announcement stock market", "nonfarm payroll announcement",
        "FOMC announcement intraday", "pre-announcement drift", "news announcement futures volatility",
        "monetary policy surprise high frequency", "employment report bond futures", "event study high frequency",
        "scheduled announcements price discovery", "economic news jumps",
    ],
    "options": [
        "dealer gamma", "gamma hedging", "zero days to expiration options", "0DTE options",
        "option pinning", "gamma exposure market volatility", "leveraged ETF rebalancing",
        "option market makers hedging", "volatility risk premium", "VIX futures", "implied volatility predicts",
    ],
    "crossasset": [
        "lead lag futures ETF", "price discovery futures spot", "lead lag high frequency",
        "Treasury yields stock returns intraday", "VIX stock index", "market breadth",
        "cross-asset momentum", "information transmission futures", "E-mini SPY price discovery",
        "bond equity correlation intraday", "Nasdaq S&P lead lag",
    ],
    "altfeat": [
        "fractional differentiation", "path signatures finance", "extreme value theory trading",
        "permutation entropy stock", "sample entropy financial", "wavelet trading signals",
        "tail risk intraday", "higher moments realized skewness",
    ],
    "ml": [
        "meta-labeling", "purged cross-validation", "machine learning trading futures",
        "deep learning limit order book", "reinforcement learning trading", "triple barrier method",
        "machine learning intraday return prediction", "feature importance financial machine learning",
        "gradient boosting stock return prediction", "deep learning high frequency trading",
    ],
    "overfit": [
        "deflated Sharpe ratio", "probability of backtest overfitting", "reality check data snooping",
        "superior predictive ability test", "multiple testing trading strategies", "backtest overfitting",
        "false discoveries finance", "replication of anomalies", "post-publication decay anomaly",
        "technical trading rules data snooping", "pseudo-mathematics financial charlatanism",
        "stepwise multiple testing", "minimum backtest length", "out-of-sample predictability returns",
    ],
    "prop_risk": [
        "position sizing", "drawdown constraint", "Kelly criterion", "risk of ruin", "optimal f",
        "maximum drawdown", "stop loss strategy", "day trading profitability", "retail day traders performance",
        "proprietary trading", "trading performance evaluation", "risk management trading strategy",
        "conditional value at risk portfolio", "growth optimal portfolio",
    ],
    "index_futures": [
        "E-mini S&P 500 futures", "Nasdaq-100 futures", "stock index futures intraday",
        "E-mini futures high frequency", "micro E-mini", "S&P 500 futures returns",
        "NQ futures", "index futures trading strategy", "stock index futures volatility", "futures market microstructure",
    ],
    "contra": [
        "intraday momentum does not survive", "failure to replicate trading strategy", "anomalies disappear",
        "technical analysis not profitable", "no evidence intraday predictability", "negative results trading strategy",
        "replication intraday momentum", "out-of-sample failure technical trading rules",
    ],
}

# Kern-Anfragen fuer die kostenpflichtige OpenAlex-Suche (title_and_abstract.search)
CORE = [
    ("momentum", "intraday momentum"), ("momentum", "opening range breakout"), ("momentum", "overnight returns"),
    ("momentum", "time series momentum futures"), ("meanrev", "intraday reversal"), ("meanrev", "price impact decay"),
    ("meanrev", "VWAP"), ("vol", "realized volatility forecasting"), ("vol", "intraday volatility periodicity"),
    ("vol", "volatility targeting"), ("vol", "jumps high-frequency"), ("micro", "order flow imbalance"),
    ("micro", "VPIN"), ("micro", "Hawkes order flow"), ("micro", "limit order book imbalance"),
    ("micro", "price impact futures"), ("amt", "volume profile"), ("amt", "market profile auction"),
    ("amt", "support resistance price levels"), ("regime", "Markov switching returns"), ("regime", "Hurst exponent stock"),
    ("regime", "variance ratio"), ("calendar", "turn of the month"), ("calendar", "pre-FOMC drift"),
    ("calendar", "option expiration stock"), ("calendar", "overnight anomaly"), ("macro", "macroeconomic announcements intraday"),
    ("macro", "FOMC announcements high frequency"), ("options", "gamma hedging"), ("options", "0DTE options"),
    ("crossasset", "lead lag futures"), ("crossasset", "price discovery index futures"), ("altfeat", "fractional differentiation"),
    ("altfeat", "path signature"), ("ml", "meta-labeling"), ("ml", "machine learning futures trading"),
    ("overfit", "backtest overfitting"), ("overfit", "data snooping trading rules"), ("prop_risk", "Kelly criterion"),
    ("prop_risk", "drawdown"), ("prop_risk", "day trading profitability"), ("index_futures", "E-mini"),
    ("index_futures", "Nasdaq-100 futures"), ("index_futures", "stock index futures intraday"),
    ("contra", "replication trading strategy"),
]

ARXIV_CATS = ["q-fin.TR", "q-fin.ST", "q-fin.PM", "q-fin.RM", "q-fin.CP", "q-fin.MF", "q-fin.GN", "q-fin.PR", "q-fin.EC"]

# Kernpapiere fuer Citation Chaining (OpenAlex referenced_works / cites). Nur DOIs, die im Bestand
# (library.jsonl / assessments.jsonl) bereits vorkommen oder hier geprueft werden.
SEED_DOIS = [
    "10.1016/j.jfineco.2018.05.009",   # Gao/Han/Li/Zhou market intraday momentum
    "10.1093/jjfinec/nbt003",          # Cont/Kukanov/Stoikov OFI
    "10.21314/jcf.2016.322",           # PBO
    "10.3905/jpm.2014.40.5.094",       # deflated Sharpe
    "10.1111/jofi.12365",              # McLean/Pontiff
    "10.1016/j.jfineco.2011.11.003",   # Moskowitz/Ooi/Pedersen TSMOM
    "10.1111/jofi.12513",              # Moreira/Muir volatility-managed
    "10.1093/jjfinec/nbp001",          # Corsi HAR
    "10.1093/rfs/hhs053",              # Easley/Lopez de Prado/O'Hara VPIN (flow toxicity)
    "10.1111/jofi.12196",              # Lucca/Moench pre-FOMC drift
    "10.1016/j.finmar.2013.05.005",    # Andersen/Bondarenko VPIN flash crash
    "10.1111/0022-1082.00163",         # Sullivan/Timmermann/White
    "10.1111/1468-0262.00152",         # White reality check
    "10.1002/fut.22375",               # Rosa intraday momentum
    "10.2139/ssrn.3546173",            # overnight drift
    "10.1111/1540-6261.00588",         # Osler currency orders
    "10.1016/j.jfineco.2019.08.004",   # TSMOM is it there
    "10.1093/rfs/hhv059",              # Harvey/Liu/Zhu
    "10.2307/1913210",                 # Kyle 1985
    "10.1111/j.1540-6261.2010.01573.x",  # Heston/Korajczyk/Sadka intraday patterns
]
# Hinweis: Nicht aufloesbare DOIs werden zur Laufzeit protokolliert und uebersprungen (nichts wird erfunden).
