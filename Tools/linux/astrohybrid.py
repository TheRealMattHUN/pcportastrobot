#!/usr/bin/env python3
"""Linux setup and launch helper for the Astro Bot native port.

The stock mode converts the title with AnyPS5's own GPU stack.  Hybrid mode is
added by the Kyty bridge work; this file owns the game-folder validation,
SELF unwrapping, relinking and runtime layout so the GUI can stay thin.
"""

from __future__ import annotations

import argparse
import json
import os
import re
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
BUILD = ROOT / "Build"
ANYPS5 = ROOT / "Tools" / "AnyPS5"
RUN = BUILD / "Run"
RUN_HYBRID = BUILD / "RunHybrid"
ELF_INPUT = BUILD / "elf-input"
GAME = ROOT / "Game" / "PPSA21567-app"
KYTY_PRESETS = ROOT / "Tools" / "KytyPS5-jetsku" / "tools"
TITLE_ID = "PPSA21567"
TESTED_VERSION = "01.019.000"
PREPARED_MARKER = RUN_HYBRID / "_PipelineCache" / "astrohybrid-prepared.txt"
NEEDS_PREPARING = 3
CACHE_NOT_SAVED = re.compile(r"(Vulkan pipeline cache|Program cache): (failed to |.* save failed)")
# These change neither shaders nor pipelines. Any other KYTY_* change prepares the shaders again.
PRESENTATION_SWITCHES = {"KYTY_GPU_WIDTH", "KYTY_GPU_HEIGHT", "KYTY_GPU_FULLSCREEN", "KYTY_GPU_PRESENT_MODE",
                         "KYTY_GPU_HOST_MODULE"}
# These choose the graphics card, its driver or the cache files.
DRIVER_SWITCHES = {"ASTROHYBRID_CACHE_TITLE_ID", "DRI_PRIME", "AMD_VULKAN_ICD", "MESA_VK_DEVICE_SELECT", "RADV_DEBUG",
                   "RADV_PERFTEST", "VK_DRIVER_FILES", "VK_ICD_FILENAMES", "VK_ADD_DRIVER_FILES",
                   "VK_LOADER_DRIVERS_SELECT", "VK_LOADER_DRIVERS_DISABLE"}


def log(message: str) -> None:
    print(message, flush=True)


def fail(message: str) -> "NoReturn":
    raise SystemExit(message)


def find_relinker() -> Path:
    for candidate in (BUILD / "anyps5-hybrid" / "core" / "relinker" / "relinker",
                      BUILD / "anyps5" / "core" / "relinker" / "relinker"):
        if candidate.is_file():
            return candidate
    fail(f"relinker not found under {BUILD}; run Tools/linux/build-anyps5.sh first")


def find_libs() -> Path:
    for libs in (BUILD / "anyps5-hybrid" / "core" / "libs" / "libs",
                 BUILD / "anyps5" / "core" / "libs" / "libs"):
        if libs.is_dir():
            return libs
    fail(f"system libraries not found under {BUILD}; run Tools/linux/build-anyps5.sh first")


def host_needs_to_intel() -> bool:
    """The relinker lowers AMD-only instructions (SSE4A, CLZERO) when asked."""
    try:
        text = Path("/proc/cpuinfo").read_text(encoding="utf-8", errors="replace")
    except OSError:
        return True
    for line in text.splitlines():
        if line.startswith("flags"):
            flags = set(line.split(":", 1)[1].split())
            return not {"sse4a", "clzero"}.issubset(flags)
    return True


def read_param(game: Path) -> dict:
    param = game / "sce_sys" / "param.json"
    if not param.is_file():
        fail(f"{param} is missing: this is not a decrypted PPSA21567 dump")
    try:
        data = json.loads(param.read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError) as exc:
        fail(f"cannot read {param}: {exc}")
    if data.get("titleId") != TITLE_ID:
        fail(f"{param}: titleId is {data.get('titleId')!r}, expected {TITLE_ID!r}")
    return data


