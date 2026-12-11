#!/usr/bin/env python3
"""scripts/derive-keyboard-layouts.py — the per-image keyboard layout table (#25).

WHAT THIS DERIVES, AND FROM WHAT

  EmuTOS 1.4 (in the tree, GPLv2): one row per shipped image under roms/emutos-1.4/, its `os_conf`
  word, its charset from the build's own control file (`localise.ctl`), and its tables parsed from
  roms/emutos-1.4/src/bios/keyb_<lang>.h — then *proved* against the shipped image, which is the
  witness: every table must be found in the image.

  TOS 1.62 (cited, never vendored): one row per accepted image of roms/tos-hashes.json, its three
  tables read out of the image itself. The offset is found structurally, not recorded: the three
  128-byte runs at a 128-byte stride whose first element is 0x00, whose escape is at 1, Backspace at
  14, Tab at 15, space at 57 and Delete at 83, whose Caps column is the normal column with letters
  upcased, and whose Shift column differs — exactly one place per image. Without `--tos-dir` the TOS
  rows cannot be re-derived from the tree, which is why they carry the accept-list's sha256.

  The character set: the codes above $7F are the image's own. `st` is read from Hatari's
  mapAtariToUnicode[] (hatari/src/str.c); `l2` and `tr` are ISO 8859-2 and ISO 8859-9 by name.

WHAT IT WRITES

  research/keyboard-layouts.json   the data (#21's build consumes it)
  research/keyboard-layouts.md     the generated blocks inside the study

  --check          re-derive what the tree allows and compare everything the study prints
  --write          regenerate both files (needs --tos-dir)
  --tos-dir DIR    a directory of the accepted TOS images (never the tree)

  The rule this script keeps: a number the study prints is computed here, never typed.
"""

import argparse
import glob
import hashlib
import json
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
EMUTOS = os.path.join(ROOT, 'roms', 'emutos-1.4')
EMUTOS_SRC = os.path.join(EMUTOS, 'src')
HATARI_STR = os.path.join(ROOT, 'hatari', 'src', 'str.c')
HASHES = os.path.join(ROOT, 'roms', 'tos-hashes.json')
JSON_PATH = os.path.join(ROOT, 'research', 'keyboard-layouts.json')
STUDY_PATH = os.path.join(ROOT, 'research', 'keyboard-layouts.md')

# The accepted TOS 1.62 entries, the file the session read each from, and the block in the source
# tree the transcription was cross-checked against (th-otto/tos1x @ 7c6680d, cited, not vendored).
TOS_ENTRIES = [
    ('1.62-cz',         'tos162cz.img',             'bios/keytbl.c:753'),
    ('1.62-de',         'tos162de.img',             'bios/keytbl.c:93'),
    ('1.62-es',         'tos162es.img',             'bios/keytbl.c:468'),
    ('1.62-fr',         'retail-fr.img',            'bios/keytbl.c:318'),
    ('1.62-fr-trimmed', 'tos162fr.img',             'bios/keytbl.c:318'),
    ('1.62-it',         'tos162it.img',             'bios/keytbl.c:543'),
    ('1.62-nl',         'tos162nl.img',             'bios/keytbl.c:828'),
    ('1.62-se-rebuild', 'tos162se.img',             'bios/keytbl.c:618'),
    ('1.62-se-retail',  'se/tos162se/tos162se.img', 'bios/keytbl.c:618'),
    ('1.62-sf',         'tos162sf.img',             'bios/keytbl.c:245'),
    ('1.62-sg',         'tos162sg.img',             'bios/keytbl.c:170'),
    ('1.62-uk-a',       'tos162uk.img',             'bios/keytbl.c:393'),
    ('1.62-uk-b',       'retail-uk.img',            'bios/keytbl.c:393'),
]

# The two shipped images the project does not support: a non-Latin layout behind a toggle (owner
# ruling, 2026-12-01). Recorded as excluded, never silently dropped.
EXCLUDED_COUNTRIES = {
    'gr': 'non-Latin layout (Greek), out of scope by the owner ruling of 2026-12-01',
    'ru': 'non-Latin layout (Russian), out of scope by the owner ruling of 2026-12-01',
}

