# #387–#391 — the video subsystem as the CPU sees it: decode gaps, register masks/lanes, scroll, line offset, the video counter

**Suite commit `6871c31`** on branch `video-oracle-suite` (`test(video): CPU-visible oracle suite against Steem and Hatari`),
based on `origin/main` `173fd0c`. `origin/main` has since moved to `054e883` (the #354–#360 disk landing); a clean
`git cherry-pick 6871c31` onto `054e883` was verified on 2026-12-16 (`video-oracles PASS — 422 check(s); 38
divergence(s) vs both oracles, 21 oracle split(s)`). The suite commit is pushed on `origin/video-oracle-suite`;
**no product code changed**.
The suite commit carries `tools/validation-harness/VideoOracleChecks.cs` (Debug-only command `check-video-oracles`,
`Program.cs` dispatch + usage, `scripts/validate.sh` step), `video-oracle-probes.tsv` (92 rows),
`video-oracle-scenarios.tsv` (13 rows), and `research/video-oracle-comparison.md`.
Every row has `hatari`, `steem`, `ours`, `verdict`, `refs`, `note`; the check asserts the recorded `ours` law and prints
every row whose `ours` differs from both oracles (`DIFF`) or where the oracles disagree (`SPLIT`).
Baseline on `6871c31`:

```
video-oracles PASS — 422 check(s); 38 divergence(s) vs both oracles, 21 oracle split(s)
summary: agree=46 diverges-both=38 oracle-split(Hatari-only)=18 oracle-split(Steem-only)=1 oracle-split(neither)=2 total=105
```

The five fix tickets are **#387, #388, #389, #390, #391**. The raster-design ticket is **#392** and has its own
handoff (`docs/handoffs/the-st-392-raster-timing-design.md`): **do not touch raster generation here** — the
`Video.Raster`/`RasterNow` geometry, mode latches, `/RESET` timing, mode value 3 and 50/60 Hz raster are #392's.

## Ticket table

| # | Title | Suite rows | Root cause | Depends on |
|---|---|---|---|---|
| #387 | Video decode: `$FF8210-$FF823F` and `$FF8280-$FF82FF` fault; STE void locations `$FF820B`/`$FF8262-63`/`$FF8266-7F` read `$00` and ignore stores | 13 | `AccessShifterOrDma` catch-all accepts every `$FF8000-$FF8FFF`; void locations answer `$FF` or latch (and `$FF8262/63` are Shifter latches) | — |
| #388 | Video register masks and lane reads: base high 6 bits, sync `$FF820A` readback, palette byte lanes | 10 (9 divergences + 1 split row) | base high stored raw; `$FF820A` read returns stored byte; palette branch ignores byte lane | #387 for `$FF820B` word rows |
| #389 | Scroll registers `$FF8264/$FF8265`: shared 4-bit HSCROLL value, mask and readback lanes | 5 (plus 1 split row) | two independent 8-bit cells, no shared low-4 value, no readback mask | — |
| #390 | `$FF820F` line offset is an additive word stride, not a mode code (colour and mono) | 1 | `LineWidthBytes()` maps `0/1/2 → 160/320/640` and ignores mono | — |
| #391 | Video counter is a continuous 500 ns slot counter and masks to 22 bits on write | 2 | `_videoAddress` mutated only by four `AdvanceVideo()` calls per `DeliverGroup`; write path masks nothing | #390 (line stride source) |

All five are labeled `bug`; each issue body has the oracle citations, affected row names and fix/witness notes.
After all five land, the suite should read:

```
video-oracles PASS — 422 check(s); 8 divergence(s) vs both oracles, 21 oracle split(s)
summary: agree=76 diverges-both=8 oracle-split(Hatari-only)=20 oracle-split(Steem-only)=1 oracle-split(neither)=0 total=105
```

The 8 remaining `diverges-both` rows are **not** these tickets: 2 palette power-on choices (`open`), 1
`scn.reset.regs` (`ours-right`), and the 5 rows owned by design ticket #392 (`scn.mode3.raster`,
`scn.mode8261.shifter`, `scn.reset.timing`, `scn.sync.60hz`, `scn.mode_switch_midline`).
The two `split-N` rows (`base.8200.word.read`, `scroll.8264.word.read`) become `split-H` when #388/#389 land.