def validate_game(game: Path) -> dict:
    game = game.expanduser().resolve()
    if not game.is_dir():
        fail(f"game folder not found: {game}")
    for required in ("eboot.bin", "sce_module", "sce_sys"):
        if not (game / required).exists():
            fail(f"{game} has no {required}; point --game at the extracted PPSA21567-app folder")
    param = read_param(game)
    log(f"== {TITLE_ID} {param.get('contentVersion', 'unknown version')} at {game}")
    return param


def unwrap(game: Path) -> None:
    unwrap_tool = ANYPS5 / "tools" / "unwrap_self.py"
    if not unwrap_tool.is_file():
        fail(f"missing {unwrap_tool}; run Tools/linux/prepare-anyps5.sh")
    ELF_INPUT.mkdir(parents=True, exist_ok=True)
    modules = ELF_INPUT / "sce_module"
    modules.mkdir(parents=True, exist_ok=True)

    log("== unwrapping eboot.bin")
    subprocess.run([sys.executable, "-I", str(unwrap_tool), str(game / "eboot.bin"),
                    str(ELF_INPUT / "eboot.elf")], check=True)

    originals = sorted((game / "sce_module").glob("*.prx"))
    for source in originals:
        if source.name.endswith(".guest.prx"):
            continue
        target = modules / source.name
        log(f"== unwrapping sce_module/{source.name}")
        subprocess.run([sys.executable, "-I", str(unwrap_tool), str(source), str(target)],
                       check=True)


def link_or_copy(source: Path, target: Path) -> None:
    if target.is_symlink() or target.is_file():
        target.unlink(missing_ok=True)
    elif target.is_dir():
        shutil.rmtree(target)
    if source.is_dir():
        target.symlink_to(source, target_is_directory=True)
    else:
        target.symlink_to(source)


def make_app0(game: Path, run: Path) -> None:
    """Give the title an app0 that does not write converted modules into the dump."""
    game = game.resolve()
    app0 = run / "app0"
    # Never rebuild into the game source itself, even through a symlink.
    target_path = app0.resolve()
    if target_path == game or target_path in game.parents or game in target_path.parents:
        fail("The game source and generated app0 directory must not overlap.")
    if app0.is_symlink():
        app0.unlink()
    app0.mkdir(parents=True, exist_ok=True)

    entries = list(game.iterdir())
    names = {entry.name for entry in entries}
    # Entries from a previous source that no longer exist must not be read
    # from the old dump. Only remove stale symlinks owned by this layout.
    for old in app0.iterdir():
        if old.name not in names and old.is_symlink():
            old.unlink()

    for entry in entries:
        target = app0 / entry.name
        if entry.name == "sce_module":
            continue  # copied below so the relinker can write the guest modules here
        if entry.name == "sce_sys":
            if target.exists() or target.is_symlink():
                if target.is_dir() and not target.is_symlink():
                    shutil.rmtree(target)
                else:
                    target.unlink()
            shutil.copytree(entry, target)
            continue
        link_or_copy(entry, target)

    modules = app0 / "sce_module"
    if modules.exists() or modules.is_symlink():
        if modules.is_dir() and not modules.is_symlink():
            shutil.rmtree(modules)
        else:
            modules.unlink()
    shutil.copytree(game / "sce_module", modules)


def relink(game: Path, run: Path, hybrid: bool) -> None:
    relinker = find_relinker()
    libs = find_libs()
    run.mkdir(parents=True, exist_ok=True)
    make_app0(game, run)

    target = run / "AstroBot"
    command = [str(relinker), "--registry"]
    if host_needs_to_intel():
        log("== host lacks SSE4A/CLZERO; lowering AMD-only instructions (--to-intel)")
        command.append("--to-intel")
    command += [str(ELF_INPUT / "eboot.elf"), str(target)]
    log(f"== relinking to {target}")
    subprocess.run(command, check=True)

    out_libs = run / "libs"
    out_libs.mkdir(parents=True, exist_ok=True)
    for item in libs.iterdir():
        if item.is_file() and item.suffix in (".prx", ".so"):
            shutil.copy2(item, out_libs / item.name)

    for directory in ("_sd_mem", "_trophy"):
        (run / directory).mkdir(exist_ok=True)

    if not hybrid:
        log("== stock AnyPS5 runtime laid out; pass --hybrid after the Kyty bridge is built")


