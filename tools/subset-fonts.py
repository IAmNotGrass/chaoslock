#!/usr/bin/env python3
"""Cuts the app's bundled fonts down to the characters its UI uses.

Usage: python3 tools/subset-fonts.py   (needs fonttools and brotli; run again after UI text changes)

  ui/fonts/serif-sc.woff2  Noto Serif CJK SC SemiBold: headings, event names (every CJK character
                           in the UI files, plus ASCII)
  ui/fonts/display.woff2   Noto Serif Display Medium: small Latin labels
  ui/fonts/title.woff2     Noto Serif Display Bold: the CHAOSLOCK title (its letters only)

All three fonts are under the SIL Open Font License; ui/fonts/OFL.txt goes with them. Characters a
heading needs that aren't in the subset (text that comes from the app at run time) fall back to
the system's serif font.
"""
import pathlib
import sys
from fontTools import subset
from fontTools.ttLib import TTCollection, TTFont

ROOT = pathlib.Path(__file__).resolve().parent.parent
UI = ROOT / "ChaoslockServer" / "ui"
SERIF_TTC = "/usr/share/fonts/noto-cjk/NotoSerifCJK-SemiBold.ttc"
SERIF_INDEX = 2  # the SC face in the collection
DISPLAY_TTF = "/usr/share/fonts/noto/NotoSerifDisplay-Medium.ttf"
TITLE_TTF = "/usr/share/fonts/noto/NotoSerifDisplay-Bold.ttf"


def ui_text() -> str:
    chars = set(chr(c) for c in range(0x20, 0x7F))
    for f in [*UI.glob("*"), *(ROOT / "docs" / "images").glob("*.html")]:  # the UI and the README banner
        if f.suffix in (".html", ".js", ".css"):
            chars.update(f.read_text(encoding="utf-8"))
    chars.update("：，。、；！？（）「」…·—0123456789")
    return "".join(sorted(c for c in chars if c.isprintable()))


def cut(font: TTFont, text: str, out: pathlib.Path) -> None:
    opts = subset.Options()
    opts.flavor = "woff2"
    opts.layout_features = ["kern", "liga", "palt"]
    opts.name_IDs = ["*"]
    opts.notdef_outline = True
    sub = subset.Subsetter(opts)
    sub.populate(text=text)
    sub.subset(font)
    font.flavor = "woff2"
    font.save(out)
    print(f"{out.relative_to(ROOT)}: {out.stat().st_size // 1024} KB")


def main() -> int:
    out = UI / "fonts"
    out.mkdir(exist_ok=True)
    text = ui_text()
    print(f"{len(text)} characters")
    cut(TTCollection(SERIF_TTC).fonts[SERIF_INDEX], text, out / "serif-sc.woff2")
    cut(TTFont(DISPLAY_TTF), "".join(chr(c) for c in range(0x20, 0x7F)), out / "display.woff2")
    cut(TTFont(TITLE_TTF), "CHAOSLK ", out / "title.woff2")
    return 0


if __name__ == "__main__":
    sys.exit(main())
