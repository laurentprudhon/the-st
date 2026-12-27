# #622 — the residue: 416 address-named data pieces and 5 298 generated labels

> **Brief for the next sitting.** Written 2026-12-27 on host `7aecd6e9d21c`; every number below was
> re-taken on `origin/main` `d40b5347` (this file lands directly above it). Since the first pass
> (`f4b1639b`) the tree moved by #650 only — `CheckGuideFigures.cs`,
> `Analysis/Guide/Figures/GuideFigureSpans.cs`, the guide README, 2 lines of the design — and no
> reading below moved. Ticket **#622** is open and four of
> its five body items are answered elsewhere: door A and the unread signature in
> `the-st-622-after-emutos-residue.md`; item 2 by **#623** (79 of the 244 `sub_` heads named, 165
> left); item 3 by **#624** (21 byte views, 32 flag-named locals, 50 positional head parameters
> left); item 4 by **#625** (82 sysvars) and **#636** (112 Line-A names). **Item 5 — the unknown
> data and the 5 298 `L_` labels — is what this file programs.** The book's chapter briefs
> (`the-st-572-…` … `the-st-575-…`) are closing states now; #566 follows #574, #567 follows #566,
> #568 waits on the three chapters, then #562/#570/#576/#577. **#475** (this repo's `book/`: 5
> stale bus sentences) and the Reverse-C tickets **#595/#612/#616/#620** are filed without briefs.

## Next ticket

**#622 item 5 — the unnamed data.** 84 226 bytes of the image are not code, and every one already
sits in a placed declaration: 17 pieces carry a source name (2 343 B) and 416 carry only their
address (`d_00E14A1A[1154]`, 81 883 B). Classify the 416 against the EmuTOS 1.4 source, give the
ones the source names a name with its `file:line` and a byte-level proof, and record one reasoned
line per class for the ones it does not. The 5 298 `L_` labels are verified and stay generated.

Small alternative — `the-st-software` only: **#566** (interactive maps in the book, follows #574
which landed) — or **#475** (this repo's `book/part-3/3.3`, `3.4`, `part-4/4.2`, `4.3`: 5 sentences
still state the old answering rule, docs-only, no gate). The owner picks; §0's precondition decides
whether the sitting may start.

## 0. the one thing first

```sh
export TMPDIR=/opt/data/cache/scratch-622; mkdir -p "$TMPDIR"
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 622-unknown-residue /opt/data/the-st-wt/622-unknown-residue origin/main
cd /opt/data/the-st-wt/622-unknown-residue
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
bash scripts/fetch-m68000-microcode.sh | tail -1     # pin 26f21525 … -> research/vendor/m68000 (none of the readings below reads it)
dotnet build TheST.sln -c Debug -v q -nologo | tail -3          # Build succeeded.
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
CLI=tools/analysis-cli/bin/Debug/net11.0/analysis-cli

$CLI cfg roms/emutos-1.4/etos256uk.img --base 0x00e00000 --entry 0x00e00000 \
    --symbols roms/emutos-1.4/etos256uk.sym > "$TMPDIR/cfg.json"
python3 - "$TMPDIR/cfg.json" <<'PY'
import collections, json, re, sys
cfg = json.load(open(sys.argv[1]))
print(cfg["coverage"], len(cfg["unknownRanges"]), sum(r["bytes"] for r in cfg["unknownRanges"]),
      len(cfg["functions"]), len(cfg["jumpTables"]))
print(collections.Counter(r["reason"] for r in cfg["unknownRanges"]))
p = json.load(open("roms/emutos-1.4/etos256uk-reversec/project.json"))
c = p["census"]
print("census", c["instructions"], c["statements"], c["functions"], c["codeBytes"], c["dataBytes"], c["unknownBytes"])
placed = [l.strip() for l in p["declarations"].splitlines()
          if re.search(r"@ 0x00E", l) and not l.strip().startswith("label ")]
auto = [l for l in placed if re.match(r"(u8|u16|u32)\s+d_[0-9A-F]{8}", l)]
sizes = {"u8": 1, "u16": 2, "u32": 4, "FontHead": 90, "KeyTbl": 30}
def extent(l):
    m = re.match(r"struct (\w+)\s+\w+(?:\[(\d+)\])?\s*@", l)
    if m:
        return sizes[m.group(1)] * (int(m.group(2)) if m.group(2) else 1)
    m = re.match(r"(u8|u16|u32)\s+\w+(?:\[(\d+)\])?\s*@", l)
    return sizes[m.group(1)] * (int(m.group(2)) if m.group(2) else 1)
print("pieces", len(placed), "extent", sum(extent(l) for l in placed), "auto", len(auto),
      "auto bytes", sum(extent(l) for l in auto), "named", len(placed) - len(auto),
      "named bytes", sum(extent(l) for l in placed if l not in auto))
st = p["statements"]
sym = {int(l.split()[0], 16) for l in open("roms/emutos-1.4/etos256uk.sym") if len(l.split()) == 3}
defs = set(re.findall(r"^\s*(L_[0-9A-F]{8}):", st, re.M))
print("labels defined", len(defs), "names", len(set(re.findall(r"\bL_[0-9A-F]{8}\b", st))),
      "at a .sym address", sum(1 for x in defs if int(x[2:], 16) in sym))
PY
# {'totalBytes': 262144, 'codeBytes': 177948, 'dataBytes': 1262, 'unknownBytes': 82934} 439 82934 1287 0
# Counter({'not a 68000 instruction': 252, 'decodes but is not reached from the entry or a seed': 149, 'not an aligned instruction': 38})
# census 54521 54171 1283 177918 84226 82962
# pieces 433 extent 84226 auto 416 auto bytes 81883 named 17 named bytes 2343
# labels defined 5298 names 5310 at a .sym address 0

for c in check-reversec check-emutos-reversible check-emutos-step check-machine-vocabulary \
         check-lowering-table check-citations check-st-calls; do
    printf '%-24s %s ok\n' "$c" "$($H $c | grep -cE '^ *ok ' || true)"
done
# check-reversec 155 ok / check-emutos-reversible 18 ok / check-emutos-step 18 ok
# check-machine-vocabulary 20 ok / check-lowering-table 17 ok / check-citations 15 ok / check-st-calls 48 ok
python3 scripts/check-emutos-continuations.py | tail -1   # continuations PASS
scripts/check-layers.sh | tail -1                         # layers PASS — Host → Emulator → Machine, no edge up, no web stack below the Host
```

