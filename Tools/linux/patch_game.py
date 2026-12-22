#!/usr/bin/env python3
"""Apply the Astro Bot stability patches to the relinked Linux executable.

These are the byte patches AstroHybrid.App/Services/GameSetup.cs applies on Windows: 16 MiB worker
command buffers, NULL-memcpy guards (#47, #50, #6, #159) and the Garlic pool +256 MiB (#166).

Usage: patch_game.py --run Build/RunHybrid
"""

from __future__ import annotations

import argparse
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]

# Executables that the full version of this port writes next to AstroBot; an upgraded install has no use for them.
OLD_VARIANTS = (
    "AstroBot-NonRT",
    "AstroBot-Ultrawide",
    "AstroBot-NonRT-Ultrawide",
    "AstroBot-NonRT-SoftAssert",
    "AstroBot-NonRT-Ultrawide-SoftAssert",
)

# (name, original hex, patched hex)
CMDBUF_TABLE_16 = "1000000010000000100000001000000010000000100020003000400008000000"
BASE_PATCHES = [
    ("cmdbuf_worker_mib_table", "0700000007000000040000000400000006000000100020003000400008000000", CMDBUF_TABLE_16),
    ("cmdbuf_worker_mib_table_16", "0800000008000000080000000800000008000000100020003000400008000000", CMDBUF_TABLE_16),
    ("cmdbuf_null_memcpy_guard1", "4531FFEB0F49C1E4024D29E74983E7FC4D897E18488B7318", "4531FFEB2649C1E4024D29E74983E7FC4D897E18488B7318"),
    ("cmdbuf_null_memcpy_guard2", "4531FFEB0F49C1E4024D29E74983E7FC4D897E18488B7328", "4531FFEB5849C1E4024D29E74983E7FC4D897E18488B7328"),
    ("cmdbuf_null_memcpy_guard3", "4531FFEB134A8D04A5000000004929C74983E7FC4D897E18488B7320", "4531FFEB634A8D04A5000000004929C74983E7FC4D897E18488B7320"),
    ("garlic_pool_plus_256mib", "B80000C08748C785", "B80000C09748C785"),
]


def log(message: str) -> None:
    print(message, flush=True)


def apply_all(buffer: bytearray, name: str, original: bytes, patched: bytes) -> int:
    """Replace every occurrence; return how many were replaced."""
    if len(original) != len(patched):
        raise SystemExit(f"{name}: original and patched lengths differ")
    count = 0
    start = 0
    while True:
        index = buffer.find(original, start)
        if index < 0:
            break
        buffer[index:index + len(original)] = patched
        count += 1
        start = index + len(patched)
    return count


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run", default=str(ROOT / "Build" / "RunHybrid"))
    args = parser.parse_args(argv)

    run = Path(args.run).expanduser().resolve()
    base_path = run / "AstroBot"
    if not base_path.is_file():
        raise SystemExit(f"{base_path} is missing; run setup first")

    base = bytearray(base_path.read_bytes())
    base_changed = False
    for name, original, patched in BASE_PATCHES:
        count = apply_all(base, name, bytes.fromhex(original), bytes.fromhex(patched))
        base_changed |= count > 0
        log(f"==   {name}: {count} match(es)")
    if base_changed:
        base_path.write_bytes(base)
    for name in OLD_VARIANTS:
        (run / name).unlink(missing_ok=True)
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))
