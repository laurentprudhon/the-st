#!/usr/bin/env python3
"""derive-emutos-source.py - generate EmutosSourceNames.cs from the EmuTOS 1.4 source tree.

The reversible C of the EmuTOS 1.4 UK ROM is decompiled from the image, so every name the
emitter can give it must be available to the decompiler without the source tree at run time.
This script reads the tracked EmuTOS 1.4 source tree (roms/emutos-1.4/src), the ROM symbol
table (etos256uk.sym) and its source-line map (etos256uk.src), and writes the C# table the
emitter consults:

  * EmutosSourceNames.Parameters - each C function's stack parameters (entry offset, width,
    name) from its source signature (EmuTOS builds with 16-bit int, WORD/UWORD 16 bits,
    LONG/ULONG/pointers 32 bits, char/UBYTE promoted to a 2-byte slot);
  * EmutosSourceNames.VocabularyText - the EmuTOS domain enums (cookie tags and values from
    include/cookie.h, the memory-validity magic numbers from tosvars.ld/bios/memory.S, the
    TRAP #2 opcodes from vdi/vdi_asm.S, aes/gemdosif.S and aes/gsx2.c, the TOS low-memory
    system variables from tosvars.ld, the Line-A variables from bios/lineavars.S) and the
    KeyTbl struct (bios/ikbd.h);
  * EmutosSourceNames.Literals / AddressLiterals - the constants the emitter may write by
    name, and the instruction addresses where an opcode literal is unambiguous;
  * EmutosSourceNames.Sysvars - the low-memory addresses tosvars.ld names, for the address
    spelling (a cast, abs_l(...), pea(...), lea(...) at one of those addresses);
  * EmutosSourceNames.LineAVars - the addresses of the bios/lineavars.S block, accumulated
    from its base _v_planes (lineavars.S fixes none), for the same address spelling;
  * EmutosSourceNames.FunctionRenames - the one unnamed entry the source identifies
    (0x00E1ECF8 = _aestrap, aes/gemdosif.S:222).

Run from the repository root: python3 scripts/derive-emutos-source.py
"""
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRCROOT = os.path.join(ROOT, 'roms', 'emutos-1.4', 'src')
SYMFILE = os.path.join(ROOT, 'roms', 'emutos-1.4', 'etos256uk.sym')
SRCFILE = os.path.join(ROOT, 'roms', 'emutos-1.4', 'etos256uk.src')
OUTFILE = os.path.join(ROOT, 'src', 'TheST.Emulator', 'Analysis', 'ReverseC', 'EmutosSourceNames.cs')

IMAGE_START = 0x00E00000
IMAGE_END = 0x00E40000


def strip_comments(text, drop_preprocessor=False):
    """Blank out C comments (keeping newlines) and optionally #-directive lines."""
    out = []
    i = 0
    n = len(text)
    while i < n:
        if text.startswith('/*', i):
            j = text.find('*/', i + 2)
            j = n if j < 0 else j + 2
            out.append(''.join('\n' if ch == '\n' else ' ' for ch in text[i:j]))
            i = j
        elif text.startswith('//', i):
            j = text.find('\n', i)
            j = n if j < 0 else j
            out.append(' ' * (j - i))
            i = j
        else:
            out.append(text[i])
            i += 1
    text = ''.join(out)
    if drop_preprocessor:
        text = '\n'.join('' if l.lstrip().startswith('#') else l for l in text.splitlines())
    return text


_TYPEDEFS = None


def load_typedefs():
    """Simple typedef -> base-type map from the EmuTOS source tree (function pointers are 4 bytes)."""
    global _TYPEDEFS
    if _TYPEDEFS is not None:
        return _TYPEDEFS
    typedefs = {}
    for dirpath, _, files in os.walk(SRCROOT):
        for fn in files:
            if not fn.endswith(('.h', '.c')):
                continue
            text = strip_comments(open(os.path.join(dirpath, fn), errors='replace').read())
            for m in re.finditer(r'\btypedef\s+[^;{}]*?\(\s*\*\s*([A-Za-z_]\w*)\s*\)[^;]*;', text):
                typedefs.setdefault(m.group(1), '*')
            for m in re.finditer(r'\btypedef\s+([^;{}]+?)\s+([A-Za-z_]\w*)\s*;', text):
                body, name = ' '.join(m.group(1).split()), m.group(2)
                if any(x in body for x in ('(*', 'struct ', 'union ', 'enum ')):
                    continue
                typedefs.setdefault(name, body)
    _TYPEDEFS = typedefs
    return typedefs


def type_size(tokens, has_pointer, text):
    if has_pointer:
        return 4
    if text.strip() in ('void', 'VOID'):
        return 0
    for token in tokens:
        if token in ('char', 'UBYTE', 'BYTE', 'UBYTE_ALIAS', 'BYTE_ALIAS'):
            return 1
        if token in ('short', 'WORD', 'UWORD', 'int', 'BOOL', 'WORD_ALIAS', 'UWORD_ALIAS'):
            return 2
        if token in ('long', 'LONG', 'ULONG', 'PFLONG', 'ULONG_ALIAS', 'LONG_ALIAS'):
            return 4
        if token in ('size_t', 'ssize_t', 'va_list', '__builtin_va_list', 'intptr_t', 'uintptr_t'):
            return 4
    typedefs = load_typedefs()
    for token in tokens:
        if token in typedefs:
            base = typedefs[token]
            if base == '*':
                return 4
            if 'struct ' in base or 'union ' in base or 'enum ' in base:
                return None
            return type_size(re.findall(r'[A-Za-z_]\w*', base), '*' in base, base)
    return None


def load_locations():
    syms = []
    for line in open(SYMFILE):
        line = line.strip()
        if not line or line.startswith('#'):
            continue
        parts = line.split(None, 3)
        if len(parts) >= 3 and parts[0].startswith('0x'):
            syms.append((int(parts[0], 16), parts[1], parts[2], ' '.join(parts[3:]) if len(parts) > 3 else ''))
    srcs = [l.rstrip('\n') for l in open(SRCFILE) if not l.startswith('#') and l.strip()]
    assert len(syms) == len(srcs), (len(syms), len(srcs))
    out = {}
    for (addr, typ, name, _), srcline in zip(syms, srcs):
        m = re.match(r'\s*0x[0-9A-Fa-f]+\s+\S\s+\S+\s+([~-]?)([^\s:]*):(\d+)\s*(.*)$', srcline)
        if m and m.group(2):
            out[(addr, name)] = (m.group(2), int(m.group(3)), m.group(4))
    return out


def find_signature(path, fname):
    """Find the definition of fname in a C file; return (parameter text, declaration text)."""
    try:
        raw = open(path, errors='replace').read()
    except OSError:
        return None, None
    text = strip_comments(raw, drop_preprocessor=True)
    for m in re.finditer(r'(?<![\w.>])' + re.escape(fname) + r'\s*\(', text):
        before = text[:m.start()].rstrip()
        declarator = before.endswith('(*') or before.endswith('( *')
        start = m.end() - 1
        depth = 0
        i = start
        while i < len(text):
            if text[i] == '(':
                depth += 1
            elif text[i] == ')':
                depth -= 1
                if depth == 0:
                    break
            i += 1
        if depth != 0:
            continue
        params = text[start + 1:i]
        j = i + 1
        # Skip trailing '(' … ')' groups and the closing parenthesis of a function-pointer
        # declarator: `LONG (*name(params))(params)` has a ')' between the parameter list and the
        # body's '{'. Only a declarator `(*name( … ))` may be followed by that ')': for a plain
        # call inside `if (name( … ))` the same skip would read the call as a definition.
        while True:
            k = j
            while k < len(text) and text[k].isspace():
                k += 1
            if declarator and k < len(text) and text[k] == ')':
                j = k + 1
                declarator = False
                continue
            if k < len(text) and text[k] == '(':
                d = 0
                kk = k
                while kk < len(text):
                    if text[kk] == '(':
                        d += 1
                    elif text[kk] == ')':
                        d -= 1
                        if d == 0:
                            break
                    kk += 1
                j = kk + 1
                continue
            if text.startswith('__attribute__', k):
                kk = text.find('(', k)
                d = 0
                while kk < len(text) and kk >= 0:
                    if text[kk] == '(':
                        d += 1
                    elif text[kk] == ')':
                        d -= 1
                        if d == 0:
                            break
                    kk += 1
                j = kk + 1
                continue
            j = k
            break
        if j < len(text) and text[j] == '{':
            line_start = text.rfind('\n', 0, m.start()) + 1
            line_end = text.find('\n', j)
            decl = ' '.join(text[line_start:line_end if line_end >= 0 else len(text)].split())
            return params, decl
    return None, None


def split_params(params):
    params = ' '.join(params.split())
    if not params or params in ('void', 'VOID'):
        return []
    parts = []
    depth = 0
    cur = ''
    for ch in params:
        if ch == ',' and depth == 0:
            parts.append(cur)
            cur = ''
        else:
            cur += ch
            if ch == '(':
                depth += 1
            elif ch == ')':
                depth -= 1
    parts.append(cur)
    return [p.strip() for p in parts if p.strip()]


def parse_parameters(params):
    entries = []
    for piece in split_params(params):
        if piece == '...' or piece.endswith('...'):
            break
        name_tokens = re.findall(r'[A-Za-z_]\w*', piece)
        if not name_tokens:
            return None
        name = name_tokens[-1]
        if '(' in piece and '*' in piece:
            m = re.search(r'\(\s*\*\s*(\w+)\s*\)', piece)
            if not m:
                return None
            name = m.group(1)
            size = 4
        elif '[' in piece:
            m = re.search(r'(\w+)\s*\[', piece)
            if not m:
                return None
            name = m.group(1)
            size = 4
        else:
            if len(name_tokens) < 2:
                return None
            type_text = piece[:piece.rfind(name)]
            size = type_size(name_tokens[:-1], '*' in type_text, type_text)
        if size is None:
            return None
        entries.append((name, size))
    return entries


RESERVED_NAMES = {
    'sp', 'sr', 'ccr',                  # the registers of the machine vocabulary
    'd0', 'd1', 'd2', 'd3', 'd4', 'd5', 'd6', 'd7',
    'a0', 'a1', 'a2', 'a3', 'a4', 'a5', 'a6',
    'if', 'for', 'while', 'do', 'else', 'goto', 'struct', 'const', 'void', 'return',
}


def emit_literal(text):
    return '"' + text.replace('\\', '\\\\').replace('"', '\\"') + '"'


def parse_cookie_header():
    cookies = []   # (macro, value, comment)
    machine = []
    video = []
    path = os.path.join(SRCROOT, 'include', 'cookie.h')
    lines = open(path).read().splitlines()
    for no, line in enumerate(lines, 1):
        m = re.match(r'#define\s+(COOKIE_\w+)\s+(0x[0-9A-Fa-f]+)L?', line)
        if m:
            value = int(m.group(2), 16)
            chars = ''.join(chr((value >> (8 * (3 - i))) & 0xFF) for i in range(4))
            cookies.append((m.group(1), value, chars, no))
            continue
        m = re.match(r'#define\s+(MCH_\w+)\s+(0x[0-9A-Fa-f]+|0)L?', line)
        if m:
            machine.append((m.group(1), int(m.group(2), 0), no))
            continue
        m = re.match(r'#define\s+(VDO_\w+)\s+(0x[0-9A-Fa-f]+|0)L?', line)
        if m:
            video.append((m.group(1), int(m.group(2), 0), no))
    return cookies, machine, video


def parse_tosvars():
    """The TOS low-memory system variables: the linker symbols in tosvars.ld at their fixed addresses.

    The identifier is the symbol without its leading underscores, upper-cased (_memvalid -> MEMVALID,
    resvalid -> RESVALID); C keywords and the other EmuTOS domains are refused. An address that two
    symbols share (0x400: sysvars_start and _etv_timer) is ambiguous and keeps its raw number in the
    statements (the owner's ruling, #625): no name is chosen for it.
    """
    path = os.path.join(SRCROOT, 'tosvars.ld')
    text = strip_comments(open(path, errors='replace').read())
    by_address = {}
    for no, line in enumerate(text.splitlines(), 1):
        m = re.match(r'\s*([A-Za-z_]\w*)\s*=\s*(0x[0-9A-Fa-f]+)\s*;', line)
        if not m:
            continue
        symbol, address = m.group(1), int(m.group(2), 16)
        name = symbol.lstrip('_').upper()
        if not re.match(r'^[A-Z][A-Z0-9_]*$', name) or name.lower() in RESERVED_NAMES or name in RESERVED_NAMES:
            continue
        by_address.setdefault(address, []).append((name, symbol, no))
    rows = []
    for address, symbols in sorted(by_address.items()):
        names = {name for name, _, _ in symbols}
        if len(names) != 1:
            continue
        name, symbol, no = symbols[0]
        rows.append((address, name, symbol, no))
    return rows


