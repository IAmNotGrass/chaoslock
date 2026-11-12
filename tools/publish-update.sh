#!/bin/bash
# Publishes a plugin build (and optionally ChaosServer.exe) to the host's update server.
# Usage: tools/publish-update.sh <version> <ChaosEventsPlugin.dll> [ChaosServer.exe] <dest>
#   <dest>: an scp target folder (user@host:/var/www/chaos/) or a local folder.
# Writes latest.json next to the files; ChaosServer (更新地址 = that folder's URL) picks them up
# within a minute: the plugin is hot-reloaded into a running server, the exe on its next start.
set -euo pipefail
[ $# -ge 3 ] || { echo "usage: $0 <version> <plugin.dll> [ChaosServer.exe] <dest>"; exit 1; }
VERSION=$1 PLUGIN=$2
if [ $# -ge 4 ]; then EXE=$3 DEST=$4; else EXE="" DEST=$3; fi
STAGE=$(mktemp -d)
trap 'rm -rf "$STAGE"' EXIT
sha() { sha256sum "$1" | cut -d' ' -f1; }
cp "$PLUGIN" "$STAGE/ChaosEventsPlugin.dll"
APP=null
if [ -n "$EXE" ]; then
  cp "$EXE" "$STAGE/ChaosServer.exe"
  APP="{ \"file\": \"ChaosServer.exe\", \"sha256\": \"$(sha "$STAGE/ChaosServer.exe")\" }"
fi
cat > "$STAGE/latest.json" <<JSON
{
  "version": "$VERSION",
  "plugin": { "file": "ChaosEventsPlugin.dll", "sha256": "$(sha "$STAGE/ChaosEventsPlugin.dll")" },
  "app": $APP
}
JSON
# Files first, manifest last, so a client never sees a manifest pointing at a missing file.
if [[ "$DEST" == *:* ]]; then
  scp -q "$STAGE"/*.dll ${EXE:+"$STAGE/ChaosServer.exe"} "$DEST"
  scp -q "$STAGE/latest.json" "$DEST"
else
  mkdir -p "$DEST"; cp "$STAGE"/*.dll ${EXE:+"$STAGE/ChaosServer.exe"} "$DEST"/; cp "$STAGE/latest.json" "$DEST"/
fi
echo "published v$VERSION to $DEST"