# The Alt pairs whose target code the image's own charset does not name (#151). The charsets carry the
# $A0-$FF column only — $80-$9F are C1 controls in ISO 8859-2 and ISO 8859-9 — while EmuTOS's Turkish and
# Hungarian Alt lists write the euro and the two curly quotes at the cp1252 positions ($80, $93, $94). Which
# glyph those codes print is the *build font's* fact, and this tree carries no font table, so a host €, “
# or ” in those images keeps ADR 0017 §3.1's third policy (the position rule) until a boot settles it.
# Recorded per layout, never silently dropped — a charset that grows the codes removes them here.
RESIDUE_NOTE = ('Alt pairs whose target code the image\'s own charset does not name: the charsets carry '
                '$A0-$FF only ($80-$9F are C1 controls in ISO 8859-2/9), while EmuTOS\'s Turkish and '
                'Hungarian Alt lists write the euro and the two curly quotes at the cp1252 positions '
                '($80, $93, $94). The glyph those codes print is the build font\'s, which no table here '
                'carries, so a host character with no code keeps ADR 0017 §3.1\'s position rule until a '
                'boot with the image settles what the desktop prints (#151).')

# The invariants of a TOS table's first rows, used to find it in an image without any oracle.
TOS_MARKS = {0: 0x00, 1: 0x1B, 14: 0x08, 15: 0x09, 57: 0x20, 83: 0x7F}


# ---------------------------------------------------------------------------------------------
# C source: the tables are initialisers, not text
# ---------------------------------------------------------------------------------------------

def strip_comments(text):
    out, i, n = [], 0, len(text)
    while i < n:
        c = text[i]
        if c == '/' and i + 1 < n and text[i + 1] == '*':
            j = text.find('*/', i + 2)
            i = n if j < 0 else j + 2
            out.append(' ')
        elif c == '/' and i + 1 < n and text[i + 1] == '/':
            j = text.find('\n', i)
            i = n if j < 0 else j
        elif c in '"\'':
            q = c
            out.append(c)
            i += 1
            while i < n:
                if text[i] == '\\':
                    out.append(text[i:i + 2])
                    i += 2
                    continue
                out.append(text[i])
                if text[i] == q:
                    i += 1
                    break
                i += 1
        else:
            out.append(c)
            i += 1
    return ''.join(out)


def take_else_arm(text):
    """Keep the #else arm of every `#ifdef MACHINE_AMIGA … #else … #endif`; keep everything else."""
    out, mode, stack = [], 'keep', []
    for line in text.splitlines():
        s = line.strip()
        if re.match(r'#\s*ifdef\s+MACHINE_AMIGA', s):
            stack.append('amiga')
            mode = 'skip'
            continue
        if re.match(r'#\s*if(n?def)?\b', s):
            stack.append('other')
            if mode == 'keep':
                out.append(line)
            continue
        if re.match(r'#\s*else', s) and stack and stack[-1] == 'amiga' and mode == 'skip':
            mode = 'keep'
            continue
        if re.match(r'#\s*endif', s):
            top = stack.pop() if stack else 'other'
            if top == 'amiga':
                mode = 'keep'
                continue
            if mode == 'keep':
                out.append(line)
            continue
        if mode == 'keep':
            out.append(line)
    return '\n'.join(out)


def split_initialiser(body):
    """Split on top-level commas, keeping char literals (which may hold a comma) whole."""
    toks, cur, i, n = [], '', 0, len(body)
    while i < n:
        c = body[i]
        if c in '"\'':
            q = c
            cur += c
            i += 1
            while i < n:
                if body[i] == '\\':
                    cur += body[i:i + 2]
                    i += 2
                    continue
                cur += body[i]
                if body[i] == q:
                    i += 1
                    break
                i += 1
        elif c == ',':
            toks.append(cur.strip())
            cur = ''
            i += 1
        else:
            cur += c
            i += 1
    if cur.strip():
        toks.append(cur.strip())
    return [t for t in toks if t]


ESCAPES = {'\\\\': 92, "\\'": 39, '\\"': 34, '\\0': 0, '\\a': 7, '\\b': 8, '\\t': 9,
           '\\n': 10, '\\r': 13, '\\f': 12, '\\v': 11}


