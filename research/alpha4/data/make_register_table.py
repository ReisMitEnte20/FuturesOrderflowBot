"""Erzeugt die Datensatz-Tabelle fuer docs/alpha4/ALPHA4_DATA_REGISTER.md aus registry.json (-> dq/register_table.md)."""
from __future__ import annotations

import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from common import DQ_ROOT, REGISTRY_PATH  # noqa: E402


def main() -> None:
    reg = json.load(open(REGISTRY_PATH, encoding="utf-8"))
    lines = ["| id | Kl. | Pfad (rel. Research-Root) | Von | Bis | Zeilen | SHA256 (12) | DQ | Befunde |",
             "|---|---|---|---|---|---|---|---|---|"]
    for d in reg["datasets"]:
        lines.append(f"| {d['id']} | {d['class']} | `{d['path']}` | {str(d['start'])[:10]} | {str(d['end'])[:10]} | "
                     f"{d['rows']} | {d['sha256'][:12]} | {d['dq_status']} | {', '.join(d['dq_issues'])} |")
    out = DQ_ROOT / "register_table.md"
    out.write_text("\n".join(lines) + "\n", encoding="utf-8")
    print(out, len(reg["datasets"]))


if __name__ == "__main__":
    main()