## Do not change — sustained/open divergences in the suite

These rows are deliberately **not** fix tickets; keep them as the suite's `open` / `oracle-split` / `steem-right` /
`ours-right` findings and document the split, not a guessed oracle answer:

- **Power-on palette latches** (`rst.8242.pal1`, `rst.825E.pal15`, `verdict=open`): both oracles read `0000`, our
  constructor seeds colours 1–15 to `$0777` (paper-white test default). Real latches have no reset pin; power-on
  state is undefined. Do not change the model default in these tickets; note the open row.
- **Even-byte holes** `$FF8200/$02/$04/$06/$08/$0C/$0E` (`rst.8200.hole`, `rst.820C.hole`, `rst.820E.hole`,
  `hole.8200.write`, `base.8202.word.read`, `open`): Hatari void `$FF` vs Steem STE idle `$FE`; keep the global
  `$FF` idle image. Only `$FF820B` (and `$FF8262/63`/`$FF8266-7F`) change to void-zero in #387; the even holes stay.
- **`$FF820D` bit 0 readback** (`base.820D.bit0`, `base.820D.bit0FF`, `oracle-split`): archive says only that bit 0
  is ignored in the address; Hatari stores raw (`$A5`), Steem masks on store (`$A4`); ours matches Hatari. Keep it.
- **Scroll readback lanes** after #389: Hatari's `$FF8264` raw cell / `$FF8265` masked effective value vs Steem's
  word-addressed even-byte-zero (`scroll.8264.FF/03`, `scroll.8264.shared.clear`, `scroll.word.write.bytes`,
  `scroll.word.read.0304`, `scroll.8265.word.bytes`, all `oracle-split`): keep Hatari-style cells and the split;
  #389 fixes only the shared effective 4-bit value, mask and `$FF8265`/word composition.
- **`$FF8261` byte/word readback splits** (`mode.8261.byte.FF`, `mode.pair.write`, `mode.word.write.read`,
  `mode.word.low`, `mode.word.mask`, `verdict=hatari-right`): our separate-latch storage already matches Hatari.
  Applying `$FF8261` to the raster belongs to #392, not here.
- **Mono-monitor readback** (`scn.mono.readback`, `verdict=steem-right`): Hatari forces `$FF8260` readback to 2
  when configured mono; Steem and ours return the stored register. Keep the stored readback.
- **`/RESET` readback split** (`scn.reset.regs`, `verdict=ours-right`): the Shifter has no reset pin; its mode/scroll
  latches survive while `$FF820A` clears. #392 designs the two-latch/raster timing; do not change reset here.

## §0 — the block to run first

```bash
git fetch -q origin main
git worktree add -b video-cpu-fixes /opt/data/the-st-wt/video-cpu-fixes origin/main
cd /opt/data/the-st-wt/video-cpu-fixes
git cherry-pick 6871c31          # suite commit; clean on 173fd0c (if main moved, resolve only Program.cs/validate.sh)

# fresh-worktree setup (same as every worktree)
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet
export PATH=/opt/data/.dotnet:$PATH
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-video-cpu-fixes
mkdir -p "$TMPDIR"

dotnet build TheST.sln -c Debug
dotnet build TheST.sln -c Release

# baseline on the suite commit (expected trailing comments)
tools/validation-harness/bin/Debug/net11.0/validation-harness check-video-oracles | tail -3
#   video-oracles PASS — 422 check(s); 38 divergence(s) vs both oracles, 21 oracle split(s)
tools/validation-harness/bin/Debug/net11.0/validation-harness check-video | tail -1   # video PASS
tools/validation-harness/bin/Debug/net11.0/validation-harness check-palette | tail -1 # palette PASS
tools/validation-harness/bin/Debug/net11.0/validation-harness check-picture | tail -1 # picture PASS
tools/validation-harness/bin/Debug/net11.0/validation-harness check-counters | tail -1 # counters PASS
tools/validation-harness/bin/Debug/net11.0/validation-harness check-io-widths | tail -1
#   io-widths PASS — 4 named divergence(s), the table and the bus rows agree with the oracles
tools/validation-harness/bin/Debug/net11.0/validation-harness check-scu-registers | tail -1
#   scu-registers PASS — the block's nets, and no counted gap left
tools/validation-harness/bin/Debug/net11.0/validation-harness check-ste-identity | tail -1
#   ste-identity PASS — $FF8901 answers and $FF8941 faults, so `has_microwire` is 1 and TOS opens the LMC1992 itself; the eleven bytes with a read net answer — and `$FF8900`'s word with them — and every byte of $FF8900-$FF89FF outside those spans is a bus error
```

