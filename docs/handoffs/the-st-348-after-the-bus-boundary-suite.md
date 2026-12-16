# #348 — the table-driven bus-boundary suite — after

**Session** 2026-12-15, branch `348-bus-boundary-suite` from `origin/main` at `08b3784` (`Merge pull request #351 from laurentprudhon/348-briefs`). The branch was rebased three times while it was open: onto `73042fb` (#341's merged video roles), onto `b8cb6a8` (#349's polled-status suite) and onto `103f3e6` (`Merge pull request #353 from laurentprudhon/350-width-rulings`, the five width/lane rulings). Final code commit **`11bdd72`**; the record's prose commit follows it. Host the laptop (12th Gen Intel i7-12700H × 20). Brief: `docs/handoffs/the-st-348-bus-boundary-suite.md`.

**In this record:** the classification registry (`tools/validation-harness/io-widths-registry.tsv`), the divergence registry as data (`io-widths-divergences.tsv`, 4 rows after #350), the structural two-layer census, the table-driven rows for every remaining block, the post-#350 red-first campaign and the green gate.

## 1. What landed

- `tools/validation-harness/io-widths-registry.tsv` — **132 rows, 1046 byte addresses**: the 842 byte addresses the 463 transcribed oracle rows expand to (Hatari ST/STE widths and void spans; Steem byte/word/long) plus 204 block-sweep extensions (`$FF8940–$FF89FF` sound page tail, `$FF9204–$FF920F` port gaps). Columns: `from to class read write divergence law`; `class` is `answer | bus-fault | ignored-write | model-slot`, `read` is `answer | fault`, `write` is `accept | ignore | fault`; `divergence` is a comma-separated id set or `-`.
- `tools/validation-harness/io-widths-divergences.tsv` — one row per named disagreement (`id addresses law oracle pointer note`): **4 rows after #350: D2, D3, D6, D8**. #341 resolved D1 (video roles); #350 ruled D4 (`$FF8260/61` mask), D5 (U300 word-only), D7 (PSG data-port read) and D9 (12-bit palette); the four remaining rows are the residual disagreements of the #340 record §2.3. D3 and D6 name the #350 decision they remain beside (decisions 2 and 3) and assert the current law.
- `tools/validation-harness/BusDriver.cs` — `WorkloadDriver.Faulted`: one bool per exchange from the answer wire's value (`0x0001` ok, `0x0002` BERR), so a faulted read and a legitimate `$0000` answer are distinguishable (`Answers` alone cannot tell them apart).
- `tools/validation-harness/IoWidthChecks.Registry.cs` / `.Blocks.cs` — partial files of the one existing `check-io-widths` command: the structural census and divergence checks, and the block rows. No new `Program.cs` case or `validate.sh` step: the existing registration, usage line and summary line carry the enlarged check (`75 assertions, 4 named divergence(s)`). #349's merged `check-io-polls` row and the updated usage line sit beside it in `Program.cs` and `validate.sh`.
- `tools/validation-harness/IoWidthChecks.cs` — partial class; calls #350's `TheU300Width()` / `ThePaletteWidth()` then the new `TheStructuralCensus()`, `TheBlockRows()`, `TheDivergenceRegistry()`; #350's rows 6/7 and its sections 9/10 are kept, and its old `TheNamedDivergences()` method is gone (the notes are data now). `Program.cs` usage line and `scripts/validate.sh` step description updated to name #348; no product code changed by this ticket (`git diff 103f3e6..11bdd72 -- src/` is empty; #350's product law sits in the base).
- Registry/block rows carry #350's laws as decided: the six U300 byte addresses (`$FF8604/06` and A1 aliases `$FF8608/0A/0C/0E`) are `bus-fault / fault / fault`; palette words store and read back masked to 12 bits; `$FF8260/61` read back masked to bits 0–1; PSG `$FF8802` read answers `$FF`; `$FF8262/63` remain documented Shifter latches (D3).

## 2. The structural two-layer census (section 12 of the check)

The check enumerates `HasReadNet`/`HasWriteNet` from `SystemControlUnit` itself (no address list in C#), derives every registry address's read/write outcome through `Machine`, and asserts the registry covers the oracle expansion exactly once. On the final tree:

```text
ok    the transcribed oracle table expands to 842 byte addresses (the pinned census of 463 rows) — 842 address(es) from 842 expanded bytes
ok    every oracle address is classified exactly once in io-widths-registry.tsv — 842 oracle address(es), 1046 registry address(es) (204 extension(s)), 0 missing, 0 duplicated
ok    every registry row's class, read and write outcomes are consistent with the recorded taxonomy — 132 rows across 1046 byte addresses
ok    layer 1 enumerates 19 HasReadNet addresses — 16 with a HasWriteNet twin and the 3 read-only sound counter nets — 19 read net(s): 16 writable, 3 read-only; enumerated from SystemControlUnit.HasReadNet over $FF8000-$FF9FFF
ok    every layer-1 net is recorded with the read/write outcome its HasReadNet/HasWriteNet pair declares — 19 net row(s) disagree with layer 1 by 0
ok    every writable layer-1 read net has a layer-2 route — a byte store through Machine lands and reads back — 16 of 16 net(s) answered 0x02
ok    the 3 read-only sound counter nets answer the running counter through the bus (never the idle image) and a store leaves them unchanged — 3 net(s), 6 read(s), 0 fault(s)
ok    a byte read through Machine at every registry address matches its recorded read outcome (answer vs bus fault) — 1046 addresses read, 784 fault(s) derived, 0 mismatch(es)
ok    a byte store through Machine at every registry address matches its recorded write outcome (accept vs bus fault) — 1046 addresses stored, 545 fault(s) derived, 0 mismatch(es)
ok    every registry row marked write=ignore really ignores a store — the read answer is identical before and after $5A — 26 ignored-write address(es), 0 changed
```

The 16 writable nets are probed one fresh machine each at tick 1000: the STE video counter triple `$FF8205/07/09` is writable and live (#341), so a shared long script would see a line reload move a byte between write and read.

## 3. The divergence registry (section 14 of the check)

```text
ok    the divergence registry is 4 rows after #350 (D2, D3, D6, D8: #341 resolved D1 and #350 ruled D4/D5/D7/D9) and the ids the classification references are exactly those recorded — 4 recorded, 4 referenced; missing , unrecorded 
ok    every divergence row carries an address set, our law, the oracle source, a pointer and its note — 4 row(s) complete
ok    the residual #350-referenced notes (D3 decision 2, D6 decision 3) name the decided ruling they remain beside — asserted as the current law, not reopened — 2 of 4 row(s) reference #350: D3,D6
ok    each divergence row's address set equals the addresses whose registry rows name its id — no unrecorded disagreement — 4 address set(s) match the registry exactly
```

The four notes print from the file (the summary line reads `io-widths PASS — 4 named divergence(s), the table and the bus rows agree with the oracles`): D2 `$FF820A`; D3 `$FF820B`/`$FF8262–63`/`$FF8266–7F`; D6 odd PSG/ACIA mirrors plus `$FF8900`; D8 `$FF9000`/port gaps/`$FFFA30–3F`/RTC. #350's five rulings are decided laws now, not open notes.

## 4. Table-driven block rows (section 13 of the check)

Each block derives its addresses from `io-widths-oracles.tsv` (rows selected by source/range/width), from the registry, or from the divergence data; none is a hand-copied address list:

- **13a FDC/DMA `$FF8604–$FF860E`** — oracle-derived word-only set (two `SIZE_WORD` rows + four even `IoMem_VoidRead` aliases) asserted as `$FF8604, $FF8606, $FF8608, $FF860A, $FF860C, $FF860E`, split into window `($FF8604/08/0C)` and mode `($FF8606/0A/0E)`; after #350 every byte store and byte load at all six faults through the bus (**12/12 faults**); word writes at the mode aliases set `Disk.Mode=$0100`, window aliases read one FDC status `$0040`; the byte counters `$FF8609/0B/0D` compose `DmaAddress=$0C1122` and read back `0C/11/22`.
- **13b Sound/Microwire `$FF8900–$FF89FF`** — oracle-derived 3 word rows (`$FF8900,$FF8922,$FF8924`); registry-derived 17 answering bytes (16 register bytes + `$FF8900`'s byte-as-SCNTL); all 256 bytes read: **239 faults, 17 answers, 0 mismatch**; all 256 stores: 0 faults; the six base/top bytes read back written; the counter triple answers `$123400` as `12/34/even`; word `$FF8900` `$0102` stores SCNTL `$02` and reads `$0002`; SAMPMOD `$FF8920/21` byte `$81`/word `$0081`, word `$0087`/byte `$87`; Microwire mask word `$F0F0`/low `$F0`, word write `$FF8922` starts a transfer and a mask write aborts it (`transfers 1, aborts 1, shifting False`).
- **13c Controllers/ports `$FF9200–$FF9222`** — oracle-derived 4 word registers (`$FF9200/02/20/22`) and 4 pad bytes (`$FF9211/13/15/17`); words answer `$FFFF`/`$0000` and ignore stores; byte read at the word registers faults (4/4); pads answer `$24` and ignore `$5A`; the D8 gap set `$FF9204–$FF9210` (13 bytes) answers idle `$FF` and ignores stores.
- **13d Palette/Shifter `$FF8240–$FF8265`** — oracle-derived 16 palette words and two byte pairs; all 16 palette words read back masked to 12 bits (`$A500|i -> $0500|i`, #350 decision 5); byte write `$6B` at `$FF8240` duplicates both lanes then masks (`$0B6B`), odd `$FF8241` is the same word's index `$7C -> $0C7C`; mode `$0102` and scroll `$0507` word cycles land both lanes (`PixelOffset 5, Prefetch True`); byte write `$FF` to `$FF8260` reads back masked `$03` (#350 decision 4); void span `$FF8262/63` answers Shifter latches `$77/$78` (D3).
- **13e Absent devices and edges** — `$FF9000` word/byte read and store all fault (3/3, D8); all 8 MFP mirrors `$FFFA31–3F` answer the same byte as `$FFFA01–0F`; all 31 RTC bytes `$FFFC21–3F` fault 62 read/store accesses (D8); the four Steem SCC addresses `$FF8C81/83/85/87` answer catch-all idle `$FF` and ignore stores.
- **13f Long cycles** — oracle-derived 2 `SIZE_LONG` registers (`$FF8A24/$FF8A32`); each is two independent word accesses at A/A+2 (`0000 0012 0012 3456`), so the suite covers the pair and invents no 32-bit bus size.

## 5. Red-first and the falsifier campaign (final tree)

Each new assertion family was ablated on the final assertion code with `scripts/mutate-and-run.sh` (one defect at a time, build before run, file restored and sha256 proved — `restored: yes`; logs under `/opt/data/cache/scratch-348/mutations-final350/`):

| mutation | file | FAIL line (log evidence) |
|---|---|---|
| delete `case 0xFF820D:` | `SystemControlUnit.cs` | `FAIL  every writable layer-1 read net has a layer-2 route … 15 of 16 net(s) answered 0x02 — $FF820D` |
| delete `case 0xFF8609:` | `SystemControlUnit.cs` | `FAIL  the three byte counter rows $FF8609/0B/0D compose the 24-bit DMA address through the bus … DmaAddress $001122 (wanted $0C1122)` |
| palette range starts at `$FF8241` | `SystemControlUnit.cs` | 4 FAILs, first `FAIL  palette writes mask to 12 bits and read back masked — $A5A5 -> $05A5, byte $FF -> $0FFF — $FF8240=$00FF (wanted $05A5)` |
| delete `case 0xFF8608:` (U300 A1 alias) | `SystemControlUnit.cs` | 5 FAILs: #350 `a byte write at each U300 register/alias faults … 5 fault(s) for 6 byte writes`; read sweep `783 faults, 1 mismatch — $FF8608 answered answer, registry says fault`; store sweep `544 faults, 1 mismatch`; word alias `$0040 $00FF $0040`; block row `every oracle-derived word-only address faults both a byte store and a byte load` |
| delete `case SoundBaseLowAddress:` | `SystemControlUnit.Sound.cs` | 4 FAILs, first `15 of 16 net(s) answered 0x02 — $FF8907`; read sweep `785 faults, 1 mismatch — $FF8907 answered BERR, registry says answer` |
| `PadAnalogIdle = 0x25` | `Controllers.cs` | `FAIL  the four pad bytes $FF9211/13/15/17 answer the neutral $24 through the bus … 4 answer(s): $25 $25 $25 $25` |
| delete the `$FF8600` registry row | `io-widths-registry.tsv` | `FAIL  every oracle address is classified exactly once … 1045 registry address(es) … 1 missing, 0 duplicated` |
| drop `D2` from the `$FF820A` registry row | `io-widths-registry.tsv` | 3 FAILs: taxonomy bad row line 26; `4 recorded, 3 referenced; missing D2`; `D2: recorded 1, derived 0` |
| delete the `D6` divergence row | `io-widths-divergences.tsv` | 2 FAILs: `3 recorded, 4 referenced; unrecorded D6`; `1 of 3 row(s) reference #350: D3` |

After each mutation the file was restored (`restored: yes`), the suite was green (75 ok / 4 notes) and `git status` showed only the stashed docs. (An earlier `pad_analog` probe caught an expectation-from-model bug: the row had used the model's own `Controllers.PadAnalogIdle`; it now spells the reference's `$24`.) A final console-label edit in `IoWidthChecks.Blocks.cs` (13a's heading, no assertion) was folded into the code commit before the final gate.

## 6. Gate, folds and the bar

`scripts/validate.sh` on final code commit `11bdd72` (the record's prose follows the gate), stamp **`runs/20261216T002947Z`** (`TMPDIR=/opt/data/cache/scratch-348`), log `runs/gate-348.log`: **1906 ok, 0 FAIL, exit 0**.

```text
== io-widths — the table-driven bus-boundary suite: widths, byte lanes and the structural census (#340, #348)
io-widths PASS — 4 named divergence(s), the table and the bus rows agree with the oracles
   ok    io-widths: 75 assertions, 4 named divergence(s)
…
== G8 — the frame budget (Release: mean frame <= the harness budget of the 20 ms frame)
   ok    G8: 6.71 ms a frame of 20.03 (budget 7.00, 6.20 on the desktop) — n 1254, 12th Gen Intel(R) Core(TM) i7-12700H × 20, 38154.8 pops a frame (2.48 a bus cycle)
```

All rows are green: `io-polls` #349 67 assertions, boot desktop 864, G3 silent, G5 7 rates, G6 `_frclock` 391/391, L1 mono desktop 929 / 9 146 907 instructions, G9 UK/FR typed, G1/G2 boot determinism, ADR 0008 §6, TOS 1.62 skipped, G8 green.

**Folds:** the colour boot's `run.state` is identical to the #340-blessed bar — digest `6ab59f69dbd15f374b832318cc058d0c6a5dcd9531727fd20fab25ef96630269`, stream `ba2b2d98a9336a5ed6e321f36587fdc322e03c2782c7f4d49792a8cb3cb49560`, desktop 864, instructions 7 959 723, pops 38 154.8. The mono gate run reaches desktop 929 with 9 146 907 instructions (the #341 record verifies the mono pair `a7714bb5… / 1fd9b6fd…` unchanged on the merged tree). The MAME corpus on this tree reads **317 500 / 317 500 state, 317 500 exact-clock, 127 files** (`cpu-tests --corpus mame`, log `/opt/data/cache/scratch-348/corpus-mame-final.log`). `git diff 103f3e6..11bdd72 -- src/` is empty: this ticket is harness-only.

## 7. Ticket state

- `check-io-widths` stays one command (Debug only), registered as before in `Program.cs` and `scripts/validate.sh`; the summary line counts 75 assertions / 4 notes dynamically.
- No product change by #348; the design pointer is `design/system-control-unit.md` §18.5 (and §19 is #350's rulings, which the suite now asserts).
- Not in it: #350's five rulings (merged as `103f3e6` while this ticket ran — now decided laws, not open notes), #349 (merged as `b8cb6a8`; its polled-status suite is the sibling check), #341 (merged as `73042fb`, which resolved D1), #342–#344 STX, the corpus. No successor brief was written.