def read_number(token, dead_offsets):
    """One initialiser element to an int. Fails loudly: a silently dropped element is a wrong table."""
    t = token.strip()
    if t in dead_offsets:
        return dead_offsets[t]
    m = re.fullmatch(r"'(.*)'", t, re.S)          # before any whitespace is stripped: ' ' is space
    if m:
        body = m.group(1)
        if body in ESCAPES:
            return ESCAPES[body]
        if len(body) == 1:
            return ord(body)
    t = re.sub(r'\s+', '', t)
    if t in dead_offsets:
        return dead_offsets[t]
    if re.fullmatch(r'0x[0-9a-fA-F]+', t):
        return int(t, 16)
    if re.fullmatch(r'\d+', t):
        return int(t)
    raise SystemExit(f'derive-keyboard-layouts: cannot read initialiser element {token!r}')


def parse_keyb(path, dead_offsets):
    text = take_else_arm(strip_comments(open(path, encoding='utf-8', errors='replace').read()))
    arrays = {}
    for m in re.finditer(r'static\s+const\s+UBYTE\s+(\w+)\s*\[\s*\]\s*=\s*\{(.*?)\}\s*;', text, re.S):
        arrays[m.group(1)] = [read_number(tok, dead_offsets) for tok in split_initialiser(m.group(2))]
    return arrays


def dead_offsets_from_ikbd_h():
    """DEAD(i) is (i + DEADMIN), and DEADMIN is the header's own number (bios/ikbd.h)."""
    text = open(os.path.join(EMUTOS_SRC, 'bios', 'ikbd.h'), encoding='utf-8', errors='replace').read()
    m = re.search(r'#define\s+DEADMIN\s+(\d+)', text)
    if not m:
        raise SystemExit('derive-keyboard-layouts: ikbd.h does not define DEADMIN')
    base = int(m.group(1))
    return {f'DEAD({i})': i + base for i in range(8)}


def parse_ctl():
    """The build's own control file: country -> language, keyboard, charset."""
    out = {}
    for line in open(os.path.join(EMUTOS_SRC, 'localise.ctl'), encoding='utf-8', errors='replace'):
        line = line.split('#', 1)[0].strip()
        fields = line.split()
        if len(fields) >= 4:
            out[fields[0]] = {'language': fields[1], 'keyboard': fields[2], 'charset': fields[3]}
    return out


def parse_country_codes():
    text = open(os.path.join(EMUTOS_SRC, 'include', 'ctrycodes.h'), encoding='utf-8', errors='replace').read()
    return {m.group(1).lower(): int(m.group(2))
            for m in re.finditer(r'#define\s+COUNTRY_([A-Z]{2})\s+(\d+)', text)}


# ---------------------------------------------------------------------------------------------
# Charsets: the codes above $7F are the image's own
# ---------------------------------------------------------------------------------------------

def st_charset():
    """Hatari's Atari-ST code -> Unicode table, the one oracle in the vendored trees."""
    text = open(HATARI_STR, encoding='utf-8', errors='replace').read()
    m = re.search(r'static int mapAtariToUnicode\[128\]\s*=\s*\{(.*?)\};', text, re.S)
    if not m:
        raise SystemExit('derive-keyboard-layouts: hatari/src/str.c carries no mapAtariToUnicode[]')
    vals = [int(v.strip().rstrip(','), 0) for v in m.group(1).split(',') if v.strip()]
    if len(vals) != 128:
        raise SystemExit(f'derive-keyboard-layouts: mapAtariToUnicode has {len(vals)} entries')
    return {0x80 + i: v for i, v in enumerate(vals)}


def iso_charset(codec):
    """ISO 8859-2 / 8859-9 for $A0-$FF; $80-$9F are C1 controls in both and unused by these images."""
    return {code: ord(bytes([code]).decode(codec)) for code in range(0xA0, 0x100)}


def charsets():
    return {
        'st': {'source': 'hatari/src/str.c (mapAtariToUnicode[])', 'codes': st_charset()},
        'l2': {'source': 'ISO 8859-2', 'codes': iso_charset('iso8859-2')},
        'tr': {'source': 'ISO 8859-9', 'codes': iso_charset('iso8859-9')},
    }


