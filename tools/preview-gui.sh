#!/bin/bash
# Screenshots every page of ChaosServer.exe on Linux, through the Wine inside Steam's Proton.
# Usage: tools/preview-gui.sh <ChaosServer.exe> <output folder>     (KDE: needs spectacle)
# Each page gets its own launch (a fresh window has focus); a capture is kept only if it is
# about the size of this window, so nothing else on screen ends up in the folder.
set -u
EXE=$(realpath "$1"); OUT=$(realpath -m "$2")
PROTON="${PROTON:-$HOME/.local/share/Steam/steamapps/common/Proton - Experimental/files}"
export WINEPREFIX="${WINEPREFIX:-$OUT/.wineprefix}" WINEDEBUG=-all
mkdir -p "$OUT/marks"
if [ ! -d "$WINEPREFIX/drive_c" ]; then
  "$PROTON/bin/wine" wineboot -i >/dev/null 2>&1
  # Stand-ins for Microsoft YaHei UI / Consolas, which Linux doesn't have.
  mkdir -p "$WINEPREFIX/drive_c/windows/Fonts"
  cp /usr/share/fonts/noto-cjk/NotoSansCJK-{Regular,Bold}.ttc /usr/share/fonts/liberation/LiberationMono-Regular.ttf "$WINEPREFIX/drive_c/windows/Fonts/" 2>/dev/null
  printf 'REGEDIT4\n\n[HKEY_LOCAL_MACHINE\\Software\\Microsoft\\Windows NT\\CurrentVersion\\FontSubstitutes]\n"Microsoft YaHei UI"="Noto Sans CJK SC"\n"Consolas"="Liberation Mono"\n' > "$OUT/fonts.reg"
  "$PROTON/bin/wine" regedit "$OUT/fonts.reg" >/dev/null 2>&1
fi
MARKS="Z:$(echo "$OUT/marks" | sed 's#/#\\#g')"
cd "$(dirname "$EXE")"
for i in ${PAGES:-1 2 3 4 5}; do
  rm -f "$OUT/marks/$i.ready"
  "$PROTON/bin/wine" "$EXE" --page "$i" "$MARKS" >/dev/null 2>&1 &
  for _ in $(seq 1 120); do [ -f "$OUT/marks/$i.ready" ] && break; sleep 0.5; done
  if [ -f "$OUT/marks/$i.ready" ]; then
    spectacle -b -n -a -o "$OUT/$i.png" >/dev/null 2>&1
    w=$(magick identify -format "%w" "$OUT/$i.png" 2>/dev/null)
    if [ -z "$w" ] || [ "$w" -lt 1200 ] || [ "$w" -gt 1450 ]; then rm -f "$OUT/$i.png"; echo "page $i: captured another window, dropped"; else echo "page $i: $OUT/$i.png"; fi
  else echo "page $i: never came up"; fi
  wait
done