def parse_lineavars():
    """The Line-A variable block: bios/lineavars.S's labels at the addresses accumulated from the base.

    lineavars.S fixes no address: a label is attached to a `.ds.b/.w/.l <n>` row (1/2/4 x n bytes), a
    label standing alone is a marker or alias at the next row's address (size 0), and the unnamed
    `.ds` gaps occupy space like the named rows. The block base is `_v_planes` (which `line_a_vars`
    also names), read from the build's own symbol table; the negative block is accumulated backwards
    from it and the positive block forwards. The `#if EXTENDED_PALETTE` block is not in the 256 KB UK
    build and is skipped. Two cross-checks, both fatal: the `// -N` offset comments where the source
    carries one (69 rows) must equal the accumulated offset, and every B row of etos256uk.sym in the
    block's range must be the file's label at the accumulated address (116 symbols / 112 addresses).
    An address two labels share (5 here: the 4 used ones and 0x1F7C) is ambiguous and keeps its raw
    number in the statements (the owner's ruling, #625): no name is chosen for it.
    """
    sym_rows = []
    for line in open(SYMFILE):
        parts = line.split()
        if len(parts) >= 3 and parts[0].startswith('0x') and parts[1] == 'B':
            sym_rows.append((int(parts[0], 16), parts[2]))
    bases = {address for address, symbol in sym_rows if symbol == '_v_planes'}
    if len(bases) != 1:
        raise SystemExit('etos256uk.sym: _v_planes is not one B row (%d)' % len(bases))
    base = bases.pop()
    for address, symbol in sym_rows:
        if symbol == 'line_a_vars' and address != base:
            raise SystemExit('etos256uk.sym: line_a_vars (0x%X) and _v_planes (0x%X) disagree' % (address, base))

    path = os.path.join(SRCROOT, 'bios', 'lineavars.S')
    raw = open(path, errors='replace').read()
    offsets = {}
    for no, line in enumerate(raw.splitlines(), 1):
        m = re.match(r'^\s*([A-Za-z_]\w*):\s*\.ds\.[bwl]\s+\d+\s*//\s*([+-]\d+)', line)
        if m:
            offsets[no] = int(m.group(2))
    text = strip_comments(raw)
    entries = []      # (label or None, size in bytes, line number)
    pending = []      # standalone labels waiting for the next .ds row: (label, line)
    sizes = {'b': 1, 'w': 2, 'l': 4}
    skip = 0
    for no, line in enumerate(text.splitlines(), 1):
        source = line.strip()
        if source.startswith('#if'):
            if skip:
                skip += 1
            elif 'EXTENDED_PALETTE' in source:
                skip = 1
            continue
        if source.startswith('#endif'):
            if skip:
                skip -= 1
            continue
        if skip or not source:
            continue
        m = re.match(r'^([A-Za-z_]\w*):\s*(.*)$', source)
        if m:
            label, rest = m.group(1), m.group(2).strip()
            if rest.startswith('.ds.'):
                for pending_label, pending_no in pending:
                    entries.append((pending_label, 0, pending_no))
                pending = []
                size = re.match(r'\.ds\.([bwl])\s+(\d+)', rest)
                if not size:
                    raise SystemExit('bios/lineavars.S:%d: cannot read the size of %s' % (no, rest))
                entries.append((label, sizes[size.group(1)] * int(size.group(2)), no))
            else:
                pending.append((label, no))
            continue
        if source.startswith('.ds.'):
            size = re.match(r'\.ds\.([bwl])\s+(\d+)', source)
            if not size:
                raise SystemExit('bios/lineavars.S:%d: cannot read the size of %s' % (no, source))
            size_bytes = sizes[size.group(1)] * int(size.group(2))
            if pending:
                entries.append((pending[0][0], size_bytes, pending[0][1]))
                for pending_label, pending_no in pending[1:]:
                    entries.append((pending_label, 0, pending_no))
                pending = []
            else:
                entries.append((None, size_bytes, no))
    if pending:
        raise SystemExit('bios/lineavars.S: a label at the end of the file is attached to nothing')

    base_index = next((i for i, entry in enumerate(entries) if entry[0] == '_v_planes'), None)
    if base_index is None:
        raise SystemExit('bios/lineavars.S: the block base _v_planes is not a label in the file')
    negative, positive = entries[:base_index], entries[base_index:]

    by_address = {}
    address = base - sum(size for _, size, _ in negative)
    for label, size, no in negative:
        if label is not None:
            by_address.setdefault(address, []).append((label, no))
        address += size
    if address != base:
        raise SystemExit('bios/lineavars.S: the negative block ends at 0x%X, not at the base 0x%X' % (address, base))
    for label, size, no in positive:
        if label is not None:
            by_address.setdefault(address, []).append((label, no))
        address += size

    for no, offset in offsets.items():
        labels = [lab for lab, lab_no in (by_address.get(base + offset, [])) if lab_no == no]
        if not labels:
            raise SystemExit('bios/lineavars.S:%d: the offset comment %+d does not meet its label at 0x%X' % (no, offset, base + offset))

    first, last = min(by_address), max(by_address)
    checked = 0
    for sym_address, symbol in sym_rows:
        if not (first <= sym_address <= last):
            continue
        labels = {label for label, _ in by_address.get(sym_address, [])}
        if symbol not in labels:
            raise SystemExit('etos256uk.sym: %s at 0x%06X is not the file label there (%s)'
                             % (symbol, sym_address, ', '.join(sorted(labels)) or 'none'))
        checked += 1

    rows = []
    for address in sorted(by_address):
        names = {label for label, _ in by_address[address]}
        if len(names) != 1:
            continue
        label, no = by_address[address][0]
        name = label.lstrip('_').upper()
        if not re.match(r'^[A-Z][A-Z0-9_]*$', name):
            continue
        rows.append((address, name, label, no))
    return rows, base, checked


