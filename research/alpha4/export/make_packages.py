"""Build the ALPHA IV export packages (allow-list, privacy scan, self-verification by unzip + pytest).

ALPHA4_AUDIT_SHAREABLE.zip  : code + docs + aggregated results (no market raw data, no ledgers with prices, no registry DB)
ALPHA4_REPLICATION_LOCAL.zip: SHAREABLE + experiment registry (sqlite) + dashboard JSONs - for local re-runs; still no raw data

Never included: parquet/csv market data, P0 reference CSVs (trade prices), .scid/.tct, DLLs, Connectors.cnf, .env, credentials,
anything under %APPDATA%. Text files are scanned for the local user/git identity (read at runtime), user-profile paths, e-mail addresses and account-like ids;
a hit aborts the build.
"""
import hashlib, os, re, shutil, subprocess, sys, zipfile
from pathlib import Path

REPO = Path(__file__).resolve().parents[3]
ROOT = Path(os.environ.get("ALPHA4_ROOT", "F:/FOB-Alpha/alpha4"))
DEST = Path(os.environ.get("ALPHA4_EXPORT", "D:/ALPHA_RESEARCH_EXPORT"))
PY = sys.executable

CODE_GLOBS = ["research/alpha4/**/*.py", "research/alpha4/**/*.json", "research/alpha4/**/*.mjs", "research/alpha4/**/*.md",
              "research/alpha4/literature/library_meta.jsonl.gz", "research/alpha4/literature/reviews.jsonl",
              "docs/alpha4/*.md", "*ALPHA4*.cmd",
              "dashboard/src/components/alpha/Alpha4Views.tsx", "src/TradingBot.AlphaLab/SlipGrid.cs", "src/TradingBot.AlphaLab/Program.cs", "dashboard/src/lib/alpha4Format.ts", "dashboard/tests/alpha4.test.mjs",
              "src/TradingBot.DevDashboard/Services/Alpha/AlphaLabService.Alpha4.cs", "tests/TradingBot.Tests/DevDashboard/Alpha4ServiceTests.cs"]
RESULT_FILES = ["runs/batch1/results.json", "runs/batch1/results_H4-D03.json", "runs/batch1/d05r.json", "runs/batch1/d05r_sealed.json",
                "runs/batch1/d05r_prop.json", "runs/batch1/i01.json", "runs/charge2/results.json", "runs/chargeP/results.json",
                "runs/portfolio/portfolio.json", "runs/audit/stats_audit.json", "runs/p0/p0_repro.json", "runs/cashflow/cashflow.json",
                "runs/browser/report.json", "data/dq/summary.md", "data/dq/register_table.md", "lit/stats.json",
                # Phase 2 (20.12.2026): aggregated only (no trade lists with prices)
                "runs/phase2/p0p1.json", "runs/phase2/nq_kaggle_audit.json", "runs/slipgrid/slipgrid_summary.json",
                "runs/charge3/o01_summary.json", "runs/charge3/e.json", "runs/charge3/e04.json", "runs/charge3/n.json"]
LOCAL_EXTRA = ["state/experiments.sqlite", "dashboard/summary.json", "dashboard/board.json", "dashboard/graveyard.json", "dashboard/money.json"]
DENY = re.compile(r"(\.parquet|\.csv|\.scid|\.tct|\.dll|\.exe|\.env|Connectors\.cnf|credentials|secret|__pycache__)", re.I)


def _private_patterns():
    """Built at runtime from the local environment - the file itself contains no personal data."""
    pats = [r"[A-Za-z]:[\\/]+Users[\\/]+[^\\/\s\"']+", r"[\w.+-]+@[\w-]+\.[a-z]{2,}", r"LT[A-Z]?\d{5,}", r"account[_ ]?id\s*[:=]\s*\w+"]
    who = set()
    for k in ("USERNAME", "USER"):
        if os.environ.get(k):
            who.add(os.environ[k])
    for key in ("user.name", "user.email"):
        try:
            v = subprocess.run(["git", "-C", str(REPO), "config", key], capture_output=True, text=True).stdout.strip()
            if v:
                who.add(v)
        except OSError:
            pass
    pats += [re.escape(w) for w in who if len(w) >= 4]
    return [re.compile(p, re.I) for p in pats]


