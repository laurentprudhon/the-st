# #348 — the table-driven bus-boundary suite: every IO address, its width, its lane — the brief

**Session** 2026-12-15, written after #340's merge and its follow-up repair (`main` at `ee9e126`).
Host the laptop (12th Gen Intel i7-12700H × 20). Number in this file was re-taken on `origin/main` at
`ee9e126` (`git log --oneline -1` after the fetch is the authority; `ee9e126` is the #340 follow-up that kept
#339's `$FF8207/$FF8209` route after the merge). Record of #340:
`docs/handoffs/the-st-340-after-the-oracle-sweep.md` (§2.3 the open divergences, §4 polled-status table, §8 the
law now in code/design, §9 shape gate).

**In it:** #348 — the one **table-driven bus-boundary suite** over the whole I/O page, the two-layer structural
invariants and the divergence registry as data. **Named, not in it:** #341 (video base/counter roles), #349 (the
separate polled-status suite), #350 (the five owner rulings from the #340 record §2.3), #342–#344 (STX fidelity), #331–#335
and the corpus. **Do not decide #350's five disagreements inside this ticket**: rows assert the current design law
and name the divergence until the owner rules.

## 0. The one thing first — copy-paste, one block, env inside it

```bash
cd /opt/data/the-st && git fetch -q origin main && git log --oneline -1
git worktree add -b 348-bus-boundary-suite /opt/data/the-st-wt/348-bus-boundary-suite origin/main
cd /opt/data/the-st-wt/348-bus-boundary-suite
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh                      # fetched, never tracked
cp -a /opt/data/the-st/roms/. roms/                    # every boot and trace row needs the ROM + .sym
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 TMPDIR=/opt/data/cache/scratch-348
mkdir -p "$TMPDIR"
dotnet build tools/validation-harness -c Debug
H=tools/validation-harness/bin/Debug/net11.0/validation-harness.dll

dotnet $H check-io-widths | tail -1    # io-widths PASS — 9 named divergence(s), the table and the bus rows agree with the oracles
dotnet $H check-scu-registers | tail -1 # scu-registers PASS — the block's nets, and no counted gap left
dotnet $H check-bus | tail -1          # bus PASS
dotnet $H check-ste-identity | tail -1 # ste-identity PASS — $FF8901 answers and $FF8941 faults, so `has_microwire` is 1 and TOS opens the LMC1992 itself; the eleven bytes with a read net answer — and `$FF8900`'s word with them — and every byte of $FF8900-$FF89FF outside those spans is a bus error
```

The two oracles live in the shared tree (read them there; never copy them into a worktree):

```bash
ls /opt/data/the-st/hatari/src/ioMem.c /opt/data/the-st/hatari/src/ioMemTabST.c \
   /opt/data/the-st/hatari/src/ioMemTabSTE.c \
   /opt/data/the-st/steemsse-V4.2.0_R10/steem/headers/device_map.h \
   /opt/data/the-st/steemsse-V4.2.0_R10/steem/ior.cpp /opt/data/the-st/steemsse-V4.2.0_R10/steem/iow.cpp
```

## 1. The next ticket — #348, and the alternative

**#348** — <https://github.com/laurentprudhon/the-st/issues/348>. One table-driven suite, one new check (extend
`check-io-widths` or add a sibling beside it — see §3), graded through the CPU bus. **Parallel alternative if the
owner prefers a smaller first slice:** #349 (the polled-status suite, §4 of the record), which uses the same
`Machine` benches and can run in another worktree; the two suites share `BusDriver.cs`/`BusBench` and do not edit
the same check file if both land, so pick #348 first when the goal is address coverage.

## 2. What the tree hands you

- `tools/validation-harness/io-widths-oracles.tsv` — **463 rows**: 140 `hatari-st`, 193 `hatari-ste`, 130 `steem`,
  with columns `source, address, width, span, read_handler, write_handler, line`. Header comment names the files;
  Hatari widths histogram is 224 `SIZE_BYTE`, 95 `SIZE_WORD`, 4 `SIZE_LONG`, 10 `void` spans. `check-io-widths`
  already asserts those counts and the canonical blitter/MFP/FDC/sound/Shifter/Steem rows — keep those assertions.