STATIC_C_FUNCTIONS = [
    # Unnamed C function entries whose source function matches uniquely on both the stack
    # signature and the set of named functions the body calls (compared over the whole 1.4 tree).
    (0x00E05952, 'bios/floppy.c', 'flopcmd'),
    (0x00E093B0, 'bios/kprint.c', 'vkprintf'),
    (0x00E0C3EC, 'bios/xhdi.c', 'XHInqDev2'),
    (0x00E0F7BC, 'bdos/fsdir.c', 'update_fcb'),
    (0x00E12868, 'bdos/proc.c', 'proc_go'),
    (0x00E16EA4, 'vdi/vdi_control.c', 'init_wk'),
    (0x00E1777A, 'vdi/vdi_fill.c', 'end_pts'),
    (0x00E18C9E, 'vdi/vdi_line.c', 'quad_xform'),
    (0x00E18CEE, 'vdi/vdi_line.c', 'draw_arrow'),
    (0x00E18E6A, 'vdi/vdi_line.c', 'draw_rect_setup'),
    (0x00E1F460, 'aes/gemctrl.c', 'ct_msgup'),
    (0x00E20BFA, 'aes/gemfslib.c', 'fs_format'),
    (0x00E21E28, 'aes/gemgraf.c', 'gr_gblt'),
    (0x00E22794, 'aes/gemgrlib.c', 'gr_stilldn'),
    (0x00E24A70, 'aes/gemmnlib.c', 'menu_select'),
    (0x00E259BA, 'aes/gemoblib.c', 'just_draw'),
    (0x00E26ACC, 'aes/gemrslib.c', 'expand_cicondata'),
    (0x00E2877E, 'aes/gemwmlib.c', 'do_walk'),
    (0x00E2B60A, 'desk/deskmain.c', 'do_filemenu'),
    (0x00E2B86C, 'desk/deskmain.c', 'desk_all'),
    (0x00E2D8FC, 'desk/deskact.c', 'act_chkobj'),
    (0x00E3103A, 'desk/deskfun.c', 'mark_matching_fnodes'),
    (0x00E327D2, 'desk/deskinf.c', 'count_ffs'),
    (0x00E3711A, 'desk/deskwin.c', 'win_blt'),
    (0x00E3B650, 'cli/cmdmain.c', 'execute'),
    # #623 matcher pass: static C functions and static-inline copies that the shipped project left
    # as sub_ heads, matched on the entry-relative stack slots the project observed, the named
    # functions their body calls (transitively through same-file statics that were inlined, and
    # through the source macros), referenced data symbols and string literals; every row is
    # unique across the 1.4 tree at its evidence depth except the static-inline strcpy copies
    # (one common header body, emitted into each object that did not inline it).
    (0x00E01770, 'bios/xbios.c', 'iorec'),  # slots 4:2, data rs232iorecptr
    (0x00E01A92, 'bios/acsi.c', 'acsi_begin'),  # calls stop_until_interrupt, data flock,hz_200
    (0x00E021F4, 'bios/blkdev.c', 'blkdev_mediach'),  # slots 4:2, calls call_etv_critic,disk_mediach,flop_mediach
    (0x00E02FA4, 'bios/clock.c', 'igetregs'),  # calls ikbdws, data hz_200
    (0x00E0307C, 'bios/clock.c', 'isetdt'),  # slots 4:4, calls ikbdws
    (0x00E040FC, 'bios/disk.c', 'natfeats_inquire'),  # slots 4:2;6:4;10:4;14:4;18:2, calls get_xhdi_nfid
    (0x00E04200, 'bios/disk.c', 'OK_id'),  # slots 4:4, calls memcmp
    (0x00E04626, 'bios/disk.c', 'disk_init_one'),  # slots 4:2;6:4, calls disk_get_capacity,get_shift,kprintf, string
    (0x00E05774, 'bios/floppy.c', 'flop_init'),  # slots 4:2, data cookie_fdc,seekrate
    (0x00E058A0, 'bios/floppy.c', 'floplock'),  # slots 4:2, data flock,has_modectl
    (0x00E05C44, 'bios/floppy.c', 'flopio'),  # slots 4:4;8:2;10:2;12:2;14:2;16:2;18:2, calls flush_data_cache,invalidate_data_cache,memcpy,set_dma_addr, data dskbufp,phystop
    (0x00E0624E, 'bios/floppy.c', 'flopio_ver'),  # slots 4:4;8:2;10:2;12:2;14:2;16:2;18:2, calls flopver, data dskbufp,fverify
    (0x00E08280, 'bios/ikbd.c', 'push_ikbdiorec'),  # slots 4:4, data ikbdiorec
    (0x00E08E00, 'bios/initinfo.c', 'cprint_devices'),  # slots 4:2, calls cprintf, data drvbits
    (0x00E0BE9E, 'bios/vt52.c', 'cursor_off'),  # data disab_cnt,v_stat_0
    (0x00E0D068, 'bios/nova.c', 'set_multiple_idxreg'),  # slots 4:2;7:1;9:1;10:4
    (0x00E0EA26, 'bdos/console.c', 'conbrk'),  # slots 4:2, calls xterm
    (0x00E0EACE, 'bdos/console.c', 'conout'),  # slots 4:2;6:2; calls conbrk (resolved through a matched caller)
    (0x00E0F4A6, 'include/string.h', 'strcpy'),  # static inline copy of include/string.h:38 strcpy
    (0x00E0F662, 'bdos/fsdir.c', 'makdnd'),  # slots 4:4;8:4, calls memcpy,xmfreblk,xmgetblk
    (0x00E11226, 'bdos/fsio.c', 'xrw'),  # slots 4:2;6:4;10:4;14:4, calls getrec,memcpy,nextcl
    (0x00E1178C, 'bdos/fsopnclo.c', 'opnfil'),  # slots 4:4;8:4;12:2, calls xmgetblk, data run,sft
    (0x00E1265C, 'bdos/proc.c', 'reserve_blocks'),  # slots 4:4;8:4, calls xmfremd
    (0x00E12698, 'bdos/proc.c', 'alloc_env'),  # slots 4:4;8:4, calls memcpy,xmxalloc, data run
    (0x00E12702, 'bdos/proc.c', 'alloc_tpa'),  # slots 4:4;8:4;12:4, calls ffit, data has_alt_ram,pmd,pmdalt
    (0x00E127A4, 'bdos/proc.c', 'init_pd_fields'),  # slots 4:4;8:4;12:4;16:4, calls bzero_nobuiltin
    (0x00E127EC, 'bdos/proc.c', 'init_pd_files'),  # slots 4:4, calls ixforce, data run
    (0x00E12E78, 'bdos/time.c', 'tikfrk'),  # slots 4:2, data current_date,current_time
    (0x00E18C30, 'vdi/vdi_line.c', 'linea_color'),  # data COLBIT0,COLBIT1,COLBIT2
    (0x00E18C5C, 'vdi/vdi_line.c', 'lineA2Attrib'),  # slots 4:4, data CLIP,PATMSK,PATPTR
    (0x00E1987C, 'vdi/vdi_line.c', 'do_circ'),  # slots 4:4;8:2;10:2, calls arb_corner,clip_line,draw_rect, data num_qc_lines
    (0x00E1ABF8, 'vdi/vdi_misc.c', 'tick_int'),  # slots 4:2, data tim_addr,tim_chain
    (0x00E1AD4C, 'vdi/vdi_mouse.c', 'gloc_key'),  # data PTSIN,TERM_CH,cur_ms_stat
    (0x00E1BECC, 'vdi/vdi_text.c', 'output_text'),  # slots 4:4;8:2;10:4;14:2;16:4, data CHUP,CLIP,DDAINC
    (0x00E1F4DC, 'aes/gemctrl.c', 'perform_untop'),  # slots 4:2, calls ct_msgup,dsptch
    (0x00E201B4, 'aes/gemfmalt.c', 'fm_strbrk'),  # slots 4:4;8:2;10:2;12:4;16:4;20:4
    (0x00E205FC, 'aes/gemfmlib.c', 'find_obj'),  # slots 4:4;8:2;10:2, calls ob_fs
    (0x00E20BE8, 'include/string.h', 'strcpy'),  # static inline copy of include/string.h:38 strcpy
    (0x00E20CF0, 'aes/gemfslib.c', 'fs_back'),  # slots 4:4;8:4, calls ins_char,strlen
    (0x00E20D52, 'aes/gemfslib.c', 'fs_pspec'),  # slots 4:4;8:4; calls fs_back (resolved through a matched caller)
    (0x00E20D9A, 'aes/gemfslib.c', 'set_mask'),  # slots 4:4;8:4, calls set_all_files,strlcpy
    (0x00E22F70, 'aes/gemgsxif.c', 'gsx_ncode'),  # slots 4:2;6:2;8:2, calls gsx2
    (0x00E237AC, 'include/string.h', 'strcpy'),  # static inline copy of include/string.h:38 strcpy
    (0x00E243AA, 'aes/geminput.c', 'post_mouse'),  # slots 4:4;8:2;10:2, calls evremove,inside
    (0x00E244DE, 'aes/geminput.c', 'post_button'),  # slots 4:4;8:2;10:2, calls downorup,evremove
    (0x00E249B2, 'aes/gemmnlib.c', 'menu_sr'),  # calls bb_restore,bb_save,gsx_sclip,ob_actxywh
    (0x00E24F7C, 'include/string.h', 'strcpy'),  # static inline copy of include/string.h:38 strcpy
    (0x00E24F8E, 'aes/gemobed.c', 'curfld'),  # slots 4:4;8:2;10:2;12:2, calls gr_just,gsx_attr,gsx_cline,gsx_gclip
    (0x00E26740, 'aes/gemqueue.c', 'doq'),  # slots 4:2;6:4;10:4, calls memcpy,rc_union
    (0x00E26BB2, 'aes/gemrslib.c', 'transform_cicon'),  # slots 4:4;8:4;12:2;14:2;16:2, calls gsx_fix,vrn_trnfm
    (0x00E27288, 'include/string.h', 'strcpy'),  # static inline copy of include/string.h:38 strcpy
    (0x00E27368, 'include/string.h', 'strcpy'),  # static inline copy of include/string.h:38 strcpy
    (0x00E28F7C, 'aes/gemwmlib.c', 'w_cpwalk'),  # slots 4:2;6:2;8:2;10:2, calls do_walk,gsx_gclip,w_bldactive,w_getsize
    (0x00E2966A, 'aes/gemwmlib.c', 'draw_change'),  # slots 4:2;6:4, calls bb_screen,everyobj,gsx_sclip,newrect
    (0x00E2B3D0, 'include/string.h', 'strcpy'),  # static inline copy of include/string.h:38 strcpy
    (0x00E2B4E0, 'desk/deskmain.c', 'cnx_put'),  # slots -; calls do_xyfix,strcpy (resolved through a matched caller)
    (0x00E2B89E, 'desk/deskmain.c', 'hndl_menu'),  # slots 4:2;6:2, calls start_dialog
    (0x00E2BBDA, 'desk/deskmain.c', 'men_list'),  # slots 4:4;8:4, calls menu_ienable
    (0x00E2BC06, 'desk/deskmain.c', 'men_update'),  # calls can_shutdown,i_find,menu_icheck,menu_ienable
    (0x00E2DA24, 'desk/deskact.c', 'gr_obfind'),  # slots 4:4;8:2;10:2;12:2, calls act_chkobj,objc_find
    (0x00E2E448, 'include/string.h', 'strcpy'),  # static inline copy of include/string.h:38 strcpy
    (0x00E2FBD0, 'include/string.h', 'strcpy'),  # static inline copy of include/string.h:38 strcpy
    (0x00E2FD88, 'desk/deskdir.c', 'do_namecon'),  # calls desk_busy_off,desk_busy_on,draw_dial,form_center
    (0x00E30F78, 'include/string.h', 'strcpy'),  # static inline copy of include/string.h:38 strcpy
    (0x00E31CD0, 'desk/deskfun.c', 'fun_file2desk'),  # slots 4:4;8:2;10:4;14:2;16:2
    (0x00E32438, 'include/string.h', 'strcpy'),  # static inline copy of include/string.h:38 strcpy
    (0x00E324C0, 'desk/deskinf.c', 'init_conf_funkeys'),  # slots 4:4;8:4, calls inf_sset,sprintf,strlen
    (0x00E32538, 'desk/deskinf.c', 'init_conf_shortcuts'),  # slots 4:4;8:2, calls inf_sset,memset,shortcut_mapping,strlen
    (0x00E325EC, 'desk/deskinf.c', 'fmt_date'),  # slots 4:2;6:2;8:4, calls sprintf,strlen, string
    (0x00E326AC, 'desk/deskinf.c', 'fmt_time'),  # slots 4:2;6:4;10:4, calls sprintf,strlen
    (0x00E32BE8, 'desk/deskinf.c', 'inf_fifosz'),  # slots 4:4;8:2;12:2, calls inf_numset
    (0x00E33828, 'include/string.h', 'strcpy'),  # static inline copy of include/string.h:38 strcpy
    (0x00E34012, 'desk/deskins.c', 'install_desktop_icon'),  # slots 4:4, calls app_alloc,deselect_all,snap_icon
    (0x00E34F38, 'include/string.h', 'strcpy'),  # static inline copy of include/string.h:38 strcpy
    (0x00E3509C, 'desk/desksupp.c', 'retry_format'),  # calls fun_alert,graf_mouse
    (0x00E3B592, 'cli/cmdmain.c', 'change_res'),  # slots 4:2, calls escape,jmp_bios,jmp_xbios
    (0x00E3BA5C, 'cli/cmdedit.c', 'delete_char'),  # slots 4:4;8:2;10:2;12:2, calls escape,jmp_bios
    (0x00E3C118, 'cli/cmdexec.c', 'find_executable'),  # slots 4:4;8:4, calls jmp_gemdos,program_extension
    (0x00E3C3D8, 'include/string.h', 'strcpy'),  # static inline copy of include/string.h:38 strcpy
    # #690 residue pass: a deeper evidence matcher (complete function bodies, macro-expanded calls and
    # data symbols, OS-call sugars, distinctive constants, and instruction shape read against the
    # source) resolved 29 more heads that #623 left behind: the function-like constants and the
    # constant-propagation clones the compiler emitted for a single call site. Every row is unique
    # inside its object's source file at its evidence depth.
    (0x00E01A74, 'bios/acsi.c', 'acsi_end'),  # data flock,hz_200
    (0x00E01D86, 'bios/acsi.c', 'acsi_testunit'),  # slots 4:2, calls send_command, data dskbufp
    (0x00E057C0, 'bios/floppy.c', 'switch_density'),  # slots 4:2, finfo[dev] drive_type +4, cur_density +5, DENSITY_HD 3
    (0x00E05856, 'bios/floppy.c', 'convert_drive_and_side'),  # slots 4:2;6:2, switch table 0xE0682A 5/3/7, side clears bit 0
    (0x00E05888, 'bios/floppy.c', 'set_fdc_reg'),  # slots 4:2;6:2, control=reg, delay loop, data=value
    (0x00E059D2, 'bios/floppy.c', 'fdc_start_dma_read'),  # count folded to 1: control 0x190 then 0x90, data=1
    (0x00E059FA, 'bios/floppy.c', 'get_fdc_reg'),  # reg folded to FDC_CS 0x80: control=0x80, delay, read data
    (0x00E05A10, 'bios/floppy.c', 'dummy_seek'),  # cur_dev 0x3138, finfo 0x3148, cur_track +6, set_fdc_reg(0x86), flopcmd
    (0x00E05B8C, 'bios/floppy.c', 'set_track'),  # slots 4:2, cur_track compare, set_fdc_reg(0x86), flopcmd(actual_rate|0x10)
    (0x00E05BFE, 'bios/floppy.c', 'decode_error'),  # slots 4:2, returns EGENRL,ESECNF,EWRPRO,E_CRC,EDRVNR
    (0x00E02CF0, 'bios/clock.c', 'int2bcd'),  # slots 4:2, /10 by mulu 0xCCCD <<4
    (0x00E02D1C, 'bios/clock.c', 'bcd2int'),  # slots 4:1, (a&0x0F)+((a>>4)*10)
    (0x00E02D3E, 'bios/clock.c', 'extract_time'),  # slots 4:4;8:2, shifts 11,5 and 0x3F masks
    (0x00E02EEA, 'bios/clock.c', 'monstersetdt'),  # slots 4:4, calls int2bcd,extract_time (extract_date/write_ds1307 inlined), year+1980 mod 100
    (0x00E039DC, 'bios/conout.c', 'cell_addr'),  # slots 4:2;6:2, data v_cel_mx,v_cel_my,v_cel_wr,v_bas_ad,v_cur_of,v_planes
    (0x00E03A32, 'bios/conout.c', 'neg_cell'),  # data v_cel_ht,v_lin_wr,v_planes,v_stat_0
    (0x00E0BC58, 'bios/vt52.c', 'nop'),  # empty body (rts); the only empty function in vt52.c
    (0x00E0F612, 'bdos/fsdir.c', 'freednd'),  # slots 4:4, calls xmfreblk, d_ofd +0x14
    (0x00E11118, 'bdos/fsio.c', 'addit'),  # slots 4:4;8:4, OFD o_dfd +4, o_dmd +8, o_curbyt +0x22, o_bytnum +0x18, DFD o_fileln +0x0A
    (0x00E08C9A, 'bios/initinfo.c', 'print_spaces'),  # slots 4:2, calls cprintf
    (0x00E169CC, 'vdi/vdi_col.c', 'vdi2ste'),  # slots 4:2, (col*3+100)/200 then ((col&1)<<3)|(col>>1)
    (0x00E176C8, 'vdi/vdi_fill.c', 'get_color'),  # slots 4:2;6:4, data v_planes
    (0x00E1BD7C, 'vdi/vdi_text.c', 'trnsfont'),  # data FWIDTH,DELY,FBASE
    (0x00E1BE24, 'vdi/vdi_text.c', 'calc_width'),  # slots 4:4;8:2;10:4, Fonthead cur_font +4, first_ade +0x24, flags +0x42 & 8, off_table +0x48, calls act_siz
    (0x00E1FC98, 'aes/gemevlib.c', 'ev_rets'),  # slots 4:4, data mtrans,pr_xrat,pr_yrat,pr_button,xrat,yrat,button,kstate
    (0x00E26910, 'aes/gemrslib.c', 'get_sub'),  # slots 4:2;6:2, rs_hdr
    (0x00E285BC, 'aes/gemwmlib.c', 'w_nilit'),  # slots 4:2;6:4
    (0x00E30FEA, 'desk/deskfun.c', 'remove_one_level'),  # slots 4:4, calls filename_start,strcpy
    (0x00E32478, 'desk/deskinf.c', 'scroll_conf_funkeys'),  # slots 4:4;8:4;12:2, calls inf_sset, textpos 0xE77A, maxpos 0xE778

    # #690 ruling (owner, accepted): the 16 object-scoped candidates #623 had left on translation-unit
    # scope alone — a candidate unique inside its object's .c source at the evidence depth (slots,
    # called names through macros/inlines, data symbols, strings) is enough evidence, even when
    # another translation unit has a same-signature function. Each row names the head whose body
    # agrees with the source function.
    (0x00E05916, 'bios/floppy.c', 'fdc_start_dma_write'),  # slots 4:2, control 0x90 then 0x190, data=count, cookie_mch MCH_FALCON modectl loop
    (0x00E07144, 'bios/ide.c', 'ata_identify'),  # slots 4:2 dev; ide_device_type(dev) == DEVTYPE_ATA (2), then ide_read(0xEC, ifnum, ifdev, 0, 1, &identify, twisted); the run's tail is atapi_identify (DEVTYPE_ATAPI == 3)
    (0x00E0F0B4, 'bdos/fsbuf.c', 'create_chain'),  # slots 4:4;8:4, calls bzero
    (0x00E13064, 'bdos/umem.c', 'find_mpb'),  # slots 4:4, data has_alt_ram, pmd/pmdalt
    (0x00E16D8C, 'vdi/vdi_control.c', 'build_vwk_chain'),  # data phys_work, vwk_ptr loop
    (0x00E1B600, 'vdi/vdi_raster.c', 'hwblit_raster'),  # slots 4:4, calls flush_data_cache, invalidate_data_cache, tas/nop
    (0x00E1BDA6, 'vdi/vdi_text.c', 'setup_width_height'),  # slots 4:4, data PTSOUT, flip_y
    (0x00E1C41A, 'vdi/vdi_text.c', 'make_header'),  # slots 4:4, calls memcpy
    (0x00E20D6C, 'aes/gemfslib.c', 'path_changed'),  # slots 4:4, calls strncmp, data rs_trees
    (0x00E20DD0, 'aes/gemfslib.c', 'select_drive'),  # slots 4:4;8:2;10:2, calls ob_draw
    (0x00E218F4, 'aes/gemgraf.c', 'gsx_xline'),  # calls gsx_1code, v_pline, data ptsin
    (0x00E228CE, 'aes/gemgrlib.c', 'gr_setup'),  # calls gsx_attr, gsx_sclip, data gl_rscreen
    (0x00E248F4, 'aes/gemmnlib.c', 'menu_fixup'),  # calls ob_add, data gl_dafirst, gl_hchar, gl_mntree
    (0x00E30B44, 'desk/deskfpd.c', 'fl_free'),  # slots 4:4, calls dos_free
    (0x00E30F8A, 'desk/deskfun.c', 'build_selected_path'),  # slots 4:4;8:4, calls add_fname, strcpy
    (0x00E34FF2, 'desk/desksupp.c', 'get_key'),  # data MOUSE_BT, calls Bconin, Supexec, stop_until_interrupt
    # #690 residue pass, third sitting: the matcher residue worked body by body. Each row is the
    # source function whose stack slots, called names, data symbols and instruction shape agree
    # with the head read whole; the twins (one candidate matching two heads at signature depth)
    # were resolved by the body itself, and a constant-propagation clone by what its body computes.
    (0x00E04F3C, 'bios/dmasound.c', 'write_microwire'),  # slots 4:2, writes (data<<1)|1 to 0xFF8922, loops until the read-back is 0
    (0x00E06A4E, 'bios/ide.c', 'ide_device_type'),  # slots 4:2, ifnum dev/2 + dev&1, has_ide bit, ifinfo[ifnum].dev[dev].type in the ATA/ATAPI range
    (0x00E06AAC, 'bios/ide.c', 'wait_for_not_BSY'),  # slots 4:4;8:4, hz_200 timeout, delay400ns 0x32F4 loop, alt status bit 7 (BSY) alone
    (0x00E06B82, 'bios/ide.c', 'ide_put_data'),  # slots 4:4;8:4;12:4;16:2, reads the buffer a0 and writes the interface a1 (16-byte swapped blocks, then words)
    (0x00E06C7E, 'bios/ide.c', 'get_disk_size'),  # slots 4:2, units[(dev+18)] stride 18 base 0x2F58, valid and size
    (0x00E06D82, 'bios/ide.c', 'wait_for_not_BSY_not_DRQ'),  # slots 4:4 (SHORT_TIMEOUT folded), alt status & 0x88
    (0x00E06DB8, 'bios/ide.c', 'set_cylinder'),  # slots 4:4;8:2, cylinder_high (interface+0x15) = hi byte, cylinder_low (0x11) = lo byte
    (0x00E06F1C, 'bios/ide.c', 'ide_select_device'),  # slots 4:4;8:2, wait_for_not_BSY_not_DRQ twice, head (0x19) = IDE_DEVICE(dev)
    (0x00E06FCA, 'bios/ide.c', 'ide_read'),  # slots 4:1;6:2;8:2;10:4;14:2;16:4;20:2, selects the device, cmd 0x20 READ SECTOR, MULTIPLE_MODE / LBA48 branches
    (0x00E08CC2, 'bios/initinfo.c', 'set_margin'),  # calls cprintf, print_spaces, left_margin 0x3580
    (0x00E08D2A, 'bios/initinfo.c', 'pair_start'),  # slots 4:4, set_margin, n = cprintf(left)+2, loop to INFO_LENGTH/2, cprintf ESC b !
    (0x00E08D78, 'bios/initinfo.c', 'pair_end'),  # cprintf ESC b / space crlf
    (0x00E08D8E, 'bios/initinfo.c', 'set_line'),  # set_margin, 0x28 (INFO_LENGTH) x cprintf single underscore, cprintf crlf crlf
    (0x00E0E100, 'bdos/bdosmain.c', 'xgetver'),  # returns GEMDOS_VERSION 0x2000
    (0x00E0E10C, 'bdos/bdosmain.c', 'freetree'),  # slots 4:4, recurses d_left/d_right, xmfreblk d_ofd, walks dirtbl 0x4186..0x4270 stride 6
    (0x00E26A26, 'aes/gemrslib.c', 'get_ciconblkptr'),  # slots 4:4, NEW_FORMAT_RSC bit of rsh_vrsn, extarray = hdr + rsh_rssize (0x22), extarray[1]
    (0x00E26AB8, 'aes/gemrslib.c', 'rs_sglobe'),  # slots 4:4, rs_global = p, rs_hdr = p->ap_rscmem (+0x0E)
    (0x00E2743C, 'aes/gemshlib.c', 'set_default_desktop'),  # psh folded to sh: sh_nextapp 3, sh_isgem 1, strcpy sh_desk DEF_DESKTOP, sh_cdir D.s_cdir
    (0x00E285F4, 'aes/gemwmlib.c', 'w_setup'),  # slots 4:4;8:2;10:2, D.w_win[w_handle] stride 132 base 0xC34C, w_owner = ppd at +2
    (0x00E28664, 'aes/gemwmlib.c', 'w_getxptr'),  # slots 4:2;6:2, switch jump table (5 cases), stride 132 on w_handle
    (0x00E286D6, 'aes/gemwmlib.c', 'w_setsize'),  # slots 4:2;6:2;8:4, calls w_getxptr, copies pt (a0) into its result
    (0x00E286FC, 'aes/gemwmlib.c', 'w_setcolor'),  # slots 4:4;8:2;10:2, w_tcolor/w_bcolor +24/+43, W_ACTIVE stride 24 base 0xCD1C, G_BOXTEXT 0x16
    (0x00E2874A, 'aes/gemwmlib.c', 'get_pwin'),  # slots 4:2, handle > 7 unsigned -> 0, VF_INUSE bit of w_flags, returns pwin or 0
    (0x00E28828, 'aes/gemwmlib.c', 'w_obadd'),  # slots 4:4;8:2;10:2, OBJECT stride 24, ob_next/ob_head/ob_tail, NIL -1
    (0x00E2887C, 'aes/gemwmlib.c', 'w_adjust'),  # slots 4:2;6:2;8:2;10:2;12:2;14:2, W_ACTIVE[obj] ob_x/y/width/height (+16..22), tail call w_obadd
    (0x00E2CFD0, 'desk/gembind.c', 'gem_if0'),  # slots 4:2, control[0..3] at 0xE3C0..0xE3C6 = (c>>9)+10, (c>>5)&15, (c>>2)&7, c&3
    (0x00E2D010, 'desk/gembind.c', 'gem_if'),  # slots 4:2, calls gem_if0, trap #2 opcode 200 (TRAP2_AES_OPCODE) with gb 0xE3A8, returns RET_CODE 0xE3E8
    (0x00E2E45A, 'desk/deskapp.c', 'app_revit'),  # no slots; reverses G.g_ahead (0xE752): next = *p; *p = head; head = p
    (0x00E345BA, 'desk/deskins.c', 'install_window_icon'),  # slots 4:4, deselect_all, curr_name strcpy, set_tedinfo_name, insert_icon, form_do
    (0x00E183A4, 'vdi/vdi_gdp.c', 'Isin'),  # slots 4:2, sin_tbl (0xE18980) interpolation: index angle>>3, remainder angle&7, (tbl[i+1]-t)*rem >> 3
    (0x00E1BDD6, 'vdi/vdi_text.c', 'act_siz'),  # slots 4:4;8:2, dda_inc 0xFFFF -> top<<1, t_sclsts (+0x1C) -> top, accu += inc loop, non-zero result at least 1
    (0x00E1CF04, 'vdi/vdi_textblit.c', 'scaleup'),  # slots 4:4;8:4;12:4, srcbit 0x8000 >> tsdad (+0x66), accum = XDDA (0x2106) + DDAINC (0x2108), width (+0x6A), in = *src++ loop
    (0x00E22FCE, 'aes/gemgsxif.c', 'gsx_setmb'),  # far_bcha (0xE1ED80) into 0x91CA + gsx_0code(125 BUT_VECX), old_bcode 0x9334 = *(0x91CE); far_mcha (0xE1EDA6) + gsx_0code(126 MOT_VECX), old_mcode 0x9338 (args folded)
    (0x00E0F458, 'bdos/fsdir.c', 'namlen'),  # slots 4:4, len and i from 1 to FNAMELEN 11, skip NUL/space, i == 9 (FNAMELEN-2) adds 2
    (0x00E0F484, 'bdos/fsdir.c', 'contains_wildcard_characters'),  # slots 4:4, scans the string for '?' or '*' and returns TRUE
    # #690 residue pass, fourth sitting: the last 55 C-object heads, each read whole body by body
    # against the object's unclaimed source functions; the constant-propagation clones are matched
    # on the constants they fold (find_pos, set_mouse_form, sh_draw's clear flag) and the header
    # static-inline copy on its shape (dos_sdta).
    (0x00E02D6A, 'bios/clock.c', 'icd_clock_begin'),  # no slots; flock = 1, DMA control 0x88 / data 0xC0 / control 0x8A, loopcount_1_usec (0x2B38) delay, returns (MFP GPIP & 0x20) == 0
    (0x00E040D0, 'bios/disk.c', 'VALID_PARTITION'),  # slots 4:4 pi, 8:4 hdsiz; (pi->flg & 1) at +0, pi->st (+4) <= hdsiz and pi->st + pi->siz (+8) <= hdsiz; the byteswap lead was a range check, not the swap loop
    (0x00E04148, 'bios/disk.c', 'internal_inquire'),  # slots 4:2;6:4;10:4;14:4;18:2, a6 frame; acsi/ide/scsi/sd ioctl by bus, strlcpy, memset
    (0x00E069D0, 'bios/ide.c', 'check_interface_magic'),  # slots 4:4 interface, 8:1 ifnum low byte; MAKE_UWORD(0xCC+ifnum, 0x33+ifnum) == sector_number (+0x0D) << 8 | sector_count (+9); run cut where addi.b's ignored high byte is 0xFF
    (0x00E06C26, 'bios/ide.c', 'check_lun_and_zeroes'),  # slots 4:4 cmd, 8:2 zerobits; cdbptr loop masked, i == 1 and (*p & 0x1F) == 0 -> INVALID_LUN (4) else INVALID_CDB (3), cdbptr[1] & 0xE0 -> INVALID_LUN
    (0x00E06CA6, 'bios/ide.c', 'ata_request_sense'),  # slots 4:2 dev; bzero(&reqsense 0x3528, 18), addl_length (+7) = 10, ifinfo[ifnum].dev[ifdev].sense cleared, INVALID_* -> asc; cont memcpy(buffer, &reqsense, min(buflen, 18))
    (0x00E06DDE, 'bios/ide.c', 'ide_rw_start'),  # slots 4:2 ifnum;6:2 dev;8:4 sector;12:2 count;14:2 cmd; CHS branch divu sectors/heads with set_start_count/set_cylinder/set_command_head, cmd 0x24/0x34/0x29/0x39 LBA48 branch
    (0x00E07232, 'bios/ide.c', 'handle_atapi_device'),  # slots 4:2 dev, 6:4 cmd; ide_select_device < 0 -> -1, bytecount = min(cmd->buflen +0x0A, 0xFE00 ATAPI_MAX_BYTECOUNT), atapi_rw_start inlined (set_cylinder, set_command_head 0xA0|IDE_DEVICE(ifdev))
    (0x00E082DE, 'bios/ikbd.c', 'handle_mouse_mode'),  # slots 4:2 newkey; shifty ($1000) MODE_ALT and kb_arrowkeys ($357C) > 0, mouse_packet ($3540) valid/cleanup, call_mousevec
    (0x00E08436, 'bios/ikbd.c', 'convert_scancode'),  # slots 4:4 scancodeptr; special keys 0x0F/0x0E/0x01/0x61/0x72/0x1C -> current_keytbl.norm ($3548), shifty MODE_ALT -> handle_mouse_mode, dumpflg++ on help, keypad/function-key shifts
    (0x00E0AA08, 'bios/screen.c', 'atari_setphys'),  # slots 4:4 addr; writes VIDEOBASE_ADDR_HI ($FF8201) and MID ($FF8203), has_ste_shifter ($35A8) -> LOW ($FF820D)
    (0x00E0AE4C, 'bios/serport.c', 'put_iorecbuf'),  # slots 4:4 out, 8:1 b; buf[tail] = b, incr_tail inlined (tail+1, wrap at size), advance only if tail != head
    (0x00E0AE7A, 'bios/serport.c', 'get_iorecbuf'),  # slots 4:4 in; set_sr(0x2700), head++ wrap at size, read buf[head], restore old sr, returns the byte
    (0x00E0B0AE, 'bios/serport.c', 'write_scc'),  # slots 4:4 port, 8:1 reg, 10:1 data; port->ctl = reg, recovery_loops ($3600) delay, port->ctl = data, delay
    (0x00E0E994, 'bdos/console.c', 'getch'),  # slots 4:2 h; buffer[h] typeahead add > remove path (KBBUFMASK, buflush inlined), else Bconin(h)
    (0x00E0E9F0, 'bdos/console.c', 'constat'),  # slots 4:2 h; buffer[h] add > remove returns -1, else Bconstat(h)
    (0x00E0F50E, 'bdos/fsdir.c', 'dopath'),  # slots 4:4 p;8:4 buf;12:4 len; recurses on p->d_parent (+0x18), packit inlined, writes PATHSEP '\\' when the name runs out
    (0x00E0F73A, 'bdos/fsdir.c', 'match'),  # slots 4:4 s1;8:4 s2; s2[FNAMELEN 11] == FA_LFN 0x0F -> FALSE, then cont: ERASE_MARKER, '?' mask, toupper loop, FA_VOL/FA_SUBDIR tail
    (0x00E11152, 'bdos/fsio.c', 'usrio'),  # slots 4:2;6:2;8:4;12:4;16:4; calls flush, longjmp, data errbuf/errcode/errdrv/rwerr
    (0x00E120A8, 'bdos/kpgmld.c', 'pgfix01'),  # slots 4:4 lastcp;8:4 nrelbytes;12:4 pi; pi->pi_bbase (+0x14) / pi->pi_tbase (+4), 0xFE skip, odd/bounds EPLFMT (-0x42), adds tbase to the long
    (0x00E123E0, 'bdos/osmem.c', 'unlink_mdblock'),  # slots 4:4 mdb; next = mdb->mdb_next, mdb->mdb_next = NULL, mdbroot ($4618) case, chain scan, returns 0/-1
    (0x00E134DC, 'util/doprintf.c', 'numconv'),  # slots 4:4;8:4;12:2;14:2;16:2 (+ local slots); mulsi3/udivsi3 division, d_00E1354C table
    (0x00E13D64, 'util/string.c', 'sprintf_outc'),  # slots 4:1 c (low byte of the promoted int slot); *sprintf_str++ ($7590) = c
    (0x00E169EE, 'vdi/vdi_col.c', 'set_color'),  # slots 4:2 colnum;6:4 rgb; v_planes ($20C6), has_ste_shifter ($35A8), vdi2ste, xbios_setcolor, 0x3E8/0x48/0x8F mono scaling
    (0x00E1745C, 'vdi/vdi_esc.c', 'bios_conws'),  # slots 4:4 string; while (*p) Bconout(2, *p++)
    (0x00E176F8, 'vdi/vdi_fill.c', 'crunch_queue'),  # no slots; qtop/qptr/qbottom at $83F0/$83EC/$83E8, EMPTY 0xFFFF, qptr >= qtop -> qbottom
    (0x00E17740, 'vdi/vdi_fill.c', 'pixelread'),  # slots 4:2 x, 6:2 y; get_start_addr(x,y) + v_planes ($20C6), mask 0x8000 >> (x & 0x0F), get_color
    (0x00E18A64, 'vdi/vdi_input.c', 'gchr_key'),  # no slots; Bconstat(2), Bconin(2), TERM_CH
    (0x00E1AE9C, 'vdi/vdi_mouse.c', 'set_mouse_form'),  # constant-propagated dst = &mouse_cdb: slot 4:4 src; mouse_flag++, xhot/yhot & 0x0F, validate_color_index bg/fg, mask_form copy
    (0x00E1B36E, 'vdi/vdi_mouse.c', 'dis_cur'),  # no slots; HIDE_CNT == 1 -> cur_display(&mouse_cdb, mcs_ptr, GCURX, GCURY), draw_flag = 0, HIDE_CNT--; else HIDE_CNT-- clamped to 0
    (0x00E1B83C, 'vdi/vdi_raster.c', 'bit_blt'),  # slots 4:4 blit_info; 231 statements, fast_bit_blt/hwblit_raster/arb_corner/validate_color_index, v_bas_ad/v_lin_wr/v_planes/CONTRL/PTSIN/INTIN
    (0x00E20E5E, 'aes/gemfslib.c', 'get_drive'),  # slots 4:4 path; extract_drive_number, if < 0 Dgetdrv (trap 1 selector 0x19)
    (0x00E234AE, 'aes/gemgsxif.c', 'bb_set'),  # a6 frame: save (a6+8), GRECT *r (a6+10); r_get, memsize (mulsi3/udivsi3), KINFO -> kprintf, gsx_fix_screen/gsx_moff/gsx_mon, vro_cpyfm, gl_src
    (0x00E237BE, 'aes/geminit.c', 'readfile'),  # slots 4:4 filename;8:4 count;12:4 buf; strcpy local tmpstr, tmpstr[0] += Dgetdrv (trap 1 selector 0x19), dos_load_file
    (0x00E25088, 'aes/gemobed.c', 'find_pos'),  # constant-propagation clone: str folded to D.g_tmpstr ($9340+$2F19), slot 4:2 pos; counts '_' and skips to the next '_'
    (0x00E273AE, 'aes/gemshlib.c', 'sh_draw'),  # slot 8:2 clear (lcmd read raw at sp+0x0C); gsx_sclip(&gl_rscreen), rs_trees[DESKTOP] ($E2A764), ob_draw ROOT (clear: CLEAR_SCREEN spec, else te_ptext = lcmd); tail holds sh_toalpha
    (0x00E2B3E2, 'desk/deskmain.c', 'do_viewmenu'),  # slot 4:2 item; jump table at 0xE2B40E (12 entries ICONITEM..BACKGRND): G.g_iview/G.g_isort + menu_icheck + win_view, G.g_ifit toggle, inf_backgrounds
    (0x00E2D89C, 'desk/deskact.c', 'gr_extent'),  # slots 4:2 numpts;6:4 xylnpts;10:4 pt; min/max scan from 0x2710 (MAX_COORDINATE), r_set inlined
    (0x00E2E482, 'desk/deskapp.c', 'setup_iconblks'),  # slots 4:4 ibstart;8:2 count; ib_wicon/8 * ib_hicon, dos_alloc_anyram (mulsi3), malloc_fail_alert, memcpy, gl_hschar/gl_wschar
    (0x00E2FBE2, 'desk/deskdir.c', 'user_abort'),  # no slots; Cconis trap 1 selector 0x0B == -1, Crawcin selector 7 & 0x00FF00FF == 0x00610000 (UNDO), fun_alert(1, STABORT 0x17)
    (0x00E2FC30, 'include/gemdos.h', 'dos_sdta'),  # static inline copy of include/gemdos.h:50 dos_sdta: trap 1 selector 0x1A (Fsetdta) with the pointer slot 4:4
    (0x00E2FC48, 'desk/deskdir.c', 'item_exists'),  # slots 4:4 path;8:2 is_folder; dos_gdta/dos_sdta(&G.g_wdta), strlen + strcpy '\\*.*', dos_sfirst ALLFILES, *p = 0, restore dta, returns !rc
    (0x00E2FCBA, 'desk/deskdir.c', 'd_dofdel'),  # slots 4:4 ppath; loop Fdelete (trap 1 selector 0x41), then fun_alert_merge(1, STDELFIL 0x2C, filename_start(ppath)): skip -1, retry, abort 0
    (0x00E2FFC4, 'desk/deskdir.c', 'd_dofcopy'),  # slots 4:4;8:4;12:2;14:2;16:2; dos_setdt + output_fname inlined (add_fname/del_fname/do_namecon/inf_sget/unfmt_str), item_exists
    (0x00E302A0, 'desk/deskdir.c', 'd_dofileren'),  # slots 4:4 oldname;8:4 newname;12:2 is_folder; Frename (trap 1 selector 0x56), item_exists, get_new_name (0xE2FF10), strcmp + dos_delete loop
    (0x00E3383A, 'desk/deskins.c', 'ins_posdisk'),  # slots 4:2 dx;6:2 dy;8:4 pdx;12:4 pdy; G.g_desk/g_icw ($E5EE)/g_ich ($E5F0) grid scan with grid_free inlined
    (0x00E33902, 'desk/deskins.c', 'insert_icon'),  # slots 4:4 tree;8:2 obj;10:2 nicon; ib = G.g_iblist[nicon] memcpy 0x22, ib_ptext '', ob_type G_ICON (0x1F), ob_spec = &ib ($E77C)
    (0x00E34F4A, 'desk/desksupp.c', 'bios_conis'),  # no slots; calls Bconstat
    (0x00E34F60, 'desk/desksupp.c', 'bios_conout'),  # slots 4:2 ch; calls Bconout
    (0x00E34F7C, 'desk/desksupp.c', 'bios_conws'),  # slots 4:4 string; loops Bconout(2, *p++)
    (0x00E3504C, 'desk/desksupp.c', 'user_input'),  # slots 4:2 c;6:2 flow_control; loops get_key / checks
    (0x00E356F4, 'desk/desksupp.c', 'file_exists'),  # slots 4:4 path;8:4 name; desk_busy_on/off, dos_gdta/dos_sdta/dos_sfirst, filename_start, strcpy
    (0x00E3B58C, 'cli/cmdmain.c', 'get_nflops'),  # no slots; returns _nflops ($4A6)
    (0x00E3BA14, 'cli/cmdedit.c', 'replace_line'),  # slots 4:4 line;8:2 num; history_line[num] copied to line with conout (Bconout 2) per char, returns p - line
    (0x00E3E66C, 'cli/cmdutil.c', 'getjar'),  # no slots; returns *(LONG *)0x5A0 (_p_cookies)
]

