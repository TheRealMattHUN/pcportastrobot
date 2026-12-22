# Astro Bot PC Port (barebones)

A native PC port of **Astro Bot** (PPSA21567, v01.019.000) for Windows and Linux that keeps the game as it is on the PS5.

This is a reduced version of [AstroHybrid by imnotsharingmyname](https://github.com/imnotsharingmyname/pcportastrobot), who made the port. Use the original if you want upscaling, frame generation, ultrawide, other controllers, cheats or trophies.

**No game files are in this repository or in the download.** You need your own legally owned decrypted dump of the game. Setup converts it on your PC.

## What is different from the original port

- The game runs with its original timing at 60 Hz. If your PC cannot hold 60 FPS, the game slows down.
- The game renders with its original lighting and its own dynamic resolution and upscaling, at 16:9.
- It is played with a DualSense or DualSense Edge, or with [keyboard and mouse](#keyboard-and-mouse). Other controllers do not work.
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
- Keyboard and mouse keys, mouse sensitivity and vertical inversion
- Audio output on Linux

`F11` or `Alt+Enter` switches between window and fullscreen in the game. Adaptive triggers, haptics and motion are always on.

## Keyboard and mouse

The keyboard and mouse always work, also next to a connected DualSense. The keys go by their position, so WASD stays in place on other keyboard layouts.

| Action | Keys |
|---|---|
| Move | W A S D |
| Camera | Mouse |
| Jump, hover, confirm (Cross) | Space, Enter |
| Punch, spin, interact (Square) | Left click |
| Call the bots (Triangle) | F |
| Back (Circle) | Left Ctrl, Backspace |
| Left and right hand (L2, R2) | Q, E |
| L1, R1 | Z, C |
| L3, R3 | Left Shift, middle click |
| Pause (Options) | Escape, Tab |
| D-pad | Arrow keys, and G for down |
| Press the touchpad | T |
| Swipe the touchpad | I J K L |
| Tilt the controller | Hold right click and move the mouse |
| Shake the controller | Hold R |

- The game takes the mouse when you click its window or press one of these keys. The click that takes the mouse does nothing else.
- F7 frees the mouse and takes it back. Switching to another window also frees it.
- The controller stays tilted while you hold the right button still. It returns to level when you let go.

### Changing keys

The Controller page of the launcher lists every control with a main and a second key. Click a box, then press the new key. For a mouse button, click the box with that button. A key that you give to another control leaves the old one. **Restore Defaults** undoes all your changes to the keys and the mouse.

The launcher shows the keys as your keyboard layout names them. `F1`, `F2`, `F7`, `F8`, `F11` and `Alt+Enter` belong to the game window and cannot be chosen.

### Button prompts

While you use the keyboard or the mouse, the buttons on the game's screen show your keys. After you use the DualSense they are the game's own again.

- This covers Cross, Circle, Square, Triangle, L1, R1, L2 and R2. The launcher draws the keys onto the pictures from your copy of the game when you press Play, and again after you change a key.
- Sticks, L3, R3, the D-pad, the touchpad, Options and the microphone button keep their PlayStation pictures. So does a button without a key.
- If the game's pictures cannot be read, the game starts with its own.
- **Show my keys in the game's button prompts** on the Controller page turns this off.

## Saves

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
