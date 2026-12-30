#!/usr/bin/env python3
"""The EmuTOS residue census: what the ROM's data bytes are, classed by a stated predicate.

    scripts/census-emutos-unknown.py [--cfg <cfg.json>] [--cli <analysis-cli>] [--no-pin]

Reads the shipped EmuTOS 1.4 reversible C project (`roms/emutos-1.4/etos256uk-reversec/project.json`),
the 256 KB image (`etos256uk.img`), its symbol table (`etos256uk.sym`) and the `cfg` verb's JSON
(run through the CLI unless `--cfg` names a file already taken), and prints the residue census of
#622 item 5 (the sixth pass of the EmuTOS reversible C):

 1. the CFG's coverage and its unknown ranges by reason;
 2. the decompiler's census;
 3. the placed data pieces: `project.json`'s declarations over the image, an explicit count of
    the named pieces and the generated `d_XXXXXXXX` views, and the extent arithmetic
    (extent == image - codeBytes, no overlap, so no gap);
 4. the content classes of the `d_` views — the predicate of each class is the code below and the
    one line quoted here:
      zero          every byte 0x00;
      printable     every byte is 0x20..0x7E or 0x00/0x09/0x0A/0x0D, and at least one is 0x20..0x7E;
      pointer table the extent is a multiple of 4 and every longword (big-endian, at the piece's
                    own address, even-aligned) is an address inside the image 0x00E00000..0x00E40000;
      other         the rest.
 5. the source-named pieces, each re-verified from the EmuTOS 1.4 source tree: the three font
    glyph tables (`bios/fnt_st_*.c` `dat_table[]`), the four character-handler dispatch tables
    (`bios/chardev.c`), the three VDI blit tables (`vdi/vdi_blit.S`), the two OS header words
    (`bios/startup.S`), the NatFeat cookie record (`bios/natfeat.S`, `bios/natfeat.h`) and
    EmuCON2's command table and twenty-two `help_*` arrays (`cli/cmdint.c`);
 6. the CFG unknown ranges attributed to their object file (the nearest preceding `<file>.o` row
    of the `.sym`), with the top twelve;
 7. the printable runs of the unknown ranges matched against the source tree (a run is a maximal
    byte string of >= 6 bytes in 0x20..0x7E inside an unknown range; a run matches when its whole
    byte string occurs verbatim in a `.c`/`.h`/`.S`/`.rsc` file of `roms/emutos-1.4/src`, the
    first match in sorted path order);
 8. the generated branch-target labels (`L_XXXXXXXX`): definitions, names, and how many stand at
    a `.sym` address.

Every number above is pinned in `PINNED`; a drift prints `FAIL` and the script exits 1.
`--no-pin` prints the measured census without comparing (for a tree that has just moved).
"""
from __future__ import annotations

import argparse
import collections
import json
import re
import struct
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
IMAGE = ROOT / "roms" / "emutos-1.4" / "etos256uk.img"
SYMBOLS = ROOT / "roms" / "emutos-1.4" / "etos256uk.sym"
SOURCE = ROOT / "roms" / "emutos-1.4" / "src"
PROJECT = ROOT / "roms" / "emutos-1.4" / "etos256uk-reversec" / "project.json"
CLI = ROOT / "tools" / "analysis-cli" / "bin" / "Debug" / "net11.0" / "analysis-cli"

BASE = 0x00E00000
IMAGE_END = BASE + 262144
STRUCT_SIZES = {"u8": 1, "u16": 2, "u32": 4, "s8": 1, "s16": 2, "s32": 4,
                "FontHead": 90, "KeyTbl": 30, "Command": 20, "NatFeatCookie": 12, "GemMupb": 12}
AUTO = re.compile(r"d_[0-9A-F]{8}")