# #690 residue pass, third sitting: the assembly (.S) local labels. A sub_ head sitting on a
    # local label of an object compiled from an .S source, matched by the label's source order
# between the surrounding global symbols and the instruction shape at the head (never by
# address order alone). The label is the source's own name; the project spells it the way the
# .sym globals are spelled (leading underscore), and _detect_cpu/_detect_fpu already carry one.
ASM_LABELS = [
    (0x00E00074, 'bios/startup.S', 408, 'vbr_ok', 'the illegal-instruction return address after movec d0,vbr (0xE00070); body move.l #not_falcon,8 then the Falcon reset pair'),
    (0x00E00088, 'bios/startup.S', 429, 'not_falcon', 'reset; the bus-error handler installed by 0xE00074; body reset then the diagnostic-cartridge check'),
    (0x00E000B2, 'bios/startup.S', 472, 'cache_done', 'the illegal-instruction return address after movec d0,cacr (0xE000AE); body move.l #not_68030,0x2c'),
    (0x00E000D4, 'bios/startup.S', 486, 'not_68030', 'the line-F handler installed by 0xE000B2; body move.l #mmu_done,0x10 then moveq #0,d0'),
    (0x00E000F2, 'bios/startup.S', 502, 'resetvec', 'cmpi.l #0x31415926,resvalid.w; also carries the mmu_done label (line 495) at the same address (no code between)'),
    (0x00E002F8, 'bios/memory.S', 628, 'call_bzero_a0_a1', 'suba.l a0,a1; move.l a1,-(sp); move.l a0,-(sp); jsr _bzero_nobuiltin; addq.l #8,sp; rts'),
    (0x00E0033C, 'bios/memory.S', 669, 'bus_detected', 'moveq #1,d0 then end_detect_bus: move.l a2,sp; movem.l (sp)+,d2/a2-a4; rts'),
    (0x00E00346, 'bios/memory.S', 677, 'sync_data_cache', 'pea 4.w; move.l a3,-(sp); jsr _flush_data_cache; then the mirror with a4 and _invalidate_data_cache; rts'),
    (0x00E00364, 'bios/processor.S', 63, '_detect_cpu', 'object start; movem.l d2/a2-a3,-(sp); saves vectors 0x10/0x2c/0xf4, installs exit, moveq #0,d0, MOVEW_CCR_D0'),
    (0x00E003E2, 'bios/processor.S', 161, '_detect_fpu', 'movem.l d2/a2,-(sp); move.l sp,a0; moveq #0,d0; saves 0x2c/0x08, installs fexit (0xE0045E) in both'),
    (0x00E00646, 'bios/vectors.S', 117, 'buggy_jit_save_registers_before_bus_error', 'rts alone (the shared RTS below _init_exc_vec)'),
    (0x00E006E4, 'bios/vectors.S', 225, 'any_vec', 'move.w #0x2700,sr; movem.l d0-d7/a0-a6,_proc_dregs.w; move.l usp,a0; move.l a0,_proc_usp.w; pops the vector offset'),
    (0x00E009E6, 'bios/vectors.S', 997, 'emulate_movep', 'move.w UI_OPWORD(a6),d1; isolates Ay (andi #7, lsl #2), movea.l UI_AREGS(a6,d0.w),a0; adda.w UI_EXTWORD(a6),a0; btst #7,d1'),
    (0x00E00A6A, 'bios/vectors.S', 1078, 'movep_write_byte', 'btst #5,UI_ISR(a6); jne mwb_sup; jbsr movep_check_prot; tst.l d1; jne mwb_exit'),
    (0x00E00B20, 'bios/vectors.S', 1184, 'movep_read_byte', 'same head as movep_write_byte, reads (a0) into d0 instead of writing'),
    (0x00E00B8A, 'bios/vectors.S', 1246, 'movep_check_prot', 'cmpa.l #0x800,a0; cmpa.l #0x00f00000,a0; cmpa.l #0x01000000,a0; cmpa.l #0xff000000,a0; flags 1 or 0'),
    (0x00E0A53E, 'bios/natfeat.S', 55, 'fail_natfeat', 'move.l a1,sp; move.l a0,vec_illegal; rts; installed as the illegal vector by _detect_native_features'),
    (0x00E12E32, 'bdos/rwa.S', 350, 'fix_trap', 'tst.w _longframe.w; shifts the trap frame words 8->10, 6->8, 4->6, 2->4, 0->2; addq.l #2,sp; rts'),
    (0x00E16850, 'vdi/vdi_asm.S', 187, 'scrn_clip', 'lea.l _DEV_TAB,a0; clips d0 against (a0) and d1 against 2(a0)'),
    (0x00E1DAE8, 'vdi/vdi_blit.S', 119, 'p1_update', 'p1_update; swap d7; move.w d7,d0; add.w P_NXLN(a6) (-30),d7; swap d7; and.w P_MASK(a6) (-26),d0'),
    (0x00E1DE62, 'vdi/vdi_blit.S', 828, 'bit_blt', 'moveq #0x0F,d5; and.w d5,d1; and.w d5,d3; four lsr.w #4; sub.w pairs; then the std_blt / word_blt choice'),
    (0x00E1E0F8, 'vdi/vdi_blit.S', 1161, 'get_fringe', 'move.w D_XMAX(a6) (-10),d0; andi #0xF; add.w d0,d0; move.w fr_r_mask(pc,d0.w),d6; swap d6; then the left mask and not.w'),
    (0x00E1E13C, 'vdi/vdi_blit.S', 1240, 's_xy2addr', 'move.l S_FORM(a6) (-58),a0; move.w S_NXLN(a6),d3; lsr.w #4,d0; mulu S_NXWD(a6),d0; mulu d3,d1; adda.l d1,a0; rts'),
    (0x00E1E152, 'vdi/vdi_blit.S', 1253, 'd_xy2addr', 'the destination twin: move.l D_FORM(a6) (-44),a1 with D_NXLN / D_NXWD'),
    (0x00E1E340, 'vdi/vdi_tblit.S', 347, 'norm_blt', 'move.w tddad(a6),d1; sub.w tsdad(a6),d1; move.w d1,d0; jpl do_rot; neg.w d1; ori.w #0x8000,d1; lea lf_tab (0xE1E24E),a2'),
    (0x00E1EC32, 'aes/gemdosif.S', 102, 'call_err', 'move.l d0,-(sp); move.w #0x0101,-(sp); move.w #5,-(sp); trap #13; addq.l #8,sp; rts (the BIOS Setexc sugar)'),
]