_CHARSETS = None


def charset_codes(name):
    """One charset's code → code point table, built once (`charsets()` reads the vendored Hatari source)."""
    global _CHARSETS
    if _CHARSETS is None:
        _CHARSETS = {key: value['codes'] for key, value in charsets().items()}
    return _CHARSETS[name]


def code_text(code, table):
    if code == 0:
        return '—'
    if 0x20 <= code < 0x7F:
        return chr(code)
    if code in table:
        ch = chr(table[code])
        return ch if ch.isprintable() else f'U+{table[code]:04X}'
    return f'U+{code:02X}'


# ---------------------------------------------------------------------------------------------
# Layouts and image rows
# ---------------------------------------------------------------------------------------------

def empty_alt(shape='none'):
    return {'shape': shape, 'norm': None, 'shift': None, 'caps': None, 'pairs': None}


def layout_key(norm, shft, caps, alt, dead):
    h = hashlib.sha256()
    for part in (norm, shft, caps, alt.get('norm'), alt.get('shift'), alt.get('caps'),
                 alt.get('pairs')):
        if part is not None:
            h.update(bytes(part))
        h.update(b'|')
    for part in dead:
        h.update(bytes(part))
        h.update(b'|')
    return h.hexdigest()[:12]


def hexrow(vals):
    return bytes(vals).hex()


def alt_residue(alt, codes):
    """The Alt pairs whose target code the layout's charset does not name — the file's `residue` (#151).

    ASCII is named by every charset by construction (`code_text` prints it from the code itself), so only
    the codes above $7F are looked up; that is the same rule `check-resolver` applies.
    """
    pairs = alt.get('pairs') or []
    out = []
    for at in range(0, len(pairs) - 1, 2):
        position, code = pairs[at], pairs[at + 1]
        if position == 0:
            break
        if code >= 0x80 and code not in codes:
            out.append({'from': position, 'to': code})
    return out


def add_layout(layouts, norm, shft, caps, alt, dead, charset, source, family):
    key = layout_key(norm, shft, caps, alt, dead)
    if key not in layouts:
        layouts[key] = {
            'family': family, 'charset': charset,
            'norm': hexrow(norm), 'shift': hexrow(shft), 'caps': hexrow(caps),
            'alt': {k: (hexrow(v) if isinstance(v, list) else v) for k, v in alt.items()},
            'dead': [hexrow(d) for d in dead],
            'sources': [],
        }
        residue = alt_residue(alt, charset_codes(charset))
        if residue:
            layouts[key]['residue'] = residue
    layouts[key]['sources'].append(source)
    return key


