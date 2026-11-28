#!/usr/bin/env python3
"""Generate a placeholder image for a figure that does not exist yet, from a capture request.

    book/tools/make-placeholder.py                       # every request in the part's REQUESTS.json
    book/tools/make-placeholder.py part-1 F-1.2-a        # one of them

A placeholder is a real file, so the book compiles and the gate stays green while the figure is
pending, and it carries the request's own words: what must be captured, in which mode, with which
settings. The request itself lives in `book/<part>/figures/REQUESTS.json`, which is the list another
machine works from — a capture request is a specification, not a wish.
"""
from __future__ import annotations

import json
import sys
import textwrap
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
INK = (32, 32, 36)
RULE = (150, 150, 158)
BG = (245, 245, 242)
ACCENT = (140, 60, 20)


def font(size: int):
    for path in ("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
                 "/usr/share/fonts/truetype/dejavu/DejaVuSansMono.ttf"):
        if Path(path).exists():
            return ImageFont.truetype(path, size)
    return ImageFont.load_default()


def draw(req: dict, out: Path) -> None:
    w, h = req.get("size", [1280, 720])
    img = Image.new("RGB", (w, h), BG)
    d = ImageDraw.Draw(img)
    d.rectangle([12, 12, w - 13, h - 13], outline=RULE, width=2)

    pad = 48
    y = pad
    d.text((pad, y), "PLACEHOLDER", font=font(26), fill=ACCENT)
    d.text((pad + 210, y + 4), req["id"], font=font(22), fill=RULE)
    y += 56
    d.text((pad, y), req["title"], font=font(34), fill=INK)
    y += 64
    d.line([pad, y, w - pad, y], fill=RULE)
    y += 28

    body = textwrap.wrap(req["spec"], width=int((w - 2 * pad) / 9.6))
    for line in body:
        if y > h - pad - 40:
            d.text((pad, y), "…", font=font(20), fill=RULE)
            break
        d.text((pad, y), line, font=font(20), fill=INK)
        y += 28

    d.text((pad, h - pad - 18), "capture pending — see figures/REQUESTS.json", font=font(18), fill=RULE)
    img.save(out)
    print(f"wrote {out.relative_to(ROOT)} ({w}×{h})")


def main() -> int:
    part = sys.argv[1] if len(sys.argv) > 1 else "part-1"
    only = sys.argv[2] if len(sys.argv) > 2 else None
    reqs_path = ROOT / "book" / part / "figures" / "REQUESTS.json"
    if not reqs_path.exists():
        print(f"{reqs_path.relative_to(ROOT)} does not exist")
        return 0
    reqs = json.loads(reqs_path.read_text())
    for req in reqs:
        if only and req["id"] != only:
            continue
        draw(req, ROOT / "book" / part / req["file"])
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
