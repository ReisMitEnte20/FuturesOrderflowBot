"""ALPHA3_PAIR_CLAUDE.zip - private comparison package of team CLAUDE for PROJECT ALPHA III.

Collects the results of ALPHA2-PAIR-01 (decisions/accounts) and ALPHA3-{XVAL,MONEY,ROBUST,STATS,MECH,ML}-01 from the private research
home, the ALPHA III documents and the analysis code. No raw market data, no credentials, no account identifiers, no private DLLs; local
paths are replaced by placeholders. The archive must never be committed to the public repo. An existing archive is never overwritten.

  python -I research/alpha/export/build_alpha3_package.py --home <FOB_ALPHA_HOME> --out <Exportordner>/ALPHA3_PAIR_CLAUDE.zip \
      --commit <sha> [--shadow-json <file>|--shadow-url http://127.0.0.1:5035/api/backtest/ofv2/forward/shadow]
"""
from __future__ import annotations

import argparse
import csv
import hashlib
import io
import json
import re
import sys
import tempfile
import urllib.request
import zipfile
from datetime import datetime, timezone
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_research_export import privacy_scan  # noqa: E402

REPO = Path(__file__).resolve().parents[3]
NAME = "ALPHA3_PAIR_CLAUDE"

COPY = {  # Paketname -> Pfad relativ zum Forschungsordner
    "decisions.csv": "runs/ALPHA2-PAIR-01/decisions.csv",
    "accounts.csv": "runs/ALPHA2-PAIR-01/accounts.csv",
    "daily.csv": "runs/ALPHA3-ROBUST-01/daily.csv",
    "funded.csv": "runs/ALPHA3-MONEY-01/funded.csv",
    "payouts.csv": "runs/ALPHA3-MONEY-01/payouts.csv",
    "monthly_cashflow.csv": "runs/ALPHA3-MONEY-01/monthly_cashflow.csv",
    "robustness.csv": "runs/ALPHA3-ROBUST-01/robustness.csv",
    "discrepancies.csv": "runs/ALPHA3-XVAL-01/discrepancies.csv",
}
EXTRA = {
    "extra/summary.csv": "runs/ALPHA2-PAIR-01/summary.csv",
    "extra/result.json": "runs/ALPHA2-PAIR-01/result.json",
    "extra/register-v1.json": "runs/ALPHA2-PAIR-01/register-v1.json",
    "extra/xval.json": "runs/ALPHA3-XVAL-01/xval.json",
    "extra/money.json": "runs/ALPHA3-MONEY-01/money.json",
    "extra/funded_same_starts_claude.csv": "runs/ALPHA3-MONEY-01/funded_same_starts_claude.csv",
    "extra/robust_accounts.csv": "runs/ALPHA3-ROBUST-01/robust_accounts.csv",
    "extra/missed_fills.csv": "runs/ALPHA3-ROBUST-01/missed_fills.csv",
    "extra/adverse_gap.json": "runs/ALPHA3-ROBUST-01/adverse_gap.json",
    "extra/stats.json": "runs/ALPHA3-STATS-01/stats.json",
    "extra/mech.json": "runs/ALPHA3-MECH-01/mech.json",
    "extra/ml.json": "runs/ALPHA3-ML-01/ml.json",
}
DOCS = {
    "REGISTER.md": "docs/alpha/ALPHA3_FORWARD_REGISTER.md",
    "RESULTS.md": "docs/alpha/ALPHA3_RESULTS.md",
    "CROSS_VALIDATION.md": "docs/alpha/ALPHA3_CROSS_VALIDATION.md",
    "docs/ALPHA3_MONEY.md": "docs/alpha/ALPHA3_MONEY.md",
    "docs/ALPHA3_LUCID_RULES.md": "docs/alpha/ALPHA3_LUCID_RULES.md",
    "docs/ALPHA3_ROBUSTNESS.md": "docs/alpha/ALPHA3_ROBUSTNESS.md",
    "docs/ALPHA3_TAXONOMY.md": "docs/alpha/ALPHA3_TAXONOMY.md",
    "docs/ALPHA3_LITERATURE.md": "docs/alpha/ALPHA3_LITERATURE.md",
    "docs/ALPHA3_RESEARCH.md": "docs/alpha/ALPHA3_RESEARCH.md",
    "docs/ALPHA3_DATA_INVENTORY.md": "docs/alpha/ALPHA3_DATA_INVENTORY.md",
    "docs/ALPHA2_PAIR_REGISTER.md": "docs/alpha/ALPHA2_PAIR_REGISTER.md",
}
CODE = [
    "research/alpha/crossval/alpha3_crossval.py", "research/alpha/money/money_tables.py", "research/alpha/robust/alpha3_stats.py",
    "research/alpha/mech/alpha3_mech.py", "research/alpha/ml/alpha3_ml.py", "research/alpha/papers/alpha3_mechanism_matrix.csv",
    "research/alpha/export/build_alpha3_package.py",
    "src/TradingBot.AlphaLab/Program.cs", "src/TradingBot.AlphaLab/Pair.cs", "src/TradingBot.AlphaLab/Money.cs", "src/TradingBot.AlphaLab/Robust.cs",
    "src/TradingBot.Alpha/AlphaRunner.cs", "src/TradingBot.Alpha/AlphaSpec.cs", "src/TradingBot.Alpha/AlphaSim.cs", "src/TradingBot.Alpha/AlphaLucid.cs",
    "src/TradingBot.Backtesting/PropFirm/LtDayControl.cs",
    "src/TradingBot.DevDashboard/Services/Research/OrderflowV2Service.Shadow.cs",
    "tests/TradingBot.Tests/Research/ShadowTests.cs",
    "config/propfirms/alpha3-shadow.json",
]
KEYS = {
    "strategies.csv": ["strategy"], "signals.csv": ["signal_id"], "decisions.csv": ["variant", "slip", "signal_id"],
    "trades.csv": ["variant", "slip", "signal_id"], "daily.csv": ["day"], "accounts.csv": ["variant", "slip", "stress", "start", "horizon"],
    "funded.csv": ["scenario", "perspective", "start"], "payouts.csv": ["scenario", "perspective", "start", "no"],
    "monthly_cashflow.csv": ["scenario", "perspective", "start", "block"], "robustness.csv": ["id"], "forward_status.csv": ["strategy", "track"],
    "discrepancies.csv": ["table", "key"], "data_inventory.csv": ["day", "source", "first_utc", "source_class"],
}
UNITS = {
    "net_usd*/net/trading*/received*/gross/trader*/payouts USD": "US-Dollar, nach Gebühr (0,50 USD je Seite je Kontrakt) und Slippage",
    "net_usd_1c": "USD für 1 MNQ (2 USD je Punkt, Tick 0,25)",
    "entry/stop/target/exit": "Indexpunkte MNQ (Front laut Rollkalender)",
    "slip": "Ticks je Seite (1 = Primär, 2 = Stress)",
    "Zeiten *_utc": "UTC ISO-8601; Tage YYYY-MM-DD (Handelstag = Sessiondatum UTC)",
    "Sessions": "London 08:00–11:00 Europe/London, NewYork 09:30–12:00 America/New_York (Ortszeit; in UTC mit der Sommerzeit verschoben, Werte in den Dateien stets UTC)",
    "Konten": "LucidFlex/Pro 50K, 3 MNQ, Startsaldo 50.000 USD, Werte am Stichtag",
}
SANITIZE = [
    (re.compile(r"[A-Za-z]:[\\/]{1,2}FOB-Alpha", re.I), "<FOB_ALPHA_HOME>"),
    (re.compile(r"[A-Za-z]:[\\/]{1,2}ALPHA_RESEARCH_EXPORT", re.I), "<EXPORT_DIR>"),
    (re.compile(r"[A-Za-z]:[\\/]{1,2}FOB-Ticks", re.I), "<TICK_DIR>"),
    (re.compile(r"[A-Za-z]:[\\/]{1,2}Projects[\\/]{1,2}FOB-atas-bridge", re.I), "<DEMO_WORKTREE>"),
    (re.compile(r"[A-Za-z]:[\\/]{1,2}Projects[\\/]{1,2}[A-Za-z0-9_.-]+", re.I), "<REPO>"),
    (re.compile(r"[A-Za-z]:[\\/]{1,2}ATAS_Data", re.I), "<ATAS_RECORDINGS>"),
    (re.compile(r"[A-Za-z]:[\\/]{1,2}Users[\\/]{1,2}[^\\/\s\"']+", re.I), "<USERPROFILE>"),
]
PRIVATE_PATH = re.compile(r"[A-Za-z]:[\\/]{1,2}(Users|Projects|FOB-Alpha|ALPHA_RESEARCH_EXPORT|ATAS_Data|FOB-Ticks)", re.I)
VERDICT = {"P0": "BEHALTEN", "P1": "SHADOW-TEST", "P2": "VERWERFEN", "P3": "VERWERFEN", "P4": "VERWERFEN", "P5": "VERWERFEN"}

