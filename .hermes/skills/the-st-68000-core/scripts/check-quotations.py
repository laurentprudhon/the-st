#!/usr/bin/env python3
"""Check every page quotation in src/TheST.Machine/Cpu/*.cs against the two pages.

A quotation is checked by normalising it and the pages to lowercase words (markdown
markers, dashes, ellipses and box drawing all become separators) and asking whether
the quotation is a substring of the page. A splice - a word dropped, a middle clause
cut, two codes skipped from a list - reads as a quotation and fails this search.

Usage:  python3 check-quotations.py [repo-root] [--dir src/TheST.Machine/Cpu]

Prints one line per *unique* missing quotation with its site count, then a total.
Exit 1 when anything is missing, so it can be a gate row.

Blind spot, by construction: a sentence the page prints inside an ASCII diagram (wrapped
across rows with arrows between them) cannot match, and neither can a table cell that
legitimately elides its middle with '…'. Verify those by eye and say so in the record.
"""
import pathlib
import re
import sys

PAGES = ['atari-st-hardware/cpu/02-mc68000-tutorial.md',
         'research/m68000-silicon-implementation.md']


def norm(text):
    text = text.lower().replace('\u2212', '-').replace('\u00d7', 'x').replace('\u2026', ' ')
    text = re.sub(r'[^a-z0-9]+', ' ', text)
    return ' '.join(text.split())


QUOTED = re.compile(r'"([^"]{12,}?)"', re.S)


def quoted_spans(block):
    return [m.group(1).strip().replace('\n', ' ') for m in QUOTED.finditer(block)]


def main():
    root = pathlib.Path(sys.argv[1] if len(sys.argv) > 1 and not sys.argv[1].startswith('--') else '.')
    cpu = root / (sys.argv[sys.argv.index('--dir') + 1] if '--dir' in sys.argv
                  else 'src/TheST.Machine/Cpu')
    page = ' ' + ' '.join(norm((root / p).read_text(encoding='utf-8')) for p in PAGES) + ' '
    misses, total = {}, 0
    for f in sorted(cpu.glob('*.cs')):
        lines = f.read_text(encoding='utf-8').splitlines()
        i = 0
        while i < len(lines):
            if not lines[i].strip().startswith('///'):
                i += 1
                continue
            j = i
            while j < len(lines) and lines[j].strip().startswith('///'):
                j += 1
            block = '\n'.join(lines[i:j])
            if '\u00a7' in block:
                for q in quoted_spans(block):
                    total += 1
                    n = norm(q)
                    if n and n not in page:
                        misses[q] = misses.get(q, 0) + 1
            i = j
    for q, n in sorted(misses.items(), key=lambda kv: -kv[1]):
        print(f'{n:3d} x  {q[:110]}')
    print(f'{total} quotations, {sum(misses.values())} not found verbatim in the pages'
          f' ({len(misses)} distinct)')
    return 1 if misses else 0


if __name__ == '__main__':
    sys.exit(main())
