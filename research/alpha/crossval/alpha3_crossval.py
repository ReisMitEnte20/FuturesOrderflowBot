"""ALPHA3-XVAL-01 - Claude vs. Codex: automatischer Vergleich der ALPHA2-Paarpakete.

Vergleicht Entscheidung fuer Entscheidung (decisions.csv) und Kontostichtag fuer
Kontostichtag (accounts.csv) zweier unabhaengig berechneter Pakete. Normalisiert
zuerst Schreibweise, Zeitzone und Rundung, klassifiziert dann jede Abweichung.

Klassen:
  IDENTISCH            gleiche Werte nach Normalisierung
  RUNDUNG              Zahlen weichen um <= tol ab (Formatierung/Fliesskomma)
  ANDERE DEFINITION    Feld ist in beiden Paketen anders definiert (z. B. Grundcode)
  DATENUNTERSCHIED     abweichende Eingangsdaten (nur mit Beleg vergeben)
  IMPLEMENTIERUNGSFEHLER  gleiche Definition, anderes Ergebnis
  NICHT VERGLEICHBAR   Schluessel nur in einem Paket vorhanden

Die Pakete werden nur gelesen; es wird nichts angeglichen. Aufruf:

    python -I alpha3_crossval.py <claude_dir> <codex_dir> <out_dir> [funded_same_starts_claude.csv [robust_accounts.csv]]

Nur Standardbibliothek. Keine Netzwerkzugriffe.
"""
from __future__ import annotations

import csv
import json
import sys
from collections import Counter, defaultdict
from datetime import datetime, timezone
from pathlib import Path

TOL_USD = 0.005
TOL_PX = 0.0001
USD_FIELDS = {"requested_share", "month1", "month2", "cash60"}

DEC_KEY = ("variant", "slip", "signal_id")
DEC_TEXT = ["day", "session", "kind", "side", "decision", "reason", "blocking_signal_id",
            "entry_utc", "exit_utc", "exit_reason"]
DEC_NUM = ["entry", "stop", "target", "exit", "net_usd_1c"]
ACC_KEY = ("variant", "slip", "stress", "start", "horizon")
ACC_TEXT = ["fair60", "status", "pass_day"]
ACC_NUM = ["net_usd", "best_day_usd", "remaining_buffer_usd"]

# Vorab festgelegte, belegte Definitionsregeln (ALPHA3_CROSS_VALIDATION.md, Abschnitt 3).
# Sie gelten nur, wenn alle Textfelder (Status, Bestehenstag, fair60) identisch sind,
# und klassifizieren - sie gleichen keine Werte an.
#  D1 "fehlt-vs-letzter-Stand": Claude laesst Betraege leer, wenn der Stichtag nicht
#     beobachtbar ist (fehlend != 0); Codex traegt den letzten bekannten Stand ein.
#  D2 "Puffer-vor-EOD": Claude = Kontostand minus MLL, das waehrend des Tages gilt
#     (vor der EOD-Nachfuehrung, LucidTraderEngine.cs:162); Codex = nach der
#     EOD-Nachfuehrung. Daher nur zulaessig, wenn Claude >= Codex.
DEF_RULES = {
    "D1": "fehlender Stichtag: Claude leer, Codex letzter bekannter Stand",
    "D2": "Restpuffer: Claude vor, Codex nach der EOD-Nachfuehrung des MLL",
}


def definition_rule(diffs) -> str | None:
    fields = {d[0] for d in diffs}
    if any(f in ("fair60", "status", "pass_day") for f in fields):
        return None
    if all(d[1] is None and d[2] is not None for d in diffs):
        return "D1"
    if fields == {"remaining_buffer_usd"} and all(d[1] is not None and d[2] is not None and d[1] >= d[2] for d in diffs):
        return "D2"
    return None


def read(path: Path) -> list[dict[str, str]]:
    with path.open(newline="", encoding="utf-8") as fh:
        return list(csv.DictReader(fh))