Those `for`-loop counts come from `grep -c` (the harness prints `ok  ` with two spaces, the loop
counts `^ *ok `). If `dotnet build` prints `error CS` for `tools/validation-harness` the checks
below are running an older binary — read the build's own output, not the solution's summary. The
box ran four chapter sittings while these numbers were taken; none of these readings is a timing.

## 1. what the tree hands you (readings on `d40b5347`)

**The two censuses, and the 28 bytes between them.**

- `cfg` on the ROM: 262 144 = code **177 948** + data **1 262** + unknown **82 934**; **439**
  `unknownRanges`; **1 287** functions; **0** jump tables. Reasons: `not a 68000 instruction`
  **252** ranges, `decodes but is not reached from the entry or a seed` **149**, `not an aligned
  instruction` **38**.
- the decompiler's census (`project.json`): instructions **54 521** (tier 1 25 594 / tier 2 28 442
  / tier 3 485), statements **54 171**, functions **1 283**, codeBytes **177 918**, dataBytes
  **84 226**, unknownBytes **82 962**; declarations **21 enums / 505 enumerators**.
- the 28-byte difference is the **four `T`-spelled data symbols** (`EmutosRomData.IsDataSymbol`:
  `_fnt_st_6x6` 0x00E149C0, `_fnt_st_8x8` 0x00E14E9C, `_fnt_st_8x16` 0x00E156F8, `_version`
  0x00E16754): `DecompileRom` skips them as seeds, `cfg`'s own seed loop does not. Measured:
  `decompile … --src` and without `--src` both read 82 962; `cfg` on a copy of the `.sym` with
  those four rows deleted reads 82 962 (code 177 920, data 1 262, 436 ranges).
- **`unknownBytes` is CFG reachability, not "no declaration".** Every non-code byte is declared:
  **433** placed data pieces, extents summing **84 226** = `262 144 − 177 918`, 0 overlaps, 0
  gaps: **17 named** (2 343 B) + **416 `d_XXXXXXXX` views** (81 883 B). 371 of the 416 views and
  13 of the 17 named pieces lie entirely inside a cfg unknown range — the ranges cut across
  declared pieces.