def cmd_check(args: argparse.Namespace) -> int:
    validate_game(Path(args.game))
    find_relinker()
    find_libs()
    log(f"== relinker: {find_relinker()}")
    log(f"== libs:     {find_libs()}")
    return 0


def cmd_setup(args: argparse.Namespace) -> int:
    game = Path(args.game).expanduser().resolve()
    param = validate_game(game)
    if args.hybrid:
        if not (RUN / "AstroBot").is_file():
            fail("Build/Run/AstroBot is missing; run 'setup' without --hybrid first")
        linked_eboot = RUN / "app0" / "eboot.bin"
        if not linked_eboot.is_file() or linked_eboot.resolve() != (game / "eboot.bin").resolve():
            fail("The base runtime belongs to a different or moved dump; run 'setup' without --hybrid for this game folder first.")
        subprocess.run([sys.executable, str(ROOT / "Tools" / "linux" / "make-run-hybrid.py")],
                       check=True)
        subprocess.run([sys.executable, str(ROOT / "Tools" / "linux" / "patch_game.py"),
                        "--run", str(RUN_HYBRID)], check=True)
    else:
        unwrap(game)
        relink(game, RUN, False)
    log(f"== done ({param.get('contentVersion', 'unknown')})")
    return 0


# The values Run-AstroHybrid.bat sets over Kyty's settings file, without its Windows thread scheduling.
PORT_SETTINGS = {
    "KYTY_BUFFER_RANGE_FIXES": "1",  # cloth, blankets and bubbles break into stray polygons without it
    "KYTY_DISPATCH_OVERLAP": "0",  # overlapping compute work can hang a PC graphics card
    "KYTY_HANG_WATCHDOG": "0",  # only records diagnostics, and costs the command processor time
    "KYTY_TEXTURE_MEMO_SLOTS": "32768",  # Sky Garden binds more textures per frame than the default holds
    "KYTY_SUBMIT_MIN_INTERVAL_US": "500",
    "KYTY_GFX_SLICE_DRAWS": "512",
}


def kyty_settings() -> dict[str, str]:
    """Kyty's settings file with its Astro Bot values and the port's own on top."""
    settings = {}
    for name in ("u59-preset.json", f"u59-preset.{TITLE_ID}.json"):
        path = KYTY_PRESETS / name
        try:
            settings |= {key: str(value) for key, value in json.loads(path.read_text(encoding="utf-8")).items()}
        except (OSError, ValueError, AttributeError) as error:
            log(f"== running without Kyty's settings file, {path} is not usable: {error}")
            return PORT_SETTINGS
    return {name: value for name, value in settings.items() if value} | PORT_SETTINGS


def refresh_runtime(runtime: Path) -> None:
    """Copy the package's libraries over the ones setup put in the runtime, when a newer package was extracted."""
    packaged = {item.name: item for item in find_libs().iterdir() if item.suffix in (".prx", ".so")}
    packaged["kyty_gpu.so"] = BUILD / "kyty-gpu" / "kyty_gpu.so"
    for name, source in packaged.items():
        target = runtime / "libs" / name
        # The graphics libraries are links to kyty_gpu.so.
        if target.is_symlink() or not source.is_file():
            continue
        new = source.stat()
        if target.is_file():
            old = target.stat()
            if (old.st_size, int(old.st_mtime)) == (new.st_size, int(new.st_mtime)):
                continue
        log(f"== updating {name}")
        partial = target.with_name(name + ".new")
        shutil.copy2(source, partial)
        os.replace(partial, target)