def emutos_rows(manifest, ctl, codes, dead_offsets):
    layouts, images, excluded = {}, [], []
    arrays_by_lang = {}
    for cc, entry in sorted(manifest['images'].items()):
        if cc not in ctl:
            raise SystemExit(f'derive-keyboard-layouts: localise.ctl has no row for {cc}')
        lang = ctl[cc]['keyboard']
        path = os.path.join(EMUTOS_SRC, 'bios', f'keyb_{lang}.h')
        if lang not in arrays_by_lang:
            arrays_by_lang[lang] = parse_keyb(path, dead_offsets)
        arrays = arrays_by_lang[lang]
        norm, shft, caps = (arrays[f'keytbl_{lang}_{n}'] for n in ('norm', 'shft', 'caps'))
        for name, table in (('norm', norm), ('shft', shft), ('caps', caps)):
            if len(table) != 128:
                raise SystemExit(f'derive-keyboard-layouts: keyb_{lang}.h {name} has {len(table)} entries')
        alt = empty_alt()
        if f'keytbl_{lang}_altnorm' in arrays:
            a_norm = arrays[f'keytbl_{lang}_altnorm']
            if len(a_norm) == 128:                      # DUAL_KEYBOARD: a second full layer
                alt = {'shape': 'full', 'norm': a_norm,
                       'shift': arrays[f'keytbl_{lang}_altshft'],
                       'caps': arrays[f'keytbl_{lang}_altcaps'], 'pairs': None}
            elif len(a_norm) >= 2:                      # a (scancode, character) pair list
                alt = empty_alt('pairs')
                alt['pairs'] = a_norm
            # a one-byte list is the terminator alone: the image has no Alt layer
        dead = [arrays[n] for n in sorted(arrays) if n.endswith(('_dead0', '_dead1'))]

        img_path = os.path.join(EMUTOS, entry['file'])
        if not os.path.exists(img_path):
            raise SystemExit(f'derive-keyboard-layouts: {img_path} is missing')
        img = open(img_path, 'rb').read()
        if hashlib.sha256(img).hexdigest() != entry['sha256']:
            raise SystemExit(f'derive-keyboard-layouts: {entry["file"]} does not match the manifest hash')
        word = int.from_bytes(img[0x1c:0x1e], 'big')
        if word >> 1 != codes[cc] or word & 1 != 1:
            raise SystemExit(f'derive-keyboard-layouts: {entry["file"]} declares os_conf '
                             f'{word:#06x}, expected country {codes[cc]} and PAL set')
        if cc in EXCLUDED_COUNTRIES:
            excluded.append({'image': entry['file'], 'country': codes[cc],
                             'reason': EXCLUDED_COUNTRIES[cc]})
            continue

        key = add_layout(layouts, norm, shft, caps, alt, dead, ctl[cc]['charset'],
                         f'emutos:{cc}', 'emutos')
        offsets = {}
        for name, table in (('norm', norm), ('shift', shft), ('caps', caps)):
            at = img.find(bytes(table))
            if at < 0:
                raise SystemExit(f'derive-keyboard-layouts: {entry["file"]} does not carry keytbl_{lang}_{name}')
            offsets[name] = at
        images.append({
            'image': entry['file'], 'family': 'emutos', 'language': entry['language'],
            'layout': key, 'charset': ctl[cc]['charset'], 'os_conf': word, 'country': word >> 1,
            'size': len(img), 'sha256': hashlib.sha256(img).hexdigest(),
            'witness': ' '.join(f'{n}@0x{o:x}' for n, o in offsets.items()),
            'source': f'roms/emutos-1.4/src/bios/keyb_{lang}.h; localise.ctl',
        })
    return layouts, images, excluded


def tos_table_offset(img):
    """The three tables identify themselves; exactly one place in each image must answer."""
    found = []
    for off in range(0, len(img) - 384, 2):
        norm = img[off:off + 128]
        if any(norm[i] != v for i, v in TOS_MARKS.items()):
            continue
        shft = img[off + 128:off + 256]
        caps = img[off + 256:off + 384]
        if any(shft[i] != v for i, v in TOS_MARKS.items()):
            continue
        if any(caps[i] != v for i, v in TOS_MARKS.items()):
            continue
        letters = [(i, b) for i, b in enumerate(norm) if 0x61 <= b <= 0x7A]
        if len(letters) < 20 or any(caps[i] != b - 0x20 for i, b in letters):
            continue
        if shft == norm:
            continue
        found.append(off)
    return found


def tos_rows(hashes, codes, dumps, layouts, images, excluded):
    if dumps is None:
        return layouts, images, excluded
    accepted = hashes['accepted']
    for key, filename, line in TOS_ENTRIES:
        if key not in accepted:
            raise SystemExit(f'derive-keyboard-layouts: {key} is not in the accept-list')
        entry = accepted[key]
        path = os.path.join(dumps, filename)
        if not os.path.exists(path):
            raise SystemExit(f'derive-keyboard-layouts: {path} is missing')
        img = open(path, 'rb').read()
        digest = hashlib.sha256(img).hexdigest()
        if digest != entry['sha256']:
            raise SystemExit(f'derive-keyboard-layouts: {filename} is {digest}, the accept-list says '
                             f'{entry["sha256"]}')
        offs = tos_table_offset(img)
        if len(offs) != 1:
            raise SystemExit(f'derive-keyboard-layouts: {filename} has {len(offs)} table candidates')
        off = offs[0]
        norm = list(img[off:off + 128])
        shft = list(img[off + 128:off + 256])
        caps = list(img[off + 256:off + 384])
        word = int.from_bytes(img[0x1c:0x1e], 'big')
        lang = key.split('-')[1]
        if word != (codes[lang] << 1) | 1:
            # ctrycodes.h is Atari's own list; the accept-list's map is a convenience that must agree.
            raise SystemExit(f'derive-keyboard-layouts: {key} declares os_conf {word:#06x}, '
                             f'ctrycodes.h gives country {codes[lang]}')
        if lang in hashes['country_codes'] and hashes['country_codes'][lang] != word:
            raise SystemExit(f'derive-keyboard-layouts: {key} declares os_conf {word:#06x}, the '
                             f'accept-list says {hashes["country_codes"][lang]:#06x}')
        layout = add_layout(layouts, norm, shft, caps, empty_alt(), [], 'st', f'tos:{key}', 'tos')
        images.append({
            'image': key, 'family': 'tos', 'language': entry['language'],
            'layout': layout, 'charset': 'st', 'os_conf': word, 'country': word >> 1,
            'size': len(img), 'sha256': digest,
            'witness': f'norm@0x{off:x}',
            'source': f'roms/tos-hashes.json (accept-list); cross-check tos1x {line}',
        })
    return layouts, images, excluded