**Two guide readings the measurement contradicts** (correct them in the sitting's docs commit):

- `guide/11-memory-map.md`: "the rest of the 262 144 is unknown to the recovery, 82 962 bytes" and
  figure 11.1's caption "84 226 data bytes, of which 82 962 are unknown bytes listed by the CFG
  and 1 264 are named data". The 1 264 is `dataBytes − unknownBytes` across two instruments; the
  named pieces are 17 / 2 343 B and no non-code byte is undeclared.
- `guide/12-open-questions.md`: "the decompile counts 82 962 because its CFG run carries the
  source map" — it is the four data symbols above; `--src` does not move the number.
- `guide/12-open-questions.md`'s "by content" tally (57 ranges / 2 821 B strings, 9 / 840 pointer
  tables, 71 / 136 zero fill, 302 / 79 137 mixed) has no committed predicate: zero fill
  reproduces (71 ranges / 136 B with "every byte 0"), the other three do not from obvious
  predicates (printable-only gives 48 ranges / 1 702 B; every aligned longword in the image gives
  3 / 336). Write the predicate in the script before quoting a class.

**The 416 `d_` views at this writing** (predicates: zero = every byte 0; printable = every byte
0x20–0x7E or 0x00/0x09/0x0A/0x0D and at least one printable; pointer table = length multiple of
4 and every aligned longword in `0x00E00000..0x00E40000`; other = the rest):

| class | pieces | bytes |
|---|---:|---:|
| other (unreached code, index data, resource blobs) | 300 | 79 094 |
| printable | 60 | 2 336 |
| zero fill | 49 | 101 |
| in-image pointer table | 7 | 352 |

116 pieces are ≥ 100 B (75 100 B, 92 % of the bytes); 95 pieces are ≤ 4 B (251 B); the largest
are 13 754, 5 574, 4 098, 3 108, 2 684, 2 168, 2 168, 2 050 bytes.

**Where the cfg ranges sit** (each range by the nearest preceding `<file>.o` row of the `.sym`;
255 such rows: 157 `T`, 95 `B`, 3 `D`; 160 inside the image over 159 distinct objects): **126**
objects carry unknown bytes; the top twelve hold **48 027 B (58 %)**: `desk_rsc.o` 13 754,
`cmdint.o` 8 258, `gem_rsc.o` 4 264, `fnt_st_8x16.o` 4 180, `nova.o` 3 652, `deskins.o` 2 195,
`icons.o` 2 192, `gemsuper.o` 2 174, `fnt_st_8x8.o` 2 132, `deskmain.o` 1 910, `deskapp.o`
1 714, `vdi_gdp.o` 1 602; then `xhdi.o` 1 574, `vdi_tblit.o` 1 540, `vt52.o` 1 502.

**What the source can be asked.** 587 runs of ≥ 6 printable characters lie inside the cfg unknown
ranges (11 224 chars); **196** match nothing in `roms/emutos-1.4/src` (416 `.c/.h/.S/.rsc` files);
first-match files: `desk/desktop.rsc` 154 runs, `cli/cmdint.c` 75, `aes/gem.rsc` 27,
`bios/kprint.c` 22, `desk/deskapp.c` 17, `bios/initinfo.c` 14, `bios/disk.c` 10,
`cli/cmdutil.c` 10, then `tools/erd.c` 5, `bdos/osmem.c` 4, `bios/machine.c` 4.

