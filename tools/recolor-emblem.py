#!/usr/bin/env python3
"""Recolours the Deadworks icon (docs/images/src/deadworks-icon.webp, MIT, (c) Deadworks) into
Chaoslock's emblem: the black wheel stays dark, the green behind it becomes brass.

Usage: python3 tools/recolor-emblem.py   (needs Pillow)  → docs/images/emblem.png
"""
import pathlib
from PIL import Image

ROOT = pathlib.Path(__file__).resolve().parent.parent
SRC = ROOT / "docs" / "images" / "src" / "deadworks-icon.webp"
OUT = ROOT / "docs" / "images" / "emblem.png"
INK = (24, 20, 15)      # the wheel
BRASS = (201, 162, 79)  # what was green


def main() -> None:
    img = Image.open(SRC).convert("RGBA")
    px = img.load()
    for y in range(img.height):
        for x in range(img.width):
            r, g, b, a = px[x, y]
            if a == 0:
                continue
            # 0 on the black wheel, 1 on the green, anything between on anti-aliased edges.
            t = min(1.0, max(0.0, (0.299 * r + 0.587 * g + 0.114 * b - 30) / 165))
            px[x, y] = tuple(round(i + (j - i) * t) for i, j in zip(INK, BRASS)) + (a,)
    img.save(OUT, optimize=True)
    print(OUT.relative_to(ROOT), img.size)


if __name__ == "__main__":
    main()
