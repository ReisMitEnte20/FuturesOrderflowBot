# ALPHA IV – Replikation

Alles ist mit freien Daten und lokalem Code nachrechenbar. Es gibt keine Broker-Verbindung, keine Orders und keine bezahlten APIs.

## 1. Umgebung

| Teil | Ort | Hinweis |
|---|---|---|
| Code | `research/alpha4/` (Branch `research/alpha4-autonomous-quant`) | engine, stats, prop, experiments, data, literature, export, tools |
| Forschungsordner | `F:\FOB-Alpha\alpha4` (über `ALPHA4_ROOT` änderbar) | venv, data, runs, state, dashboard, lit |
| Python | 3.13, venv: pandas, numpy, scipy, statsmodels, pyarrow, duckdb, yfinance, exchange_calendars, pytest | `PIP_CACHE_DIR`/`TMP` auf F: (C: hat wenig Platz) |
| Ports | Research 5035 (API), 5037 (ATAS-Listener der Research-Instanz), 5900 (UI) | 5034/5036/5899 sind geschützt und werden nicht benutzt |

## 2. Reihenfolge

```
START-ALPHA4-DATA.cmd          freie Daten + DQ        -> F:\FOB-Alpha\alpha4\data
START-ALPHA4-LITERATURE.cmd    Literatur-DB (offline)  -> F:\FOB-Alpha\alpha4\lit
START-ALPHA4-EXPERIMENTS.cmd   Charge 1, H4-D03, I01, Cashflow
START-ALPHA4-VALIDATION.cmd    pytest, P0-Reproduktion, statistisches Audit
START-ALPHA4-DASHBOARD.cmd     Export + Research-API :5035 + UI :5900
ALPHA4-STATUS.cmd / PAUSE-ALPHA4.cmd / RESUME-ALPHA4.cmd / STOP-ALPHA4.cmd
```

**Einzelskripte**, jeweils aus `research/alpha4` mit dem venv-Python:
- `experiments/batch1_run.py [--only H4-D03]`, `d05r_run.py`, `d05r_sealed.py` (nur einmal erlaubt, Registry sperrt), `d05r_prop.py`
- `experiments/charge2_run.py`, `chargeP_run.py`, `portfolio_check.py`, `stats_audit.py`, `p0_repro.py`, `cashflow.py`
- `export/dashboard_export.py`, `tools/browser_check.mjs` (Edge headless, CDP-Port 9334)

## 3. Erwartete Kontrollwerte

| Prüfung | Erwartung |
|---|---|
| `p0_repro.py` | 172 / 4.386,00; 4.232,00; 142 / 3.849,50; fair60 59/129 (1 Tick), 51/129 (2 Ticks); 15/165 bis Tag 30 |
| `pytest tests/` | 23 grün (Engine, Prop, Kausalität Tages- und Minutendaten) |
| `pytest data/test_dq.py` | 32 grün |
| `charge2_run.py` | 734 nutzbare Tage (440 Entwicklung / 294 Validierung), alle drei Hypothesen in der Entwicklung verworfen |
| `browser_check.mjs` | 35/35 Prüfungen ohne Befund |
| Registry | idempotent: bereits gerechnete Konfigurationen kommen aus dem Cache (Hash aus Hypothese, Stufe, Aufteilung, Parametern und Daten-Fingerprint) |

## 4. Was **nicht** reproduzierbar mitgeliefert wird

- **Marktrohdaten:** yfinance (Yahoo-ToS), Kaggle NQ 1m (Herkunft ungeklärt), Cboe sowie die P0-Referenz-CSV.
  - Die Skripte laden die freien Daten neu.
  - Die P0-Referenz liegt nur lokal (`F:\FOB-Alpha\export-staging\reference`).
  - Ohne diese Datei laufen `p0_repro`, `chargeP`, `portfolio` und `cashflow` nicht.
- **Versiegelte Öffnung:** Die Öffnung von H4-D05R ist im Register protokolliert (15.12.2026, 22:50:28 UTC). Eine Wiederholung zählt nicht als neuer Test.
- **Yahoo-Daten ändern sich rückwirkend** (Revisionen, vorläufige Volumina). Fingerprints in den Manifesten zeigen Abweichungen an.

## 5. Export-Pakete

- `D:\ALPHA_RESEARCH_EXPORT\ALPHA4_AUDIT_SHAREABLE.zip`: Code, Dokumente, aggregierte Ergebnisse. Ohne Rohdaten, Konten, DLLs, Zugangsdaten und persönliche Pfade.
- `D:\ALPHA_RESEARCH_EXPORT\ALPHA4_REPLICATION_LOCAL.zip`: zusätzlich Registry und Ergebnis-JSONs für die lokale Nachrechnung. Ebenfalls ohne Marktrohdaten.