# ---------------------------------------------------------------------------------------------
# Rendering
# ---------------------------------------------------------------------------------------------

def render_counts(data):
    emu = [r for r in data['images'] if r['family'] == 'emutos']
    tos = [r for r in data['images'] if r['family'] == 'tos']
    excluded = data['excluded']
    distinct_norm = len({layout['norm'] for layout in data['layouts'].values()})
    return '\n'.join([
        f'- **{len(data["images"])} image rows** — {len(emu)} shipped EmuTOS images and {len(tos)} accepted '
        f'TOS 1.62 images — over **{len(data["layouts"])} distinct layouts**, because a layout is its three '
        '128-byte tables, its Alt layer and its dead lists together, so two images that carry the same '
        'bytes share one layout and still keep two rows below [113] [116].',
        f'- **{distinct_norm} distinct unshifted tables** among them: the machine\'s QWERTY is one table '
        'with several spellings, and two layouts can differ in their shifted column or their Alt layer '
        'while printing the same letters unshifted [113].',
        f'- **{len(excluded)} shipped images excluded** — {", ".join(e["image"] for e in excluded)} — both '
        'carrying a non-Latin layout, which is out of scope by the owner ruling of 2026-12-01; the '
        'emulator flags such an image and boots the default rather than typing it (ADR 0017 §3.2; [122]).',
    ])


def render_images(data):
    rows = ['| image | family | country `$1D` | charset | Alt layer | dead lists | witness |',
            '|---|---|---|---|---|---|---|']
    for row in sorted(data['images'], key=lambda r: (r['family'], r['image'])):
        layout = data['layouts'][row['layout']]
        alt = {'none': '—', 'pairs': 'pairs', 'full': 'second table'}[layout['alt']['shape']]
        dead = f'{len(layout["dead"])} lists' if layout['dead'] else '—'
        rows.append(f'| `{row["image"]}` | {row["family"]} | {row["country"]} | `{row["charset"]}` | '
                    f'{alt} | {dead} | `{row["witness"]}` |')
    return '\n'.join(rows)


def reference_layout(data):
    """The machine's own QWERTY: the UK table, which is also NL's, in both families."""
    for key, layout in data['layouts'].items():
        if 'emutos:uk' in layout['sources'] or 'tos:1.62-uk-a' in layout['sources']:
            return key
    raise SystemExit('derive-keyboard-layouts: no UK layout to compare against')


def render_diffs(data):
    ref = bytes.fromhex(data['layouts'][reference_layout(data)]['norm'])
    rows = ['| the table | positions moved vs the UK table | the first six |', '|---|---|---|']
    for key, layout in sorted(data['layouts'].items(), key=lambda kv: kv[1]['sources'][0]):
        norm = bytes.fromhex(layout['norm'])
        diff = [i for i in range(128) if norm[i] != ref[i]]
        shown = ', '.join(f'`{i:02X}`' for i in diff[:6]) + (' …' if len(diff) > 6 else '')
        rows.append(f'| {", ".join(layout["sources"])} | {len(diff)} | {shown or "—"} |')
    return '\n'.join(rows)