**One worked fact — the three font glyph tables.** Each `struct FontHead _fnt_st_*` (a declared
90-byte view) carries `dat_table` at +0x4C: 6x6 `0x00E14A1A`, 8x8 `0x00E14EF6`, 8x16 `0x00E15752`
— each the start of exactly one `d_` view (1 154 / 2 050 / 4 098 B). The source arrays
`static const UWORD dat_table[]` (`bios/fnt_st_6x6.c:14` declares `[576]`, `bios/fnt_st_8x8.c:14`
and `bios/fnt_st_8x16.c:14` are unsized and count 1 024 and 2 048 words from their initialisers)
equal the image word for word (1 152 / 2 048 / 4 096 B); each view is its array **+ 2 trailing
bytes** (the next object's first word).

**Labels.** The statements define **5 298** distinct `L_XXXXXXXX` labels; **5 310** distinct names
occur (12 more only inside `uses(...)` clauses — `L_00E00618`, `L_00E0533A`, `L_00E3E5B1` …
`L_00E453C9`); **0** label addresses carry a `.sym` row.

**Candidates, not a plan: the pointer words.** Inside the 82 934 cfg-unknown bytes, 1 751 aligned
(even-address) longwords hold a value in `0x00E00000..0x00E40000`, in 113 ranges; 977 distinct
targets; 616 of the 1 510 even-target hits land in bytes the CFG does not know; 27 distinct
targets are an unknown-range start. A seed pass over them is a CFG change — a different ticket,
the owner's call (Q3).

**Artifact and witnesses.** `project.json` 3 967 055 B sha256
`0eb003f267f6df4515b66a6d921412ba0a0570e761c85ae7d6a479c0bb95616c`; `.gz` 835 158 B sha256
`f74034e6b19a00e261dc8c22c62240a2e4bfdf5405bb5b558ea87a558f5c960d`; `compile --verify`
`equal: true`; `scripts/build-emutos-reversec.sh` reproduces both shas (verified at this writing).

## 2. the residue as four questions

1. **What is the residue, counted by one instrument on the tip?** The piece census (433 pieces /
   84 226 B / 17 named / 416 `d_` views / 0 gap), the cfg census (439 / 82 934 / three reasons),
   the labels (5 298 / 0 at a `.sym` address) and the 28-byte delta's cause. If the piece census
   is not 433 / 84 226 / 17 / 416, none of the numbers below is valid.
2. **Which of the 416 pieces does the EmuTOS 1.4 source name with a fact** — a source `file:line`
   whose data equals the bytes (the font `dat_table[]` above; `cli/cmdint.c:72–128`'s
   `help_cat[]`, `help_cd[]` … pointer arrays and their literals; whatever else it finds) — and
   which does it only attribute to a file or object (the generated `.rsc` blocks: `desk_rsc.o`
   from `desk/desktop.rsc` + `desk/icon.rsc`, `gem_rsc.o` from `aes/gem.rsc`), and which does it
   not touch at all (196 of the 587 runs; the unreached code, e.g. `nova.o`)?
3. **What form does a named piece take, and what moves when it lands?** A view longer than its
   source array splits (the +2 bytes stay a `d_` view); a static name repeated in three files
   (`dat_table`) takes the project's disambiguation (`_keytbl_uk_norm`-style, by the object, never
   by address order); and the counts move together: named pieces 17 → 17+k, named bytes
   2 343 → 2 343+Δ, `d_` pieces fewer, artifact sha, README, `CheckEmutosReversible.cs`, the
   design, the guide, the schemas. A view copies the manifest's bytes, so a wrong name compiles
   green — every named piece needs a second reading (the array compare, a pinned row).
4. **The labels**: does the 0-at-`.sym` claim hold on the tip, and is naming them the recorded
   stance ("a reading, not a fact; stays `L_…`") or an owner's ruling? Record; do not name.

## 3. the phases, their witnesses, and the conditions they land under

**A — the census instrument (no artifact change).** Land `scripts/census-emutos-unknown.py`
(the pattern is `scripts/check-emutos-continuations.py`: standalone, reads the shipped artifact,
prints its census, exits 1 on drift): it reads `project.json`, the `.img`, the `.sym` and the
`cfg` verb's JSON (running the CLI or taking a path); it prints the piece census (with the two
struct sizes it needs — `FontHead` 90, `KeyTbl` 30 — or a general extent reader), the cfg census
with the three reasons, the content classes with the predicate in its docstring, the object
attribution, the printable-run match against `roms/emutos-1.4/src`, and the label counts. Pinned
numbers; exit 1 when they move. In the same commit series rewrite the guide from its output:
ch11's last paragraph and figure 11.1's caption, ch12's first two bullets (the delta's cause, the
deleted 1 264, the classes), `guide/schemas/21-rom-partition.svg` and `20-residue-census.svg`
counts, and `design/analysis-toolchain.md` §10's EmuTOS paragraph if it repeats them. Witness:
the script's own output on the tip; `check-machine-vocabulary` 20 ok with its guide-citation row
still `0 unresolved`; the artifact unmoved (`git diff --exit-code roms/emutos-1.4/etos256uk-reversec`).

**B — name the pieces the source names**, in the order the facts are strongest:

- **B1 the three font glyph tables** (the worked fact in §1): each `d_` view → `u16
  fnt_st_<n>_dat_table[N] @ …` (N 576 / 1 024 / 2 048, the source `file:line` in the annotation
  the way `_off_6x6_table` carries `bios/fnt_off_6x6.c:14`) + its trailing `u8 d_…[2]`.
- **B2 `cli/cmdint.c`** (`help_*` arrays, lines 72–128): the 7 pointer-table views (352 B) and the
  printable pieces that equal the source literals; name them after the source arrays; the sitting
  records the declaration form it chose.
- **B3 whatever else Q2 finds with a fact**, then stop at the classes with no source fact — one
  line per class with its bytes in ch12 (the generated `.rsc` blocks; the unreached code; the 196
  unmatched runs). Name no byte there.