README = """# ALPHA3_PAIR_CLAUDE – Paket für den unabhängigen Abgleich (Team CLAUDE)

Nur Simulation auf mehrfach genutzter Forschungshistorie (02.01.–24.11.2026). Keine Orders, keine Kontoverbindung, keine Freigabe.
Lies zuerst `RESULTS.md` (Ergebnisse und Urteile), dann `CROSS_VALIDATION.md` (Claude gegen Codex) und `REGISTER.md` (Vorwärtsregister).

## Format
UTF-8, Komma-CSV mit Kopfzeile, Dezimalpunkt, keine Tausendertrennung. Zeiten UTC ISO-8601, Tage YYYY-MM-DD. Leeres Feld = nicht
beobachtbar bzw. nach dem Terminalereignis (Definition D1), **nicht 0**. Schlüssel je Datei und Dubletten-Prüfung: `manifest.json` → `files`.

## Dateien
| Datei | Inhalt | Schlüssel |
|---|---|---|
| strategies.csv | P0–P5: Definition, Kennzahlen 1 MNQ (1/2 Ticks, base), Bestehen Tag 60, Urteil | strategy |
| signals.csv | 180 Ursprungssignale (B/R0), Tag, Session, Typ, Richtung | signal_id |
| decisions.csv | jede Entscheidung: Signal × Variante P0–P5 × 1/2 Ticks (taken/blocked/dropped, Grund, Ein-/Ausstieg, Netto 1 MNQ) | variant, slip, signal_id |
| trades.csv | nur `decision == taken` aus decisions.csv | variant, slip, signal_id |
| daily.csv | Tagesnetto 1 MNQ je Variante_Ticks (Tage ohne Trade = 0, nur Handelstage der Historie) | day |
| accounts.csv | Kontostand je Variante × Ticks × Stress × Start × Stichtag (14/21/30/45/60/90), fair60-Markierung | variant, slip, stress, start, horizon |
| funded.csv | Kette Eval → Funded → Live je Szenario × Perspektive × Start | scenario, perspective, start |
| payouts.csv | jede modellierte Auszahlung (Antrag, Eingang +2 Werktage, brutto, nach 90 % Split) | scenario, perspective, start, no |
| monthly_cashflow.csv | 30-Tage-Blöcke je Start: Eingang nach Split, Handelsergebnis | scenario, perspective, start, block |
| robustness.csv | 170 Stress-/Ausführungsvarianten (Schlüsseltage, Verzögerung, Slippage, Gebühr, Gaps) | id |
| forward_status.csv | Vorwärtsstand ALPHA3-SHADOW-01 zum Paketzeitpunkt (P0/P1, Primär 1 Tick und Stress 2 Ticks) | strategy, track |
| discrepancies.csv | jede Nicht-Identität aus dem Abgleich mit ALPHA2_PAIR_CODEX, Klasse und Felder | table, key |
| data_inventory.csv | Tickdaten-Inventur je Tag und Quelle (Pfade durch Quellklasse ersetzt) | day, source, first_utc, source_class |
| config.json | Shadow-Konfiguration, Register ALPHA2-PAIR-01 (Kosten, Varianten), Geld-Definitionen | – |
| extra/ | Zwischenergebnisse: xval/stats/mech/ml/money JSON, robust_accounts, missed_fills, funded_same_starts | – |
| docs/ | übrige ALPHA-III-Berichte · code/ Analysecode (Python + C#-Auszug) | – |

## Einheiten
{units}

## Herkunft (Provenienz)
- Engine: C#-Referenz `TradingBot.AlphaLab` (Pair, Money, Robust) auf Datenversion `{data_version}` (Kerzen + 1m-Footprint, privat, NICHT im Paket).
- Statistik/Mechanismen/ML: Python-Skripte unter `code/research/alpha/` (Seed 13122026, Bootstrap B = 10000, Tagesblöcke).
- Abgleich: `code/research/alpha/crossval/alpha3_crossval.py` gegen `ALPHA2_PAIR_CODEX.zip` (SHA256 {codex_sha}).
- Rundung: CSV-Werte wie erzeugt (USD auf 0,01 bzw. 4 Stellen); Berichte runden auf ganze USD.
- Code-Commit: `{commit}` (Branch research/alpha2-pair). Paket erstellt {created}.

## Nachrechnen
1. Repo auf dem Commit auschecken; privaten Forschungsordner mit `data/v1` bereitstellen.
2. `dotnet build -c Release src/TradingBot.AlphaLab`
3. `dotnet run --project src/TradingBot.AlphaLab -c Release --no-build -- pair --home <Forschungsordner>`, danach `money` und `robust`.
4. Python 3.11+: `python -I code/research/alpha/robust/alpha3_stats.py …` usw. (Aufrufe stehen jeweils im Kopf des Skripts).
5. Prüfsummen: `sha256sum -c SHA256SUMS`.

## Was fehlt (ehrlich)
- Rohdaten (Kerzen/Footprint/Ticks) und private Module – Nachrechnen der Engine braucht den privaten Forschungsordner.
- Ebene 7 „Netto nach Eval-Preis“: Lucid-Preise nicht prüfbar veröffentlicht; `extra/money.json` enthält Break-even-Preise.
- Vorwärtsdaten: zum Paketzeitpunkt 0 abgeschlossene Sessions nach dem Freeze.
"""