def launch_environment(args: argparse.Namespace) -> dict[str, str]:
    env = os.environ.copy()
    fonts = ROOT / "fonts"
    if fonts.is_dir():
        env.setdefault("ANYPS5_SYSTEM_FONTS", str(fonts))
    if args.hybrid:
        env.setdefault("APS5_GPU_ENGINE", "kyty")
        env.setdefault("APS5_HOST_IMPORT_MIB", "11264")
        env.setdefault("APS5_PAD_TRIGGER_STATE", "1")
        env.setdefault("KYTY_GPU_HOST_MODULE", "libs/libAstroHybridHost.prx")
        env.setdefault("KYTY_GPU_WIDTH", "1920")
        env.setdefault("KYTY_GPU_HEIGHT", "1080")
        env.setdefault("KYTY_GPU_PRESENT_MODE", "Mailbox")
        env.setdefault("DISABLE_VK_LAYER_VALVE_steam_fossilize_1", "1")
        # Without Kyty's loader there is no title metadata, and Kyty keeps no shader caches without an ID.
        env.setdefault("ASTROHYBRID_CACHE_TITLE_ID", TITLE_ID)
        # Off by default in Kyty: without it only the driver's half of the compiled shaders is kept between runs.
        env.setdefault("KYTY_PROGRAM_CACHE", "1")
        # Give the Kyty command-processor thread a physical core of its own (Linux patch 0008):
        # ~+11% in Sky Garden, which is bound by that thread. KYTY_CPU_RESERVE=off (or --env) opts out.
        env.setdefault("KYTY_CPU_RESERVE", "cp")
        # int22 Astro Bot: proactively publish recurrent GPU-written pages.
        env.setdefault("KYTY_READBACK_EAGER_WRITES", "1")
        env.setdefault("KYTY_READBACK_EAGER_PAGES", "256")
        # Run Kyty's upload DMA on an async compute queue (Linux patch 0009): RADV exposes no
        # transfer-only queue, so it was off on AMD. ~+7% at 4K. KYTY_UPLOAD_DMA_COMPUTE=0 (or --env) opts out.
        env.setdefault("KYTY_UPLOAD_DMA_COMPUTE", "1")
        # The keyboard and mouse bindings, which the launcher writes. The game runs in this folder.
        if (RUN_HYBRID / "keymap.txt").is_file():
            env.setdefault("ASTROHYBRID_KEYMAP", "keymap.txt")
            # The button pictures the launcher drew for those bindings.
            if dict(args.env).get("ASTROHYBRID_KEYMAP", env["ASTROHYBRID_KEYMAP"]) == "keymap.txt" and (RUN_HYBRID / "prompts.bin").is_file():
                env.setdefault("ASTROHYBRID_PROMPTS", "prompts.bin")
        # Kyty's settings file only fills what nothing above and no one else set. ASTROHYBRID_KYTY_PRESET=0 leaves it out.
        if dict(args.env).get("ASTROHYBRID_KYTY_PRESET", env.get("ASTROHYBRID_KYTY_PRESET")) != "0":
            for name, value in kyty_settings().items():
                env.setdefault(name, value)
    for name, value in args.env:
        env[name] = value
    return env


def cmd_run(args: argparse.Namespace) -> int:
    run = RUN_HYBRID if args.hybrid else RUN
    binary = run / "AstroBot"
    if not binary.is_file():
        fail(f"{binary} is missing; run 'astrohybrid.py setup' first")
    if args.hybrid:
        refresh_runtime(run)
    if args.direct_audio:
        helper = ROOT / "Tools" / "linux" / "route-audio.py"
        if helper.is_file():
            command = [sys.executable, str(helper), "--quiet"]
            if args.audio_sink:
                command += ["--sink", args.audio_sink]
            try:
                subprocess.Popen(command, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                                 start_new_session=True)
            except OSError:
                pass
    env = launch_environment(args)
    # Other settings or another driver replace the saved shaders, so the prepared ones may be gone after this run.
    if args.hybrid and PREPARED_MARKER.is_file() and not is_prepared(env, prepared_key(env, pipeline_lists())):
        PREPARED_MARKER.unlink()
    log(f"== launching {binary}" + (" (hybrid)" if args.hybrid else ""))
    os.chdir(run)
    os.execve(binary, [str(binary), *args.extra], env)