# #690 residue pass, fifth sitting: a continuation <owner>_cont is entered by a branch from the
# owner at a known stack delta D, so a slot the continuation sees at offset N is the owner's
# entry offset N + D. Rows here are only where (a) the emitter's own linear stack-delta
# simulation equals the branch path's delta at every access of the slot, and (b) N + D is an
# owner source parameter of the same width (and the body uses it as that parameter). The
# continuation keeps its <owner>_cont name (no FunctionRenames row); only the slot is named.
# Slots left positional on purpose: _convert_drive_and_side_cont sp+4 is the outgoing argument of
# the tail jump to set_psg_porta (0xE05820); the _gettime_cont/_fs_input_cont locals are the
# owner's own frame (negative owner offsets); the variadics' slots are the va_list area.
CONTINUATION_PARAMETERS = [
    (0x00E065CA, 76, 2, 'track',   'bios/floppy.c flopfmt(WORD track) owner 0x00E063FE offset 16; branch delta -60'),
    (0x00E065CA, 78, 2, 'side',    'bios/floppy.c flopfmt(WORD side) owner 0x00E063FE offset 18; branch delta -60'),
    (0x00E06D58, 10, 2, 'buflen',  'bios/ide.c ata_request_sense(WORD buflen) owner 0x00E06CA6 offset 6; branch delta -4; min(buflen,18)'),
    (0x00E06D58, 12, 4, 'buffer',  'bios/ide.c ata_request_sense(UBYTE *buffer) owner 0x00E06CA6 offset 8; branch delta -4; memcpy source'),
    (0x00E07B8E, 82, 2, 'count',   'bios/ide.c ide_rw(UWORD count) owner 0x00E07938 offset 10; branch delta -72; count -=, loop on it'),
    (0x00E215DE, 260, 4, 'pisel',   'aes/gemfslib.c fs_input(char *pisel) owner 0x00E20ECA offset 8; branch delta -252; pushed to strcpy'),
    (0x00E215DE, 264, 4, 'pbutton', 'aes/gemfslib.c fs_input(WORD *pbutton) owner 0x00E20ECA offset 12; branch delta -252; *pbutton = d0'),
    (0x00E25732, 38, 4, 'pth',     'aes/gemobjop.c ob_sst(WORD *pth) owner 0x00E25674 offset 30; branch delta -8; *pth = d0'),
]