PINNED = {
    "cfg": {"total": 262144, "code": 177948, "data": 1262, "unknown": 82934, "ranges": 439,
            "functions": 1287, "jumpTables": 0,
            "reasons": {"not a 68000 instruction": 252,
                        "decodes but is not reached from the entry or a seed": 149,
                        "not an aligned instruction": 38}},
    "census": {"instructions": 53218, "statements": 52868, "functions": 1276,
               "codeBytes": 172772, "dataBytes": 89372, "unknownBytes": 88030},
    "pieces": {"pieces": 483, "extent": 89372, "named": 55, "namedBytes": 15839,
               "views": 428, "viewBytes": 73533, "overlaps": 0},
    "classes": {"other": [295, 69446], "printable": [81, 3980], "zero": [52, 107],
                "pointer table": [0, 0]},
    "labels": {"defined": 5291, "names": 5293, "atSymbol": 0},
    "objects": {"markers": 255, "T": 157, "B": 95, "D": 3, "inImage": 160, "distinctObjects": 159,
                "withUnknown": 126, "top12Bytes": 48027},
    "runs": {"runs": 587, "chars": 11224, "unmatched": 196, "sourceFiles": 406},
    "named": {"fontGlyphTables": 3, "fontGlyphBytes": 7296, "fontTails": 3,
              "chardevTables": 4, "vdiTables": 3, "headerWords": 2, "natfeatCookies": 1,
              "gemMupbRecords": 1, "dataOnlySites": 5,
              "cmdintHelpArrays": 22, "cmdtableRows": 22, "cmdintBytes": 768},
}


