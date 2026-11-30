#!/usr/bin/env python3
"""Fetch a figure from Wikimedia Commons, record its provenance, and keep the record honest.

    book/tools/fetch-figure.py part-1/figures/1.1-the-machine.jpg "File:Atari 1040 STE.jpg"
    book/tools/fetch-figure.py --list part-1          # what this part already carries

Every image the book uses has an entry in `book/<part>/figures/MANIFEST.json`: the Commons title, the
URL actually fetched, the retrieval date, the licence Commons reports, the author, the dimensions and
the sha256 of the bytes we stored. The book's rule (§6.5) is that a picture is sourced like a claim —
this script is the only way in, and it writes the record itself, so a figure cannot arrive without one.

The fetched file is a 1600 px-wide rendition: enough for print at a book's measure, small enough that
the repository does not carry 6500 px originals.
"""
from __future__ import annotations

import argparse
import datetime as dt
import hashlib
import json
import re
import struct
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
UA = {"User-Agent": "the-st-book/1.0 (Atari STE reference book; figure retrieval)"}
WIDTH = 1600


def polite(url: str, timeout: int = 60, binary: bool = False):
    """Commons rate-limits hard, and a batch of figures should not look like an attack."""
    delay = 5
    for attempt in range(6):
        try:
            req = urllib.request.Request(url, headers=UA)
            with urllib.request.urlopen(req, timeout=timeout) as r:
                return r.read() if binary else json.load(r)
        except urllib.error.HTTPError as e:
            if e.code not in (429, 503) or attempt == 5:
                raise
            print(f"  {e.code}, waiting {delay}s …", file=sys.stderr)
            time.sleep(delay)
            delay = min(delay * 2, 60)
    raise SystemExit("gave up")


def api(params: dict) -> dict:
    params = {**params, "action": "query", "format": "json"}
    url = "https://commons.wikimedia.org/w/api.php?" + urllib.parse.urlencode(params)
    time.sleep(1.5)
    return polite(url)


def info(title: str) -> dict:
    d = api({"titles": title, "prop": "imageinfo", "iiprop": "url|size|extmetadata",
             "iiurlwidth": WIDTH})
    pages = d.get("query", {}).get("pages", {})
    if not pages:
        raise SystemExit(f"not found: {title}")
    page = next(iter(pages.values()))
    if "imageinfo" not in page:
        raise SystemExit(f"no imageinfo for: {title} (is it a File: title?)")
    ii = page["imageinfo"][0]
    md = ii.get("extmetadata", {})
    g = lambda k: re.sub(r"<[^>]+>", "", (md.get(k, {}).get("value") or "")).strip()
    return {
        "commons_title": page["title"],
        "commons_page": f"https://commons.wikimedia.org/wiki/{urllib.parse.quote(page['title'].replace(' ', '_'))}",
        "source_url": ii["url"],
        # Commons now serves thumbnails only at the widths on its own list, so the rendition we store may be
        # wider than WIDTH: record the width the API says it produced, not the one we asked for.
        "thumb_url": ii.get("thumburl"),
        "thumb_width": ii.get("thumbwidth"),
        "width": ii["width"],
        "height": ii["height"],
        "licence": g("LicenseShortName") or "unstated",
        "licence_url": g("LicenseUrl"),
        "author": g("Artist") or "unstated",
        "credit": g("Credit")[:200],
        "retrieved": dt.date.today().isoformat(),
    }


def stored_size(data: bytes) -> tuple[int, int]:
    """The rendition's real pixel size, read from the bytes — the API's width is a request, not a promise."""
    if data[:8] == b"\x89PNG\r\n\x1a\n":
        w, h = struct.unpack(">II", data[16:24])
        return w, h
    i = 2
    while i < len(data) - 9:
        if data[i] != 0xFF:
            i += 1
            continue
        marker = data[i + 1]
        if marker in (0xC0, 0xC1, 0xC2):
            h, w = struct.unpack(">HH", data[i + 5:i + 9])
            return w, h
        if marker in (0xD8, 0xD9) or 0xD0 <= marker <= 0xD7:
            i += 2
            continue
        i += 2 + struct.unpack(">H", data[i + 2:i + 4])[0]
    raise SystemExit("cannot read the rendition's size")


def fetch(thumb_url: str) -> bytes:
    """Fetch the rendition the API named — never a URL built here, which Commons may refuse."""
    if not thumb_url:
        raise SystemExit("the API returned no thumbnail url")
    return polite(thumb_url, timeout=120, binary=True)


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("target", nargs="?", help="path relative to book/, e.g. part-1/figures/1.1-the-machine.jpg")
    ap.add_argument("title", nargs="?", help='Commons title, e.g. "File:Atari 1040 STE.jpg"')
    ap.add_argument("--list", metavar="PART")
    ap.add_argument("--note", default="", help="what the picture shows, in the book's words")
    a = ap.parse_args()

    if a.list:
        m = ROOT / "book" / a.list / "figures" / "MANIFEST.json"
        if not m.exists():
            print(f"{m.relative_to(ROOT)} does not exist")
            return 0
        for e in json.loads(m.read_text()):
            print(f"{e['file']:<44} {e['licence']:<18} {e['commons_title']}")
        return 0

    if not a.target or not a.title:
        ap.error("target and title are required unless --list")

    target = ROOT / "book" / a.target
    target.parent.mkdir(parents=True, exist_ok=True)
    meta = info(a.title)
    data = fetch(meta["thumb_url"])
    target.write_bytes(data)
    digest = hashlib.sha256(data).hexdigest()

    manifest_path = target.parent / "MANIFEST.json"
    entries = json.loads(manifest_path.read_text()) if manifest_path.exists() else []
    entries = [e for e in entries if e["file"] != a.target.split("/", 2)[-1]]
    entries.append({
        "file": a.target.split("/", 2)[-1],
        "note": a.note,
        **meta,
        "stored_width": stored_size(data)[0],
        "stored_height": stored_size(data)[1],
        "bytes": len(data),
        "sha256": digest,
    })
    entries.sort(key=lambda e: e["file"])
    manifest_path.write_text(json.dumps(entries, indent=2, ensure_ascii=False) + "\n")

    print(f"wrote {a.target} ({len(data)} bytes, sha256 {digest[:16]}…)")
    print(f"  {meta['commons_title']} — {meta['licence']} — {meta['author'][:60]}")
    print(f"  recorded in {manifest_path.relative_to(ROOT)}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