- `tools/validation-harness/IoWidthChecks.cs` — the existing suite: sections 1 the table provenance, 2 the
  blitter pair (known-correct encoding proof), 3 MFP word lane, 4 video counter pair, 5 SCU block word lanes, 6
  Shifter pairs, 7 PSG pair, 8 ACIA pair, 9 `TheNamedDivergences()` (9 `note`s printed; no failures). It is
  `internal static` and registered in `Program.cs:143` (`case "check-io-widths":` Debug only) and
  `scripts/validate.sh:387`; it currently reports **24 `ok`, 0 FAIL, 9 `note`** on `ee9e126`.
- `src/TheST.Machine/Chips/SystemControlUnit.cs` — the bus law comment before `PerformBusCycle` (the cycle
  mapping, low-lane normalization, two-layer warning, oracle line index), then `Access`/`AccessIo`/
  `AccessShifterOrDma`/`AccessSoundChannel`/`LaneByte` and the address branches: `$FF8A00–3F` blitter,
  `$FFFA00–3F` MFP, `$FFFC00–07` ACIA, `$FF8000–823F` video/SCU block (word lanes first, then the switch),
  `$FF8260–65` Shifter pairs, `$FF8240–5F` palette, `$FF8604–0E` U300/DMA window + `$FF8609/0B/0D` counter,
  `$FF8800–FF` PSG, `$FF8900–89FF` sound page, `$FF9200–9222` ports, `$FF9000`/`$FFFC21–3F` etc. The `$FF8604/06`
  and sound blocks are the ones #340's rows do **not** yet cover.
- `src/TheST.Machine/Chips/SystemControlUnit.Surface.cs` — layer 1: `HasReadNet`/`HasWriteNet` (19 read-net bytes:
  9 in `$FF8000–$FF8265` + 10 in the sound channel), `NoReadImage = 0xFF`, `ReadRegister`/`WriteRegister`/`HeldAt`.
  `SystemControlUnit.cs`'s comment and `design/system-control-unit.md` **§18** are the written law; the skill
  copy is `the-st-virtual-chips/references/io-byte-lanes.md` (the two-layer rule and oracle lines).