def main() -> int:
    parser = argparse.ArgumentParser(description="The EmuTOS residue census (#622 item 5).")
    parser.add_argument("--cfg", help="a cfg verb JSON already taken (the CLI is run when omitted)")
    parser.add_argument("--cli", default=str(CLI), help="the analysis-cli binary (default: the Debug build)")
    parser.add_argument("--no-pin", action="store_true", help="print the measured census, do not compare")
    args = parser.parse_args()

    image = IMAGE.read_bytes()
    symbols = read_symbols(SYMBOLS)
    project = json.loads(PROJECT.read_text())
    cfg = json.loads(args.cfg and Path(args.cfg).read_text() or run_cfg(args.cli))

    checks = []  # (ok, label, measured)

    def expect(name, actual, expected):
        ok = actual == expected
        checks.append((ok, name, f"{actual!r}" if not ok else "", expected))
        return ok

    # ---- 1. the CFG -------------------------------------------------------------------------
    coverage = cfg["coverage"]
    reasons = collections.Counter(r["reason"] for r in cfg["unknownRanges"])
    cfg_pin = PINNED["cfg"]
    expect("cfg coverage code/data/unknown", (coverage["codeBytes"], coverage["dataBytes"],
                                             coverage["unknownBytes"], coverage["totalBytes"]),
           (cfg_pin["code"], cfg_pin["data"], cfg_pin["unknown"], cfg_pin["total"]))
    expect("cfg unknown ranges", (len(cfg["unknownRanges"]),
                                  sum(r["bytes"] for r in cfg["unknownRanges"])),
           (cfg_pin["ranges"], cfg_pin["unknown"]))
    expect("cfg functions / jump tables", (len(cfg["functions"]), len(cfg["jumpTables"])),
           (cfg_pin["functions"], cfg_pin["jumpTables"]))
    expect("cfg unknown reasons", dict(reasons), cfg_pin["reasons"])
    print("1. the CFG on the ROM")
    print(f"   coverage {coverage['codeBytes']} code + {coverage['dataBytes']} data + "
          f"{coverage['unknownBytes']} unknown = {coverage['totalBytes']} bytes; "
          f"{len(cfg['unknownRanges'])} unknown ranges; {len(cfg['functions'])} functions; "
          f"{len(cfg['jumpTables'])} jump tables")
    print("   reasons: " + ", ".join(f"{reason} {count}" for reason, count in sorted(reasons.items())))

    # ---- 2. the decompiler's census --------------------------------------------------------
    census = project["census"]
    census_pin = PINNED["census"]
    expect("project census", tuple(census[key] for key in census_pin), tuple(census_pin.values()))
    print("2. the decompiler's census")
    print("   " + ", ".join(f"{key} {census[key]}" for key in census_pin))

    # ---- 3. the placed data pieces ---------------------------------------------------------
    pieces = read_pieces(project["declarations"])
    extent = sum(piece["extent"] for piece in pieces)
    overlaps = count_overlaps(pieces)
    named = [piece for piece in pieces if not AUTO.fullmatch(piece["name"])]
    views = [piece for piece in pieces if AUTO.fullmatch(piece["name"])]
    piece_pin = PINNED["pieces"]
    expect("pieces", (len(pieces), extent, overlaps),
           (piece_pin["pieces"], piece_pin["extent"], piece_pin["overlaps"]))
    expect("piece extent is the data complement",
           extent == len(image) - census["codeBytes"], True)
    expect("named pieces", (len(named), sum(piece["extent"] for piece in named)),
           (piece_pin["named"], piece_pin["namedBytes"]))
    expect("d_ views", (len(views), sum(piece["extent"] for piece in views)),
           (piece_pin["views"], piece_pin["viewBytes"]))
    print("3. the placed data pieces")
    print(f"   {len(pieces)} pieces, extent {extent} (= image {len(image)} - code "
          f"{census['codeBytes']}), {overlaps} overlaps, so 0 gaps")
    print(f"   named {len(named)} pieces / {sum(piece['extent'] for piece in named)} bytes; "
          f"d_ views {len(views)} pieces / {sum(piece['extent'] for piece in views)} bytes")

    # ---- 4. the content classes of the d_ views --------------------------------------------
    classes = collections.defaultdict(lambda: [0, 0])
    for piece in views:
        offset = piece["address"] - BASE
        cls = classify(image[offset:offset + piece["extent"]])
        classes[cls][0] += 1
        classes[cls][1] += piece["extent"]
    measured_classes = {key: classes.get(key, [0, 0]) for key in PINNED["classes"]}
    for key, expected in PINNED["classes"].items():
        expect(f"class {key}", measured_classes[key], expected)
    print("4. the content classes of the d_ views")
    for key, (count, total) in measured_classes.items():
        print(f"   {key:<14} {count:4d} pieces {total:6d} bytes")

    # ---- 5. the source-named pieces --------------------------------------------------------
    named_checks = verify_named_data(image, symbols)
    expect("named data (fonts)", (named_checks["fontGlyphTables"], named_checks["fontGlyphBytes"],
                                  named_checks["fontTails"]),
           (PINNED["named"]["fontGlyphTables"], PINNED["named"]["fontGlyphBytes"],
            PINNED["named"]["fontTails"]))
    expect("named data (chardev)", named_checks["chardevTables"], PINNED["named"]["chardevTables"])
    expect("named data (vdi_blit)", named_checks["vdiTables"], PINNED["named"]["vdiTables"])
    expect("named data (header words)", named_checks["headerWords"], PINNED["named"]["headerWords"])
    expect("named data (natfeat)", named_checks["natfeatCookies"], PINNED["named"]["natfeatCookies"])
    expect("named data (gem_mupb)", named_checks["gemMupbRecords"], PINNED["named"]["gemMupbRecords"])
    expect("named data (data-only T rows)", named_checks["dataOnlySites"], PINNED["named"]["dataOnlySites"])
    expect("named data (cmdint)", (named_checks["cmdintHelpArrays"], named_checks["cmdtableRows"],
                                   named_checks["cmdintBytes"]),
           (PINNED["named"]["cmdintHelpArrays"], PINNED["named"]["cmdtableRows"],
            PINNED["named"]["cmdintBytes"]))
    expect("named data (all verified against the source)", named_checks["verified"], True)
    print("5. the source-named pieces, re-read from the EmuTOS 1.4 source tree")
    print(f"   font glyph tables {named_checks['fontGlyphTables']} "
          f"({named_checks['fontGlyphBytes']} bytes) + {named_checks['fontTails']} two-byte tails; "
          f"chardev {named_checks['chardevTables']} tables; vdi_blit {named_checks['vdiTables']}; "
          f"header words {named_checks['headerWords']}; natfeat cookies {named_checks['natfeatCookies']}; "
          f"gem_mupb {named_checks['gemMupbRecords']}; data-only T rows {named_checks['dataOnlySites']}; "
          f"cmdint {named_checks['cmdintHelpArrays']} help arrays + cmdtable "
          f"{named_checks['cmdtableRows']} rows ({named_checks['cmdintBytes']} bytes)")

    # ---- 6. the unknown ranges by object file ----------------------------------------------
    markers = symbol_markers(symbols)
    marker_types = collections.Counter(kind for _, kind, _ in markers)
    in_image = [marker for marker in markers if BASE <= marker[0] < IMAGE_END]
    by_object = collections.Counter()
    for rng in cfg["unknownRanges"]:
        by_object[object_at(int(rng["address"], 16), markers)] += rng["bytes"]
    top12 = sum(bytes_ for _, bytes_ in by_object.most_common(12))
    expect("symbol object markers", (len(markers), marker_types["T"], marker_types["B"],
                                     marker_types["D"], len(in_image),
                                     len({name for _, _, name in in_image})),
           (PINNED["objects"]["markers"], PINNED["objects"]["T"], PINNED["objects"]["B"],
            PINNED["objects"]["D"], PINNED["objects"]["inImage"],
            PINNED["objects"]["distinctObjects"]))
    expect("objects carrying unknown bytes", (len(by_object), top12),
           (PINNED["objects"]["withUnknown"], PINNED["objects"]["top12Bytes"]))
    print("6. the CFG unknown ranges by object file (nearest preceding `<file>.o` row of the .sym)")
    print(f"   {len(markers)} object markers ({marker_types['T']} T, {marker_types['B']} B, "
          f"{marker_types['D']} D); {len(in_image)} in the image over "
          f"{len({name for _, _, name in in_image})} objects; {len(by_object)} objects carry unknown "
          f"bytes; the top twelve {top12}")
    for name, bytes_ in by_object.most_common(12):
        print(f"     {name:<16} {bytes_:6d}")

    # ---- 7. the printable runs matched against the source ----------------------------------
    source_files = [path for path in sorted(SOURCE.rglob("*"))
                    if path.suffix in (".c", ".h", ".S", ".rsc")]
    texts = [path.read_text(errors="replace") for path in source_files]
    runs = [run for rng in cfg["unknownRanges"]
            for run in printable_runs(image, int(rng["address"], 16), rng["bytes"])]
    unmatched = 0
    for run in runs:
        needle = run.decode("latin1")
        if not any(needle in text for text in texts):
            unmatched += 1
    expect("printable runs", (len(runs), sum(len(run) for run in runs), unmatched, len(source_files)),
           (PINNED["runs"]["runs"], PINNED["runs"]["chars"], PINNED["runs"]["unmatched"],
            PINNED["runs"]["sourceFiles"]))
    print("7. the printable runs of the unknown ranges matched against the source tree")
    print(f"   {len(runs)} runs of >= 6 printable bytes, {sum(len(run) for run in runs)} chars; "
          f"{unmatched} match nothing in the {len(source_files)} .c/.h/.S/.rsc source files; "
          f"{len(runs) - unmatched} lead to a file")

    # ---- 8. the generated labels -----------------------------------------------------------
    statements = project["statements"]
    defined = set(re.findall(r"^\s*(L_[0-9A-F]{8}):", statements, re.M))
    names = set(re.findall(r"\bL_[0-9A-F]{8}\b", statements))
    at_symbol = sum(1 for label in defined if int(label[2:], 16) in symbols)
    expect("labels", (len(defined), len(names), at_symbol),
           (PINNED["labels"]["defined"], PINNED["labels"]["names"], PINNED["labels"]["atSymbol"]))
    print("8. the generated branch-target labels")
    print(f"   {len(defined)} definitions, {len(names)} distinct names, {at_symbol} at a .sym address")

    # ---- verdict ---------------------------------------------------------------------------
    failures = 0
    for ok, label, measured, expected in checks:
        if args.no_pin:
            continue
        if not ok:
            failures += 1
            print(f"FAIL  {label}: measured {measured}, pinned {expected!r}")
        else:
            print(f"  ok  {label}")
    if args.no_pin:
        print("\ncensus measured (no pins compared)")
        return 0
    print()
    print("residue census PASS" if failures == 0 else f"residue census FAIL — {failures} assertion(s)")
    return 0 if failures == 0 else 1


