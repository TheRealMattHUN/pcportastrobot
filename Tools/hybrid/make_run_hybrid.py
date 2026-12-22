"""Assemble Build\\RunHybrid: AstroBot.exe with Kyty's GPU stack (AstroHybrid, milestone 2).

Build\\Run stays the working AnyPS5 build and is only read. RunHybrid gets:
  AstroBot.exe and its registries        hard links to Build\\Run (same files, no copies)
  libs\\*.prx (all others)                hard links to Build\\Run\\libs
  libs\\libc.prx, libs\\libkernel.prx      fresh build (Build\\anyps5): GuestArenaDonate and the
                                          APS5_GPU_ENGINE=kyty direct-memory forwarding
  libs\\libSceAgc.prx, libSceAgcDriver.prx, libSceVideoOut.prx
                                          forwarder DLLs: each NID resolves to kyty_gpu.dll, the
                                          two AnyPS5-internal HDR calls to astrohybrid_host.dll
  kyty_gpu.dll (+ .pdb)                   Build\\kyty-gpu-pgo, or KYTY_GPU (exe directory, so
                                          the loader finds it when it resolves the forwarders)
  astrohybrid_host.dll                    AnyPS5's libAstroHybridHost.prx under the name kyty_gpu
                                          is told to load (KYTY_GPU_HOST_MODULE)
  app0                                    junction/symlink to the selected game dump (read only)
  app0.zar                                sibling hard link/copy when the dump uses streamed data
  _sd_mem, _trophy                        copies of Build\\Run's, made once
  u59-preset.json, u59-preset.cmd         the Kyty engine's environment preset, with its Astro Bot values

Usage: python -I Tools/hybrid/make_run_hybrid.py [--game DUMP]
       python -I Tools/hybrid/make_run_hybrid.py --without-game
       python -I Tools/hybrid/make_run_hybrid.py --stage-runtime BUILD_DIR
       python -I Tools/hybrid/make_run_hybrid.py --layout-only --game DUMP --output RUN
The dump defaults to ASTROHYBRID_GAME_DUMP, then Build\\Run\\app0, then Game\\PPSA21567-app.
"""

import argparse
import hashlib
import json
import os
import pathlib
import re
import shutil
import stat
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parents[2]
RUN = ROOT / "Build" / "Run"
HYBRID = ROOT / "Build" / "RunHybrid"
BUILT = ROOT / "Build" / "anyps5" / "core" / "libs" / "libs"
# The same folders and environment variables as build-kyty-pgo.cmd.
KYTY_SRC = pathlib.Path(os.environ.get("KYTY_SRC") or ROOT / "Tools" / "KytyPS5-jetsku")
# The PGO + ThinLTO build (Jetsku's int21 recipe) is about 4 fps faster in Sky Garden than the plain one;
# ASTROHYBRID_KYTY_GPU=plain or a directory picks another build.
KYTY_GPU_BUILDS = {"pgo": pathlib.Path(os.environ.get("KYTY_GPU") or ROOT / "Build" / "kyty-gpu-pgo"),
                   "plain": ROOT / "Build" / "kyty-gpu"}
_choice = os.environ.get("ASTROHYBRID_KYTY_GPU", "pgo")
RECORD = ".astrobot-kyty.json"


def select_kyty_gpu(choice, builds=KYTY_GPU_BUILDS):
    chosen = builds.get(choice, pathlib.Path(choice))
    if choice == "pgo" and not (chosen / "kyty_gpu.dll").exists():
        return builds["plain"]
    return chosen


KYTY_GPU = select_kyty_gpu(_choice)
NIDS = KYTY_SRC / "src" / "hybrid" / "kytyGpuNids.inc"
LLVM = pathlib.Path(os.environ.get("KYTY_LLVM") or r"C:\Program Files\LLVM\bin")
GAME = pathlib.Path(os.environ.get("ASTROHYBRID_GAME_DUMP") or
                    (RUN / "app0" if (RUN / "app0").is_dir() else ROOT / "Game" / "PPSA21567-app"))

GCC = ROOT / "Tools" / "winlibs" / "mingw64" / "bin"
SHIMS = ("libSceAgc.prx", "libSceAgcDriver.prx", "libSceVideoOut.prx")
FRESH = ("libc.prx", "libkernel.prx", "libScePad.prx")
KYTY_PRESET = KYTY_SRC / "tools" / "u59-preset.json"
KYTY_TITLE_PRESET = KYTY_SRC / "tools" / "u59-preset.PPSA21567.json"
HOST_FORWARDS = {
    "libSceAgcDriver.prx": {
        "doCCHPPfxkI": "astrohybrid_host.AstroHybridHostHdr_nid_no_patch",
        "KMphJjTcNgk": "astrohybrid_host.AstroHybridNoteReportedToneMapPeak_nid_no_patch",
    },
}


def sha256_file(path):
    digest = hashlib.sha256()
    with open(path, "rb") as stream:
        for block in iter(lambda: stream.read(1 << 20), b""):
            digest.update(block)
    return digest.hexdigest()


