# Linux build and run

Status: the native Linux hybrid runtime boots to the title screen, reaches the
worldmap and the Crash Site tutorial, and renders through Kyty's Vulkan stack.
The test machine is a CachyOS/Arch desktop with an AMD Radeon RX 9070 XT
(RADV) and a Valve Steam Controller. The Windows build remains untouched.

## Requirements

- x86-64 Linux with Vulkan 1.3+ (RADV or the NVIDIA driver).
- GCC/Clang with C++20, CMake 3.22+, Ninja, Python 3.9+.
- Clang is required for the Kyty U59 tree; its Vulkan-Hpp code does not compile
  with GCC 16.
- SDL's X11/Wayland/audio development files if the bundled dependencies are not
  used. AnyPS5's default build uses its submodules.
- Your own decrypted Astro Bot PPSA21567 dump, version 01.019.000 is tested.
  Extract it as `Game/PPSA21567-app`; game files are never committed.
- About 200 GB free for the dump plus both build trees.

## One-shot hybrid build

```sh
Tools/linux/build.sh hybrid
```

This downloads the AnyPS5 and Kyty submodules, applies the patches, builds the patched AnyPS5 system
libraries, builds `kyty_gpu.so`, relinks the title (if `Game/PPSA21567-app` is
present) and lays out `Build/RunHybrid`.

Then launch:

```sh
Tools/linux/run.sh run --hybrid
# or the GUI
Tools/linux/launch-gui.sh
```

The launcher prepares the game's shaders before the first start, and again after a graphics driver or
Kyty update. From a terminal, run this once before playing, or levels stutter while the game builds them:

```sh
Tools/linux/run.sh prepare
```

![Preparing shaders](screenshots/linux-shaders.png)

## Baseline (AnyPS5's own renderer)

```sh
Tools/linux/build.sh stock
Tools/linux/run.sh setup --game Game/PPSA21567-app
Tools/linux/run.sh run
```

The baseline confirms the dump, relinker, Vulkan driver and input before the
Kyty bridge is added. It is much slower than the hybrid and is not the playable
target.

## Manual stages

```sh
python3 Tools/prepare_sources.py
Tools/linux/build-anyps5.sh Build/anyps5-hybrid
Tools/linux/build-kyty.sh
Tools/linux/run.sh setup --game Game/PPSA21567-app
Tools/linux/run.sh setup --hybrid --game Game/PPSA21567-app
```

AnyPS5 and Kyty are git submodules. `prepare_sources.py` downloads them at the pinned
commits and applies the patches from `Source/`, including the `-linux` folders.
[Source/README.md](../Source/README.md) explains how to change or update them.

## Layout

```text
Build/anyps5/                 stock AnyPS5 build tree
Build/anyps5-hybrid/          patched AnyPS5 build tree
Build/kyty-clang/             Kyty build tree
Build/kyty-gpu/kyty_gpu.so    hybrid GPU shared library
Build/elf-input/              unwrapped eboot and bundled modules
Build/Run/                    base runtime (AstroBot, libs/, app0/)
Build/RunHybrid/              hybrid runtime (Kyty graphics, patched kernel)
Tools/AnyPS5/                 AnyPS5 submodule
Tools/KytyPS5-jetsku/         Kyty submodule
Game/PPSA21567-app/           extracted dump (ignored)
```

## How the hybrid is wired

- `kyty_gpu.so` exports the 82 graphics NIDs (plus the two AnyPS5 HDR calls) that
  the game imports from `libSceAgc`, `libSceAgcDriver` and `libSceVideoOut`.
  Those three run-directory libraries are symlinks to it.
- The kernel memory NIDs are not in the ELF global scope: `libkernel.prx` reaches
  them through `KytyGpuGetNid`, so they cannot shadow libkernel's own exports.
- `libkernel.prx` is moved ahead of the graphics libraries in the executable's
  `DT_NEEDED` order for the same reason.
- `libkernel.prx` receives the game's guest memory through the AnyPS5 donation
  API; Kyty adopts the ranges as free space before it starts its renderer.
- AnyPS5's APR reads use a staging buffer because a `read(2)` into a
  Kyty-protected page returns `EFAULT` instead of taking the fault handler.
