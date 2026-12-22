# Reproducible build of the Astro Bot Windows runtime from the project root.
# Steps: toolchain -> AnyPS5 (pinned) -> configure/build -> unwrap SELFs -> relink -> runtime layout.
# Usage: powershell -ExecutionPolicy Bypass -File Tools\build.ps1 [-SkipToolchain] [-SkipBuild] [-LibrariesOnly] [-GameDumpPath DUMP]
# -LibrariesOnly stops before the steps that need a game dump.
param(
    [switch]$SkipToolchain,
    [switch]$SkipBuild,
    [switch]$LibrariesOnly,
    [string]$GameDumpPath = $env:ASTROHYBRID_GAME_DUMP
)
$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$Tools = "$Root\Tools"
$Game = if ($GameDumpPath) { (Resolve-Path -LiteralPath $GameDumpPath).Path } else { "$Root\Game\PPSA21567-app" }
$WinLibs = 'https://github.com/brechtsanders/winlibs_mingw/releases/download/15.2.0posix-14.0.0-ucrt-r7/winlibs-x86_64-posix-seh-gcc-15.2.0-mingw-w64ucrt-14.0.0-r7.zip'
$SevenZip = 'C:\Program Files\7-Zip\7z.exe'

function Step($m) { Write-Host "== $m" -ForegroundColor Cyan }
function Check { if ($LASTEXITCODE -ne 0) { throw "failed with exit code $LASTEXITCODE" } }

if (-not $SkipToolchain) {
    if (-not (Test-Path "$Tools\winlibs\mingw64\bin\g++.exe")) {
        Step 'Downloading WinLibs GCC 15.2.0 (UCRT, the toolchain AnyPS5 CI uses)'
        New-Item -ItemType Directory -Force "$Tools\dl" | Out-Null
        curl.exe -sSfL -o "$Tools\dl\winlibs.zip" $WinLibs; Check
        & $SevenZip x "$Tools\dl\winlibs.zip" "-o$Tools\winlibs" -y | Out-Null; Check
    }
    Step 'Checking out AnyPS5 and applying its patches'
    python -I "$Tools\prepare_sources.py" anyps5; Check
}

$env:PATH = "$Tools\winlibs\mingw64\bin;C:\Program Files\Git\cmd;C:\Program Files\Git\usr\bin;$env:PATH"
$env:SSL_CERT_FILE = 'C:\Program Files\Git\mingw64\etc\ssl\certs\ca-bundle.crt'
$B = "$Root\Build\anyps5"
if (-not $SkipBuild) {
    Step 'Configuring AnyPS5'
    $py = (Get-Command python).Source -replace '\\', '/'
    cmake -S "$Tools\AnyPS5" -B $B -G Ninja -DCMAKE_BUILD_TYPE=Release -DCMAKE_C_COMPILER=gcc -DCMAKE_CXX_COMPILER=g++ "-DPython3_EXECUTABLE=$py"; Check
    Step 'Building relinker and runtime'
    cmake --build $B --parallel; Check
    Step 'Building system libraries'
    cmake --build $B --target libs --parallel; Check
}

if ($LibrariesOnly) { Step "Done: $B"; return }

Step 'Unwrapping SELF containers (segments are unencrypted; no keys involved)'
$In = "$Root\Build\elf-input"
New-Item -ItemType Directory -Force "$In\sce_module" | Out-Null
python -I "$Tools\AnyPS5\tools\unwrap_self.py" "$Game\eboot.bin" "$In\eboot.elf"; Check
foreach ($m in 'libc', 'libSceNpCppWebApi') {
    python -I "$Tools\AnyPS5\tools\unwrap_self.py" "$Game\sce_module\$m.prx" "$In\sce_module\$m.prx"; Check
}

Step 'Relinking to a Windows PE'
$Run = "$Root\Build\Run"
New-Item -ItemType Directory -Force "$Run\libs" | Out-Null
# Share the selected dump as app0; app0.zar is linked/copied beside it and stale archives are removed.
# The same layout helper assembles RunHybrid; it never extracts or modifies the source dump.
python -I "$Tools\hybrid\make_run_hybrid.py" --layout-only --game "$Game" --output "$Run"; Check
& "$B\core\relinker\relinker.exe" --windows --registry "$In\eboot.elf" "$Run\AstroBot.exe"; Check

Step 'Assembling runtime libraries'
Copy-Item "$B\core\libs\libs\*.prx", "$B\core\libs\libs\*.dll" "$Run\libs\" -Force
foreach ($d in 'libgcc_s_seh-1.dll', 'libstdc++-6.dll', 'libwinpthread-1.dll') {
    Copy-Item "$Tools\winlibs\mingw64\bin\$d" "$Run\libs\" -Force
}
Step "Done: $Run\AstroBot.exe"