def pipeline_lists() -> list[Path]:
    """The shipped list, then the one recorded with this port. A source checkout keeps them in Source/."""
    for folder in (RUN_HYBRID / "PipelineLists", ROOT / "Source" / "pipeline-lists"):
        lists = [folder / name for name in (f"{TITLE_ID}.kyplst", f"{TITLE_ID}.hybrid.kyplst")]
        if found := [path for path in lists if path.is_file()]:
            return found
    return []


def driver_files(env: dict[str, str]) -> list[Path]:
    """The Vulkan manifests and the driver libraries they name."""
    chosen = env.get("VK_DRIVER_FILES") or env.get("VK_ICD_FILENAMES")
    manifests = [Path(path) for path in chosen.split(":")] if chosen else [
        path for folder in ("/usr/share/vulkan/icd.d", "/etc/vulkan/icd.d") for path in sorted(Path(folder).glob("*.json"))]
    files = []
    for manifest in manifests:
        try:
            library = json.loads(manifest.read_text(encoding="utf-8"))["ICD"]["library_path"]
        except (OSError, ValueError, KeyError):
            continue
        folders = [manifest.parent] if "/" in library else [
            Path("/usr/lib"), Path("/usr/lib64"), Path("/usr/lib/x86_64-linux-gnu")]
        files += [manifest, *(folder / library for folder in folders if (folder / library).is_file())]
    return files


def prepared_key(env: dict[str, str], lists: list[Path]) -> str:
    """Everything the prepared shaders depend on."""
    files = [RUN_HYBRID / "AstroBot", RUN_HYBRID / "libs" / "kyty_gpu.so", *lists, *driver_files(env)]
    stamps = [f"{path} {stat.st_size} {stat.st_mtime_ns}" for path in files for stat in [path.stat()]]
    cards = sorted(path.read_text().strip() for path in Path("/sys/class/drm").glob("card[0-9]/device/device"))
    switches = [f"{name}={value}" for name, value in sorted(env.items())
                if name in DRIVER_SWITCHES or name.startswith("KYTY_") and name not in PRESENTATION_SWITCHES]
    return "\n".join(stamps + cards + switches) + "\n"


def saved_caches(env: dict[str, str]) -> list[str]:
    folder = Path("_PipelineCache")
    title = env["ASTROHYBRID_CACHE_TITLE_ID"]
    paths = [env.get("KYTY_PIPELINE_CACHE_PATH") or folder / f"{title}.bin",
             env.get("KYTY_PROGRAM_CACHE_PATH") or folder / f"{title}.programs.bin"]
    return [str(path) for path in paths if (RUN_HYBRID / path).is_file()]


def is_prepared(env: dict[str, str], key: str) -> bool:
    """The marker holds the key and the caches that the preparation saved."""
    if not PREPARED_MARKER.is_file():
        return False
    prepared, _, caches = PREPARED_MARKER.read_text(encoding="utf-8").partition("\n\n")
    return prepared + "\n" == key and set(caches.split("\n")) <= set(saved_caches(env))


