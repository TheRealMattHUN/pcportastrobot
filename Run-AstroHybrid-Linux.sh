#!/usr/bin/env bash
# AstroHybrid on Linux through Wine (11+ or Proton's wine; tested with Wine 11.22 on CachyOS).
#
#   ./Run-AstroHybrid-Linux.sh                  start the game (same settings as Run-AstroHybrid.bat)
#   ./Run-AstroHybrid-Linux.sh --setup <dump>   build Build/RunHybrid from your PS5 dump, headless: a dump
#                                               folder, a .zar, a PS5 fake package (.pkg) or an image
#                                               (.ffpfsc, .ffpfs, .ffpkg, .exfat); a package or image is
#                                               read in place, so keep it where it is
#   ./Run-AstroHybrid-Linux.sh --launcher       open the AstroHybrid launcher (needs dotnet48 in the prefix)
#
# The game itself needs no winetricks; the WPF launcher needs `winetricks dotnet48 corefonts`.
# Environment variables set before running this script reach the game (Wine passes them through),
# so e.g. `KYTY_GPU_WIDTH=2560 KYTY_GPU_HEIGHT=1440 ./Run-AstroHybrid-Linux.sh` or wrapping the script in
# gamescope/MangoHud works as usual.
#   WINEPREFIX              Wine prefix (default: ~/.wine)
#   WINE                    wine binary (default: wine)
#   ASTROHYBRID_DS_BT_FIX=0 skip the Bluetooth DualSense registry fix (#59)
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
WINE="${WINE:-wine}"
# --help works without Wine installed; everything else needs it.
case "${1:-}" in
    -h|--help) ;;
    *) command -v "$WINE" >/dev/null || { echo "wine not found (set WINE=/path/to/wine)" >&2; exit 1; } ;;
esac

# Wine marks a Bluetooth DualSense's parent devnode only as WINEBUS\WINE_COMP_HID, so SDL (inside
# kyty_gpu.dll) treats it as USB and sends USB-format output reports: no rumble, haptics or light bar
# over Bluetooth (#59). Adding the BTHENUM compatible IDs that Windows reports makes SDL see it as
# wireless. Idempotent; only touches DualSense (054C:0CE6) and DualSense Edge (054C:0DF2) entries.
# ASTROHYBRID_DS_BT_FIX=0 skips it.
fix_dualsense_bt() {
    local base='HKLM\System\CurrentControlSet\Enum\BTHENUM'
    local uuid='{00001124-0000-1000-8000-00805f9b34fb}'
    local key pid
    WINEDEBUG=-all "$WINE" reg query "$base" /s 2>/dev/null | tr -d '\r' | awk '
        /^HKEY/ { key = $0 }
        /CompatibleIDs/ && key ~ /VID_054C&PID_(0CE6|0DF2)\\/ && $0 !~ /BTHENUM/ { print key }' |
    while read -r key; do
        pid=$(sed -nE 's/.*PID_([0-9A-F]{4}).*/\1/p' <<<"$key" | tr 'A-F' 'a-f')
        WINEDEBUG=-all "$WINE" reg add "$key" /v CompatibleIDs /t REG_MULTI_SZ \
            /d "BTHENUM\\${uuid}_VID&0002054c_PID&${pid}\\0BTHENUM\\${uuid}\\0WINEBUS\\WINE_COMP_HID" /f >/dev/null &&
            echo "DualSense Bluetooth fix applied to ${key##*\\}"
    done || true
}

case "${1:-}" in
    --setup)
        [ -d "${2:-}" ] || [ -f "${2:-}" ] || {
            echo "usage: $0 --setup <folder with eboot.bin, sce_module, sce_sys | .zar | .pkg | .ffpfsc | .ffpfs | .ffpkg | .exfat>" >&2
            exit 1
        }
        if [ -d "$2" ]; then dump="$(cd "$2" && pwd)"; else dump="$(cd "$(dirname "$2")" && pwd)/$(basename "$2")"; fi
        cd "$ROOT"
        exec "$WINE" AstroHybrid.exe --setup "Z:${dump//\//\\}"
        ;;
    --launcher)
        [ "${ASTROHYBRID_DS_BT_FIX:-1}" = "0" ] || fix_dualsense_bt
        cd "$ROOT"
        exec "$WINE" AstroHybrid.exe
        ;;
    -h|--help)
        sed -n '2,/^set -euo/p' "${BASH_SOURCE[0]}" | sed -n 's/^# \{0,1\}//p'
        exit 0
        ;;
esac

if [ ! -f "$ROOT/Build/RunHybrid/AstroBot.exe" ]; then
    echo "Build/RunHybrid not found: run $0 --setup <dump folder> first" >&2
    exit 1
fi
[ "${ASTROHYBRID_DS_BT_FIX:-1}" = "0" ] || fix_dualsense_bt

# Start through Run-AstroHybrid.bat, as the launcher's Play button does, so Linux gets the same defaults
# as Windows (u59-preset.cmd engine preset, trigger state, motion, priorities, logs).
# Variables set before running this script still take precedence.
# The DLL overrides keep Wine from replacing the shipped DLLs with builtin stubs.
export WINEDLLOVERRIDES="${WINEDLLOVERRIDES:-astrohybrid_host=n,b;kyty_gpu=n,b}"
# Setup run on a PS5 fake package or image: the game streams its files from it. Setup recorded its
# (Wine) path in app0-image.txt; set it here rather than relying on cmd's `set /p`. A Linux path given
# in APS5_APP0_IMAGE is turned into its Z: path.
image_record="$ROOT/Build/RunHybrid/app0-image.txt"
if [ -z "${APS5_APP0_IMAGE:-}" ] && [ -f "$image_record" ]; then
    IFS= read -r APS5_APP0_IMAGE < "$image_record" || true
    APS5_APP0_IMAGE="${APS5_APP0_IMAGE%$'\r'}"
fi
if [ -n "${APS5_APP0_IMAGE:-}" ]; then
    case "$APS5_APP0_IMAGE" in
        /*) APS5_APP0_IMAGE="Z:${APS5_APP0_IMAGE//\//\\}" ;;
    esac
    case "$APS5_APP0_IMAGE" in
        [Zz]:\\*)
            unix_image="${APS5_APP0_IMAGE:2}"
            unix_image="${unix_image//\\//}"
            if [ ! -f "$unix_image" ]; then
                echo "The game's package or image is not at $unix_image any more: put it back, or run $0 --setup <its new path>" >&2
                exit 1
            fi
            ;;
    esac
    export APS5_APP0_IMAGE
fi
cd "$ROOT"
exec "$WINE" cmd /c Run-AstroHybrid.bat "$@"
