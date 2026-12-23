# Source of the files in the AstroHybrid download

AstroHybrid's binaries are built from two GPL-2.0 projects plus this repository. This page lists, for
every program file in the download, the exact public base it starts from and the patch series used to
build it. The original release provenance is recorded below. The canonical AnyPS5 series now also
contains two ZAR compatibility patches; these require rebuilding the runtime and are not supplied by
rerunning game setup with an older download. See [the ZAR guide](../Docs/ZAR.md).

| File in the download | Built from |
|---|---|
| `Build\RunHybrid\kyty_gpu.dll` | KytyPS5 (Jetsku), tag `u59-windows-20261118-int22` (commit `dd9f9901dbafc5419a8f8e98b8bda0eb80492b2c`) + `Source/kyty-hybrid/*.patch` |
| `Build\RunHybrid\libs\*.prx`, `astrohybrid_host.dll`, `tools\relinker.exe` | AnyPS5, upstream `main` commit `319621ba2e578bd053b0baba2877fe70520e0737` + `Source/anyps5/*.patch` |
| `tools\ps5pkgx.exe` | far-ps5pkg (`3rdparty/ps5pkg` in AnyPS5, added by patch 0041), its GPL-2.0-or-later package and image core; `licenses\ps5pkg.license.txt` |
| `AstroHybrid.exe` | `AstroHybrid.App/` in this repository |
| `Build\RunHybrid\anyps5-fonts\*` | Noto fonts, unmodified (SIL Open Font License) |

The game executable (`AstroBot*.exe`) is not in the download: the setup converts each player's own dump.

This is the barebones build. It has nothing the PS5 version lacks: no DLSS, FSR, XeSS, frame generation,
Reflex, frame-rate or game-speed options, cheats, overlays or trophy popups. Input is a DualSense, a keyboard and a mouse.

## Getting the sources

AnyPS5 and KytyPS5 are git submodules in `Tools/AnyPS5` and `Tools/KytyPS5-jetsku`, pinned to the commits above.
One command downloads both, checks out the pinned commits and applies the patches:

```
python Tools/prepare_sources.py
```

Add `anyps5` or `kyty` to prepare only one, or `--stock` to leave the patches out. A plain `git clone` of this
repository is enough, because the script fetches what is missing. Run it again after pulling new patches. It stops
if a submodule holds changes you have not saved on a branch.

`git submodule update` puts a submodule back on its unpatched commit, so run the script after it.

- **Change a source:** commit in the submodule, then save the commit with `git format-patch -1` as the next number in
  the matching folder under `Source/`.
- **Move to a newer upstream commit:** check it out in the submodule, then run `git add --force Tools/AnyPS5` (or
  `Tools/KytyPS5-jetsku`) here. `--force` is needed because `.gitmodules` hides the patched state from git. For Kyty,
  also update the tag in `Tools/hybrid/kyty_build_record.ps1`.

## Kyty GPU runtime (`kyty_gpu.dll`)

Base: https://github.com/Jetsku/KytyPS5, tag `u59-windows-20261118-int22`.
`Source/kyty-hybrid` holds one patch per subject between that tag and the source of the shipped DLL, including
the bridge (`src/hybrid/kytyGpuBridge.cpp`, `kytyGpuApi.h`, `kyty_gpu.def`, `kytyGpuNids.inc`) and the
DLL link script (`tools/hybrid/build_kyty_gpu.py`). `Source/kyty-hybrid-linux` holds the fixes only the Linux
build needs, six of them from Kyty's own `ci/linux-fix-int22` branch. The older `Source/hybrid/patches` folder
belongs to the int21 series, kept for history.

Build on Windows with the Visual Studio 2022 Build Tools (C++ workload), LLVM 22.1.3, CMake, Ninja, Python
and glslang on `PATH` (the Vulkan SDK has glslang):

```
python Tools\prepare_sources.py kyty
set KYTY_LLVM=<LLVM 22.1.3>\bin
Tools\hybrid\build-kyty-pgo.cmd
```

