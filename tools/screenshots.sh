#!/bin/bash
# The README's images, rendered with headless Chrome: the banner (docs/images/banner.html, two inks) and
# screenshots of the UI from the browser preview (ui/ + mock.js).
# Usage: tools/screenshots.sh   → docs/images/*.png
# Each UI page is opened with ?demo=… (see mock.js), which puts it in the state worth showing.
set -euo pipefail
cd "$(dirname "$0")/.."
CHROME=${CHROME:-$(command -v google-chrome-stable || command -v google-chrome || command -v chromium)}
PORT=5199
python3 -m http.server $PORT --bind 127.0.0.1 --directory . >/dev/null 2>&1 &
SERVER=$!
trap 'kill $SERVER' EXIT
sleep 1
render() { # name, path, size, scale, virtual milliseconds to let the page's timers run
  "$CHROME" --headless=new --disable-gpu --hide-scrollbars --window-size="$3" --force-device-scale-factor="$4" \
    --virtual-time-budget="$5" --screenshot="docs/images/$1.png" "http://127.0.0.1:$PORT/$2" >/dev/null 2>&1
  echo "docs/images/$1.png"
}
shot() { render "$1" "ChaoslockServer/ui/index.html?demo=$2" 1280,800 1.5 "$3"; }
# The banner, transparent, in dark ink (GitHub light theme) and cream (dark theme).
for ink in light dark; do
  "$CHROME" --headless=new --disable-gpu --hide-scrollbars --window-size=1000,250 --force-device-scale-factor=2 \
    --default-background-color=00000000 --virtual-time-budget=1500 \
    --screenshot="docs/images/banner-$ink.png" "http://127.0.0.1:$PORT/docs/images/banner.html?ink=$ink" >/dev/null 2>&1
  echo "docs/images/banner-$ink.png"
done
shot home home 2000
shot live live 20000
shot mode-fists modes:fists 2000
shot replays replays 6000