# #690 residue pass, sixth sitting: the positional slots the Parameters table could not reach.
# (a) an assembly (.S) entry whose C prototype (a header or a .c declaration) names its
#     parameters, verified against the .S body's own sp offsets: the prototype's names in order,
#     the body reading the same offsets;
# (b) a constant-propagation clone of a static C function — its first parameter was folded to a
#     constant, so the remaining one sits at entry offset 4 at its own width.
EXTRA_PARAMETERS = [
    (0x00E0CD80, 4, 4, 'loopcount', 'bios/delay.c:44 ULONG run_calibration(ULONG loopcount); bios/delayasm.S:61 move.l 4(a7),d0 //loopcount'),
    (0x00E1E234, 4, 4, 'vars',      'vdi/vdi_textblit.c:106 void normal_blit(LOCALVARS *vars, UBYTE *src, UBYTE *dst); vdi/vdi_tblit.S:245 move.l 44+4(sp),a6 // load ptr to end of vars'),
    (0x00E1E234, 8, 4, 'src',       'vdi/vdi_textblit.c:106; vdi/vdi_tblit.S:246 move.l 44+8(sp),a0'),
    (0x00E1E234, 12, 4, 'dst',      'vdi/vdi_textblit.c:106; vdi/vdi_tblit.S:247 move.l 44+12(sp),a1'),
    (0x00E1E9E4, 4, 4, 'p',         'aes/gemasm.h:17 extern void psetup(AESPD *p, PFVOID codevalue); aes/gemasm.S:58 movea.l 4(sp),a0 // AESPD *'),
    (0x00E1E9E4, 8, 4, 'codevalue', 'aes/gemasm.h:17; aes/gemasm.S:59 move.l 8(sp),d0 // New process entry point'),
    (0x00E25088, 4, 2, 'pos',       'aes/gemobed.c:158 static WORD find_pos(char *str, WORD pos) emitted as a constant-propagation clone: str is folded to its constant, pos alone is read at 12(sp) behind the two pushes (entry offset 4) and decremented per underscore'),
]

# #690 residue pass, fifth sitting: T rows whose compiler line info points at an inlined header
# line (the function is defined in its object's own .c source, and the first instruction came
# from the inline body). The signature reader reads the named definition instead of the header;
# the .sym name and every rename stay the symbol table's own.
LOCATION_FIXES = [
    (0x00E13F62, '_set_all_files', 'util/miscutil.c', 'set_all_files'),  # .src said include/string.h:40 (inlined strcpy body)
    (0x00E242F0, '_set_ctrl', 'aes/geminput.c', 'set_ctrl'),            # .src said include/rectfunc.h:25 (inlined rc_copy body)
    (0x00E24308, '_get_ctrl', 'aes/geminput.c', 'get_ctrl'),            # .src said include/rectfunc.h:25 (inlined rc_copy body)
]