The check is Debug-only (`#if DEBUG`); Release must still build (`check-video-oracles` prints the Debug-only refusal).
`video-oracle-suite` is already the pushed suite branch; do not add a second suite block to `scripts/validate.sh`.
Run the full gate on a quiet host after the slices (`TMPDIR="$TMPDIR" bash scripts/validate.sh`); if another session
is active, keep the branch on its own worktree and record both runs. The shared `/opt/data/the-st` clone is other
sessions' territory.

## §1 — slices, asks and traps

Order: **#387 → #388 → #389 → #390 → #391**. After each slice update the affected `video-oracle-*.tsv` `ours` cells and
verdicts (the check asserts the recorded law, so a law change with stale `ours` is a FAIL), rebuild, and run
`check-video-oracles` plus the checks named for that slice. Never edit an `ours` cell to match an oracle without
implementing the law.

### #387 — decode gaps and STE void-zero locations (13 rows)

Source: `SystemControlUnit.cs:1492-1768` (`AccessShifterOrDma`), `SystemControlUnit.Surface.cs:70-205` (`HasReadNet`,
`ReadRegister`, `WriteRegister`, `HeldAt`, `LaneByte`), `Video.cs:1011-1039` (`RegisterShifter`), and the `$FF8260–$FF8265`
branch at `SystemControlUnit.cs:1522-1560`.

1. **Gap bus errors.** In `AccessShifterOrDma`, before the generic catch-all at `SystemControlUnit.cs:1756-1768`,
   fault every access whose address is in `$FF8210–$FF823F` or `$FF8280–$FF82FF`: set `faulted = true` and return;
   do **not** call `WriteRegister` on a write and do not answer `NoReadImage`. Hatari: `hatari/src/ioMem.c:117-134`
   default bus-error region with no `ioMemTabSTE.c:102-103,118-124` entries; Steem: `ior.cpp:286-288,296-298`
   (`$10–$3F` and `ad_byte > $7E`). Pay attention to **word cycles**: a word at an even address whose two bytes fall
   in the gap must fault too; a word inside the valid video bytes stays as today. Rows: `hole.8210.read`,
   `hole.823F.read`, `hole.8280.read`, `hole.82FF.read`, `hole.8210.write`, `hole.8280.write`.
2. **`$FF820B` is void-zero.** It lies inside the `$FF8000–$FF823F` word block (`LaneByte` / word composition at
   `SystemControlUnit.cs:1514-1520`, `LaneByte` helper below). On a read return `$00`; on a write ignore it (do not
   latch into `_regs`). The even holes (`$FF8200`, `$FF8202`, …) keep the global `$FF` idle image — do not make the
   whole block zero. Rows: `rst.820B.hole`, `hole.820B.write`.
3. **`$FF8262/$FF8263` and `$FF8266–$FF827F` are void-zero.** Intercept `$FF8262/$FF8263` before the Shifter branch
   (`SystemControlUnit.cs:1522-1560`) so they read `$00` and ignore stores (remove their Shifter-latch behaviour in
   the reachable path; keep the Shifter array indexing within bounds). For `$FF8266–$FF827F`, add a void-zero
   branch before the catch-all: read `$00`, drop stores. Rows: `rst.8266.hole`, `rst.827F.hole`, `hole.8266.write`,
   `hole.8262.write`, `hole.8263.write`.