PRIVATE = _private_patterns()
ALLOWED_EMAIL = re.compile(r"noreply@anthropic\.com")


def collect(local: bool):
    files = []
    for g in CODE_GLOBS:
        files += [(p, p.relative_to(REPO).as_posix()) for p in REPO.glob(g) if p.is_file()]
    for r in RESULT_FILES + (LOCAL_EXTRA if local else []):
        p = ROOT / r
        if p.exists():
            files.append((p, "results/" + r))
    seen, out = set(), []
    for p, arc in files:
        if arc in seen or (DENY.search(arc) and not arc.endswith(".sqlite")):
            continue
        seen.add(arc); out.append((p, arc))
    return out


def scan(files):
    hits = []
    for p, arc in files:
        if p.suffix in (".gz", ".sqlite"):
            continue
        text = p.read_text(encoding="utf-8", errors="ignore")
        for rx in PRIVATE:
            for m in rx.finditer(text):
                if ALLOWED_EMAIL.fullmatch(m.group(0)):
                    continue
                hits.append(f"{arc}: {rx.pattern} -> {m.group(0)[:40]}")
    return hits


def build(name, local):
    files = collect(local)
    hits = scan(files)
    if hits:
        print("PRIVACY SCAN FAILED:\n  " + "\n  ".join(hits[:40]))
        sys.exit(2)
    DEST.mkdir(parents=True, exist_ok=True)
    zp = DEST / name
    with zipfile.ZipFile(zp, "w", zipfile.ZIP_DEFLATED) as z:
        for p, arc in files:
            z.write(p, arc)
        z.writestr("README_EXPORT.txt", f"PROJECT ALPHA IV export ({name}).\nSiehe docs/alpha4/ALPHA4_REPLICATION.md und ALPHA4_EXECUTIVE_SUMMARY.md.\n"
                   "Keine Marktrohdaten, keine Kontodaten, keine Zugangsdaten. Yahoo/Kaggle/Cboe-Daten bitte selbst laden.\n")
    h = hashlib.sha256(zp.read_bytes()).hexdigest()
    (DEST / (name + ".sha256")).write_text(f"{h}  {name}\n", encoding="ascii")
    print(f"{name}: {len(files)} Dateien, {zp.stat().st_size/1e6:.1f} MB, sha256 {h[:16]}")
    return zp


def verify(zp):
    tmp = ROOT / "tmp" / ("verify_" + zp.stem)
    shutil.rmtree(tmp, ignore_errors=True)
    with zipfile.ZipFile(zp) as z:
        bad = z.testzip()
        if bad:
            raise SystemExit(f"{zp.name}: CRC-Fehler in {bad}")
        z.extractall(tmp)
    hits = scan([(p, p.relative_to(tmp).as_posix()) for p in tmp.rglob("*") if p.is_file()])
    if hits:
        raise SystemExit(f"{zp.name}: privater Inhalt nach Entpacken: {hits[:5]}")
    r = subprocess.run([PY, "-I", "-m", "pytest", "-q", "-p", "no:cacheprovider", "tests/test_engine.py", "tests/test_prop.py",
                        "tests/test_charge2_causal.py", "tests/test_charge3_causal.py", "data/test_dq.py"], cwd=tmp / "research" / "alpha4", capture_output=True, text=True,
                       env=dict(os.environ, PYTHONPATH=str(tmp / "research" / "alpha4")))
    tail = (r.stdout.strip().splitlines() or ["(keine Ausgabe)"])[-1]
    print(f"  verify {zp.name}: entpackt, CRC ok, Privatscan ok, pytest: {tail}")
    shutil.rmtree(tmp, ignore_errors=True)
    return r.returncode == 0


if __name__ == "__main__":
    ok = True
    for name, local in (("ALPHA4_AUDIT_SHAREABLE.zip", False), ("ALPHA4_REPLICATION_LOCAL.zip", True)):
        ok &= verify(build(name, local))
    sys.exit(0 if ok else 1)