def run_cfg(cli: str) -> str:
    result = subprocess.run(
        [cli, "cfg", str(IMAGE), "--base", "0x00e00000", "--entry", "0x00e00000",
         "--symbols", str(SYMBOLS)], capture_output=True, text=True, check=False)
    if result.returncode != 0 or not result.stdout.strip():
        raise SystemExit(f"census: cfg failed ({result.returncode}): {result.stderr.strip()}")
    return result.stdout


def read_symbols(path: Path) -> list[tuple[int, str, str]]:
    rows = []
    for line in path.read_text().splitlines():
        parts = line.split()
        if len(parts) == 3:
            rows.append((int(parts[0], 16), parts[1], parts[2]))
    return rows


def symbol_markers(symbols) -> list[tuple[int, str, str]]:
    return [row for row in symbols if len(row) == 3 and row[2].endswith(".o")]


def object_at(address: int, markers) -> str:
    best = None
    for marker in markers:
        if marker[0] <= address and (best is None or marker[0] >= best[0]):
            best = marker
    return best[2] if best else "(none)"


def read_pieces(declarations: str) -> list[dict]:
    pieces = []
    pattern = re.compile(r"^(struct\s+\w+|[a-z]\w*)\s+(\w+)(?:\[(\d+)\])?\s*@\s*0x([0-9A-Fa-f]{8})\s*;")
    for line in declarations.splitlines():
        match = pattern.match(line.strip())
        if not match:
            continue
        type_text, name, count, address = match.group(1), match.group(2), match.group(3), int(match.group(4), 16)
        base_type = type_text.replace("struct ", "", 1)
        if base_type not in STRUCT_SIZES or not (BASE <= address < IMAGE_END):
            continue
        extent = STRUCT_SIZES[base_type] * (int(count) if count else 1)
        pieces.append({"address": address, "extent": extent, "name": name})
    pieces.sort(key=lambda piece: piece["address"])
    return pieces