def render_charsets(data):
    out = []
    for name in ('st', 'l2', 'tr'):
        table = {int(k): v for k, v in data['charsets'][name]['codes'].items()}
        codes = sorted(table)
        out += [f'**`{name}`** — {data["charsets"][name]["source"]}', '',
                '| code | char | code | char | code | char | code | char |',
                '|---|---|---|---|---|---|---|---|']
        width = (len(codes) + 3) // 4
        columns = [codes[i * width:(i + 1) * width] for i in range(4)]
        for r in range(width):
            cells = []
            for col in columns:
                if r < len(col):
                    cells += [f'`{col[r]:02X}`', code_text(col[r], table)]
                else:
                    cells += ['', '']
            out.append('| ' + ' | '.join(cells) + ' |')
        out.append('')
    return '\n'.join(out).rstrip()


def render_residue(data):
    """The Alt pairs no charset names — the file's `residue`, with the reason it is kept (#151)."""
    rows = []
    for key, layout in sorted(data['layouts'].items(), key=lambda kv: kv[1]['sources'][0]):
        for entry in layout.get('residue', []):
            rows.append(f"| `{', '.join(layout['sources'])}` | `{layout['charset']}` | "
                        f"`${entry['from']:02X}` → `${entry['to']:02X}` |")
    if not rows:
        return ('No Alt pair names a code its layout\'s charset does not: every Alt code is in the '
                'charset it is read through.\n\n' + data['residue_note'])
    return ('| the layout | its charset | the Alt pair |\n|---|---|---|\n' + '\n'.join(rows) +
            '\n\n' + data['residue_note'])


RENDERERS = {'counts': render_counts, 'images': render_images, 'diffs': render_diffs,
             'charsets': render_charsets, 'residue': render_residue}


def fill_study(path, data):
    text = open(path, encoding='utf-8').read()
    for name, render in RENDERERS.items():
        begin, end = f'<!-- layouts:{name}:begin -->', f'<!-- layouts:{name}:end -->'
        if begin not in text or end not in text:
            raise SystemExit(f'derive-keyboard-layouts: {path} has no {name} block')
        head, rest = text.split(begin, 1)
        _, tail = rest.split(end, 1)
        text = head + begin + '\n\n' + render(data) + '\n\n' + end + tail
    return text


# ---------------------------------------------------------------------------------------------
# Entry point
# ---------------------------------------------------------------------------------------------

def derive(dumps=None):
    manifest = json.load(open(os.path.join(EMUTOS, '..', 'emutos-1.4-manifest.json'), encoding='utf-8'))
    hashes = json.load(open(HASHES, encoding='utf-8'))
    ctl = parse_ctl()
    codes = parse_country_codes()
    layouts, images, excluded = emutos_rows(manifest, ctl, codes, dead_offsets_from_ikbd_h())
    layouts, images, excluded = tos_rows(hashes, codes, dumps, layouts, images, excluded)
    return {
        'schema': 'the-st/keyboard-layouts/1',
        'generated_by': 'scripts/derive-keyboard-layouts.py',
        'note': ('Derived, not typed. An EmuTOS row comes from the tree, its tables parsed from the '
                 'source and proved against the shipped image; a TOS row is read out of the accepted '
                 'image itself and cannot be re-derived without one, which is why it carries the '
                 'accept-list sha256.'),
        'charsets': {k: {'source': v['source'], 'codes': {str(c): u for c, u in sorted(v['codes'].items())}}
                     for k, v in charsets().items()},
        'layouts': dict(sorted(layouts.items())),
        'images': sorted(images, key=lambda r: (r['family'], r['image'])),
        'excluded': excluded,
        'residue_note': RESIDUE_NOTE,
    }


def strip_sources(layouts):
    return {k: {f: v for f, v in layout.items() if f != 'sources'} for k, layout in layouts.items()}


