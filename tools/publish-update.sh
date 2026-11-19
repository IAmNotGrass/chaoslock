#!/bin/bash
# Publishes a plugin build for hot reload. Distribute the desktop app via GitHub Releases.
# <dest> is an scp target folder or a local folder.
set -euo pipefail
[ $# -eq 3 ] || { echo "usage: $0 <version> <plugin.dll> <dest>"; exit 1; }
VERSION=$1 PLUGIN=$2 DEST=$3
STAGE=$(mktemp -d)
trap 'rm -rf "$STAGE"' EXIT
sha() { sha256sum "$1" | cut -d' ' -f1; }
cp "$PLUGIN" "$STAGE/Chaoslock.dll"
cat > "$STAGE/latest.json" <<JSON
{
  "version": "$VERSION",
  "plugin": { "file": "Chaoslock.dll", "sha256": "$(sha "$STAGE/Chaoslock.dll")" }
}
JSON
# Files first, manifest last, so a client never sees a manifest pointing at a missing file.
if [[ "$DEST" == *:* ]]; then
  scp -q "$STAGE"/*.dll "$DEST"
  scp -q "$STAGE/latest.json" "$DEST"
else
  mkdir -p "$DEST"; cp "$STAGE"/*.dll "$DEST"/; cp "$STAGE/latest.json" "$DEST"/
fi
echo "published v$VERSION to $DEST"