- `libAstroHybridHost.prx` supplies the event-queue, guest-memory and pad
  callbacks to Kyty.

## Audio routing

PipeWire can restore the game's stream into a desktop filter sink such as JamesDSP or a virtual
surround chain. Those filters add latency and make the audio sound late even when the game's own
audio queue is small (the AudioOut2 trace shows about 53 ms unread in the tested build).

`astrohybrid.py run --direct-audio` (and the GUI's Advanced page, which enables it by default) starts
`Tools/linux/route-audio.py`. That helper waits for the game's PipeWire client, disconnects it from
the filter sink and links `AstroBot:output_FL/FR` directly to the default sink. Pass
`--audio-sink <name>` (or fill the sink field in the GUI) to select a specific sink. The helper is a
no-op when `pactl`/`pw-link` are absent.

For a quick manual check while the game is running:

```sh
pactl list short sink-inputs
pw-link -l | grep -A2 AstroBot
```

## Launcher

`AstroHybrid.App.Avalonia` is the Linux launcher. It has the resolution, fullscreen, graphics card, language and audio
settings, and the wireless speaker and haptics switches for a DualSense connected over Bluetooth. Its settings are in
`~/.config/astrohybrid/settings.json`.

`astrohybrid.py run` holds the defaults the game always needs. A variable that is already set in your environment, or
passed with `--env NAME VALUE`, takes precedence.

The game also starts with Kyty's own settings, `u59-preset.json` and `u59-preset.PPSA21567.json` in
`Tools/KytyPS5-jetsku/tools`, as on Windows. They fill in what is not set otherwise. `--env ASTROHYBRID_KYTY_PRESET 0`
starts the game without them.

"Uninstall AstroHybrid" on the Installation page keeps your saves in `Build/RunHybrid/_sd_mem`.

The game is played with a DualSense, or with the [keyboard and mouse](../README.md#keyboard-and-mouse).
You can change the keys on the Controller page. The launcher writes them to `Build/RunHybrid/keymap.txt` when you change
one and at every start of the game, and `astrohybrid.py run --hybrid` gives that file to the game, also from a terminal.

`--env ASTROHYBRID_KEYMAP <file>` starts it with your own keys. [Source/README.md](../Source/README.md#keyboard-and-mouse)
describes the file. With your own file the game keeps its PlayStation button pictures.

The launcher also writes `Build/RunHybrid/prompts.bin`, with which the [button prompts](../README.md#button-prompts) show
your keys. `--env ASTROHYBRID_PROMPTS 0` turns that off.

If your desktop does not let the game capture the mouse, the camera stops when the cursor reaches the edge of the
screen. You can bind keys for the camera in the launcher.

## Troubleshooting

- `kyty_gpu.so ... cannot allocate memory in static TLS block`: libkernel loads
  the already-mapped shim through `dl_iterate_phdr`; if you launch the game from a
  wrapper that clears the global scope, keep `libs/libSceVideoOut.prx` as a
  normal `DT_NEEDED` symlink.
- `APR: read failed`: the Linux APR path stages reads; make sure the patched
  `libkernel.prx` from `Build/anyps5-hybrid` is installed, not the stock one.
- `APS5_GPU_ENGINE=kyty` is set by `astrohybrid.py run --hybrid`; launching
  `Build/RunHybrid/AstroBot` by hand needs it and `KYTY_GPU_HOST_MODULE`.
- Audio sounds late: check `pw-link -l` for `AstroBot -> jamesdsp_sink` or another filter sink and
  use `--direct-audio` (or the GUI's Audio option). `route-audio.py --sink <name>` can move a running
  stream.

## Upstream work

The Linux changes are prepared as three PR tracks:

- `pcportastrobot-linux` — build scripts, runtime layout, setup, Avalonia
  launcher and documentation.
- `AnyPS5` — guest-arena donation support, the Linux `dlopen` host-module path,
  `KytyGpuGetNid`, and the APR staging fix.
- `KytyPS5` — optional `kyty_gpu.so` embedding target, Linux guest-range
  adoption, `dlopen` host loading and the build fixes.

No game files or user-specific paths are part of any patch series.