- `tools/validation-harness/RegisterChecks.cs` — `TheBusPath()` (#339) drives the 17 writable block/sound read
  nets through `BusBench` and the video counter pair in its own bench; `TheBusPath` was repaired in `ee9e126` to
  stage `$FF820A` with `bytes: true`. It is a **subset** of read nets, not the full-width suite: build on its
  rows, do not duplicate its 19 read-net checks blindly.
- `tools/validation-harness/RegisterChecks.cs` (check-scu-registers), `IoWidthChecks.cs` (check-io-widths, the new
  file from #340), `CheckBus.cs`, `SteIdentityChecks.cs`, `CheckControllers.cs`, `CheckDisk.cs`, `CheckFdc.cs`,
  `SoundChecks.cs`, `CheckVideo.cs`, `CheckPalette.cs` — existing semantic/check rows; the suite must not clone
  these.
- `tools/validation-harness/BusDriver.cs` — `WorkloadDriver.Step` and `Byte` default note: **a word step is not a
  byte store** (an even byte register needs `Byte: true`; odd addresses auto-select byte; a word step takes the
  high byte for the even lane and low for the odd). `CheckIoWidths.cs` uses `BusBench`; `RegisterChecks.cs`'s
  `TheBusPath` is the byte-step example. Debug-only types are under `#if DEBUG`.

## 3. The ticket's asks — separable slices, in order

1. **The structural two-layer census (no behaviour change).** Add a check that enumerates every `HasReadNet`/
   `HasWriteNet` address from layer 1 and asserts each has a layer-2 route in `AccessIo`/`AccessSoundChannel`/
   `AccessShifterOrDma`/etc.; enumerate every oracle-table address (byte ranges/spans expanded) and assert the
   SCU's classification (answer vs bus fault vs ignored write vs documented model slot) is recorded exactly once
   in the data registry. Use the data registry's own definitions; do not hand-copy the address list into the check.
   Prove it can red first: delete one `case`/route temporarily (or use a synthetic missing address in the data
   table) and quote the failure; restore.
2. **The divergence registry as data.** Move `TheNamedDivergences()`' 9 comment-notes into
   `tools/validation-harness/io-widths-divergences.tsv` (or `.json`) with one row per disagreement: address set,
   our law, oracle source/line, and pointer (`#341` / `#350` / design section). The check asserts **derived set ==
   recorded set** and a pinned count (9 on `ee9e126`), so deleting a note or adding an unrecorded disagreement
   fails. The five open rulings of the #340 record §2.3 are rows in this file pointing at **#350**; the suite asserts the
   current law and names them until the owner rules. The two-layer rule says a fact a check's comment carries
   belongs in data.
3. **Table-driven bus rows for the remaining blocks** (each through `Machine`, not a chip method):
   - **FDC/DMA `$FF8604–$FF860E`** — word registers `$FF8604`/`$FF8606` + A1 aliases `08/0A/0C/0E`, byte
     counter `$FF8609/0B/0D`; byte/word/dropped-write/fault expectations from `ioMemTabST/STE.c:74–75,126–127`
     and the table; assert the known U300 byte-access divergence as a registry row (do not change it, #350).
   - **Sound/Microwire `$FF8900–$FF89FF`** — `$FF8900` SIZE_WORD and `$FF8901` byte, frame base/top bytes,
     counter triple read-only bytes, `$FF8920/21` SAMPMOD, `$FF8922/24` Microwire words; also every byte of the
     page outside the eleven read nets must fault a **read** and answer/ignore a store per the existing
     `check-ste-identity` law; word lanes through the page where Hatari/Steem declare them.
   - **Controllers/ports `$FF9200–$FF9222`** — `$FF9200/02` word-only (byte refused per design/input-path;
     `check-controllers` and Hatari `joy.c`), pad bytes `$FF9211/13/15/17`, pen bytes `$FF9220/22`; assert our
     empty-port answer/idle and named oracle gaps from the table.
   - **Palette/Shifter `$FF8240–$FF8265`** — palette words byte/word lane behavior, Shifter pairs (existing rows);
     include `$FF8260`/`61` mask and palette read-back as **recorded divergences** pointing at #350, not fixes.
   - **Absent devices/edges** — `$FF9000` void, `$FFFA30–3F` MFP mirror, `$FFFC21–3F` absent RTC, SCC
     `$FF8C81/83/85/87` (MegaSTE/TT only): assert our fault/idle/mirror law and the registry entry for each
     oracle difference; do not see them as a reason to change a chip.
   - **Long cycles** — where a long is two word cycles (`ReadLongAsync`/`WriteLongAsync` high word first), a
     row or two proves the suite covers the pair and not a 32-bit single access; do not invent a long bus size.
4. **Wire it once.** Keep the Program/validate registration to the one check (or add one new check line if you
   split files); update the `validate.sh` summary line if counts/notes change; state the new count in the commit
   message and the record. The gate runs the suite on `ee9e126` + your commits; no product change is expected.

Each slice's witness: the existing suites' green summary lines in §0, the pre-fix red proof on the parent or an
ablated route, the `Machine` bus answers in the new rows, and the bar in §4.

## 4. The bar to reproduce

`origin/main` at `ee9e126`: colour `6ab59f69… / ba2b2d98…`, desktop 864, `38 154.8` pops; mono
`a7714bb5… / 1fd9b6fd…`, desktop 929, `41 216.5` pops (read `scripts/cpu-shape-check.sh`'s `EXPECT_*` on the tip
before quoting; those constants are the authority). A harness-only ticket **passes by not moving the machine**:
the pair, desktop frame and corpus stay identical against `ee9e126`; `check-io-widths` stays 24 ok/9 notes until
your new rows are added, then quote the actual printed count. Run `scripts/validate.sh` with your ticket's
`TMPDIR`; run `scripts/cpu-shape-check.sh ee9e126` only if the owner asks for the shape gate on the merged tree
(the folds/corpus/interface rows must pass; G8 may be the ambient host reading — quote both sides, never assume).

## 5. Traps

1. **Byte steps are not word steps.** `WorkloadDriver.Step.Byte` defaults to false: stage every even-address
   byte register (`$FF820A`, `$FF8800/02`, `$FF8260/62/64`, `$FFFC00/04`, sound `…01/03/05/07/0F/11/13`, ports
   even byte registers) with `bytes: true`. Odd addresses auto-select byte. `$FF8604/06` are word registers in
   the oracle table; a byte step there is the #350 divergence, not a word.
2. **Never grade the chip's contract as the bus.** `HasReadNet`/`ReadRegister`/`Register(...)` cannot see width
   or lane and cannot see a missing route. Every new assertion crosses `Machine`; `check-scu-registers` stays
   the layer-1 row.
3. **The oracle is a case, the die study is the law.** Where they disagree (U300 byte access, STE `VoidRead_00`
   holes, PSG `$FF8802`, `$FF8260` mask, palette 12-bit, odd PSG/ACIA mirrors, `$FF9000`/RTC gaps) the row holds
   our law and registers the divergence; do not quietly "fix" an oracle disagreement in this ticket.
4. **The merged tree already has a duplicated-case scar.** #339 added `$FF8207/$FF8209` inside the grouped
   `$FF8201..0F` case; #340 added separate cases; `ee9e126` dropped #340's duplicate. Do not re-add a separate
   case for those two; a word cycle in `$FF8000–$FF823F` is handled by `AccessShifterOrDma`'s early
   `size != 0` block before the switch (its `LaneByte` split is #340's law).
5. **The data file is the authority, not a comment.** Move the divergence notes and the per-block width
   expectations into data; assert derived == recorded and pin the count. A hard-coded `if address in [...]`
   list in C# goes stale the moment a register is added.
6. **Do not touch `scripts/validate.sh` while a gate is running**, and build Release for any gate; keep
   `#if DEBUG` around `BusBench`/`WorkloadDriver` checks so Release compiles.
7. **Do not reuse #350's five decisions.** Read #350's table and the #340 record §2.3 first; if the owner has
   ruled by the time you start, turn that ruling into a red-first slice and a registry update only after its
   own word is in the issue.

## 6. Reading list

- #348 (this ticket), #340's record `docs/handoffs/the-st-340-after-the-oracle-sweep.md` (§2.3, §4, §8, §9),
  #349 (poll suite), #350 (five rulings), #341 (role mapping).
- `design/system-control-unit.md` §18 and §16; `design/disk-path.md` §4; `design/sound-path.md` §7;
  `design/input-path.md` §8; `design/video.md` §4; `design/timers-and-events.md` §6.
- `the-st-virtual-chips/references/io-byte-lanes.md` and `references/check-rows.md` (word-step trap and data
  rows); `references/reference-emulators.md`.
- `tools/validation-harness/IoWidthChecks.cs`, `io-widths-oracles.tsv`, `RegisterChecks.cs` (`TheBusPath`),
  `CheckBus.cs`, `SteIdentityChecks.cs`, `CheckControllers.cs`, `BusDriver.cs`;
  `src/TheST.Machine/Chips/SystemControlUnit.cs` bus section + `Surface.cs`.
- Oracles: `/opt/data/the-st/hatari/src/ioMem.c`, `ioMemTabST.c`, `ioMemTabSTE.c`;
  `/opt/data/the-st/steemsse-V4.2.0_R10/steem/{headers/device_map.h,ior.cpp,iow.cpp}`.