Witness per renamed piece: the piece census moves by exactly k pieces / Δ bytes;
`scripts/build-emutos-reversec.sh` twice → sha equal and `git diff --exit-code`; `compile --verify`
`equal: true`; and one row (a `check-reversec` section or an assertion in the census script) that
pins the piece's address, extent and `file:line` — the compare with the source array is the proof
the name is not self-confirming.

**C — the labels and the close.** Verify the count and the 0-at-`.sym` row; write the stance into
ch12; then either close #622 (rewrite this file as its closing state and name the next ticket) or,
if B leaves a residue that is a sitting of its own, file it with the census numbers — #622's
practice was to file #623/#624/#625 as follow-ons rather than hold the ticket.

**Conditions before B lands** (A is a python script + docs; its condition is the citations row):

- the artifact regenerated after the last generator edit; two rebuilds equal; `compile --verify`
  `equal: true`;
- every pin the artifact moves in the same commit series: `CheckEmutosReversible.cs`
  (project.json bytes/sha, gz bytes/sha, statements / tiers / functions / bytes), `README.md`,
  `src/TheST.Emulator/TheST.Emulator.csproj`'s comment, `design/analysis-toolchain.md`, the guide,
  the schema counts;
- `check-reversec`, `check-emutos-reversible`, `check-emutos-step`, `check-machine-vocabulary`
  (which carries the guide-citation row), `check-lowering-table`, `check-citations`,
  `check-st-calls`, `check-emutos-continuations.py`, `check-layers.sh` green;
  `src/TheST.Machine` untouched (`git diff --stat origin/main -- src/TheST.Machine` empty);
  `scripts/validate.sh` not run end to end — tooling-only ticket, say so in the record;
- no CFG seed change: the pointer-word scan is a measurement, not a licence to change coverage.

## 4. the bar to reproduce (on the tip)

| witness | expected |
|---|---|
| `cfg` on the ROM | coverage 177 948 / 1 262 / 82 934, 439 ranges, 1 287 functions, 0 jump tables; reasons 252 / 149 / 38 |
| `project.json` census | 54 521 / 54 171 / 1 283; code 177 918, data 84 226, unknown 82 962; 21 enums / 505 enumerators |
| piece census | 433 pieces, extent 84 226, 0 overlap, 0 gap; 17 named (2 343 B) + 416 `d_` views (81 883 B) |
| labels | 5 298 defined, 5 310 names, 0 at a `.sym` address |
| artifact | `project.json` 3 967 055 B `0eb003f2…`; `.gz` 835 158 B `f74034e6…`; rebuild twice identical |
| `compile --verify project.json` | `equal: true`, image 262 144 = 262 144 |
| `check-reversec` / `check-emutos-reversible` / `check-emutos-step` | 155 / 18 / 18 ok |
| `check-machine-vocabulary` / `check-lowering-table` / `check-citations` / `check-st-calls` | 20 / 17 / 15 / 48 ok |
| `check-machine-vocabulary`'s guide row | 14 guide files, 221 address tokens, 29 mentions, 0 unresolved |
| `python3 scripts/check-emutos-continuations.py` | PASS — 143 continuation heads, 2 shared `run_` tails |
| `scripts/check-layers.sh` | PASS |
| `git diff --stat origin/main -- src/TheST.Machine` | empty |

The bar for a landing with B is this table *after* the artifact moved, each moved number quoted
from its own run; the harness counts that grow with new rows (B's pinned piece rows) are quoted at
the commit that adds them.

## 5. traps

1. **`unknownBytes` is reachability, not "no declaration".** All 84 226 non-code bytes are declared
   (433 pieces); never write "82 962 bytes unknown to the recovery" as if they were undeclared.
2. **The 28-byte delta is the four `T`-spelled data symbols**, not the source map (measured both
   ways: `--src` does not move the decompile's number; `cfg` without those four rows reads 82 962).
3. **The guide's "1 264 named data" is `dataBytes − unknownBytes` across two instruments.** The
   named pieces are 17 / 2 343 B; the rest are 416 `d_` views.
4. **Two `dataBytes`**: `cfg`'s 1 262 is what the CFG found through operands (strings, jump
   tables); the project's 84 226 is the complement of code (named + `d_` views). Never quote one
   for the other.
5. **A view copies the manifest's bytes.** A wrong name compiles green and `compile --verify`
   stays equal; the witness is a second reading (the source array compare, a pinned row).
6. **`.sym` object markers** are rows named `<file>.o` at the object's start (157 `T`, 95 `B`, 3
   `D`; 160 in the image over 159 distinct objects). "Nearest preceding marker" is a rule the
   script states, not a link in the `.sym`; the `B` markers sit below the image (BSS) and must
   not be matched against image addresses.