def definition_line(path, fname):
    """Line number of fname's definition in the raw C file (a matching line without a ';')."""
    try:
        for no, line in enumerate(open(path, errors='replace'), 1):
            if re.search(r'(?<![\w.>])' + re.escape(fname) + r'\s*\(', line) and ';' not in line:
                return no
    except OSError:
        return 0
    return 0


def build():
    locations = load_locations()
    location_fixes = {(addr, name): (file_, fname) for addr, name, file_, fname in LOCATION_FIXES}

    # --- parameters of every C function the symbol table names in the image ---
    functions = []
    for (addr, name), (file_, line_no, text) in sorted(locations.items()):
        if not (IMAGE_START <= addr < IMAGE_END) or not file_.endswith(('.c', '.h')):
            continue
        fix = location_fixes.get((addr, name))
        if fix is not None:
            file_, fname = fix
        else:
            fname = name.lstrip('_')
        path = os.path.join(SRCROOT, file_)
        if not os.path.exists(path):
            if fix is not None:
                raise SystemExit('location fix %s: %s not found' % (name, file_))
            continue
        if fix is not None:
            line_no = definition_line(path, fname)
        params_text, decl = find_signature(path, fname)
        if params_text is None and fix is None and name.startswith('_'):
            params_text, decl = find_signature(path, name)
        if params_text is None:
            if fix is not None:
                raise SystemExit('location fix %s: %s not found in %s' % (name, fname, file_))
            continue
        parsed = parse_parameters(params_text)
        if parsed is None:
            continue
        offset = 4
        rows = []
        for pname, size in parsed:
            if pname not in RESERVED_NAMES:
                rows.append((offset, size, pname))
            offset += 2 if size <= 2 else 4
        functions.append((addr, name, file_, line_no, decl, rows))

    for addr, file_, fname, in STATIC_C_FUNCTIONS:
        path = os.path.join(SRCROOT, file_)
        params_text, decl = find_signature(path, fname)
        if params_text is None:
            raise SystemExit('static C function %s not found in %s' % (fname, file_))
        parsed = parse_parameters(params_text)
        if parsed is None:
            raise SystemExit('static C function %s: parameters not parsed (%s)' % (fname, params_text))
        offset = 4
        rows = []
        for pname, size in parsed:
            if pname not in RESERVED_NAMES:
                rows.append((offset, size, pname))
            offset += 2 if size <= 2 else 4
        functions.append((addr, '_' + fname, file_, 0, decl, rows))

    cookies, machine, video = parse_cookie_header()
    sysvars = parse_tosvars()
    lineavars, lineavars_base, lineavars_checked = parse_lineavars()
    taken = {macro for macro, *_ in cookies} | {macro for macro, *_ in machine} | {macro for macro, *_ in video}
    taken |= {'MEMVALID_MAGIC', 'RESVALID_MAGIC', 'MEMVAL2_MAGIC', 'MEMVAL3_MAGIC',
              'TRAP2_VDI_OPCODE', 'TRAP2_AES_OPCODE', 'TRAP2_AES_TRAP_OPCODE'}
    for address, name, symbol, no in sysvars:
        if name in taken or name.startswith(('HW_', 'VEC_')):
            raise SystemExit('tosvars.ld:%d %s: the name %s collides with the vocabulary' % (no, symbol, name))
        taken.add(name)
    for address, name, symbol, no in lineavars:
        if name in taken or name.startswith(('HW_', 'VEC_')):
            raise SystemExit('bios/lineavars.S:%d %s: the name %s collides with the vocabulary' % (no, symbol, name))
        taken.add(name)

    lines = []
    w = lines.append
    w('// <auto-generated>')
    w('// EmutosSourceNames.cs - generated by scripts/derive-emutos-source.py from the tracked')
    w('// EmuTOS 1.4 source tree (roms/emutos-1.4/src) and etos256uk.sym / etos256uk.src.')
    w('// Do not edit by hand: change the generator and run it again.')
    w('// </auto-generated>')
    w('using System.Collections.Immutable;')
    w('')
    w('namespace TheST.Emulator.Analysis.ReverseC;')
    w('')
    w('/// <summary>One parameter of an EmuTOS C function: the entry-relative stack offset it is passed at.</summary>')
    w('public readonly record struct EmutosParameter(uint Function, int Offset, int Width, string Name);')
    w('')
    w('/// <summary>An EmuTOS constant the decompiler writes by name: the literal value (long/word width).</summary>')
    w('public readonly record struct EmutosLiteral(uint Address, uint Value, int Width, string Identifier);')
    w('')
    w('/// <summary>A function entry whose name the EmuTOS source identifies.</summary>')
    w('public readonly record struct EmutosFunctionName(uint Address, string Name, string Why);')
    w('')
    w('/// <summary>')
    w('/// What the EmuTOS 1.4 source tree says about the ROM\'s own names: the C functions\' stack')
    w('/// parameters (from their source signatures, at the entry-relative offsets EmuTOS\'s -mshort')
    w('/// m68k calling convention lays them out at), the source-named data, the domain constants and')
    w('/// the one unnamed entry the source identifies. The decompiler consults it only when the image')
    w('/// is the EmuTOS 1.4 UK ROM (EmutosRomData.Matches).')
    w('/// </summary>')
    w('public static class EmutosSourceNames')
    w('{')
    w('    /// <summary>Entry-relative stack parameters of the C functions, ordered by function then offset.</summary>')
    w('    public static readonly ImmutableArray<EmutosParameter> Parameters =')
    w('    [')
    for addr, name, file_, line_no, decl, rows in functions:
        where = '%s:%d' % (file_, line_no) if line_no else file_
        w('        // 0x%08X %s  %s  %s' % (addr, name, where, decl))
        for off, size, pname in rows:
            w('        new(0x%08X, %d, %d, "%s"),' % (addr, off, size, pname))
    w('        // Continuation slots that are the owner\'s C source parameters (CONTINUATION_PARAMETERS):')
    w('        // the continuation is entered at a branch with a fixed stack delta, so its slot at')
    w('        // offset N is the owner\'s entry offset N + delta; the emitter\'s own offset is used.')
    for addr, off, size, pname, note in CONTINUATION_PARAMETERS:
        w('        new(0x%08X, %d, %d, "%s"),  // %s' % (addr, off, size, pname, note))
    w('        // Assembly entries with a C prototype, and a constant-propagation clone (EXTRA_PARAMETERS):')
    w('        // the prototype\'s parameter names at the offsets the .S body / the clone reads.')
    for addr, off, size, pname, note in EXTRA_PARAMETERS:
        w('        new(0x%08X, %d, %d, "%s"),  // %s' % (addr, off, size, pname, note))
    w('    ];')
    w('')
    w('    /// <summary>Data objects the EmuTOS source names at fixed ROM addresses (see EmutosRomData).</summary>')
    w('    public static readonly ImmutableArray<(uint Address, string Name)> DataNames =')
    w('    [')
    w('        (0x00E0173E, "bios_ent"),       // bios/bios.c:1262 const UWORD bios_ent = ARRAY_SIZE(bios_vecs) (= 12)')
    w('        (0x00E01740, "bios_vecs"),      // bios/bios.c:1247 const PFLONG bios_vecs[] (12 BIOS command vectors)')
    w('        (0x00E0183A, "xbios_ent"),      // bios/xbios.c:1517 const UWORD xbios_ent = ARRAY_SIZE(xbios_vecs) (= 142)')
    w('        (0x00E0183C, "xbios_vecs"),     // bios/xbios.c:1285 const PFLONG xbios_vecs[] (142 XBIOS command vectors)')
    w('        (0x00E03F2E, "_keytbl_uk"),     // bios/keyb_uk.h:84 static const struct keytbl keytbl_uk')
    w('        (0x00E03F4C, "_keytbl_uk_norm"),    // bios/keyb_uk.h:17 static const UBYTE keytbl_uk_norm[128]')
    w('        (0x00E03FCC, "_keytbl_uk_shft"),    // bios/keyb_uk.h static const UBYTE keytbl_uk_shft[128]')
    w('        (0x00E0404C, "_keytbl_uk_caps"),    // bios/keyb_uk.h static const UBYTE keytbl_uk_caps[128]')
    w('        (0x00E040CC, "_keytbl_uk_altnorm"), // bios/keyb_uk.h:72 static const UBYTE keytbl_uk_altnorm[]')
    w('        (0x00E040CD, "_keytbl_uk_altshft"), // bios/keyb_uk.h:76 static const UBYTE keytbl_uk_altshft[]')
    w('        (0x00E040CE, "_keytbl_uk_altcaps"), // bios/keyb_uk.h:80 static const UBYTE keytbl_uk_altcaps[]')
    w('    ];')
    w('')
    w('    /// <summary>Functions the source identifies where the symbol table leaves an entry unnamed.</summary>')
    w('    public static readonly ImmutableArray<EmutosFunctionName> FunctionRenames =')
    w('    [')
    w('        new(0x00E1ECF8, "_aestrap", "aes/gemdosif.S:222 the TRAP #2 AES entry (cmpi.w #0xC8/#0xC9; vector installed by _set_aestrap)"),')
    for addr, file_, fname in STATIC_C_FUNCTIONS:
        if fname == 'strcpy' and file_ == 'include/string.h':
            why = '%s:38 static inline strcpy, emitted copy (byte-copy loop, two pointer slots)' % file_
        else:
            why = '%s static %s, matched by stack signature and the named functions it calls' % (file_, fname)
        w('        new(0x%08X, "_%s", "%s"),' % (addr, fname, why))
    for addr, file_, line_no, label, why in ASM_LABELS:
        name = label if label.startswith('_') else '_' + label
        text_why = '%s:%d local label %s, matched by source order and instruction shape (%s)' % (file_, line_no, label, why)
        w('        new(0x%08X, "%s", "%s"),' % (addr, name, text_why))
    w('    ];')
    w('')
    w('    /// <summary>EmuTOS domain enums (declarations text, appended for the EmuTOS ROM).</summary>')
    vocab = []
    v = vocab.append
    v("// EmuTOS's own constants (from roms/emutos-1.4/src).")
    v('// Cookie tags: include/cookie.h COOKIE_* macros; the four characters are the tag as ASCII.')
    v('enum CookieTag : u32 {')
    for macro, value, chars, no in cookies:
        v('  %s = 0x%08X,  // "%s" (include/cookie.h:%d)' % (macro, value, chars, no))
    v('};')
    v('')
    v('// Values of the _MCH cookie: include/cookie.h MCH_* macros.')
    v('enum MachineId : u32 {')
    for macro, value, no in machine:
        v('  %s = 0x%08X,  // include/cookie.h:%d' % (macro, value, no))
    v('};')
    v('')
    v('// Values of the _VDO cookie: include/cookie.h VDO_* macros.')
    v('enum VideoId : u32 {')
    for macro, value, no in video:
        v('  %s = 0x%08X,  // include/cookie.h:%d' % (macro, value, no))
    v('};')
    v('')
    v('// Memory-validity magic numbers: tosvars.ld comments, written and checked by bios/memory.S.')
    v('enum MemoryValidityMagic : u32 {')
    v('  MEMVALID_MAGIC = 0x752019F3,  // _memvalid ($420), "memory conf valid, if 0x752019f3" (tosvars.ld:37)')
    v('  RESVALID_MAGIC = 0x31415926,  // resvalid ($426), "validates resvector, if 0x31415926" (tosvars.ld:40)')
    v('  MEMVAL2_MAGIC = 0x237698AA,   // _memval2 ($43A), "validates memcntrl/memconf, if 0x237698aa" (tosvars.ld:45)')
    v('  MEMVAL3_MAGIC = 0x5555AAAA,   // _memval3 ($51A), "memory conf valid if = $5555aaaa" (tosvars.ld:99)')
    v('};')
    v('')
    v('// The three TRAP #2 opcodes: the VDI call (vdi/vdi_asm.S:35 cmp.w #0x73,d0; aes/gsx2.c:27)')
    v('// and the two AES entry opcodes (aes/gemdosif.S:223,225 cmpi.w #0xC8/#0xC9,d0).')
    v('enum Trap2Opcode : u16 {')
    v('  TRAP2_VDI_OPCODE = 0x0073,      // VDI call (115)')
    v('  TRAP2_AES_OPCODE = 0x00C8,      // AES call (200)')
    v('  TRAP2_AES_TRAP_OPCODE = 0x00C9, // AES trap call (201)')
    v('};')
    v('')
    v('// TOS low-memory system variables: the fixed addresses tosvars.ld names (supervisor mode only).')
    v('enum TosSysvar : u32 {')
    for address, name, symbol, no in sysvars:
        v('  %s = 0x%08X,  // tosvars.ld:%d %s' % (name, address, no, symbol))
    v('};')
    v('')
    v('// Line-A variables: the bios/lineavars.S block, its labels at the addresses accumulated from')
    v('// the base _v_planes (0x%08X; lineavars.S fixes no address itself).' % lineavars_base)
    v('enum LineAVar : u32 {')
    for address, name, symbol, no in lineavars:
        v('  %s = 0x%08X,  // bios/lineavars.S:%d %s %+d' % (name, address, no, symbol, address - lineavars_base))
    v('};')
    v('')
    w('    public static readonly string VocabularyText =')
    for idx, line in enumerate(vocab):
        esc = line.replace('\\', '\\\\').replace('"', '\\"')
        tail = ' +' if idx + 1 < len(vocab) else ';'
        w('        "' + esc + '\\n"' + tail)
    w('')
    w('    /// <summary>Cookie tag values written as long constants (width 4), by value.</summary>')
    w('    public static readonly ImmutableArray<EmutosLiteral> Literals =')
    w('    [')
    for macro, value, chars, no in cookies:
        w('        new(0, 0x%08X, 4, "%s"),  // "%s"' % (value, macro, chars))
    for name, value, comment in [('MEMVALID_MAGIC', 0x752019F3, 'tosvars.ld:37'),
                                 ('RESVALID_MAGIC', 0x31415926, 'tosvars.ld:40'),
                                 ('MEMVAL2_MAGIC', 0x237698AA, 'tosvars.ld:45'),
                                 ('MEMVAL3_MAGIC', 0x5555AAAA, 'tosvars.ld:99')]:
        w('        new(0, 0x%08X, 4, "%s"),  // %s' % (value, name, comment))
    w('    ];')
    w('')
    w('    /// <summary>The TRAP #2 opcodes: only at the instruction addresses where the source says which opcode it is.</summary>')
    w('    public static readonly ImmutableArray<EmutosLiteral> AddressLiterals =')
    w('    [')
    w('        new(0x00E167D8, 0x0073, 2, "TRAP2_VDI_OPCODE"),       // vdi/vdi_asm.S:35 cmpi.w #0x0073,d0')
    w('        new(0x00E1ECF8, 0x00C8, 2, "TRAP2_AES_OPCODE"),       // aes/gemdosif.S:223 cmpi.w #0xC8,d0')
    w('        new(0x00E1ECFE, 0x00C9, 2, "TRAP2_AES_TRAP_OPCODE"),  // aes/gemdosif.S:225 cmpi.w #0xC9,d0')
    w('        new(0x00E27C40, 0x00C8, 2, "TRAP2_AES_OPCODE"),       // aes/gemsuper.c:456 case 0xC8 (cx)')
    w('        new(0x00E27C46, 0x00C9, 2, "TRAP2_AES_TRAP_OPCODE"),  // aes/gemsuper.c case 0xC9 (cx)')
    w('        new(0x00E2D01C, 0x00C8, 2, "TRAP2_AES_OPCODE"),       // aes: move.w #0xC8,d0 before trap #2')
    w('        new(0x00E09E4C, 0x00010000, 4, "VDO_STE"),            // bios/machine.c fill_cookie_jar: cookie_vdo = STE')
    w('        new(0x00E09E94, 0x00010010, 4, "MCH_MSTE"),           // bios/machine.c fill_cookie_jar: cookie_mch = MSTE')
    w('        new(0x00E09EA0, 0x00010000, 4, "MCH_STE"),            // bios/machine.c fill_cookie_jar: cookie_mch = STE')
    w('        new(0x00E01218, 0x00010000, 4, "MCH_STE"),            // bios/bios.c:291 cookie_mch == MCH_STE')
    w('        new(0x00E01220, 0x00010010, 4, "MCH_MSTE"),           // bios/bios.c:291 cookie_mch == MCH_MSTE')
    w('        new(0x00E0A08C, 0x00010010, 4, "MCH_MSTE"),           // bios/machine.c:815 case MCH_MSTE in machine_name')
    w('        new(0x00E0A0A0, 0x00010000, 4, "MCH_STE"),            // bios/machine.c:813 case MCH_STE')
    w('        new(0x00E0A0B0, 0x00020000, 4, "MCH_TT"),             // bios/machine.c:817 case MCH_TT')
    w('        new(0x00E0A0BE, 0x00030000, 4, "MCH_FALCON"),         // bios/machine.c:819 case MCH_FALCON')
    w('        new(0x00E0B776, 0x00030000, 4, "MCH_FALCON"),         // bios/serport.c:966 cookie_mch == MCH_FALCON')
    w('        new(0x00E0B7A2, 0x00030000, 4, "MCH_FALCON"),         // bios/serport.c:974 cookie_mch == MCH_FALCON')
    w('        new(0x00E0B7AA, 0x00010010, 4, "MCH_MSTE"),           // bios/serport.c:974 cookie_mch == MCH_MSTE')
    w('        new(0x00E0B7EE, 0x00020000, 4, "MCH_TT"),             // bios/serport.c:982 cookie_mch == MCH_TT')
    w('        new(0x00E0BA6E, 0x00020000, 4, "MCH_TT"),             // bios/sound.c:64 HAS_LAN_PORT: cookie_mch == MCH_TT')
    w('        new(0x00E0BA76, 0x00010010, 4, "MCH_MSTE"),           // bios/sound.c:64 HAS_LAN_PORT: cookie_mch == MCH_MSTE')
    w('        new(0x00E0CF14, 0x00010010, 4, "MCH_MSTE"),           // bios/memory2.c:150 cookie_mch == MCH_MSTE')
    w('        new(0x00E0CF84, 0x00010010, 4, "MCH_MSTE"),           // bios/memory2.c:192 cookie_mch == MCH_MSTE')
    w('        new(0x00E0593C, 0x00030000, 4, "MCH_FALCON"),         // bios/floppy.c:1639 cookie_mch == MCH_FALCON')
    w('        new(0x00E3B9DC, 0x00030000, 4, "VDO_FALCON"),         // cli/cmdmain.c:307 vdo_value == _VDO_VIDEL (0x30000)')
    w('        new(0x00E3B9F6, 0x00020000, 4, "VDO_TT"),             // cli/cmdmain.c:315 vdo_value != _VDO_TT (0x20000)')
    w('    ];')
    w('')
    w('    /// <summary>The TOS low-memory system variables: the addresses tosvars.ld names, from the source.</summary>')
    w('    public static readonly ImmutableArray<(uint Address, string Name)> Sysvars =')
    w('    [')
    for address, name, symbol, no in sysvars:
        w('        (0x%08X, "%s"),  // tosvars.ld:%d %s' % (address, name, no, symbol))
    w('    ];')
    w('')
    w('    /// <summary>The Line-A variables: the addresses bios/lineavars.S gives one label, from its base _v_planes.</summary>')
    w('    public static readonly ImmutableArray<(uint Address, string Name)> LineAVars =')
    w('    [')
    for address, name, symbol, no in lineavars:
        w('        (0x%08X, "%s"),  // bios/lineavars.S:%d %s' % (address, name, no, symbol))
    w('    ];')
    w('')
    w('    public static bool TryParameter(uint function, int offset, int width, out string name)')
    w('    {')
    w('        foreach (EmutosParameter parameter in Parameters)')
    w('        {')
    w('            if (parameter.Function == function && parameter.Offset == offset &&')
    w('                (parameter.Width == width || (parameter.Width == 1 && width == 2)))')
    w('            {')
    w('                name = parameter.Name;')
    w('                return true;')
    w('            }')
    w('        }')
    w('')
    w('        name = string.Empty;')
    w('        return false;')
    w('    }')
    w('')
    w('    /// <summary>The source parameter whose stack slot strictly contains this entry offset (a 1-byte parameter is passed in a 2-byte promoted slot).</summary>')
    w('    public static bool TryParameterView(uint function, int offset, out EmutosParameter parameter)')
    w('    {')
    w('        foreach (EmutosParameter candidate in Parameters)')
    w('        {')
    w('            int width = candidate.Width == 1 ? 2 : candidate.Width;')
    w('            if (candidate.Function == function && offset > candidate.Offset && offset < candidate.Offset + width)')
    w('            {')
    w('                parameter = candidate;')
    w('                return true;')
    w('            }')
    w('        }')
    w('')
    w('        parameter = default;')
    w('        return false;')
    w('    }')
    w('')
    w('    public static bool TryFunctionName(uint address, out string name)')
    w('    {')
    w('        foreach (EmutosFunctionName rename in FunctionRenames)')
    w('        {')
    w('            if (rename.Address == address)')
    w('            {')
    w('                name = rename.Name;')
    w('                return true;')
    w('            }')
    w('        }')
    w('')
    w('        name = string.Empty;')
    w('        return false;')
    w('    }')
    w('')
    w('    public static void ApplyConstants(LowerEnv env)')
    w('    {')
    w('        foreach (EmutosLiteral literal in Literals)')
    w('        {')
    w('            env.Consts[literal.Identifier] = literal.Value;')
    w('            env.ConstWidths[literal.Identifier] = literal.Width;')
    w('        }')
    w('')
    w('        foreach (EmutosLiteral literal in AddressLiterals)')
    w('        {')
    w('            env.Consts[literal.Identifier] = literal.Value;')
    w('            env.ConstWidths[literal.Identifier] = literal.Width;')
    w('        }')
    w('')
    w('        foreach ((uint Address, string Name) sysvar in Sysvars)')
    w('        {')
    w('            env.Consts[sysvar.Name] = sysvar.Address;')
    w('            env.ConstWidths[sysvar.Name] = 4;')
    w('        }')
    w('        foreach ((uint Address, string Name) lineavar in LineAVars)')
    w('        {')
    w('            env.Consts[lineavar.Name] = lineavar.Address;')
    w('            env.ConstWidths[lineavar.Name] = 4;')
    w('        }')
    w('    }')
    w('')
    w('    public static bool TrySysvar(uint address, out string name)')
    w('    {')
    w('        foreach ((uint Address, string Name) sysvar in Sysvars)')
    w('        {')
    w('            if (sysvar.Address == address)')
    w('            {')
    w('                name = sysvar.Name;')
    w('                return true;')
    w('            }')
    w('        }')
    w('')
    w('        name = string.Empty;')
    w('        return false;')
    w('    }')
    w('')
    w('    public static bool TryLineAVar(uint address, out string name)')
    w('    {')
    w('        foreach ((uint Address, string Name) lineavar in LineAVars)')
    w('        {')
    w('            if (lineavar.Address == address)')
    w('            {')
    w('                name = lineavar.Name;')
    w('                return true;')
    w('            }')
    w('        }')
    w('')
    w('        name = string.Empty;')
    w('        return false;')
    w('    }')
    w('')
    w('    public static bool TryDataName(uint address, out string name)')
    w('    {')
    w('        foreach ((uint Address, string Name) entry in DataNames)')
    w('        {')
    w('            if (entry.Address == address)')
    w('            {')
    w('                name = entry.Name;')
    w('                return true;')
    w('            }')
    w('        }')
    w('')
    w('        name = string.Empty;')
    w('        return false;')
    w('    }')
    w('}')
    w('')

    text = '\n'.join(lines)
    with open(OUTFILE, 'w') as handle:
        handle.write(text)
    print('wrote %s: %d functions, %d parameter rows, %d cookie tags, %d sysvars, %d lineavars (%d sym symbols checked)'
          % (os.path.relpath(OUTFILE, ROOT), len(functions), sum(len(f[5]) for f in functions) + len(CONTINUATION_PARAMETERS), len(cookies),
             len(sysvars), len(lineavars), lineavars_checked))


if __name__ == '__main__':
    build()