def read_csv(path: Path) -> tuple[list[str], list[dict]]:
    with path.open(encoding="utf-8", newline="") as f:
        r = csv.DictReader(f)
        return list(r.fieldnames or []), list(r)


def write_csv(path: Path, cols: list[str], rows: list[dict]) -> None:
    with path.open("w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, fieldnames=cols, lineterminator="\n")
        w.writeheader()
        for r in rows:
            w.writerow({c: r.get(c, "") for c in cols})


def sanitize(text: str) -> str:
    for rx, rep in SANITIZE:
        text = rx.sub(rep, text)
    return text


def source_class(hint: str) -> str:
    h = hint.replace("\\", "/").lower()
    if "cache_v2" in h:
        return "ATAS-Cache (geschütztes Format, nicht gelesen)"
    if "atas-capture" in h:
        return "ATAS-Bridge-Capture"
    if "collection(london)" in h:
        return "ATAS-Recording London"
    if "atas_data" in h:
        return "ATAS-Recording"
    if "fob-ticks" in h:
        return "Recorder"
    return "sonstige" if h else ""


def check_keys(path: Path, key: list[str]) -> dict:
    cols, rows = read_csv(path)
    seen, dup = set(), 0
    for row in rows:
        k = tuple(row.get(c, "") for c in key)
        dup += k in seen
        seen.add(k)
    return dict(rows=len(rows), columns=cols, key=key, duplicates=dup)


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--home", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--commit", required=True)
    ap.add_argument("--shadow-json", default="")
    ap.add_argument("--shadow-url", default="http://127.0.0.1:5035/api/backtest/ofv2/forward/shadow")
    a = ap.parse_args()
    home, out = Path(a.home), Path(a.out)
    if out.exists():
        print(f"{out.name} existiert bereits – wird nicht überschrieben.", file=sys.stderr)
        return 2
    missing = [p for p in list(COPY.values()) + list(EXTRA.values()) + ["alpha3/data_inventory.csv"] if not (home / p).exists()]
    missing += [p for p in list(DOCS.values()) + CODE if not (REPO / p).exists()]
    if missing:
        print(f"fehlende Dateien: {missing}", file=sys.stderr)
        return 2
    if a.shadow_json:
        shadow = json.loads(Path(a.shadow_json).read_text(encoding="utf-8"))
    else:
        with urllib.request.urlopen(a.shadow_url, timeout=30) as r:
            shadow = json.loads(r.read().decode("utf-8"))
    created = datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
    reg = json.loads((home / EXTRA["extra/register-v1.json"]).read_text(encoding="utf-8"))
    codex_zip = home / "alpha3/inbox/ALPHA2_PAIR_CODEX.zip"
    codex_sha = hashlib.sha256(codex_zip.read_bytes()).hexdigest() if codex_zip.exists() else "nicht vorhanden"

    with tempfile.TemporaryDirectory() as td:
        pkg = Path(td) / NAME
        pkg.mkdir()
        for dst, src in {**COPY, **EXTRA}.items():
            (pkg / dst).parent.mkdir(parents=True, exist_ok=True)
            (pkg / dst).write_bytes((home / src).read_bytes())
        for dst, src in DOCS.items():
            (pkg / dst).parent.mkdir(parents=True, exist_ok=True)
            (pkg / dst).write_text(sanitize((REPO / src).read_text(encoding="utf-8")), encoding="utf-8", newline="\n")
        for rel in CODE:
            (pkg / "code" / rel).parent.mkdir(parents=True, exist_ok=True)
            (pkg / "code" / rel).write_text(sanitize((REPO / rel).read_text(encoding="utf-8")), encoding="utf-8", newline="\n")

        # signals / trades aus decisions
        dcols, drows = read_csv(home / COPY["decisions.csv"])
        sig = {}
        for r in drows:
            sig.setdefault(r["signal_id"], {k: r[k] for k in ("signal_id", "day", "session", "kind", "side")})
        write_csv(pkg / "signals.csv", ["signal_id", "day", "session", "kind", "side"], sorted(sig.values(), key=lambda x: int(x["signal_id"])))
        write_csv(pkg / "trades.csv", dcols, [r for r in drows if r["decision"] == "taken"])

        # strategies aus Register + summary + robustness
        _, srows = read_csv(home / EXTRA["extra/summary.csv"])
        _, rrows = read_csv(home / COPY["robustness.csv"])
        rob = {r["id"]: r for r in rrows}
        summ = {(r["variant"], r["slip"], r["stress"]): r for r in srows}
        st = []
        for v, text in reg["variants"].items():
            row = dict(strategy=v, definition=text, verdict=VERDICT.get(v, "UNKLAR"))
            for s in ("1", "2"):
                sm, rb = summ.get((v, s, "base"), {}), rob.get(f"{v}|{s}|base|ref", {})
                row.update({f"trades_{s}t": sm.get("trades", ""), f"net_usd_1c_{s}t": sm.get("net_usd", ""), f"max_dd_usd_1c_{s}t": sm.get("max_dd_usd", ""),
                            f"fair_pass60_{s}t": rb.get("fair_pass60", ""), f"fair_lost60_{s}t": rb.get("fair_lost60", ""),
                            f"new_pass_vs_p0_{s}t": rb.get("new_pass_vs_p0", ""), f"lost_pass_vs_p0_{s}t": rb.get("lost_pass_vs_p0", "")})
            st.append(row)
        write_csv(pkg / "strategies.csv", list(st[0].keys()), st)

        # forward_status aus dem Shadow-Endpunkt (ohne Quellpfad)
        fwd = []
        for side in shadow.get("sides", []):
            for track in ("primary", "stress"):
                t = side.get(track) or {}
                fwd.append(dict(strategy=side["strategy"], track=track, slip=t.get("slip", ""), status=t.get("status", ""), start=t.get("start") or "",
                                through=t.get("through") or "", phase=t.get("phase", ""), trades=t.get("trades", 0), net_after_costs_usd=t.get("netAfterCosts", 0),
                                balance_usd=t.get("balance", ""), buffer_usd=t.get("buffer", ""), received_trader_usd=t.get("receivedTrader", 0),
                                signals=side.get("signals", 0), taken=side.get("taken", 0), rejected_by_rules=side.get("rejectedByRules", 0),
                                dropped_by_direction=side.get("droppedByDirection", 0), account_days=len(shadow.get("accountDays") or []),
                                complete_sessions=shadow.get("completeSessions", 0), checks_ok=sum(1 for c in shadow.get("checks", []) if c.get("ok")),
                                checks_total=len(shadow.get("checks", [])), config_sha256=shadow.get("configSha256", ""),
                                freeze_utc=(shadow.get("config") or {}).get("freezeUtc", ""), generated_utc=shadow.get("generatedUtc", "")))
        write_csv(pkg / "forward_status.csv", list(fwd[0].keys()) if fwd else ["strategy", "track"], fwd)

        # data_inventory ohne Pfade
        icols, irows = read_csv(home / "alpha3/data_inventory.csv")
        for r in irows:
            r["source_class"] = source_class(r.pop("path_hint", ""))
            for k in r:
                r[k] = sanitize(r[k])
        write_csv(pkg / "data_inventory.csv", [c for c in icols if c != "path_hint"] + ["source_class"], irows)

        money = json.loads((home / EXTRA["extra/money.json"]).read_text(encoding="utf-8"))
        cfg = dict(shadow=json.loads((REPO / "config/propfirms/alpha3-shadow.json").read_text(encoding="utf-8")),
                   shadow_config_sha256_lf=shadow.get("configSha256", ""), pair_register=reg,
                   money=dict(id=money.get("id"), data_version=money.get("data_version"), data_first=money.get("data_first"), data_end=money.get("data_end"),
                              engine=money.get("engine"), receipt=money.get("receipt"), prices=money.get("prices"), horizons=money.get("horizons"),
                              definitions=money.get("definitions"), scenarios=[{k: v for k, v in s.items() if not isinstance(v, (list, dict))} for s in money["scenarios"]]))
        (pkg / "config.json").write_text(json.dumps(cfg, indent=2, ensure_ascii=False), encoding="utf-8", newline="\n")

        (pkg / "README.md").write_text(README.format(units="\n".join(f"- **{k}**: {v}" for k, v in UNITS.items()), data_version=reg.get("data_version"),
                                                     codex_sha=codex_sha, commit=a.commit, created=created), encoding="utf-8", newline="\n")

        files = {f: check_keys(pkg / f, k) for f, k in KEYS.items()}
        man = dict(package=f"{NAME} (privat, nie ins öffentliche Repo)", created_utc=created, code_commit=a.commit, branch="research/alpha2-pair",
                   data_version=reg.get("data_version"), history="2026-01-02..2026-11-24 (Forschungshistorie, kein Holdout)",
                   forward=dict(register="ALPHA3-SHADOW-01", freeze_utc=(shadow.get("config") or {}).get("freezeUtc"), complete_sessions=shadow.get("completeSessions", 0)),
                   timezone="UTC", decimal=".", encoding="utf-8", units=UNITS, files=files, codex_package_sha256=codex_sha,
                   excluded=["Rohmarktdaten (Kerzen, Footprint, Ticks)", "private Module/DLLs", "Zugangsdaten, Kontokennungen", "lokale Pfade (durch Platzhalter ersetzt)"])
        (pkg / "manifest.json").write_text(json.dumps(man, indent=2, ensure_ascii=False), encoding="utf-8", newline="\n")

        priv = privacy_scan(pkg)
        bad_paths = sorted(f.relative_to(pkg).as_posix() for f in pkg.rglob("*") if f.is_file() and PRIVATE_PATH.search(f.read_text(encoding="utf-8", errors="ignore")))
        if priv["connector_values"] or priv["user_profile_name"] or bad_paths:
            print(json.dumps(dict(privacy=priv, private_path_files=bad_paths), ensure_ascii=False), file=sys.stderr)
            return 3
        allf = sorted(f for f in pkg.rglob("*") if f.is_file())
        sums = "".join(f"{hashlib.sha256(f.read_bytes()).hexdigest()}  {f.relative_to(pkg).as_posix()}\n" for f in allf)
        (pkg / "SHA256SUMS").write_text(sums, encoding="utf-8", newline="\n")
        out.parent.mkdir(parents=True, exist_ok=True)
        with zipfile.ZipFile(out, "x", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as z:
            for f in sorted(pkg.rglob("*")):
                if f.is_file():
                    z.write(f, f"{NAME}/" + f.relative_to(pkg).as_posix())
    out.with_name(out.name + ".sha256").write_text(hashlib.sha256(out.read_bytes()).hexdigest() + "  " + out.name + "\n", encoding="utf-8", newline="\n")

    ok, bad = True, []
    with zipfile.ZipFile(out) as z:
        root = f"{NAME}/"
        names = {n for n in z.namelist() if not n.endswith("/")}
        listed = dict((l.split("  ", 1)[1], l.split("  ", 1)[0]) for l in z.read(root + "SHA256SUMS").decode().splitlines() if l)
        for rel, h in listed.items():
            if root + rel not in names or hashlib.sha256(z.read(root + rel)).hexdigest() != h:
                ok = False
                bad.append(rel)
        unlisted = [n for n in names if n[len(root):] not in listed and n != root + "SHA256SUMS"]
        ok = ok and not unlisted
    print(json.dumps(dict(zip=out.name, mb=round(out.stat().st_size / 1e6, 2), files=len(listed) + 1,
                          keys={f: (v["rows"], v["duplicates"]) for f, v in files.items()}, privacy=priv, checksums_ok=ok, bad=bad, unlisted=unlisted),
                     indent=1, ensure_ascii=False))
    return 0 if ok and all(v["duplicates"] == 0 for v in files.values()) else 1


if __name__ == "__main__":
    sys.exit(main())