4. **Layer consistency.** `ReadRegister`/`WriteRegister` are called directly by layer-1 tests; make the same law
   apply there without adding these addresses to the 19-entry `HasReadNet` census (the net count is graded by
   `check-scu-registers`). Add a small helper/set for the STE void-zero addresses used by both the bus path and
   `ReadRegister`/`WriteRegister`. Do not alter the `NoReadImage = 0xFF` law for other holes.
5. **Docs/registry.** Remove the D3 row from `tools/validation-harness/io-widths-divergences.tsv` (the file is
   pinned at 4 rows; header count and any `check-io-widths` note/registry expectations must move; D2 is removed by
   #388, so after both the file has 2 rows: D6 and D8). Update `design/system-control-unit.md` §19 decision 2 note
   and §18.5, and `design/video.md` §4's mention of `$FF8262/63` latches. Check `io-widths-registry.tsv` rows for
   these addresses.
6. **Witness.** All 13 rows become agree; `check-io-widths`, `check-scu-registers`, `check-ste-identity` and
   `check-video-oracles` stay PASS. After #388, verify the `$FF820A/$FF820B` word composition reads `$FE00`.

### #388 — register masks and byte lanes (9 divergences + 1 split row)

Source: `SystemControlUnit.Surface.cs:130-206` (`HeldAt`, `ReadRegister`, `WriteRegister`), `SystemControlUnit.cs:1492-1520`
(palette branch, `LaneByte`), `SystemControlUnit.cs:1514-1520` (word block), `Video.cs:1011-1039` (`RegisterShifter`).

1. **Base high mask.** In `WriteRegister` for `$FF8201`, store `(byte)(value & 0x3F)` (Hatari
   `Video_ScreenBase_WriteByte` `video.c:5112-5114` + `DMA_MaskAddressHigh` `m68000.c:958-975`; Steem `iow.cpp:955-980`).
   `$FF8203` stays full 8 bits; writing either `$FF8201` or `$FF8203` still resets `$FF820D` to 0. Row
   `base.8201.mask` becomes agree `ok 003F`; `base.8200.word.read` becomes `ok FF3F` (split-H; update its verdict
   from split-N to `oracles-right` split note).
2. **Sync readback forces bits 2–7 high.** In the read path for `$FF820A` (both `ReadRegister`/`HeldAt` layer and the
   bus `LaneByte` path), answer `0xFC | stored`; do not alter the stored byte on write (the write still stores the
   byte, releases the overlay and stamps `_syncStoredAt`; bits 0/1 are the sync fields). Hatari
   `Video_Sync_ReadByte` `video.c:5268-5276`; Steem `ior.cpp:240-250,332-350`. Byte rows `rst.820A.sync`
   (`00FC`), `sync.read.00` (`00FC`), `sync.read.02` (`00FE`), `sync.read.A5` (`00FD`), `sync.read.FF` (`00FF`
   stays agree), and the word rows `sync.word.write` (write `0200` → `$820A=02`, `$820B` void from #387; read `$820A`
   `FE`, `$820B` `00`), `sync.word.read` (`$FE00`). Coordinate #387 first.
3. **Palette byte lane.** In the palette branch (`SystemControlUnit.cs:1492-1508`), for a byte read (`size == 0 &&
   !isWrite`) take the lane the CPU asked for: even address returns the high byte `(word >> 8) & 0xFF`, odd returns
   `word & 0xFF` (the SCU normalises the answer to the low-lane byte form, like the blitter/MFP branches); word
   reads return the full word and byte writes keep the existing 16-bit duplication (`value & 0xFF * 0x0101`) before
   `RegisterPalette`'s 12-bit mask. Hatari `video.c:5479-5500` + `IoMem_bget`; Steem `ior.cpp:90-130,1094 io_read_b`.
   Rows `pal.read.even.byte` (`000A 00BC`), `pal.read.even.byte2` (`0012 0034`).
4. **Docs/registry.** Remove D2 from `io-widths-divergences.tsv`; amend `design/system-control-unit.md` §19
   decision 2/4 notes and §18.5, `design/video.md` §4's `$FF820A` note; update `check-io-widths` notes/registry
   expectations if they asserted the old stored readback. `test`/`check-video` palette and word rows stay green.
5. **Witness.** All 9 divergences become agree; `base.8200.word.read` split-H; `check-io-widths`,
   `check-scu-registers`, `check-video`, `check-palette`, `check-video-oracles` PASS.

### #389 — scroll registers `$FF8264/$FF8265` (5 divergences + 1 split row)

Source: `Video.cs:337-352` (`Prefetch`, `PixelPhase`, `PixelOffset`), `Video.cs:1011-1039` (`RegisterShifter`),
the scroll painting use of `_shifter[0x24]`/`[0x25]`, and `SystemControlUnit.cs:1522-1560` (byte/word pair).

1. **One effective HSCROLL value.** Add a shared `_hscroll` byte (effective 0–15). A write to **either** `$FF8264`
   or `$FF8265` stores `value & 0x0F` into `_hscroll`; use `_hscroll` for `PixelOffset`, `PixelPhase` and the paint's
   fine-scroll offset. Keep the `$FF8265` prefetch request (`Prefetch => _shifter[0x25] & 0x0F != 0` or equivalent
   stored last-8265 value; writing `$FF8265` updates the prefetch flag/byte, `$FF8264` does not clear it; the existing
   `check-video` 21st-group rows must stay green). Hatari `Video_HorScroll_Write` `video.c:5870-5950`,
   `Video_HorScroll_Read` `video.c:5342-5348`; Steem `shifter.cpp:465-485` + `glue.cpp` comment.
2. **Readback lanes.** Keep a separate `$FF8264` cell (last byte written to `$FF8264`, raw) for its byte/word read;
   `$FF8265` byte read returns `_hscroll & 0x0F` (the effective shared value). This matches Hatari's cell/effective
   split and leaves the Steem word-addressed even-byte-zero as `oracle-split`; do not copy Steem's lane.
   Word read composes `$FF8264` cell high byte + `$FF8265` effective low byte (`03`/`03` → `$0303`). Do not alter
   the split rows' verdicts except `scroll.8264.word.read` (becomes split-H, ours `0303`).
3. Rows that become **agree**: `scroll.8265.FF` (`000F`), `scroll.8265.80` (`0000`),
   `scroll.8265.writes.8264` (`0003`), `scroll.8264.word.set` (`ok ok 0003`), `scroll.8265.cleared`
   (`ok ok 0000 0000`). Reset clears `_hscroll`, the `$FF8264` cell and prefetch (`rst.8264.scroll`,
   `rst.8265.prefetch` stay agree). Keep all other scroll split rows as they are.
4. Update `design/video.md` §4/§6 and `design/system-control-unit.md` §19/§20 scroll prose; `check-video`,
   `check-palette`, `check-picture`, `check-video-oracles` PASS.

### #390 — `$FF820F` is an additive word stride (1 row)

Source: `SystemControlUnit.cs:809-822` (`LineWidthBytes`), `Counters.cs:100-109` (`BeginVideoLine`).

1. Replace the mode-code switch with `baseLineBytes + 2 * _regs[0x20F]`, using `MonoLineBytes` (80) in the mono
   raster and 160 in colour low/medium. Values `3..255` are ordinary word counts (not a fallback); keep the 24-bit
   mask in `BeginVideoLine`. Do **not** touch the display window, DE, group count or raster timing — this is only
   the line-to-line fetch stride. Hatari `pVideoRaster += LineWidth*2` `video.c:3810-3854,4238-4245`; Steem
   `vc += LINEWID*2` `mmu.cpp:640-665`; archive `research/archive/ste-hardware-overview.md` 6.5.
2. Row `scn.linewidth.stride` becomes `low0=160 low1=162 low2=164 mono0=80 mono1=82` (agree); `lw.readback.*`
   and `lw.word.write` stay agree. Update the `LineWidthBytes` comment block and the `$FF820F` rows in
   `design/video.md` §4 / `design/system-control-unit.md` §3.4/§5.3 (remove "mode's own reading"/mono-ignored prose).
3. Existing `check-video`, `check-counters`, `check-picture` stay green at default `LINEWIDTH=0`; #391 uses this
   corrected stride and must land after this ticket.

### #391 — continuous video counter and 22-bit write mask (2 rows)

Source: `SystemControlUnit.Counters.cs:43-116` (`_videoAddress`, `VideoAddress`, `BeginVideoLine`, `AdvanceVideo`),
`SystemControlUnit.cs:791-800` (`DeliverGroup`), `SystemControlUnit.Surface.cs:130-180` (`HeldAt`, `WriteRegister`),
`SystemControlUnit.AddressPath.cs:166-172` (`AddressSource.Video`).

1. **Slot arithmetic.** Replace the mutable group-advanced field with a function of the line phase. At
   `BeginVideoLine` keep the line base from #390 (`VideoBase + offsetLines * LineWidthBytes()`); during an active
   line DE window (`lineStart + RasterNow.DeAssert` … `+ DisplayTicks`) the counter advances one word (2 bytes) per
   16-tick (500 ns) slot: `VideoAddressAt(instant) = lineBase + 2 * min(slots, (instant - deAssert) / 16)`, with
   `slots = DisplayTicks / 16` (80 words = 160 bytes in colour; 40 words = 80 bytes in mono); before DE it is the
   reload base, after DE the end value. Pin the exact slot-edge floor/ceil convention with a boundary test (the
   oracles' continuous arithmetic in Hatari `video.c:1470-1560` and Steem `mmu.cpp:620-680` gives delta 4 per
   32 ticks — the suite's `scn.counter.quantum` row).
2. **Reads and fetch use the same function.** `HeldAt` / `ReadRegister` for `$FF8205/07/09` and the word-lane path
   call `VideoAddressAt(Clock)` (one snapshot for all three bytes). `DeliverGroup` fetches its four words from
   `lineBase + 2 * (4 * _groupIndex + word)` (or the prefetch group's own slot addresses) and must not call
   `AdvanceVideo`; remove the field or make it derived so no stale second source exists. `AddressFor(AddressSource.Video)`
   in `AddressPath.cs` must use `VideoAddressAt` at the instant it is asked (not a separate cached field).
3. **STE counter writes.** Mask the reconstructed written 24-bit value with `& 0x3FFFFE` (bit 0 clear; high byte
   `$FF8205` masked to `$3F`; `m68000.c:958-975`, `mmu.cpp:760-775`), then re-anchor the line base so
   `VideoAddressAt(instant) == written` and later slots continue from there: `lineBase = written - 2 * slotsAt(instant)`
   modulo 24 bits; the next `BeginVideoLine` reloads from the programmed base as today. Existing
   `scn.counter.low_bit0` (`parity=0`) and `scn.counter.write_bytes` (`hi=02 mid=34 low_even=True`) stay agree.
4. **Rows.** `scn.counter.quantum` becomes `deltas=4,4,4,4`; `scn.counter.high_mask` becomes `high=3F`.
5. **Existing checks/docs.** `CounterChecks.cs` currently asserts group-step behaviour (`:284-310` `afterFirstGroup`/
   `afterWindow`, `:327-355` byte/field assumptions), `RegisterChecks.cs:272-288` and `IoWidthChecks.cs:256`
   (`base + (line-39)*160 + groups*8`) assume the old law; rewrite them to the slot law and the derived counter.
   Update `Counters.cs` comments (it already says "one word per 500 ns cycle" — make the code match), `design/system-control-unit.md`
   §9/§12/§3.4 and `design/video.md` where the video address is defined. Run `check-counters`, `check-scu-registers`,
   `check-io-widths`, `check-video`, `check-picture`, `check-video-oracles`; all PASS.

## Traps

1. **`$FF820B` is inside the word block; the other even holes are not.** #387 must make only the listed void-zero
   locations return `$00` and ignore stores; keep `NoReadImage = 0xFF` for `$FF8200/$02/$04/$06/$08/$0C/$0E`.
   #388's word rows depend on #387's `$FF820B` — do not fix them by editing expected strings.
2. **The divergence registry is pinned.** `io-widths-divergences.tsv` is asserted by `check-io-widths` at 4 rows
   (D2/D3/D6/D8); #387 removes D3 and #388 removes D2; update the header count and any registry rows that carry
   those divergence IDs in the same commit, and re-run `check-io-widths` (4 → 2 rows: D6/D8 stay).
3. **Do not make the counter a cached field advanced in `DeliverGroup`.** The arithmetic must be one source used by
   `HeldAt`, the bus read, `AddressFor` and `DeliverGroup`; `AdvanceVideo` removed. Update `CounterChecks` rather
   than keeping group-step assertions that pass by accident. #391 depends on #390's corrected stride.
4. **Scroll readback is a split, not a licence to copy Steem.** Keep the Hatari cell/effective composition and the
   split verdict; the five rows to move are the shared-value/mask rows. Preserve prefetch semantics (`$FF8265`
   nonzero → 21st group) so `check-video`'s group count stays green.
5. **Raster generation is out of scope for #387–#391.** No edits to `Video.Raster`, `Video.Mode`, `RasterNow`,
   `Raster` structs, `$FF820A` timing, mode 3, `$FF8261` application or scheduler line geometry in these tickets;
   those are design ticket #392's subject. Line offset stride (#390) and counter slot arithmetic (#391) are fetch
   arithmetic, not raster timing.
6. **The suite asserts recorded `ours` laws.** A code fix without the matching TSV `ours`/verdict change reads FAIL;
   an `ours` edit without code reads PASS while hiding the divergence. Do both in the same commit, and keep
   `VideoOracleChecks` PASS with every remaining row classified exactly once.
7. **`check-video-oracles` and the existing video checks are Debug-only; Release must still compile.** Build both
   configurations; do not add a second suite block to `scripts/validate.sh` (the suite commit already added it).
8. **Folds/pairs:** a corrected register answer can move the boot's `run.digest`/`run.stream` if the guest samples it
   (TOS/VBL hooks read device registers). Measure the pair on the branch against the parent with the same
   `--frames`; never edit `EXPECT_DIGEST`/`EXPECT_STREAM` or re-bless in these tickets — report the pair and ask the
   owner.

## Reading list

- `tools/validation-harness/VideoOracleChecks.cs`, `video-oracle-probes.tsv`, `video-oracle-scenarios.tsv`,
  `research/video-oracle-comparison.md` (suite commit `6871c31`).
- Issues #387, #388, #389, #390, #391; design ticket #392 and its brief `docs/handoffs/the-st-392-raster-timing-design.md`.
- `design/video.md` §4 (register file), §5 (virtual screen), §6 (scroll), Interlace/Overscan notes;
  `design/system-control-unit.md` §9/§12/§18/§19.
- `research/archive/ste-hardware-overview.md` §6.5–6.6; `research/archive/ste-study-transcript.md` §3–10;
  `research/gst-shifter-implementation.md` §3.3–3.6, §4.1–4.3; `research/gstmcu-silicon-implementation.md` §5.3, §5.6.
- Vendored oracles: `hatari/src/video.c`, `ioMemTabSTE.c`, `ioMem.c`, `m68000.c`; `steemsse-V4.2.0_R10/steem/ior.cpp`,
  `iow.cpp`, `mmu.cpp`, `shifter.cpp`, `glue.cpp`.
- Existing checks: `CounterChecks.cs`, `RegisterChecks.cs`, `IoWidthChecks.cs`, `VideoChecks.cs`, `PaletteChecks.cs`,
  `PictureChecks.cs`, `RegisterChecks.cs` (the `check-scu-registers` entry), `IoWidthChecks` registry files.