def norm_text(field: str, v: str | None) -> str:
    v = (v or "").strip()
    if v.lower() in ("nan", "none", "null"):
        v = ""
    if field == "side":
        return v.lower()
    if field in ("entry_utc", "exit_utc") and v:
        t = datetime.fromisoformat(v.replace("Z", "+00:00"))
        if t.tzinfo is None:
            t = t.replace(tzinfo=timezone.utc)
        return t.astimezone(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
    if field in ("blocking_signal_id", "signal_id", "slip", "horizon") and v:
        return str(int(float(v)))
    if field == "fair60" and v:
        return "1" if v.lower() in ("1", "true", "1.0") else "0"
    return v


def norm_num(v: str | None) -> float | None:
    v = (v or "").strip()
    if v == "" or v.lower() in ("nan", "none"):
        return None
    return float(v)


def key_of(row: dict[str, str], key: tuple[str, ...]) -> tuple[str, ...]:
    return tuple(norm_text(k, row.get(k)) for k in key)


def compare_rows(a: dict[str, str], b: dict[str, str], text: list[str], num: list[str]):
    """Gibt (klasse, [abweichende Felder], detail) zurueck."""
    diffs, rounding = [], []
    for f in text:
        x, y = norm_text(f, a.get(f)), norm_text(f, b.get(f))
        if x != y:
            diffs.append((f, x, y))
    for f in num:
        x, y = norm_num(a.get(f)), norm_num(b.get(f))
        if x is None and y is None:
            continue
        if x is None or y is None:
            diffs.append((f, x, y))
            continue
        tol = TOL_USD if ("usd" in f or f in USD_FIELDS) else TOL_PX
        if abs(x - y) > tol:
            diffs.append((f, x, y))
        elif x != y:
            rounding.append((f, x, y))
    if not diffs:
        return ("RUNDUNG" if rounding else "IDENTISCH"), [d[0] for d in rounding], rounding
    rule = definition_rule(diffs)
    if rule is not None:
        return "ANDERE DEFINITION", [d[0] for d in diffs], [rule] + diffs
    return "IMPLEMENTIERUNGSFEHLER", [d[0] for d in diffs], diffs


def compare_table(name, ca, cb, key, text, num, order_key, out):
    ia = {key_of(r, key): r for r in ca}
    ib = {key_of(r, key): r for r in cb}
    dup_a, dup_b = len(ca) - len(ia), len(cb) - len(ib)
    classes = Counter()
    first_by_group: dict[tuple, dict] = {}
    field_counter = Counter()
    for k in sorted(set(ia) | set(ib), key=order_key):
        a, b = ia.get(k), ib.get(k)
        if a is None or b is None:
            cls, fields, detail = "NICHT VERGLEICHBAR", [], "nur " + ("Codex" if a is None else "Claude")
        else:
            cls, fields, detail = compare_rows(a, b, text, num)
        classes[cls] += 1
        for f in fields:
            field_counter[(cls, f)] += 1
        if cls not in ("IDENTISCH", "RUNDUNG"):
            grp = k[:2] if name in ("decisions", "funded_same_starts") else k[:3]
            rec = {"table": name, "key": "|".join(k), "class": cls,
                   "fields": ";".join(fields), "detail": json.dumps(detail, ensure_ascii=False, default=str)}
            out.append(rec)
            first_by_group.setdefault(grp, rec)
    return {
        "rows_claude": len(ca), "rows_codex": len(cb), "duplicate_keys_claude": dup_a,
        "duplicate_keys_codex": dup_b, "classes": dict(classes),
        "fields": {f"{c}:{f}": n for (c, f), n in field_counter.items()},
        "first_difference_per_group": {"|".join(g): r for g, r in first_by_group.items()},
    }


def dec_order(k):
    return (k[0], int(k[1] or 0), int(k[2] or 0))


def acc_order(k):
    return (k[0], int(k[1] or 0), k[2], k[3], int(k[4] or 0))


def main(argv: list[str]) -> int:
    if len(argv) < 4:
        print(__doc__)
        return 2
    claude, codex, out_dir = (Path(p) for p in argv[1:4])
    out_dir.mkdir(parents=True, exist_ok=True)
    disc: list[dict] = []
    res: dict = {"id": "ALPHA3-XVAL-01", "claude": str(claude.name), "codex": str(codex.name)}

    dec_a, dec_b = read(claude / "decisions.csv"), read(codex / "decisions.csv")
    res["decisions"] = compare_table("decisions", dec_a, dec_b, DEC_KEY, DEC_TEXT, DEC_NUM, dec_order, disc)

    acc_a, acc_b = read(claude / "accounts.csv"), read(codex / "accounts.csv")
    hz_a = sorted({int(r["horizon"]) for r in acc_a})
    hz_b = sorted({int(r["horizon"]) for r in acc_b})
    common = set(hz_a) & set(hz_b)
    res["accounts_horizons"] = {"claude": hz_a, "codex": hz_b, "compared": sorted(common)}
    # Horizonte, die nur ein Team rechnet, sind per Auftrag nicht verlangt -> separat zaehlen, nicht als Fehler.
    only = Counter(int(r["horizon"]) for r in acc_b if int(r["horizon"]) not in common)
    only.update(int(r["horizon"]) for r in acc_a if int(r["horizon"]) not in common)
    res["accounts_extra_horizon_rows"] = dict(only)
    acc_a = [r for r in acc_a if int(r["horizon"]) in common]
    acc_b = [r for r in acc_b if int(r["horizon"]) in common]
    res["accounts"] = compare_table("accounts", acc_a, acc_b, ACC_KEY, ACC_TEXT, ACC_NUM, acc_order, disc)

    # Optional: Funded-Konten ab denselben Starttagen und Juli-Stress (drop 15.07.).
    extra = argv[4:]
    if len(extra) >= 1 and extra[0] != "-":
        fa = [r for r in read(Path(extra[0])) if r.get("product", "Flex") == "Flex"]
        fb = read(codex / "funded_same_starts.csv")
        res["funded_same_starts"] = compare_table(
            "funded_same_starts", fa, fb, ("variant", "slip", "funded_start"),
            ["lost", "first_request"], ["requested_share", "month1", "month2", "cash60"],
            lambda k: (k[0], int(k[1] or 0), k[2]), disc)
    if len(extra) >= 2:
        ra = [dict(r, stress="drop_jul15") for r in read(Path(extra[1])) if r["stress"] == "drop_0715" and r["horizon"] == "60"]
        rb = read(codex / "extra_july.csv")
        vb = {r["variant"] for r in rb}  # Codex rechnet den Juli-Stress nur fuer diese Varianten
        ra = [r for r in ra if r["variant"] in vb and r["fair60"] == "1"]  # Codex: nur faire 60-Tage-Starts
        res["extra_july"] = compare_table(
            "extra_july", ra, rb, ACC_KEY, ACC_TEXT, ["net_usd"], acc_order, disc)

    # Trade-Summen je Variante als Kontrollrechnung (aus decisions, nicht aus summary).
    sums = defaultdict(lambda: [0, 0.0, 0, 0.0])
    for r in dec_a:
        if r["decision"] == "taken":
            s = sums[(r["variant"], r["slip"])]
            s[0] += 1
            s[1] += float(r["net_usd_1c"])
    for r in dec_b:
        if r["decision"] == "taken":
            s = sums[(r["variant"], norm_text("slip", r["slip"]))]
            s[2] += 1
            s[3] += float(r["net_usd_1c"])
    res["totals"] = {f"{v}|{s}": {"claude_n": x[0], "claude_net": round(x[1], 2),
                                   "codex_n": x[2], "codex_net": round(x[3], 2)}
                     for (v, s), x in sorted(sums.items())}

    with (out_dir / "discrepancies.csv").open("w", newline="", encoding="utf-8") as fh:
        w = csv.DictWriter(fh, fieldnames=["table", "key", "class", "fields", "detail"])
        w.writeheader()
        w.writerows(disc)
    (out_dir / "xval.json").write_text(json.dumps(res, indent=2, ensure_ascii=False), encoding="utf-8")
    print(json.dumps({k: {kk: vv for kk, vv in res[k].items() if kk != "first_difference_per_group"} for k in ("decisions", "accounts", "funded_same_starts", "extra_july") if k in res}, indent=1, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
