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
    system variables from tosvars.ld) and the KeyTbl struct (bios/ikbd.h);
  * EmutosSourceNames.Literals / AddressLiterals - the constants the emitter may write by
    name, and the instruction addresses where an opcode literal is unambiguous;
  * EmutosSourceNames.Sysvars - the low-memory addresses tosvars.ld names, for the address
    spelling (a cast, abs_l(...), pea(...), lea(...) at one of those addresses);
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
]


def build():
    locations = load_locations()

    # --- parameters of every C function the symbol table names in the image ---
    functions = []
    for (addr, name), (file_, line_no, text) in sorted(locations.items()):
        if not (IMAGE_START <= addr < IMAGE_END) or not file_.endswith(('.c', '.h')):
            continue
        path = os.path.join(SRCROOT, file_)
        if not os.path.exists(path):
            continue
        params_text, decl = find_signature(path, name.lstrip('_'))
        if params_text is None and name.startswith('_'):
            params_text, decl = find_signature(path, name)
        if params_text is None:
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
    taken = {macro for macro, *_ in cookies} | {macro for macro, *_ in machine} | {macro for macro, *_ in video}
    taken |= {'MEMVALID_MAGIC', 'RESVALID_MAGIC', 'MEMVAL2_MAGIC', 'MEMVAL3_MAGIC',
              'TRAP2_VDI_OPCODE', 'TRAP2_AES_OPCODE', 'TRAP2_AES_TRAP_OPCODE'}
    for address, name, symbol, no in sysvars:
        if name in taken or name.startswith(('HW_', 'VEC_')):
            raise SystemExit('tosvars.ld:%d %s: the name %s collides with the vocabulary' % (no, symbol, name))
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
        w('        new(0x%08X, "_%s", "%s static %s, matched by stack signature and the named functions it calls"),' % (addr, fname, file_, fname))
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
    print('wrote %s: %d functions, %d parameter rows, %d cookie tags, %d sysvars'
          % (os.path.relpath(OUTFILE, ROOT), len(functions), sum(len(f[5]) for f in functions), len(cookies), len(sysvars)))


if __name__ == '__main__':
    build()
