#!/bin/bash
# Publishes a plugin build (and optionally Chaoslock.exe) to the host's update server.
# Usage: tools/publish-update.sh <version> <Chaoslock.dll> [Chaoslock.exe] <dest>
#   <dest>: an scp target folder (user@host:/var/www/chaos/) or a local folder.
# Writes latest.json next to the files; Chaoslock (更新地址 = that folder's URL) picks them up
# within a minute: the plugin is hot-reloaded into a running server, the exe on its next start.
set -euo pipefail
[ $# -ge 3 ] || { echo "usage: $0 <version> <plugin.dll> [Chaoslock.exe] <dest>"; exit 1; }
VERSION=$1 PLUGIN=$2
if [ $# -ge 4 ]; then EXE=$3 DEST=$4; else EXE="" DEST=$3; fi
STAGE=$(mktemp -d)
trap 'rm -rf "$STAGE"' EXIT
sha() { sha256sum "$1" | cut -d' ' -f1; }
cp "$PLUGIN" "$STAGE/Chaoslock.dll"
APP=null
if [ -n "$EXE" ]; then
  cp "$EXE" "$STAGE/Chaoslock.exe"
  APP="{ \"file\": \"Chaoslock.exe\", \"sha256\": \"$(sha "$STAGE/Chaoslock.exe")\" }"
fi
cat > "$STAGE/latest.json" <<JSON
{
  "version": "$VERSION",
  "plugin": { "file": "Chaoslock.dll", "sha256": "$(sha "$STAGE/Chaoslock.dll")" },
  "app": $APP
}
JSON
# Files first, manifest last, so a client never sees a manifest pointing at a missing file.
if [[ "$DEST" == *:* ]]; then
  scp -q "$STAGE"/*.dll ${EXE:+"$STAGE/Chaoslock.exe"} "$DEST"
  scp -q "$STAGE/latest.json" "$DEST"
else
  mkdir -p "$DEST"; cp "$STAGE"/*.dll ${EXE:+"$STAGE/Chaoslock.exe"} "$DEST"/; cp "$STAGE/latest.json" "$DEST"/
fi
echo "published v$VERSION to $DEST"
