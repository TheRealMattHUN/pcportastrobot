# Astro Bot PC Port (barebones)

A native PC port of **Astro Bot** (PPSA21567, v01.019.000) for Windows and Linux that keeps the game as it is on the PS5.

This is a reduced version of [AstroHybrid by imnotsharingmyname](https://github.com/imnotsharingmyname/pcportastrobot), who made the port. Use the original if you want upscaling, frame generation, ultrawide, other controllers, cheats or trophies.

**No game files are in this repository or in the download.** You need your own legally owned decrypted dump of the game. Setup converts it on your PC.

## What is different from the original port

- The game runs with its original timing at 60 Hz. If your PC cannot hold 60 FPS, the game slows down.
- The game renders with its original lighting and its own dynamic resolution and upscaling, at 16:9.
- It is played with a DualSense or DualSense Edge. The game cannot be played with a keyboard, a mouse or other controllers.
- There are no upscalers, frame generation, frame limits, overlays, cheats, trophy pages, mods or updater.

The stability patches the game needs on a PC are kept. They enlarge its command buffers, guard against null copies and add graphics memory.

## How it works

- **AnyPS5** relinks the game's x86-64 code into a native executable and implements the PS5 system libraries.
- **Kyty** translates the game's graphics commands and shaders to Vulkan.

## Requirements

- Windows 10 or 11 (64-bit), or x86-64 Linux
- A graphics card with Vulkan 1.3 and 8 GB of video memory
- 16 GB of RAM, 32 GB recommended
- A fast processor. The original port recommends 8 cores, such as a Ryzen 7 7700X or a Core i7-13700K, for 60 FPS without frame generation. This version has not been benchmarked separately.

## Setup on Windows

1. Download the zip from [Releases](https://github.com/TheRealMattHUN/pcportastrobot/releases) and extract it into a new folder with about 1 GB free.
2. Start `AstroHybrid.exe` and select your dump. It can be a folder, a ZArchive (`.zar`), a PS5 fake package (`.pkg`) or an image (`.ffpfsc`, `.ffpfs`, `.ffpkg`, `.exfat`). Packages and images are [read in place](Docs/PKG.md).
3. Click **Check source**, then **Install**. This takes about 2 minutes and never changes your dump.
4. Click **Play**. The first start prepares the shaders. Let it finish, or the game will stutter while it compiles them.

Only v01.019.000 is fully tested. Other versions are accepted.

Command line:

| Command | What it does |
|---|---|
| `AstroHybrid.exe --setup "<dump>"` | Runs setup without a window |
| `AstroHybrid.exe --play` | Starts the game with the saved settings. `Play-AstroBot.bat` does the same |
| `AstroHybrid.exe --remove-game` | Removes what setup built and keeps your saves |

## Setup on Linux

See [Docs/LINUX.md](Docs/LINUX.md).

## Settings

- Output resolution from 960 x 540 up, windowed or borderless fullscreen
- Graphics card
- Game language
- DualSense speaker, and on Linux also wireless haptics
- Audio output on Linux

`F11` or `Alt+Enter` switches between window and fullscreen in the game. Adaptive triggers, haptics and motion are always on.

Your saves are in `Build/RunHybrid/_sd_mem`. Repairing, rebuilding or removing the game does not touch them.

## Screenshots

| Home | Graphics | Controller |
|---|---|---|
| ![Home page](docs/screenshots/app-home.png) | ![Graphics page](docs/screenshots/app-graphics.png) | ![Controller page](docs/screenshots/app-controller.png) |

The Linux launcher looks the same:

| Home | Controller |
|---|---|
| ![Linux home page](docs/screenshots/linux-home.png) | ![Linux controller page](docs/screenshots/linux-controller.png) |

![Sky Garden](docs/screenshots/gameplay-skygarden.png)

## Credits

- [imnotsharingmyname/pcportastrobot](https://github.com/imnotsharingmyname/pcportastrobot), the original port, and its contributors listed in [NOTICE](NOTICE)
- [AnyPS5](https://github.com/boykopovar/AnyPS5)
- [KytyPS5](https://github.com/Jetsku/KytyPS5)

Not affiliated with or endorsed by Sony Interactive Entertainment or Team ASOBI. Astro Bot is a trademark of its owner.
