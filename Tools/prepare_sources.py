"""Put the AnyPS5 and KytyPS5 submodules on their pinned commits and apply the patches in Source/ to them.

Usage: python Tools/prepare_sources.py [anyps5] [kyty] [--stock]
Without a name it prepares both. --stock leaves the patches out.
"""

import argparse
import os
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SOURCES = {
    "anyps5": ("Tools/AnyPS5", ("anyps5", "anyps5-linux")),
    "kyty": ("Tools/KytyPS5-jetsku", ("kyty-hybrid", "kyty-hybrid-linux")),
}
# Kyty compares its sources byte for byte with the patches, so Windows must not convert the line endings.
SETTINGS = ("-c", "core.autocrlf=false", "-c", "core.longpaths=true", "-c", "commit.gpgsign=false")


def git(folder, *args):
    subprocess.run(["git", *SETTINGS, "-C", str(folder), *args], check=True)


def query(folder, *args):
    return subprocess.run(["git", "-C", str(folder), *args], stdout=subprocess.PIPE, text=True).stdout.strip()


def refuse_to_lose_work(source):
    """Stop when the checkout holds edits or commits that exist nowhere else."""
    if query(source, "status", "--porcelain", "--untracked-files=no", "--ignore-submodules=all"):
        sys.exit(f"{source} has uncommitted changes. Commit them to a branch or undo them, then run this again.")
    own_commit = query(source, "log", "-1", "--format=%ce") == query(source, "config", "user.email")
    if own_commit and not query(source, "for-each-ref", "--contains", "HEAD"):
        sys.exit(f"{source} has commits that are on no branch. Create one with 'git switch -c <name>', then run this again.")


def prepare(name, stock):
    path, series = SOURCES[name]
    source = ROOT / path
    if (source / ".git").exists():
        if (source / query(source, "rev-parse", "--git-path", "rebase-apply")).is_dir():
            git(source, "am", "--abort")
        refuse_to_lose_work(source)
        if os.name == "nt" and query(source, "ls-files", "--eol", "CMakeLists.txt").startswith("i/lf    w/crlf"):
            git(source, "rm", "-rq", "--cached", ".")
            git(source, "reset", "-q", "--hard")

    print(f"== {path}: checking out the pinned commit", flush=True)
    git(ROOT, "submodule", "update", "--init", "--force", "--", path)
    if not stock:
        folders = series if sys.platform == "linux" else series[:1]
        patches = [str(patch) for folder in folders for patch in sorted((ROOT / "Source" / folder).glob("*.patch"))]
        print(f"== {path}: applying {len(patches)} patches", flush=True)
        git(source, "-c", "user.name=local", "-c", "user.email=local@localhost", "am", "-q", "--3way", "--keep-cr", *patches)
    # After the patches, because one of them adds a submodule to AnyPS5.
    git(source, "submodule", "update", "--init", "--recursive", "--depth", "1", "-j", "8")
    print(f"== {path}: ready, tree {query(source, 'rev-parse', 'HEAD^{tree}')}", flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("names", nargs="*", metavar="name", help="anyps5 or kyty")
    parser.add_argument("--stock", action="store_true", help="leave the patches out")
    args = parser.parse_args()
    unknown = set(args.names) - set(SOURCES)
    if unknown:
        parser.error(f"unknown source: {', '.join(sorted(unknown))}")
    try:
        for name in args.names or SOURCES:
            prepare(name, args.stock)
    except subprocess.CalledProcessError as error:
        sys.exit(f"failed: {subprocess.list2cmdline(error.cmd[:12])}")


if __name__ == "__main__":
    main()