7. **A pointer word inside unknown bytes is a candidate, not a fact**: 1 751 aligned in-image
   longwords in 113 ranges, 977 distinct targets, 27 at a range start. Do not seed from them in
   this ticket.
8. **A `d_` view can be longer than its source array**: 1 154 / 2 050 / 4 098 against 1 152 / 2 048
   / 4 096. Split into the typed array + a `d_` view for the tail; the compiler refuses overlapping
   placements, so the extent must be conserved exactly.
9. **`dat_table` is the static name in all three `bios/fnt_st_*.c`**; disambiguate by the object
   (`fnt_st_8x16_dat_table` or the project's convention), never by address order.
10. **Counting labels**: `L_[0-9A-F]{8}` over the statements text gives 5 310 distinct names but
    5 298 definitions — 12 names occur only inside `uses(...)` clauses. Count definitions.
11. **String matches are leads**: 196 of 587 runs match nothing in the 416-file source tree
    (generated, locale, compressed); a first-match file is not a fact. Take the longest unique
    run, a 6-character floor, and compare the whole literal.
12. **`check-citations`'s 15 ok are the harness's fixture rows**, not the EmuTOS guide: the guide's
    citations are `check-machine-vocabulary`'s row (14 guide files, 221 address tokens, 29
    mentions, 0 unresolved). A backticked lowercase identifier with `_` in the guide must exist in
    the project's text; bare backticked `d_…` / `sub_…` fail; SVG files are not scanned, figure
    captions are.
13. **Regenerate with the merged generator** and move every pin together (`CheckEmutosReversible.cs`,
    README, the csproj comment, the design, ch11/ch12, schemas 20/21/22); `scripts/build-emutos-reversec.sh`
    needs the Debug `analysis-cli`; hash both files before and after a second run.
14. **Don't touch `src/TheST.Machine`** (tooling-only ticket); no `validate.sh` end to end.

## 6. reading list

- Issues **#622** (item 5), **#623**, **#624**, **#625**, **#636** (the four doors' closing briefs);
  the record `docs/handoffs/the-st-622-after-emutos-residue.md`.
- `design/analysis-toolchain.md` §10's EmuTOS paragraph (`derived`), §5.1–5.2 (the contract, views
  vs spelled initialisers), §9's `check-emutos-reversible` row.
- `roms/emutos-1.4/etos256uk-reversec/guide/11-memory-map.md` (the ROM image table, fig 11.1) and
  `12-open-questions.md` ("What is not settled", "What would close the gaps");
  `guide/schemas/20-residue-census.svg`, `21-rom-partition.svg`, `22-source-pipeline.svg`;
  `roms/emutos-1.4/etos256uk-reversec/README.md` (pins).
- `src/TheST.Emulator/Analysis/Cli.cs` (`CfgVerb`, `BuildCfg`), `Analysis/Disassembly/ControlFlow.cs`
  (`UnknownRanges`, the three reasons), `Analysis/ReverseC/Decompiler.cs` `DecompileRom` +
  `EmutosRomData.cs` (`IsDataSymbol`), `Analysis/ReverseC/Decompiler.V2.cs` (`BuildProjectV2`, the
  data pieces), `Analysis/ReverseC/Compiler.cs` (`ViewPiece` — a view copies the original image).
- `scripts/check-emutos-continuations.py` (the standalone census pattern),
  `scripts/derive-emutos-source.py` (`parse_lineavars`, the source-reading patterns),
  `scripts/build-emutos-reversec.sh`, `tools/validation-harness/CheckEmutosReversible.cs`,
  `CheckMachineVocabulary.cs` (the guide-citation row), `CheckReverseC.cs` (section 13).
- `roms/emutos-1.4/src/bios/fnt_st_{6x6,8x8,8x16}.c` (`dat_table[]`), `include/fonthdr.h` (the
  `FontHead` pointers), `cli/cmdint.c:72–128` (`help_*[]`), `desk/desktop.rsc`, `desk/icon.rsc`,
  `aes/gem.rsc`, `roms/emutos-1.4/etos256uk.sym` (object markers), `etos256uk.src`.
- Neighbouring open tickets without briefs: **#475** (this repo's book), **#595**, **#612**,
  **#616**, **#620** (Reverse C notation).
