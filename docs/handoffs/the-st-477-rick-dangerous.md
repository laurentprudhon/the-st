# #477 — Rick Dangerous: the first full title — sitting 1: the unpack, the process kernel, the missing-tooling filings

> **Brief for a fresh session — the campaign's first sitting.** Written 2026-12-20 on `origin/main`
> **`c2602eb1`** (the #472 ruling commit; sources identical to `30a2405d`). Ticket **#477** is the
> campaign ticket (a set of sittings: the goal is the repeatable process itself); its map and
> deliverables are in the ticket body. Sources of record: the S6 end-to-end record at
> `/opt/data/the-st-analysis/rick-dangerous/analysis/report.md` (#431), the toolchain design
> `design/analysis-toolchain.md`, and the probe/trace-diff design `design/machine-debugging.md`
> (#472). The numbers below were re-taken on `c2602eb1` in a throwaway worktree on 2026-12-20.
>
> **This sitting takes slice S1 only** (§2): A1–A4 in §3. Slices S2–S7 are named for the next
> tickets; the sitting that lands a slice files the next ticket and its brief, and writes down what
> it learned — the process is the deliverable.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-477; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 477-rick-dangerous /opt/data/the-st-wt/477-rick-dangerous origin/main
cd /opt/data/the-st-wt/477-rick-dangerous
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-volume check-disasm check-reversec check-st-calls check-assets check-probe check-trace-diff; do
  printf '%-18s %s ok\n' "$c" "$($H $c | grep -c '^  ok  ')"
done
```

Expected readings (trailing numbers are the counts):

```
check-volume       64 ok
check-disasm       50 ok
check-reversec     102 ok
check-st-calls     48 ok
check-assets       54 ok
check-probe        42 ok
check-trace-diff   18 ok
```

`check-input-map` (26) boots EmuTOS and takes minutes — not a quick reading. `check-probe` is ~25 s;
the rest are each under a second.

**The rules this ticket runs on:**

- **Analysis and instrumentation only.** `src/TheST.Machine` stays untouched in every sitting of
  #477 (`git diff --stat <base> HEAD -- src/TheST.Machine` empty). A machine defect found on the
  way is its own ticket, never fixed here.
- **The owner's images and the derived game code never enter `the-st`.** The project lives outside
  the repository (`/opt/data/the-st-analysis/rick-dangerous/` is the existing home; its `disks/`
  holds the copied image). `the-st` carries the tooling, the process, the records and the briefs.
- **No circumvention.** The second image's copy protection (Rob Northen Copylock) is recorded as a
  fact, never defeated. Running the title's own depacker on the title's own payload is the title's
  own code path — allowed, and required here.
- **The process is the deliverable.** Every sitting updates the process doc and the skill with what
  it measured, and files/fixes the missing tooling it hit (`design/game-revival.md`,
  `.hermes/skills/the-st-game-revival/`).

## 1. What the tree hands you (measured on `c2602eb1`)

**Two Rick Dangerous images are in the owner's spool** (`/opt/data/the-st/store/spool.json`):

| image | facts |
|---|---|
| `05a43357dff2f9ab.st` — **the target** ("Rick Dangerous (1989)(Core Design - Firebird)[cr Medway Boys][t].st") | sha256 `05a43357dff2f9ab5479733ca9ba17f1a2a753309d828c4de1f8ddb21550f580`, 368 640 B, `.st` 80×1×9×512; BPB agrees; boot checksum `$6EB0`, not bootable (TOS mounts and runs `AUTO/RICK.PRG`); 0 diagnostics, 0 flags; 4 files: `AUTO/RICK.PRG` 198 B, `RICK.PRG` 198 B (same bytes, sha256 `ab932481…`), `RICK.DAT` 99 762 B, `RUN.S` 463 B (the loader's own assembler source); boots to the desktop and the cracktro on the emulator (#431) |
| `79c2d1d15e908ed2.stx` — the original (Firebird UK/FR) | 943 464 B, `.stx` 83×1×10, track length 6 233; boot checksum `$1234` bootable, boot sector carries "Protection (C)1989 Rob Northen Computing…"; `survey` reports a non-parsing volume: BPB field values absurd (`totalSectors32` 4042319688, `mediaDescriptor` 0, `volumeId` 3948288, `driveNumber` 63), FAT copy 2 differs from copy 1 at byte 3, 59 garbage root entries / 40 volume-label entries, 80 diagnostics, label `\x07NMX?G?\x00|&9`; `boot --floppy …stx --frames 800` never reaches the desktop (pc `$E13CA2` in the ROM FDC wait, 30 disk commands, fdc track 54, 28 interrupts, 0 dropouts, 5.8 s) |

**`RICK.DAT`** — sha256 `f5d3676b5a8ce71d76745446f7ed73082241d91ee315245de2fac39793c080da`, GEMDOS PRG
magic `60 1A`, `absflag $FFFF`, text 99 730 B, data 0, symbols 0, no relocation stream (the 4-byte
`00000000`); **packed**: loaded at `$015BD4` in the #431 phase map (phase 5's DMA destination);
`decompile RICK.DAT --base 0x15BD4` reaches only **552 code bytes, 4 functions (entries
`0x015BF0`, `0x015D56`, `0x015E0A`, `0x015E16`), 177 instructions** and leaves
`0x015E30..0x02E186` (99 158 B) as "decodes but is not reached from the entry or a seed" — the game
is inside the compressed payload. The startup at `0x015BF0` copies `0x31` bytes from `0x015D3E` to
`screenBase + $7F00` (`a2 = a5 = Physbase() + $7F00`), fixes up the base page, loads `a1/a4/a6/d2`
and does `jmp (a5)` at `0x015D3C` — the RAM stub runs at `$0FFFF00` on the `$0F8000` screen base.
The four decompiled functions include bit-unpackers (`roxr.l`/`roxr`/`eor`/`lsr`/`roxl` at
`0x015E0A` and `0x015E16`) and palette/save helpers.

**Tooling present** (`tools/analysis-cli/bin/Release/net11.0/analysis-cli`): `survey files extract
prg disasm cfg decompile compile assets keys run session library probe trace-diff`; `init <dir>`
takes `--prg <file>` or `--rom <file> --base <addr>` only; `decompile <prg|rom>`; the reversible-C
round trip is 33/33 equal on the real-PRG sweep including `RICK.DAT` as a file (#460 — its unknown
bytes are data and pass through); the replay probe (`probe`, #472) writes full 1 MiB `ram-F.bin`
dumps (`--ram-at F`); `scripts/hatari-oracle.py` and `trace-diff` exist for oracle diffs.

**Tooling missing today** (what the campaign's slices will land; each needs its own ticket):

- no FAT12 **volume writer** — `Volume` is read-only (`Open`, `Report`, `Files`; `extract` copies
  out only); no way to put a rebuilt file's bytes back into the volume's cluster chain;
- no **`.st` raw encoder** — `MsaWriter.Encode` and `StxWriter.Encode` exist, `StReader` has no
  writer;
- no **`rebuild` verb** to take a project + original image, replace the files, re-encode the
  container and report the rebuilt image's sha256 against the original's;
- no **unpacked-image project kind** — `init`/`decompile` take `prg|rom` only; an unpacked RAM image
  has no PRG header (a synthetic wrapper around it, or an image kind, is the session's call);
- no **packer/depacker instrument** for the `RICK.DAT` format — this sitting writes it down;
- the **process** is one record (`/opt/data/the-st-analysis/rick-dangerous/analysis/report.md`),
  not a design doc or a skill.

`/opt/data/the-st-analysis/rick-dangerous/` holds the #431 S6 project: `project/` (`project.json`,
`decl/{machine.h,declarations.c}`, `src/statements.c`, `assets/`, `analysis/`, `skills/`, `verify` —
`RICK.PRG` decompiled, named, `verify` equal) and `analysis/` (`report.md`, `verify.json`,
`session.json`, `session-lint.json`, `analysis-*.json`, `keys.json`, `assets-screen.json`,
`RUN.S`). `work/05a43357dff2f9ab/` holds the extracted files.

## 2. The campaign map (the deliverables are the ticket body's D1–D6)

One sitting takes one slice; each slice ends with its witness, the process/skill update, the record,
and the next ticket + brief filed and claimed (`gh issue edit <n> --add-assignee @me`).

| slice | the ask | witness |
|---|---|---|
| **S1 (this sitting)** | the unpack and the process kernel: A1–A4 in §3 | unpacked game image (base, range, sha256) + `compile --verify` equal on it; `design/game-revival.md` + `.hermes/skills/the-st-game-revival/` seeded; the missing-tooling tickets filed |
| S2 | the game's reversible-C project(s): the decompiled title named with evidence (session store `session --lint` clean at scale), every function equal under `compile --verify`; the naming workflow written down | project(s) at scale: functions/statements verified equal, lint clean, the naming rules in the skill |
| S3 | the assets: screens, sprites/tiles, palettes, sounds/music extracted and round-tripped; the format documented | each asset PNG/SND round trip identical; the decode documented with its addresses |
| S4 | the inputs: the key map resolved against the live machine and the game's own read sites | `keys` on the rebuilt title; each control attributed to its reading PC |
| S5 | the rebuild — the missing tooling: FAT12 volume writer, `.st` encoder, `rebuild` verb, harness `check-rebuild` rows, `validate.sh` row; then **rebuilt PRG bytes equal original files** and **rebuilt disk image sha256 equal to `05a43357…f580`** | the image hash equals the original's; the rebuilt disk boots the title in the machine with the same boot/probe witness as the original |
| S6 | the guide — a full documentation of how the game works: mechanics, level/entity formats, engine loops, interrupts/sound, screen flow, scoring/timer, controls, cited into the reversible C | the document reviewed against the code: every claim names its function or address |
| S7 | the campaign screen: re-read the skill/design against what the sessions actually did; close #477 | the process doc and skill match the landed tooling and its evidence |

The order S2–S6 may shift as the tree dictates; the witness column does not.

## 3. This sitting's asks (A1–A4, cheap first)

### A1 — the two-image disposition (≈15 min)

Confirm the target (`05a43357dff2f9ab.st`) and record the `.stx`'s measured state (§1). Resolve
the `.stx` question: is its garbage volume the protection (the copylock's boot sector carries those
BPB bytes / scrambles tracks), or the `Volume` reader flattening a 10-sector/6 233-byte STX track
map wrongly? Approach: compare the STX's track descriptors (sector counts, IDs, track length) with
what `Volume` reads; probe one directory sector by hand through the media (`StxReader` /
`DiskMedia`); check whether the boot sector's own top-level ST fields look like the copylock's
encrypted/patched bytes vs a systematic off-by-track map. **Witness:** one paragraph with the
commands and the measured answer in the process doc's `formats.md` (or the project's `analysis/`);
if it is a `Volume`/STX defect, file the ticket with the evidence instead of fixing the-st here.

### A2 — the unpack (the core)

1. **Snapshot the unpacked game from RAM.** The probe dumps a whole 1 MiB RAM image at the end of a
   frame (`--ram-at F` → `ram-F.bin`, 1 048 576 B):

   ```sh
   CLI=tools/analysis-cli/bin/Release/net11.0/analysis-cli
   $CLI probe --rom roms/emutos-1.4/etos256uk.img \
        --floppy /opt/data/the-st/store/05a43357dff2f9ab.st \
        --frames 1600 --ram-at 1600 --no-digest --dir out/ram1600
   ```

   (#431: the screen is blank at frame 800, painted by frame 1 600, stable to 5 000.) Search the
   dump for the unpacked payload: the stub runs from `$0FFFF00`, the file's bytes sat at `$015BD4`
   (base-page region), the cracktro strings ("THE MEDWAY BOYS", "RICK DANGEROUS+", "Press 'T' for
   Trainer") are in the payload — find where the 99 762-byte compressed blob becomes the game
   (compare with `RICK.DAT`'s bytes, follow the depacker's destination writes, look for the
   decompressed size/header). Take several frames if needed (`--ram-at 1600,2000,2600`) to see the
   unpack's progress and its end.
2. **Reverse the stub and the depacker.** `disasm` the bytes at `0x015D3E` (49 bytes: the copy
   source) and read the four decompiled functions at base `0x15BD4`; the RAM copy at `$0FFFF00` is
   the ground truth of what runs (position-fixed, different address). Re-implement the depacker in
   a scratch Python script and confirm it turns `RICK.DAT`'s payload into the RAM image byte-for-byte
   (or confirm which run-time state it needs). Write the format down: stream layout, bit order,
   block/literal encoding, end marker, output base and length.
3. **Decompile the unpacked image.** Wrap the unpacked bytes as a reversible-C input (a synthetic
   PRG with `absflag $FFFF` + the right `loadBase`, or a small `init`/`decompile` extension — the
   session settles and records the shape) and run `decompile --base <true base>` then
   `compile --verify`. **Witness:** the unpacked image's load base, address range and sha256
   recorded; the depacker format documented; the decompile census (functions, instructions,
   codeBytes of totalBytes, unknown ranges with their reasons) and `compile --verify` `equal: true`;
   the cracktro/trainer strings located in the image or its data.

If the RAM snapshot is ambiguous, the stub re-implementation is the fallback (not a second sitting).

### A3 — the process kernel

Create, in the-st:

- `design/game-revival.md` — the repeatable pipeline measured so far: intake (owner's image in the
  spool, copy into the project's `disks/`, never commit) → survey → layout → unpack → decompile →
  project/init → naming with evidence → `compile --verify` → assets → inputs → rebuild PRG →
  rewrite the disk image → verify the image → the guide; each step with its command, its witness
  and the formats it pins; the missing-tooling register.
- `.hermes/skills/the-st-game-revival/` — `SKILL.md` + references (`process.md`, `formats.md` — the
  packer format and the disk formats, `tooling-gaps.md`, `witnesses.md`), the README table row in
  `.hermes/skills/README.md`, and the profile copy at `/opt/data/skills/the-st-game-revival/`
  (refresh per `.hermes/skills/README.md`).
- Seed both with what is *measured* here (the §1 facts, A1/A2 results, the traps in §5), not plans.

**Witness:** the files exist with commands and numbers; `git show --stat HEAD` names them; the
README row and the profile copy agree.

### A4 — the filings

1. **Ticket: the disk writer and the rebuild verb** — FAT12 volume writer (replace a file's bytes
   in place on its cluster chain; same-size replaces the chain's sectors; a size change is the
   session's design), `.st` raw encoder (beside `MsaWriter`/`StxWriter`), the `analysis-cli` verb
   (suggested `rebuild`), a harness check with literal fixtures and a `validate.sh` row; witness:
   rebuilt PRG bytes equal, rebuilt image sha256 equals `05a43357…f580`. Body carries the measured
   state (there is no writer today; the read-only members) and the S5 slice.
2. **Ticket: the unpacked-image project kind** — only if S1 needs it (`init`/`decompile` take
   `prg|rom`; no image kind). Body quotes the shape S1 settled and the `RICK.DAT` evidence.
3. **The next sitting's ticket and its brief** — S2 (the reversible-C project at scale) with its
   own header/§0/table/bar, naming what S1 landed; claim every new ticket with
   `gh issue edit <n> --add-assignee @me` in the same turn.

**Witness:** the issue numbers and titles quoted in the record; the next brief committed on main
beside this one (one file per ticket, no second slug).

## 4. The bar to reproduce

- `src/TheST.Machine` untouched: `git diff --stat <base> HEAD -- src/TheST.Machine` empty; if only
  docs and the skill land, the compiled-source tree sha256 (`git ls-tree -r HEAD -- src tools tests
  '*.sln' | sha256sum`) equals `c2602eb1`'s.
- If code lands in the-st (a check row, the process doc only — S1 should not need code): both
  builds 0/0 and the harness project's own build 0/0, `scripts/check-layers.sh` PASS (16 `   ok`),
  the affected checks green with their counts, `scripts/validate.sh` PASS with a stamp taken on the
  clean committed tree (`TMPDIR` own; no sibling harness running; G8 is the box's reading — quote
  the series and the parent alone like `docs/handoffs/the-st-472-after-machine-debugging-workbench.md`,
  and nothing is re-run until green).
- The machine's readings are unmoved against the header sha: `boot --frames 1400` colour
  `654642d0… / 7288a4c4…` desktop 1124, mono `309aa22f… / 3ce6c8c7…` desktop 894, wake chains
  `8b1fabdb…` (29 457 wakes) / `7cc4be79…` (4 838 wakes), corpus 317 500 / 317 500 — **no bless is
  owed** (analysis only).
- The project side lives outside the repository: extend `/opt/data/the-st-analysis/rick-dangerous/`
  (or a new directory the owner names) — `disks/`, the unpacked image, the decompiled C, the
  analysis JSONs and the report stay out of the-st.
- Record: `docs/handoffs/the-st-477-after-s1-the-unpack.md` (one docs commit) with the witnesses
  table, the byte-for-byte unpack proof, what was filed, and the traps that were real.

## 5. Traps

1. **The 552 code bytes are the loader, not the game.** `decompile`'s closure ends at `jmp (a5)`
   (`0x015D3C`); the 99 158 unknown bytes are the compressed payload and no cfg flag reaches into
   it. Unpack first (RAM dump or stub re-implementation).
2. **The load base is a reading, not a constant.** The #431 phase map puts `RICK.DAT` at `$015BD4`
   (phase 5 DMA destination) and `AUTO/RICK.PRG` at `$0159D4` (phase 3), but the map accounts for
   193 of `RICK.DAT`'s 195 sectors, and the code at `0x15BF0` is PC-relative — a `--base` off by
   `$200` decompiles plausibly and moves every address. Settle it from the dump (where the bytes
   actually are) before quoting absolute addresses. `absflag $FFFF` means stored values are
   absolute; the real run's base is the one the machine used.
3. **The 49-byte stub runs at `$0FFFF00`, not at `0x015D3E`.** It is copied to `Physbase()+$7F00`
   and jumped to; its in-place disassembly is the *copy source* (`pc`-relative operands in the
   listing are misleading once relocated). Read the RAM copy in `ram-F.bin` for the truth.
4. **`--ram-at F` dumps the end of frame F.** One frame may be mid-unpack; take 2–3 frames and
   compare. The probe writes `ram-F.bin` under `--dir`, and its stdout is one JSON object.
5. **The `.stx` is not the target.** Its volume does not parse and its boot never reaches the
   desktop in 800 frames — 15 minutes to record and disposition (A1), not a sitting. Protection is
   documented, never bypassed.
6. **Owner images and derived code never enter `the-st`.** `disks/` belongs to the project
   directory outside; `the-st` carries the tooling, the process and the documents.
7. **`init`/`decompile` take `prg|rom` only.** An unpacked RAM image needs a synthetic PRG wrapper
   (`absflag $FFFF`, header text size = image length, `loadBase` = its runtime base) or a small
   `init`/`decompile` extension; whichever you choose, record it as a deviation and a trap.
8. **RICK.DAT round-trips today as a PRG (#460, 33/33).** If `compile --verify` fails on the file
   itself, the compiler broke; the packed payload is not a decompiler defect.
9. **The quick readings are cheap on purpose.** `check-input-map` boots the machine (minutes);
   `check-probe` ~25 s; the other six are sub-second. Do not run the full gate unless code lands.
10. **Keep the counts from the check's own run** (`grep -c '^  ok  '`), never arithmetic on rows;
    `grep -c` exits 1 on zero — separate it from `&&` chains.

## 6. Reading list

- **#431** — `docs/handoffs/the-st-431-after-agent-kit.md` (the S6 end-to-end table) and
  `/opt/data/the-st-analysis/rick-dangerous/analysis/report.md` (all eight steps, the phase map,
  the `RICK.PRG` project and its verify).
- **#425** — the analysis build map (`V1 build map — the analysis toolchain`), for the S1–S9
  vocabulary and what each slice owns.
- **#428, #429** — the volume/program slice (`check-volume`, `check-disasm`) and the reversible-C
  language/compiler/round trip (`design/analysis-toolchain.md` §5–§6).
- **#430** — assets and inputs (`design/analysis-toolchain.md` §4.2, `assets`/`keys` verbs).
- **#442, #443, #460, #461** — the TOS/register catalogue, the tier-3 sugars, the real-PRG sweep
  (33/33; the absflag `00000000` relocation stream `RICK.DAT` carries) and the catalogue gaps.
- **#472** — `design/machine-debugging.md` §4 (probe/trace-diff/oracle formats),
  `.hermes/skills/the-st-machine-debugging/` (probe usage, neutrality, traps), and the
  `docs/handoffs/the-st-472-after-machine-debugging-workbench.md` record (the G8 host-reading
  precedent).
- **Skills**: `.hermes/skills/the-st-disk-analysis/` (`SKILL.md` + `references/naming-with-evidence.md`,
  `recipes.md`), `.hermes/skills/the-st-analysis-toolchain/` (boundaries, envelopes, `--out`).
- **Design**: `design/analysis-toolchain.md` §1.4 (address classes), §7 (the eight steps), §7.1
  (verbs), §7.3 (project shape), §9 (checks), §10–§11 (what is open, the landed readings).