def verified_record(build):
    """The build record of the DLL in `build`, or SystemExit when it is missing or describes another DLL."""
    build = pathlib.Path(build)
    dll, record = build / "kyty_gpu.dll", build / RECORD
    if not dll.is_file():
        sys.exit(f"missing {dll}")
    if not record.is_file():
        sys.exit(f"{record} is missing: build kyty_gpu.dll with Tools/hybrid/build-kyty-pgo.cmd, which writes it")
    try:
        described = json.loads(record.read_text(encoding="utf-8-sig"))["dllSha256"]
    except (ValueError, KeyError, TypeError):
        sys.exit(f"{record} is not a Kyty build record")
    if described != sha256_file(dll):
        sys.exit(f"{dll} is not the DLL {record} describes: build kyty_gpu.dll again")
    return record


def stage_kyty_runtime(build, target):
    """Copy kyty_gpu.dll, its PDB and its build record from one build directory, record last and only if it matches."""
    build, target = pathlib.Path(build), pathlib.Path(target)
    record = verified_record(build)
    if same_file(build / "kyty_gpu.dll", target / "kyty_gpu.dll"):
        return
    remove_generated_path(target / RECORD)
    for name in ("kyty_gpu.dll", "kyty_gpu.pdb"):
        if (build / name).exists():
            copy(build / name, target / name)
        else:
            remove_generated_path(target / name)
    copy(record, target / RECORD)
    verified_record(target)


def same_file(source, target):
    try:
        return os.path.samefile(source, target)
    except OSError:
        return False


def remove_generated_path(path):
    """Remove a generated entry, never following symlinks or Windows junctions."""
    path = pathlib.Path(path)
    try:
        info = path.lstat()
    except FileNotFoundError:
        return
    if stat.S_ISLNK(info.st_mode):
        path.unlink()
    elif getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT:
        # lstat also sees broken junctions; removing one must not recurse into the dump.
        if info.st_file_attributes & stat.FILE_ATTRIBUTE_DIRECTORY:
            os.rmdir(path)
        else:
            path.unlink()
    elif stat.S_ISDIR(info.st_mode):
        for child in path.iterdir():
            remove_generated_path(child)
        path.rmdir()
    else:
        path.unlink()


def link(source, target):
    source, target = pathlib.Path(source).resolve(), pathlib.Path(target)
    if not source.is_file():
        raise FileNotFoundError(f"missing file: {source}")
    if same_file(source, target):
        return
    remove_generated_path(target)
    try:
        os.link(source, target)
    except OSError:
        # Cross-volume/network dumps cannot be hard linked. Copy only this file, not the dump.
        shutil.copy2(source, target)


def copy(source, target):
    source, target = pathlib.Path(source).resolve(), pathlib.Path(target)
    if not source.is_file():
        raise FileNotFoundError(f"missing file: {source}")
    if same_file(source, target):
        return
    # Detach old hard links/symlinks before overwriting so Build\\Run and the dump stay unchanged.
    remove_generated_path(target)
    shutil.copy2(source, target)


def link_directory(source, target):
    if same_file(source, target):
        return
    remove_generated_path(target)
    if os.name != "nt":
        target.symlink_to(source, target_is_directory=True)
        return
    # Junctions do not need elevation; directory symlinks also support network drives.
    for flag in ("/J", "/D"):
        result = subprocess.run(["cmd", "/c", "mklink", flag, str(target), str(source)],
                                capture_output=True, text=True)
        if result.returncode == 0:
            return
        remove_generated_path(target)
    raise OSError(f"Cannot link {source}: {result.stdout.strip()} {result.stderr.strip()}. "
                  "For a network dump, enable Windows Developer Mode or run once as administrator.")


def setup_game_layout(game, output):
    """Share the dump as app0 and place its streamed data archive beside it, without extraction."""
    game, output = pathlib.Path(game).resolve(), pathlib.Path(output).resolve()
    app0 = output / "app0"
    if output == game or game in output.parents or app0 == game or app0 in game.parents:
        raise ValueError("The runtime layout must not overwrite or be created inside the source dump")
    if not game.is_dir():
        raise FileNotFoundError(f"missing game dump: {game}")
    source_archive = game / "app0.zar"
    archive = source_archive.resolve()
    has_archive = archive.is_file() and archive.stat().st_size > 0
    if os.path.lexists(source_archive) and not has_archive:
        raise ValueError(f"not a usable archive: {archive}")
    data = game / "data"
    if not has_archive and not data.is_dir():
        raise ValueError(f"{game}: neither data nor app0.zar is available")
    output.mkdir(parents=True, exist_ok=True)
    link_directory(game, app0)
    if has_archive:
        link(archive, output / "app0.zar")
    else:
        # A plain dump must not accidentally mount a previous dump's streamed data.
        remove_generated_path(output / "app0.zar")