def count_overlaps(pieces) -> int:
    return sum(1 for left, right in zip(pieces, pieces[1:])
               if right["address"] < left["address"] + left["extent"])


def classify(data: bytes) -> str:
    if all(byte == 0 for byte in data):
        return "zero"
    if (len(data) >= 2 and
            all(0x20 <= byte <= 0x7E or byte in (0x00, 0x09, 0x0A, 0x0D) for byte in data) and
            any(0x20 <= byte <= 0x7E for byte in data)):
        return "printable"
    if (len(data) % 4 == 0 and
            all(BASE <= struct.unpack(">I", data[i:i + 4])[0] < IMAGE_END
                for i in range(0, len(data), 4))):
        return "pointer table"
    return "other"


def printable_runs(image: bytes, address: int, length: int) -> list[bytes]:
    offset = address - BASE
    runs = []
    i = 0
    while i < length:
        j = i
        while j < length and 0x20 <= image[offset + j] <= 0x7E:
            j += 1
        if j - i >= 6:
            runs.append(image[offset + i:offset + j])
        i = j + 1 if j > i else i + 1
    return runs


# ---- 5. the source-named pieces -------------------------------------------------------------

def verify_named_data(image: bytes, symbols) -> dict:
    """Re-read each named piece's fact from the source tree and compare it with the image."""
    word = lambda address: struct.unpack(">I", image[address - BASE:address - BASE + 4])[0]
    symbol_at = {name: address for address, _, name in symbols}
    result = {"verified": True, "fontGlyphTables": 0, "fontGlyphBytes": 0, "fontTails": 0,
              "chardevTables": 0, "vdiTables": 0, "headerWords": 0, "natfeatCookies": 0,
              "gemMupbRecords": 0, "dataOnlySites": 0,
              "cmdintHelpArrays": 0, "cmdtableRows": 0, "cmdintBytes": 0}

    def fail(message: str):
        result["verified"] = False
        print(f"FAIL  named data: {message}")

    # the three font glyph tables: bios/fnt_st_<name>.c `static const UWORD dat_table[] = {...}`
    for name, address in (("6x6", 0x00E14A1A), ("8x8", 0x00E14EF6), ("8x16", 0x00E15752)):
        text = (SOURCE / "bios" / f"fnt_st_{name}.c").read_text()
        match = re.search(r"static const UWORD dat_table\[(\d*)\]\s*=\s*\{(.*?)\};", text, re.S)
        if not match:
            fail(f"bios/fnt_st_{name}.c has no dat_table[]")
            continue
        words = [int(value, 16) for value in re.findall(r"0x[0-9A-Fa-f]+", match.group(2))]
        data = b"".join(struct.pack(">H", value) for value in words)
        if match.group(1) and int(match.group(1)) != len(words):
            fail(f"bios/fnt_st_{name}.c declares dat_table[{match.group(1)}], counts {len(words)} words")
            continue
        if image[address - BASE:address - BASE + len(data)] != data:
            fail(f"dat_table of bios/fnt_st_{name}.c differs from the image at 0x{address:08X}")
            continue
        result["fontGlyphTables"] += 1
        result["fontGlyphBytes"] += len(data)
        if image[address - BASE + len(data):address - BASE + len(data) + 2] == bytes(2) and \
                piece_extent_matches(address + len(data), 2):
            result["fontTails"] += 1

    # the four character-handler dispatch tables of bios/chardev.c
    chardev = (SOURCE / "bios" / "chardev.c").read_text()
    for index, match in enumerate(re.finditer(
            r"static LONG \(\* const (\w+)\[NUM_CHAR_VECS\]\)\([^)]*\)\s*=\s*\{(.*?)\};",
            chardev, re.S)):
        table = match.group(1)
        entries = re.findall(r"\b(char_dummy|bconin\d|bconstat\d|bcostat\d|bconout\d|charout_dummy)\b",
                             match.group(2))
        address = 0x00E02C70 + 32 * index
        expected = [symbol_at.get("_" + entry) for entry in entries]
        if len(entries) != 8 or None in expected or \
                [word(address + 4 * i) for i in range(8)] != expected:
            fail(f"bios/chardev.c {table}[] does not match the image at 0x{address:08X}")
            continue
        result["chardevTables"] += 1

    # the three VDI blit tables of vdi/vdi_blit.S: entry count, object range and label order
    blit = (SOURCE / "vdi" / "vdi_blit.S").read_text()
    lines = blit.splitlines()
    definitions = {}
    for number, line in enumerate(lines, 1):
        label = re.match(r"^([A-Za-z_]\w*):", line)
        if label and label.group(1) not in definitions:
            definitions[label.group(1)] = number
    for table, address, entries in (("solo_tab", 0x00E1DF7C, 4), ("frag_tab", 0x00E1DF8C, 32),
                                    ("log_op", 0x00E1E09A, 16)):
        start = next(i for i, line in enumerate(lines) if re.match(rf"^{table}:", line))
        labels = []
        for line in lines[start + 1:]:
            text = line.strip()
            if not text or text.startswith("//"):
                continue
            directive = re.match(r"\.dc\.l\s+(.*)", text)
            if not directive:
                break
            labels += [item.strip() for item in re.split(r"//", directive.group(1))[0].split(",")
                       if item.strip()]
        if len(labels) != entries:
            fail(f"vdi/vdi_blit.S {table} has {len(labels)} entries, expected {entries}")
            continue
        pointers = [word(address + 4 * i) for i in range(entries)]
        by_line = [label for _, label in sorted((definitions.get(label, 0), label) for label in labels)]
        by_address = [labels[i] for i in sorted(range(entries), key=lambda i: pointers[i])]
        if by_line != by_address:
            fail(f"vdi/vdi_blit.S {table} pointer order does not follow its label definitions")
            continue
        result["vdiTables"] += 1

    # the OS header words (bios/startup.S) and the NatFeat cookie record (bios/natfeat.S, bios/natfeat.h)
    if word(0x00E00004) == symbol_at.get("_main") and word(0x00E00014) == symbol_at.get("_ui_mupb"):
        result["headerWords"] = 2
    else:
        fail("the OS header words reseth/os_magic do not equal _main/_ui_mupb")
    natfeat_header = (SOURCE / "bios" / "natfeat.h").read_text()
    cookie_source = re.search(
        r"long\s+magic;\s*long\s*\(\s*\*\s*nfID\s*\)\s*\(const char \*\);\s*"
        r"long\s*\(\s*\*\s*nfCall\s*\)\s*\(long ID, \.\.\.\);\s*\}\s*NatFeatCookie;",
        natfeat_header)
    cookie_decl = piece_struct_matches(0x00E0A552, "NatFeatCookie", "_natfeat_cookie")
    if word(0x00E0A552) == 0x20021021 and word(0x00E0A556) and word(0x00E0A55A) and \
            image[word(0x00E0A556) - BASE:word(0x00E0A556) - BASE + 4] == bytes.fromhex("73004e75") and \
            image[word(0x00E0A55A) - BASE:word(0x00E0A55A) - BASE + 4] == bytes.fromhex("73014e75") and \
            cookie_source and cookie_decl:
        result["natfeatCookies"] = 1
    else:
        fail("the NatFeat cookie (struct NatFeatCookie _natfeat_cookie @ 0x00E0A552: magic 0x20021021, "
             "nfID 0x7300 rts, nfCall 0x7301 rts; bios/natfeat.h NatFeatCookie) does not match")

    # the GEM_MUPB record (bios/endrom.c:26, include/biosdefs.h:36-43) and the five T rows on data
    # that are not source objects: none of the six seeds a function (#714, cmdparse.o in #690).
    endrom = (SOURCE / "bios" / "endrom.c").read_text()
    biosdefs = (SOURCE / "include" / "biosdefs.h").read_text()
    mupb_decl = piece_struct_matches(0x00E3EC2C, "GemMupb", "_ui_mupb")
    if word(0x00E3EC2C) == 0x87654321 and word(0x00E3EC30) == symbol_at.get("__end_os_stram") and \
            word(0x00E3EC34) == symbol_at.get("_ui_start") and \
            "const GEM_MUPB ui_mupb" in endrom and "GEM_MUPB_MAGIC 0x87654321" in biosdefs and \
            "gm_magic" in biosdefs and mupb_decl:
        result["gemMupbRecords"] = 1
    else:
        fail("the GEM_MUPB record (struct GemMupb _ui_mupb @ 0x00E3EC2C: magic 0x87654321, "
             "gm_end __end_os_stram, gm_init _ui_start; bios/endrom.c GEM_MUPB ui_mupb) does not match")
    statements_text = json.loads(PROJECT.read_text())["statements"]
    initinfo = (SOURCE / "bios" / "initinfo.c").read_text()
    natfeats = (SOURCE / "bios" / "natfeats.c").read_text()
    linker = (SOURCE / "emutos.ld").read_text()
    data_only = [
        ("the string literal \" \" of bios/initinfo.c", 0x00E08C98,
         image[0x8C98:0x8C9A] == b" \x00" and 'cprintf(" ")' in initinfo),
        ("the NatFeat name table of bios/natfeats.c", 0x00E0A580,
         image[0xA580:0xA5B8] == b"NF_NAME\x00NF_STDERR\x00XHDI\x00NF_SHUTDOWN\x00BOOTSTRAP\x00NF_CONFIG\x00\x00" and
         'NFID("NF_NAME")' in natfeats and 'NFID("NF_CONFIG")' in natfeats),
        ("the empty icon text word before _icon_rs_iconblk", 0x00E3AC28,
         image[0x3AC28:0x3AC2A] == b"\x00\x00" and word(0x00E3AC32) == 0x00E3AC28),
        ("the cli/cmdparse.c message literals behind the cmdparse.o marker", 0x00E3E540,
         image[0x3E540:0x3E58C] == b"more than one redirection\x00no filename for redirection\x00error in quoted field\x00" and
         'messagenl(_("more than one redirection"))' in (SOURCE / "cli" / "cmdparse.c").read_text()),
        ("the zero tail after __etext", 0x00E3EC38,
         image[0x3EC38:] == bytes(len(image) - 0x3EC38) and "__etext = .;" in linker),
    ]
    for label, address, fact in data_only:
        if fact and not re.search(rf"@ 0x{address:08X} \{{", statements_text):
            result["dataOnlySites"] += 1
        else:
            fail(f"{label} at 0x{address:08X} seeds a function or differs from the source")
    if re.search(r"@ 0x00E3EC2C \{", statements_text):
        fail("the GEM_MUPB record at 0x00E3EC2C still seeds a function")

    # EmuCON2's command table and help arrays (cli/cmdint.c)
    cmdint = (SOURCE / "cli" / "cmdint.c").read_text()

    def text_at(address: int) -> bytes | None:
        offset = address - BASE
        if not (0 <= offset < len(image)):
            return None
        end = offset
        while end < len(image) and image[end] != 0 and end - offset < 400:
            end += 1
        return image[offset:end] if end < len(image) and image[end] == 0 else None

    def unescape(literal: str) -> bytes:
        return bytes(literal, "latin1").decode("unicode_escape").encode("latin1")

    located = {}
    for match in re.finditer(r"LOCAL const char \* const (\w+)\[\]\s*=\s*\{(.*?)\};", cmdint, re.S):
        table = match.group(1)
        literals = [unescape(item) for item in re.findall(r'"((?:[^"\\]|\\.)*)"', match.group(2))]
        found = None
        for candidate in range(0x00E3DAC4, 0x00E3E540 - 4 * (len(literals) + 1), 2):
            if all(text_at(word(candidate + 4 * k)) == literal for k, literal in enumerate(literals)) \
                    and word(candidate + 4 * len(literals)) == 0:
                found = candidate
                break
        if found is None:
            fail(f"cli/cmdint.c {table}[] is not found in the image")
            continue
        located[table] = found
        result["cmdintHelpArrays"] += 1
        result["cmdintBytes"] += 4 * (len(literals) + 1)

    table = re.search(r"LOCAL const COMMAND cmdtable\[\]\s*=\s*\{(.*?)\n\};", cmdint, re.S)
    if table is None:
        fail("cli/cmdint.c has no cmdtable[]")
        return result
    rows = []
    for line in table.group(1).splitlines():
        row = re.match(r'\s*\{\s*"([^"]*)"\s*,\s*(?:NULL|"([^"]*)")\s*,\s*(\d+)\s*,\s*(\d+)\s*,'
                       r'\s*(\w+)\s*,\s*(?:NULL|(\w+))\s*\}', line)
        if row:
            rows.append(row)
    command_table = 0x00E3DC1A
    rows_ok = True
    for index, row in enumerate(rows):
        address = command_table + 20 * index
        name, synonym, minargs, maxargs, _, help_name = row.groups()
        good = text_at(word(address)) == name.encode() and \
            (text_at(word(address + 4)) == synonym.encode() if synonym else word(address + 4) == 0) and \
            struct.unpack(">H", image[address + 8 - BASE:address + 10 - BASE])[0] == int(minargs) and \
            struct.unpack(">H", image[address + 10 - BASE:address + 12 - BASE])[0] == int(maxargs) and \
            (word(address + 16) == located.get(help_name) if help_name else word(address + 16) == 0)
        if not good:
            rows_ok = False
            fail(f"cli/cmdint.c cmdtable row {index} ({name}) does not match the image at 0x{address:08X}")
    if rows_ok:
        result["cmdtableRows"] = len(rows)
        result["cmdintBytes"] += 20 * len(rows)
    return result


def piece_extent_matches(address: int, extent: int) -> bool:
    """Whether a piece declaration starts at this address with this extent (a two-byte d_ tail)."""
    declarations = json.loads(PROJECT.read_text())["declarations"]
    pattern = re.compile(rf"^u8 d_{address:08X}\[{extent}\] @ 0x{address:08X};$", re.M)
    return bool(pattern.search(declarations))


def piece_struct_matches(address: int, struct_name: str, name: str) -> bool:
    """Whether the declarations carry `struct <struct_name> <name> @ 0x<address>;` (a 12-byte struct piece)."""
    declarations = json.loads(PROJECT.read_text())["declarations"]
    pattern = re.compile(rf"^struct {re.escape(struct_name)} {re.escape(name)} @ 0x{address:08X};", re.M)
    return bool(pattern.search(declarations))


if __name__ == "__main__":
    raise SystemExit(main())
