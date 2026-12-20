"""Extract a QA fixture only from one positive run and its confirmed native save."""
import argparse
import json
from pathlib import Path
import re

MARKER = "BRIDGE-MARKET-QA/1"
PREP = re.compile(
    r"WORKSHOP_PREP_FIXTURE depot=(\S+) depotRecord=(.+?) carrier=([0-9]+) "
    r"producer=(\S+) producerRecord=(.+?) product=(\S+)$"
)
END = re.compile(r"\bWORKSHOP_PREP_END pass=(True|False)\b")
READY = re.compile(r"\bWORKSHOP_PREP_END pass=True source=1 carrier=0 depot=0 powerOn=False\b")

def child(root: Path, *parts: str) -> Path:
    path = root
    for part in parts:
        path = path / part
        if path.is_symlink() or path.is_junction():
            raise ValueError(f"linked QA path: {part}")
    if not path.resolve().is_relative_to(root):
        raise ValueError("not inside the isolated QA root")
    return path

def checked_fixture(root: Path, run: str, save: str) -> dict:
    if not all(re.fullmatch(r"[a-z0-9][a-z0-9-]{0,62}", x) for x in (run, save)):
        raise ValueError("expected plain QA run and slot names")
    if save.casefold() == "bridge-qa-limits":
        raise ValueError("input slot is not a prepared save")
    if root.is_symlink() or root.is_junction():
        raise ValueError("linked QA root")
    root = root.resolve(strict=True)
    if child(root, ".bridge-market-qa").read_text(encoding="utf-8-sig").strip() != MARKER:
        raise ValueError("isolated QA marker missing")
    log = child(root, run, "stdout.log")
    slot = child(root, run, "profile", "save", save)
    file = child(root, run, "profile", "save", save, "quick.save")
    if not file.is_file() or file.stat().st_size == 0:
        raise ValueError("named QA save is absent or empty")
    if log.stat().st_size > 8 * 1024 * 1024:
        raise ValueError("unexpected QA log size")
    # StandardOutput redirected by Meitou may use Windows-1251/1252 for unrelated
    # narration. The proof markers and fixture records for this test are ASCII.
    lines = log.read_text(encoding="utf-8-sig", errors="replace").splitlines()
    markers = [(i, m) for i, line in enumerate(lines) if (m := END.search(line))]
    fixture = [(i, m) for i, line in enumerate(lines) if (m := PREP.search(line))]
    if len(markers) != 1 or len(fixture) != 1:
        raise ValueError("fixture or terminal result missing/ambiguous")
    end_i, end = markers[0]
    fixture_i, f = fixture[0]
    if end.group(1) != "True" or not READY.search(lines[end_i]) or fixture_i >= end_i:
        raise ValueError("no prior exact empty target/water source witness")
    save_msg = re.compile(r"^save\s+" + re.escape(str(slot)) + r": captured in .*\bwritten in [0-9]+ ms\s*$", re.I)
    if sum(bool(save_msg.search(line)) for line in lines[end_i + 1:]) != 1:
        raise ValueError("exact native save writer not confirmed after the result")
    depot, depot_record, carrier_str, source, source_record, product = f.groups()
    keys = (depot, depot_record, source, source_record, product)
    if not all(x.strip() == x and 1 <= len(x) <= 256 and x.isascii() and x.isprintable() for x in keys):
        raise ValueError("unsupported or malformed exact fixture records")
    carrier = int(carrier_str)
    if source == depot or not 1 <= carrier <= (1 << 64) - 1:
        raise ValueError("conflicting physical identities")
    return {
        "ProducerSite": source, "ProducerRecord": source_record, "DepotSite": depot,
        "DepotRecord": depot_record, "Product": product, "Carrier": carrier,
    }

if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("qa_root", type=Path)
    p.add_argument("run")
    p.add_argument("save")
    args = p.parse_args()
    try:
        fixture = checked_fixture(args.qa_root, args.run, args.save)
    except (ValueError, OSError) as exc:
        p.exit(2, f"WORKSHOP_FIXTURE refused: {exc}\n")
    print(json.dumps(fixture, indent=2))