def build_shim(library, nids, out):
    work = HYBRID / "_shims"
    work.mkdir(exist_ok=True)
    empty = work / "empty.c"
    empty.write_text("int astrohybrid_shim;\n", encoding="ascii")
    obj = work / "empty.obj"
    subprocess.run([str(LLVM / "clang-cl.exe"), "/nologo", "/c", f"/Fo{obj}", str(empty)], check=True)
    lines = [f"LIBRARY {library}", "EXPORTS"]
    for nid in nids:
        lines.append(f'    "{nid}" = kyty_gpu.{nid}')
    for nid, target in HOST_FORWARDS.get(library, {}).items():
        lines.append(f'    "{nid}" = {target}')
    definition = work / (library + ".def")
    definition.write_text("\n".join(lines) + "\n", encoding="ascii")
    subprocess.run([str(LLVM / "lld-link.exe"), "/NOLOGO", "/DLL", "/NOENTRY", "/MACHINE:X64", f"/DEF:{definition}",
                    f"/OUT:{out}", f"/IMPLIB:{work / (library + '.lib')}", str(obj)], check=True)
    return len(lines) - 2


def main(game=GAME):
    """Without a game (None), only the runtime files a release ships."""
    if game and not (RUN / "AstroBot.exe").exists():
        sys.exit("Build\\Run\\AstroBot.exe is missing")
    for required in [KYTY_GPU / "kyty_gpu.dll", BUILT / "libAstroHybridHost.prx", NIDS] + [BUILT / name for name in FRESH]:
        if not required.exists():
            sys.exit(f"missing {required}")
    if game:
        setup_game_layout(game, HYBRID)
        built_libs = list((RUN / "libs").iterdir())
    else:
        built_libs = [item for item in BUILT.iterdir() if item.suffix in (".prx", ".dll")]
        built_libs += [GCC / name for name in ("libgcc_s_seh-1.dll", "libstdc++-6.dll", "libwinpthread-1.dll")]
    libs = HYBRID / "libs"
    libs.mkdir(parents=True, exist_ok=True)
    for item in RUN.iterdir() if game else ():
        if item.is_file() and item.name.startswith("AstroBot."):
            link(item, HYBRID / item.name)
    replaced = {name.lower() for name in SHIMS + FRESH}
    linked = 0
    for item in built_libs:
        if item.is_file() and item.name.lower() not in replaced:
            link(item, libs / item.name)
            linked += 1
    for name in FRESH:
        copy(BUILT / name, libs / name)
    copy(BUILT / "libAstroHybridHost.prx", HYBRID / "astrohybrid_host.dll")
    stage_kyty_runtime(KYTY_GPU, HYBRID)
    rows = [re.match(r'KYTY_GPU_NID\(\d+, "([^"]+)", "([^"]+)"', line) for line in NIDS.read_text(encoding="utf-8").splitlines()]
    per_library = {name: [m.group(1) for m in rows if m and m.group(2) == name] for name in SHIMS}
    shims = {name: build_shim(name, nids, libs / name) for name, nids in per_library.items()}
    if KYTY_PRESET.exists():
        preset = {}
        for source in (KYTY_PRESET, KYTY_TITLE_PRESET):
            preset.update(json.loads(source.read_text(encoding="utf-8")))
        (HYBRID / "u59-preset.json").write_text(json.dumps(preset, indent=2) + "\n", encoding="utf-8")
        lines = [f"@rem Kyty engine preset (generated from {KYTY_PRESET.name} and {KYTY_TITLE_PRESET.name})"]
        lines += [f'if not defined {key} set "{key}={value}"' for key, value in preset.items()]
        (HYBRID / "u59-preset.cmd").write_text("\r\n".join(lines) + "\r\n", encoding="ascii")
    for name in ("_sd_mem", "_trophy"):
        if (RUN / name).exists() and not (HYBRID / name).exists():
            shutil.copytree(RUN / name, HYBRID / name)
    print(f"RunHybrid: {linked} prx linked, fresh {', '.join(FRESH)}, shims " + ", ".join(f"{k} {v} exports" for k, v in shims.items()))
    print(f"kyty_gpu.dll from {KYTY_GPU}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", type=pathlib.Path, default=GAME, help="source game dump (never modified)")
    parser.add_argument("--without-game", action="store_true", help="only the runtime files make_release.ps1 packs")
    parser.add_argument("--stage-runtime", type=pathlib.Path, metavar="BUILD_DIR",
                        help="only replace kyty_gpu.dll, its PDB and build record in Build/RunHybrid from BUILD_DIR")
    parser.add_argument("--layout-only", action="store_true", help="only link app0 and its sibling archive")
    parser.add_argument("--output", type=pathlib.Path, default=HYBRID, help="runtime directory for --layout-only")
    args = parser.parse_args()
    if args.stage_runtime:
        stage_kyty_runtime(args.stage_runtime, HYBRID)
        print(f"kyty_gpu.dll from {args.stage_runtime}")
    elif args.layout_only:
        setup_game_layout(args.game, args.output)
    else:
        if args.output != HYBRID:
            parser.error("--output requires --layout-only")
        main(None if args.without_game else args.game)