def compare_layout_subsets(fresh, current, prefix, other):
    """Every layout the tree (or the images) derive must be in the JSON, with the same content."""
    bad = []
    fresh_body, current_body = strip_sources(fresh['layouts']), strip_sources(current['layouts'])
    for key, layout in fresh_body.items():
        if key not in current_body:
            bad.append(f'layout {key} is missing from the JSON')
        elif current_body[key] != layout:
            bad.append(f'layout {key} differs from a fresh derivation')
    # and every JSON layout the fresh side cannot see must belong to the other family alone
    for key, layout in current['layouts'].items():
        if key in fresh_body:
            continue
        if all(s.startswith(other) for s in layout['sources']):
            continue                    # the other family's, which this side cannot derive
        if not any(s.startswith(prefix) for s in layout['sources']):
            bad.append(f'layout {key} is in the JSON for neither family here')
        elif any(not s.startswith(prefix) for s in layout['sources']):
            bad.append(f'layout {key} mixes families and only one side could be derived')
    return bad


def main():
    ap = argparse.ArgumentParser(description='Derive the per-image keyboard layout table (#25).')
    ap.add_argument('--check', action='store_true', help='re-derive and compare; fail on any difference')
    ap.add_argument('--write', action='store_true', help='write the JSON and the study blocks')
    ap.add_argument('--tos-dir', help='a directory of the accepted TOS images (never the tree)')
    ap.add_argument('--study', default=STUDY_PATH, help='the study whose generated blocks are compared')
    args = ap.parse_args()
    if not (args.check or args.write):
        ap.error('one of --check or --write')

    data = derive(args.tos_dir)

    if args.write:
        if args.tos_dir is None:
            raise SystemExit('derive-keyboard-layouts: --write needs --tos-dir (the TOS rows come from images)')
        if len(data['images']) != len(TOS_ENTRIES) + 16:
            raise SystemExit(f'derive-keyboard-layouts: {len(data["images"])} image rows, expected '
                             f'{len(TOS_ENTRIES) + 16}')
        body = json.dumps(data, indent=1, ensure_ascii=False) + '\n'
        study = fill_study(args.study, data) if os.path.exists(args.study) else None
        open(JSON_PATH, 'w', encoding='utf-8').write(body)
        if study is not None:
            open(args.study, 'w', encoding='utf-8').write(study)
        print(f'wrote {os.path.relpath(JSON_PATH, ROOT)} — {len(data["images"])} images, '
              f'{len(data["layouts"])} layouts')
        return 0

    if not os.path.exists(JSON_PATH):
        print(f'FAIL {os.path.relpath(JSON_PATH, ROOT)} does not exist (run --write)')
        return 1
    current = json.load(open(JSON_PATH, encoding='utf-8'))
    fail = 0
    fresh = derive(None)
    for problem in compare_layout_subsets(fresh, current, 'emutos:', 'tos:'):
        print(f'FAIL {problem}')
        fail = 1
    if fresh['charsets'] != current['charsets']:
        print('FAIL charsets differ from a fresh derivation')
        fail = 1
    if fresh['excluded'] != current['excluded']:
        print('FAIL excluded rows differ')
        fail = 1
    if fresh['residue_note'] != current['residue_note']:
        print('FAIL residue_note differs from a fresh derivation')
        fail = 1
    if [r for r in fresh['images'] if r['family'] == 'emutos'] != \
            [r for r in current['images'] if r['family'] == 'emutos']:
        print('FAIL EmuTOS image rows differ from the shipped images')
        fail = 1
    if len([r for r in current['images'] if r['family'] == 'tos']) != len(TOS_ENTRIES):
        print(f'FAIL {len([r for r in current["images"] if r["family"] == "tos"])} TOS rows in the JSON, '
              f'expected {len(TOS_ENTRIES)}')
        fail = 1
    if args.tos_dir:
        fresh = derive(args.tos_dir)
        for problem in compare_layout_subsets(fresh, current, 'tos:', 'emutos:'):
            print(f'FAIL {problem}')
            fail = 1
        if [r for r in fresh['images'] if r['family'] == 'tos'] != \
                [r for r in current['images'] if r['family'] == 'tos']:
            print('FAIL TOS image rows differ from the images in --tos-dir')
            fail = 1
    text = open(args.study, encoding='utf-8').read()
    if fill_study(args.study, current) != text:
        print(f'FAIL {os.path.relpath(args.study, ROOT)}: a generated block is stale (run --write)')
        fail = 1
    if not fail:
        print(f'ok   keyboard layouts: {len(current["images"])} images, {len(current["layouts"])} layouts')
    return fail


if __name__ == '__main__':
    sys.exit(main())