The script configures Release with clang-cl, link-time optimization and the PGO profile
`tools/pgo/u59-int22-1.profdata` from the int22 tag. Then it builds `kyty_emulator` and links
`Build\kyty-gpu-pgo\kyty_gpu.dll` from its objects and the bridge with `tools/hybrid/build_kyty_gpu.py`.
The top of the script lists the folders it accepts from the environment.

The script wraps the build in `Tools/hybrid/record_kyty_build.ps1`: `Begin` refuses a Kyty checkout that is not the pinned commit
plus `Source/kyty-hybrid` and clears the old `kyty_gpu.dll`, PDB and record from `<out>`; `Finish`,
after a successful link, writes `<out>\.astrobot-kyty.json` (DLL SHA-256, pinned commit,
patch fingerprint and count, source tree). A build that skips the wrapper has no record, and
`Tools/hybrid/make_run_hybrid.py` and `Tools/release/make_release.ps1` refuse its DLL.
`make_run_hybrid.py` copies the DLL, PDB and record together from one build folder after checking the
SHA-256 (`--stage-runtime <build>` does only that).

### Keyboard and mouse

Patch `0008` holds the keyboard and mouse input. `ASTROHYBRID_KEYMAP=<path>` names a UTF-8 text file that replaces the
whole default layout. A relative path starts at `Build/RunHybrid`. Without a readable file the built-in layout applies,
which is the one in the [README](../README.md#keyboard-and-mouse). `AstroHybrid.Input` holds the
same defaults for the launchers, so change both together.

```
# One Control=Input per line. A line that starts with # is a comment.
LeftStickUp=W
Cross=Space
Cross=Return
Square=Mouse:Left
MouseSensitivity=1.0
MouseInvertY=0
```

- **Controls:** `LeftStick` and `RightStick` followed by `Up`, `Down`, `Left` or `Right`, `Cross`, `Square`, `Triangle`,
  `Circle`, `L1`, `R1`, `L2`, `R2`, `L3`, `R3`, `Options`, `Up`, `Down`, `Left`, `Right`, `TouchPad`, `TouchPadSwipe`
  followed by a direction, `Tilt` and `Shake`. One control can have several inputs.
- **Inputs:** SDL3 scancode names such as `Left Ctrl`, which mean a position on the keyboard, or `Mouse:Left`,
  `Mouse:Right`, `Mouse:Middle`, `Mouse:X1` and `Mouse:X2`. The last line for an input counts. F1, F2, F7, F8 and F11 are reserved.
- **Mouse:** `MouseSensitivity` goes from 0.1 to 5.0. `MouseInvertY=1` inverts the camera, not the tilt.

The game's error output names every line that was skipped. The constants for the feel of the camera, the tilt and the
shake are at the top of `src/libs/hostPad.cpp`.

### Button prompts

Patch `0009` shows the bound keys on the game's button pictures while the keyboard or the mouse is in use.
`ASTROHYBRID_PROMPTS=<path>` names the table with the pictures. A relative path starts at `Build/RunHybrid`. Without the
variable, with `0`, or with a table that is damaged or has another version, the game keeps its own pictures.

- **Table:** the launchers write `Build/RunHybrid/prompts.bin` before the game starts, from the textures in the player's
  own game. It holds each button texture as the game has it and a version with the key. They build it again when the keys,
  the keyboard layout, the game files or the drawing code changed. A file that is missing from the loose dump comes from
  `app0.zar` or the package. `AstroHybrid.Input/Prompts` holds the format and the drawing.
  The table contains game artwork, so never publish one.
- **Pictures:** the texture cache compares the upload of a 64 KB BC7 texture with the table. The keyboard version goes into
  a separate image without a guest address, and only a shader that samples the button gets it. The game's memory and the
  game's own image keep the game's bytes. So a key can never end up in what the GPU writes, copies or reads back.
- **When the button stays:** the game's own picture is shown when anything wrote to its image since the upload, and when the
  GPU owned the memory, or a readback was on its way there, at the upload.
- **Change of device:** it takes effect after a flip. Each keyboard picture is uploaded once, the first time it is shown.
- **Device in use:** a bound key or mouse button, or a button of the controller. A stick or a trigger counts once it
  is pushed past half its way. Only the controller of player 1 counts. Moving the mouse, tilting the controller and
  touching its touchpad do not count. A game that starts without a DualSense starts with the keys.

These are test badges before and after, on the 3 mip levels that get a key. They are not the game's pictures.

![Test badges before and after](../docs/screenshots/button-prompts.png)

The launchers pass `ASTROHYBRID_PROMPTS=0` when the player turned the prompts off or when the key file or the table could not
be written. They draw nothing when `ASTROHYBRID_KEYMAP` names a player's own file, because the pictures would show the
launcher's keys. When the key file could not be written, the game uses its default keys, also when an old file is still
there.

## AnyPS5 system libraries and relinker

Base: https://github.com/boykopovar/AnyPS5, commit `319621ba2e578bd053b0baba2877fe70520e0737` (on `main`).
Build the runtime with all patches in `Source/anyps5`, including:

- `0028-fix-app0-archive-odx-fallback.patch`: root-relative archive lookup and exact-first `.odxb` fallback.
- `0029-feat-libc-archive-stdio-streams.patch`: read-only libc archive streams and regression tests.
- `0041-feat-libc-read-app0-from-a-PS5-package-or-image.patch`: a second `/app0` archive backend that reads PS5
  fake packages and .ffpfsc/.ffpfs/.ffpkg/exFAT images in place ([Docs/PKG.md](../Docs/PKG.md)).
  - **Submodule:** the patch adds `3rdparty/ps5pkg`, [far-ps5pkg](https://github.com/danzig666/far-ps5pkg).
    Its package-reading core is GPL-2.0-or-later, built with `PS5PKG_GPL2_ONLY`.
  - **`ps5pkgx.exe`:** the setup tool shipped in `tools\` is built from the same submodule.

`Tools/build.ps1` runs `prepare_sources.py` itself. It uses this series, not the older `Source/patches` subset.

Build with WinLibs GCC 15.2.0 (posix-seh UCRT) as `Tools/build.ps1` does (`-LibrariesOnly` needs no game dump): configure with Ninja in
Release, build everything and the `libs` target. `core/relinker/relinker.exe` is the relinker; the
`libs` target produces the `.prx` system libraries, `libAstroHybridHost.prx` is shipped as
`astrohybrid_host.dll`. `Tools/hybrid/make_run_hybrid.py` shows how the game folder is laid out.
`libSceAgc.prx`, `libSceAgcDriver.prx` and `libSceVideoOut.prx` in the download are not AnyPS5's own
builds: they are small forwarder shims made by `make_run_hybrid.py` that hand graphics to `kyty_gpu.dll`.
Installing AnyPS5's real ones makes the game stop with `DisplayWindow: Couldn't create window`.
The older `Source/patches` folder holds a historical 26-patch subset; it does not include the new ZAR fixes.

Focused regression tests after a configured build:

```
ctest --test-dir Build/anyps5 -R "app_archive|archive_stdio" --output-on-failure
python -m unittest discover -s Tests -p "test_zar_layout.py" -v
```

For a focused Linux build using actual libc/kernel implementations, GCC 13+ and system `libzstd`:

```
python3 Tests/run_zar_native.py
python3 Tests/run_zar_native.py --zarchive-source ../ZArchive-master --work-dir work/zar-native-supplied
```

This runner does not stub archive or stdio behavior. It runs lookup, stdio and kernel regressions
against either the pinned dependency or the supplied ZArchive checkout. It omits the kernel `mmap`
mode on Linux: that mode tests an explicit refusal using the guest terminate handler, but the
standalone native exception bridge aborts instead of reaching that handler. The original CTest
mode remains available in the full runtime build; it has not been validated here.

A full Windows build and a game smoke test remain necessary to validate the deployed libraries.