def prepare_list(env: dict[str, str], pipeline_list: Path) -> str:
    """Let Kyty build one list's shaders and pipelines. It saves its caches and exits before the game starts."""
    env = env | {"KYTY_PIPELINE_LIST": str(pipeline_list), "KYTY_PIPELINE_LIST_CROSS": "1",
                 "KYTY_PIPELINE_LIST_PREPARE": "1", "DISABLE_VULKAN_OBS_CAPTURE": "1"}
    result = "failed"
    saved = True
    with subprocess.Popen([str(RUN_HYBRID / "AstroBot")], cwd=RUN_HYBRID, env=env, stdout=subprocess.PIPE,
                          stderr=subprocess.STDOUT, text=True, errors="replace") as process:
        for line in process.stdout:
            log(line.rstrip("\n"))
            if line.startswith("Prepare shaders: done"):
                result = "done"
            elif line.startswith("Prepare shaders: no usable pipeline list"):
                result = "unusable"
            # Kyty reports "done" even when it could not write its caches.
            elif CACHE_NOT_SAVED.match(line):
                saved = False
    return result if saved else "failed"


def cmd_prepare(args: argparse.Namespace) -> int:
    if not (RUN_HYBRID / "AstroBot").is_file():
        fail(f"{RUN_HYBRID / 'AstroBot'} is missing; run 'astrohybrid.py setup' first")
    refresh_runtime(RUN_HYBRID)
    env = launch_environment(args)
    # Kyty ignores the preparation switch without these and would start the game instead.
    if env["APS5_GPU_ENGINE"] != "kyty" or not re.fullmatch("PPSA[0-9]{5}", env["ASTROHYBRID_CACHE_TITLE_ID"]):
        fail("shaders can only be prepared with APS5_GPU_ENGINE=kyty and a title ID in ASTROHYBRID_CACHE_TITLE_ID")
    lists = pipeline_lists()
    key = prepared_key(env, lists)
    if args.check:
        return 0 if not lists or is_prepared(env, key) else NEEDS_PREPARING
    if not lists:
        fail("no pipeline list found, so there are no shaders to prepare")
    PREPARED_MARKER.unlink(missing_ok=True)
    results = []
    for number, pipeline_list in enumerate(lists, 1):
        log(f"== preparing shaders ({number} of {len(lists)})")
        results.append(prepare_list(env, pipeline_list))
    if "failed" in results:
        fail("Kyty stopped before it finished and saved the shaders")
    caches = saved_caches(env)
    if "done" not in results or not caches:
        fail("Kyty could not use the pipeline lists with this game, or saved no shaders")
    PREPARED_MARKER.write_text(key + "\n" + "\n".join(caches), encoding="utf-8")
    log("== shaders prepared")
    return 0


def add_common(parser: argparse.ArgumentParser) -> None:
    parser.add_argument("--game", default=str(GAME), help="extracted PPSA21567-app folder")
    parser.add_argument("--hybrid", action="store_true", help="use the Kyty bridge runtime")


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="command", required=True)

    p_check = sub.add_parser("check", help="validate the dump and build outputs")
    add_common(p_check)
    p_check.set_defaults(func=cmd_check)

    p_setup = sub.add_parser("setup", help="unwrap and relink the title")
    add_common(p_setup)
    p_setup.set_defaults(func=cmd_setup)

    p_run = sub.add_parser("run", help="launch the converted title")
    add_common(p_run)
    p_run.add_argument("--env", nargs=2, action="append", default=[], metavar=("NAME", "VALUE"))
    p_run.add_argument("--direct-audio", action="store_true",
                       help="route the game's stream to the default sink, bypassing filter chains")
    p_run.add_argument("--audio-sink", default="", help="PipeWire sink name for --direct-audio")
    p_run.add_argument("extra", nargs=argparse.REMAINDER)
    p_run.set_defaults(func=cmd_run)

    p_prepare = sub.add_parser("prepare", help="build the game's shaders before playing, so levels do not stutter")
    p_prepare.add_argument("--env", nargs=2, action="append", default=[], metavar=("NAME", "VALUE"))
    p_prepare.add_argument("--check", action="store_true",
                           help=f"only check: exit with {NEEDS_PREPARING} when the shaders need preparing")
    p_prepare.set_defaults(func=cmd_prepare, hybrid=True)

    args = parser.parse_args(argv)
    return args.func(args)


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))
