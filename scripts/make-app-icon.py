#!/usr/bin/env python3
"""Rebuild assets/LinkBotsCs.ico from the 512px master assets/LinkBotsCs-512.png.

The .ico carries the sizes Windows picks from for Explorer, the taskbar, the window icon and the
installer shortcuts: 16 / 24 / 32 / 48 / 64 / 128 / 256 px.

Requires Pillow (python -m pip install pillow).  The design source is assets/LinkBotsCs.svg;
src/LinkBotsCs/LinkBotsCs.csproj embeds this .ico as the exe's ApplicationIcon.
"""
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
SRC = ROOT / "assets" / "LinkBotsCs-512.png"
OUT = ROOT / "assets" / "LinkBotsCs.ico"
SIZES = [(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)]


def main() -> None:
    master = Image.open(SRC).convert("RGBA")
    master.save(OUT, format="ICO", sizes=SIZES)
    print(f"wrote {OUT} ({OUT.stat().st_size} bytes)")


if __name__ == "__main__":
    main()
