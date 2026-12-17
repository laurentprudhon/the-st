# #370–#377 — the sound subsystem as the CPU sees it: PSG, DMA registers, the page window, SNDCS lanes, Microwire, empty frame

> **EXECUTED — 2026-12-16, branch `sound-cpu-fixes`: #370–#377 fixed, witnessed and owner-blessed.**
> Commits on the rebased branch: `41eaea6` (#370/#371), `f1b4080` (#372/#373),
> `d94399e` (#374/#375), `5f8bd0a` (#376), `ff012dd` (#377), `9f23cc8`
> (`check-scu-registers`), `fc5309b` (boot wake chains re-blessed). Full record:
> `docs/handoffs/the-st-370-after-sound-cpu-fixes.md`. `check-sound-oracles`
> PASS — 302 checks, 3 divergences vs both oracles (the sustained `ours-right`
> rows), 16 oracle splits; `validate.sh` `runs/20261216T230307Z` all rows PASS
> except G8 7.20 ms under sibling load (host reading; parent over budget too);
> the boot pair moved with every work count identical, and was blessed by the
> owner on 2026-12-16 (*"bless the folds and push"*); the constants are updated in
> the bless commit. See the record.

**`05389f1`** on branch `sound-oracle-suite` (`test(sound): CPU-visible oracle suite against Steem and Hatari`),
based on `43a306b`. The suite commit is pushed on `origin/sound-oracle-suite`; **no product code changed**.
`origin/main` has since moved to **`0f562d8`** (the MFP #362–#369 suite and handoff landed above the branch base);
a clean `git cherry-pick 05389f1` onto `0f562d8` was verified on 2026-12-16.

What the suite commit carries:

- `tools/validation-harness/SoundOracleChecks.cs` — Debug-only command `check-sound-oracles` (`Program.cs`
  dispatch + usage; added to `scripts/validate.sh`). 75 rows: 65 fixed bus scripts in
  `sound-oracle-probes.tsv` and 10 stateful/timed scenarios in `sound-oracle-scenarios.tsv`.
- `sound-oracle-probes.tsv` / `sound-oracle-scenarios.tsv` — every row has `hatari`, `steem`, `ours`,
  `verdict`, `refs`, `note`. The suite asserts the recorded `ours` law and prints every row whose `ours`
  differs from both oracles (`DIFF`) or where the oracles disagree (`SPLIT`).
- Baseline on `05389f1`: **`sound-oracles PASS — 302 check(s); 41 divergence(s) vs both oracles, 16 oracle split(s)`**
  (`18 agree, 41 diverges-both, 6 split-H, 1 split-S, 9 split-N` over 75 rows).
- Reference files: `research/gstmcu-silicon-implementation.md` §4 (April 1988 memo), `design/sound-path.md`,
  `design/board-inventory.md` §3.5 (U401 pins), `research/gst-shifter-implementation.md` §4.6,
  `research/standard-parts-implementation.md`.

**No product fixes are in this branch.** The fix session updates the `ours` cells and verdicts in the two
TSVs as each law moves; `check-sound-oracles` must finish **PASS** with 0 FAIL, and every remaining `DIFF`/`SPLIT`
must have a verdict/note that says why (or that it is open).

## Ticket table

| # | Title | Suite rows | Root cause | Depends on |
|---|---|---|---|---|
| #370 | PSG register interface: 8-bit select, unmasked read latch, odd aliases and R14 reset | 14 | `Sound.Register` masks select `&0x0F`, no unmasked read latch, odd aliases answer; `ResetPsg` clears R14 | — |
| #371 | PSG R7 port-direction bits are swapped: bit 6 is IOA and bit 7 is IOB | 3 | `Sound.PortA` checks `&0x80` and `PortB` `&0x40`; `Disk.ApplyBoard` reads `PortA` | — |
| #372 | DMA sound register masks, 22-bit address width and SCNTL lanes | 5 | SCNTL full byte; base/top raw bytes; `SoundAddressMask = 0x1FFFFF` (21-bit); `$FF8900` even byte aliases SCNTL | — |
| #373 | DMA counter while stopped and 68000 word cycles through the frame-register holes | 12 | `_soundAddress` not reloaded on stop/base write while off; `AccessSoundChannel` byte-addressed only, no word decomposition | #372 masks |
| #374 | Sound page decode is 64 bytes ($FF8900–$FF893F); inside holes complete, ≥$FF8940 writes fault too | 4 | #291 generalised “hole” to the whole 256-byte page; stores accepted on both sides of the real 64-byte window | #372/#373 decode touch |
| #375 | SNDCS page widths/lanes: SAMPMOD mask, U401 byte duplication and byte-read lanes | 10 | `Sound.Page` `&0x8F`; SCU passes low-normalized byte and no lane selection; no U401 duplicate-byte rule | — |
| #376 | Microwire shift read-back is shifted left; data writes while busy are ignored | 2 | `MicrowireData` returns low-aligned remainder; data branch calls `StartMicrowire` unconditionally | #375 for byte-write path |
| #377 | Empty frame with repeat=1 raises an immediate SINT and interrupt | 1 | `SoundSlot` fires `SoundBoundary` on `base==top && repeat` | — |

All eight are labeled `bug`; each issue body has the full source citations, row names and fix/witness notes.
Fix order in one session: **#370/#371 (PSG) → #372/#373 (DMA registers and decode) → #374/#375 (page window and
SNDCS lanes) → #376 (Microwire) → #377 (empty frame);** build and run the suite after each slice.

## Do not change — sustained/later-ruled divergences in the suite

These rows are deliberately **not** tickets; they stay in the suite as `ours-right` or `hatari-right` findings:

- **SINT/GPIP7 while playing** (`scn.sint.gpip_while_playing`, `scn.sint.boundary_gpip`, `verdict=ours-right`):
  the oracles keep XSINT high for the whole playing period (GPIP7 `$7B` mid-frame); ours is the memo's 480 ns
  high pulse at the boundary (GPIP7 `$7B` for 15 ticks then `$FB`). The April 1988 memo supports ours; do not
  bend GPIP7 to the oracles' level simplification.
- **Microwire mask write during a transfer aborts** (`scn.mw.mask_during`, `verdict=ours-right`): the study §4.6 /
  reconstruction comment says the abort is required (Systematic Error demo); both oracles ignore/deny the write.
  Keep the abort and its clearing of the mask. Data writes while busy are ignored by #376 (a separate question).
- **Late Microwire write after 16 µs** (`scn.mw.late_530`, `verdict=hatari-right`): ours matches Hatari (512 ticks
  done); Steem's 576-tick `MW_LATENCY_CYCLES` is its own `quite the hack, TODO`. No change.
- **`$FF8802` data-port read returns `$FF`** (#350 decision 3; `psg.data_port.reads` agree). Keep it.
- **`$FF8941` read bus-errors** (`page.read.8941` agree; the #291 TOS/Falcon probe). Only the inside-window
  holes/writes change in #374; this probe stays a fault.

**Open oracle splits to leave documented, not silently decided:**

- **Unused high byte / high lane** of SCNTL and SAMPMOD word reads: Hatari answer `$00`, Steem `$FF`
  (`dma.scntl.word_mask`, `dma.scntl.byte_lanes`, `samp.reset`, `samp.word_0003`). #372 picks the minimal
  high-lane `$00` for `$FF8900` and masks SCNTL low bits; #375 keeps the implemented SAMPMOD low byte and the
  high lane as `$00` (the current model's open value). Leave those rows `open`/oracle-split in the suite and
  note them in `design/sound-path.md`; do not invent a value that matches one oracle by copying its bug.
- **Hatari's own bugs** to not copy: SAMPMOD `&0x8F` (bits 2–3 absent), byte-shadow partial writes on U401
  registers that have no UDS/LDS (`mw.mask_*`, `samp.even_byte_8920`), and Hatari ignores R7 direction for the
  FDC side effect (`psg.port.r7_80`). Steem is the oracle for those lanes/masks; for the R7=`$00`/`$80` splits
  Steem matches the YM2149 datasheet.

## §0 — the block to run first

```bash
git fetch -q origin main
git worktree add -b sound-cpu-fixes /opt/data/the-st-wt/sound-cpu-fixes origin/main
cd /opt/data/the-st-wt/sound-cpu-fixes
git cherry-pick 05389f1          # suite files only; clean on 0f562d8 (if main moved, resolve only Program.cs/validate.sh)

# the fresh-worktree setup (same as every worktree)
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet
export PATH=/opt/data/.dotnet:$PATH
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-sound-cpu-fixes
mkdir -p "$TMPDIR"

dotnet build TheST.sln -c Debug
dotnet build TheST.sln -c Release

# baseline on the suite commit (expected trailing comments)
tools/validation-harness/bin/Debug/net11.0/validation-harness check-sound-oracles | tail -3
# sound-oracles PASS — 302 check(s); 41 divergence(s) vs both oracles, 16 oracle split(s)
tools/validation-harness/bin/Debug/net11.0/validation-harness check-sound-boundary | tail -1   # sound-boundary PASS
tools/validation-harness/bin/Debug/net11.0/validation-harness check-sound          | tail -1   # sound PASS
tools/validation-harness/bin/Debug/net11.0/validation-harness check-ste-identity   | tail -1   # ste-identity PASS
tools/validation-harness/bin/Debug/net11.0/validation-harness check-io-widths      | tail -1   # io-widths PASS

TMPDIR="$TMPDIR" bash scripts/validate.sh
```

The MFP suite on `main` (`check-timers-interrupts`) is the sibling ticket range #362–#369 and may still be red
on its 26 rows; it is not this handoff's work. If a sibling session lands MFP fixes during this session, keep
your branch on its own worktree, re-fetch before the land, and compare boot folds on the same merged tip.
The shared `/opt/data/the-st` clone is other sessions' territory. `sound-oracle-suite` is already in
`scripts/validate.sh` (added by `05389f1`); do not add a second block.

## §1 — slices, asks and traps

### #370 — PSG register interface (14 rows)

Source: `src/TheST.Machine/Chips/Sound.cs` `Register` (`:505-550`), `Store` (`:648-720`), `ResetPsg`
(`:426-445`), and the PSG branch in `SystemControlUnit.cs` (`:1620-1655`).

1. **Full 8-bit select.** `_selected` is a byte 0–255; drop `& 0x0F`. Data writes at `$FF8802` are ignored
   while `_selected >= 16`; data reads there stay `$FF`; reads from `$FF8800` answer `$FF` when
   `_selected >= 16`. A select write sets the read latch to the masked stored register (or `$FF` if invalid),
   matching Hatari `PSG_Set_SelectRegister` (`psg.c:252-267`) and Steem `iow.cpp:656-658` / `ior.cpp:656-658`.
2. **Unmasked read latch.** Add a `_readData` byte: on data write store the unmasked written value before
   `Store()` masks it; on select write store the masked register value (or `$FF` if `_selected >= 16`). Return
   `_readData` for reads at `$FF8800` (and mirror even addresses). This makes the immediate read after writing
   `$FF` to masked registers answer `$FF` while the stored/selected value stays masked (both oracles).
3. **Odd aliases and mirrors.** `Register(offset, ...)` must treat only `(offset & 0x03) == 0` as a select-pair
   address; `(offset & 0x03) == 1` is the odd alias and reads `$FF`. Mirrors every 4 bytes work through the same
   mask. Word cycles at `$FF8800`/`$FF8802` keep the SCU lane behavior (`SystemControlUnit.cs:1628-1655`):
   high byte selects/writes and word read high byte is the latch with low `$FF`; do not break `IoWidthChecks`
   PSG word rows (lines ~260-375). Data-port reads remain `$FF`.
4. **Reset R14 = `$FF`.** In `ResetPsg`, after clearing `_r`, set `_r[14] = 0xFF` (Hatari `psg.c:223`; Steem
   `psg.cpp:56` / `TYM2149::Reset`). `PortA`/`PortB` still read `$FF` as inputs (see #371 for directions);
   CPU readback of R14 is now `$FF`.

Witness rows: `psg.select16.read`, `psg.select16.write_ignored`, `psg.selectFF.read`,
`psg.width.r01/r03/r05/r06/r08/r09/r0A/r0D`, `psg.odd_alias.read`, `psg.mirror.read`, `psg.reset.r14`.
Existing checks to update: `PsgChecks.TheRegisterFile` (`PsgChecks.cs:78-105` — add invalid-select, odd-alias
and unmasked-latch rows; keep data-port `$FF`); `PsgChecks.TheReset` (`:400-445` — `cleared` loop currently
asserts all sixteen registers zero; R14 is now `$FF`, ports still `$FF`); `PsgChecks.TheWidths` internal
`Psg.Psg()` assertions remain valid; `IoWidthChecks` PSG rows use full-width R7 `$22`/`$34`, so unchanged;
`PsgChecks` header comment on direction bits changes in #371. Update `sound-oracle-probes.tsv` `ours` and
verdicts (all affected rows become agree; `psg.select16.write_ignored` etc).

### #371 — PSG R7 port directions (3 rows)

1. In `Sound.cs:1766-1777`: `PortA => (_r[7] & 0x40) != 0 ? _r[14] : (byte)0xFF`,
   `PortB => (_r[7] & 0x80) != 0 ? _r[15] : (byte)0xFF`; fix the XML comments (they currently say bit 7 is
   port A). `Disk.ApplyBoard` (`Disk.cs:411-427`) reads `PortA`; `SystemControlUnit.cs:1656` calls it after any
   PSG write. Do not add a Hatari-style unconditional drive side effect: when port A is input, R14 writes must
   not change `Disk.SelectedDrive` (Steem `iow.cpp:694` checks `BIT_6`).
2. Update `PsgChecks.ThePorts` (`PsgChecks.cs:344-395`): row at `:300` currently writes `R7 = $80` expecting
   port A output / port B input — use `R7 = $40`; the both-outputs `$C0` row stays; keep the R14 drive-select
   sequence under R7=`$40`; add/keep a row that R7=`$80` leaves port A input (`PortA == $FF`) and drive select
   unchanged (`SelectedDrive` stays -1). Update the header comment `PsgChecks.cs:23` and any design prose
   saying bits 7/6.
3. Update `sound-oracle-probes.tsv`: `psg.port.r7_40_drivesel` becomes agree (`0`), `r7_00`/`r7_80` match
   Steem (`-1`) and remain oracle splits vs Hatari; verdict `steem-right` for those two is the intent.
   `psg.port.r7_c0` stays agree.

### #372 — DMA register masks, 22-bit width, SCNTL lanes (5 rows)

Source: `SystemControlUnit.Sound.cs:89` (`SoundAddressMask`), `:140-144` (`SoundBaseRegister`/`TopRegister`),
`:160-225` (`AccessSoundChannel`), `:231-260` (`WriteSoundControl`), and `SystemControlUnit.cs:1640-1686`.

1. **SCNTL bits 0–1 only.** `WriteSoundControl` stores `value & 0x03`; `SoundControl` readback masks/returns
   bits 0–1. Word write at `$FF8900` still uses its low byte (`value & 0x03`); high byte lane remains the high
   byte rule below.
2. **Base/top byte masks on write.** Store frame base/top high bytes as `value & 0x3F` and low bytes
   `value & 0xFE` (mid bytes full). Both readback (`AccessSoundChannel` register reads) and effective registers
   (`SoundBaseRegister`/`TopRegister`) must agree; update `SystemControlUnit.Sound.cs:52-54`'s “latches read
   back as written / 21 bits” model-choice comment and the same prose in `design/sound-path.md` /
   `design/system-control-unit.md`.
3. **22-bit byte / 21-bit word address.** `SoundAddressMask` becomes `0x3FFFFE` (or keep the word-aligned
   high `0x3F`, low bit clear); update `SoundBaseRegister`/`SoundTopRegister`, any `AdvanceSound` wrap and the
   comment. Base `$200000` must remain `$200000`; row `dma.base.high20` reads high/mid `20/00`.
4. **`$FF8900` even byte is not SCNTL.** Only `$FF8901` is the SCNTL data byte; `$FF8900` is the word's high
   byte. Return `$00` (consistent with the model's existing word high lane and Hatari; Steem's `$FF` is the open
   split) on a byte read at `$FF8900`; `$FF8901` returns SCNTL; word read `$FF8900` returns high `$00` + low
   SCNTL (`$0003` etc); word write `$0102` must store `$02` (keep the #294 `clr.w $FF8900` path working).
   Update rows `dma.scntl.word_mask` (mask fixed low `03`, high lane open), `dma.scntl.byte_lanes` (even `$00`,
   odd SCNTL; high lane open vs Steem), `dma.scntl.byte_mask` (agree `0003`), `dma.base.top.mask_readback`
   (agree), `dma.base.high20` (agree).
5. Existing checks: `IoWidthChecks.Blocks.cs:327-339` word `$FF8900` `$0102 -> $0002` still passes after
   masking; `SoundChecks.TheRegisters` programs base `0x200` (unmasked values unchanged); `SoundChecks` 32-word
   frame etc unaffected. Check `PsgChecks`/`IoPollChecks` for raw base/top readback; update `SoundChecks` if it
   asserts the old 21-bit mask (grep `SoundAddressMask` / `SoundBaseRegister`).
6. `sound-oracle-probes.tsv`: update `ours`/verdicts; `dma.scntl.word_mask` and `byte_lanes` stay
   `open`/oracle-split on the high byte; others agree.

### #373 — stopped counter and word cycles through frame registers (12 rows)

Source: `SystemControlUnit.Sound.cs` `AccessSoundChannel` (`:160-225`), `WriteSoundControl` (`:231-255`),
`LatchSoundFrame` (`:256-258`), `SystemControlUnit.cs` `AccessIo` (`:1640-1733`).

1. **Count reads while off return the base.** If `!SoundEnabled`, `$FF8909/0B/0D` read the frame base
   (`SoundBaseRegister` after #372 masks), not stale `_soundAddress`. Also keep `_soundAddress` consistent when
   turning sound off (capture/base reload) and on base/top writes while off (memo: values written while SCNTL
   bit0 low are effective immediately). Confirm `SoundChecks.TheBoundaryAndThePulse` after a one-shot stop still
   expects the counter/boundary semantics it asserts; `IoPollChecks` repeat=0 empty stop row already expects
   base bytes `00/02/00` and stays green.
2. **Word cycles over the channel block.** A 68000 word access at an even address `$FF8902-$FF8913` must
   decompose into the even byte (high lane) and the odd register byte (low lane):
   - word write at `$FF8902/04/06/0E/10/12`: high byte goes to the even hole (ignored/no latch), low byte
     lands on the odd register (`$FF8903/05/07/0F/11/13`) after #372's masks;
   - word read at `$FF8902/04/0E`: high byte from the hole is `$FF` (unused/idle), low byte is the odd
     register (masked value); word read at `$FF8908/0A/0C` composes `$FF` high with the count byte (count is
     read-only, `$FF8908` from `$FF8909` high => `$FF00` while stopped/base);
   - keep `$FF8900`'s word rule (#294) and do not make even-hole writes land in the `_regs` block latch.
   Implement in `AccessSoundChannel`/`AccessIo` (or a small helper using `size`/`lane`; remember `Access`
   already reconstructs A0 for byte accesses). The #372 mask change is a prerequisite for expected values.
3. Rows: `dma.count.stopped_after_base`, `scn.dma.stop_counter`, `dma.wordwrite.FF8902/04/06/0E/10/12`,
   `dma.wordread.8902/04/0E/08` — update `ours`/verdicts; all become agree with both oracles.
4. Watch `SoundChecks.TheCountIsReadOnly` (uses `HeldAt` while playing; check the helper reads actual
   counter/register semantics after the change) and `IoWidthChecks.Blocks.TheSoundPageRows` word `$FF8900` row.

### #374 — 64-byte sound page decode (4 rows)

Source: `SystemControlUnit.cs:1669-1733` (SNDCS branch + hole rule), `design/sound-path.md` §7,
`design/system-control-unit.md` sound-page paragraph; tests `SteIdentityChecks.cs`, `IoWidthChecks.Blocks.cs`
`TheSoundPageRows`, `tools/validation-harness/io-widths-registry.tsv`.

1. Bound the decoded sound block at **`$FF8900-$FF893F`** (64 bytes; U401 has A1–A6). Inside: the registers of
   #370-#376 behave as specified; every other byte reads `$FF` (idle image) with no fault and its store is
   ignored (no fault, no observable latch). Outside `$FF8940-$FF89FF`: reads **and writes** bus-error. Keep
   `$FF8941` a read fault (the EmuTOS `gpx_data_port` probe; `SteIdentityChecks` rows for `$FF8901` →
   `$FF8941` -> identity tuple (1,0,1) unchanged).
2. Update `SteIdentityChecks.cs`: `TheTwoProbes` currently asserts `$FF8902` faults (`:69-95`) — make it
   `$FF8941`/outside-window fault, and change the `$FF8902` row to expect a completing `$FF` read; `TheWindow`
   (`:112-180`) hole list splits into inside-window bytes that answer `$FF` (no fault) and outside `$FF8940+`
   bytes that fault; the store row at `:168-180` currently expects stores not to fault (including `$FF8941`):
   change to inside-window stores complete (ignored) and outside-window stores fault once each. Update the exit
   sentence. Keep `ring`/`Sweep` helpers generic.
3. Update `IoWidthChecks.Blocks.cs:TheSoundPageRows` (`:187-290`): page classification sweep currently expects
   every hole read to fault and every store to complete — rewrite for the 64-byte rule; update
   `io-widths-registry.tsv` classifications/rows for `$FF8902-...`, `$FF8926-$FF893F` (inside void/answer) and
   `$FF8940+` (fault read/write), and any pinned decoded/hole counts (`:207` expects 17 decoded rows; “hole”
   registry semantics may need a new/updated classification). Keep `IoWidthChecks`'s other blocks untouched.
   `design/sound-path.md` §7 and `design/system-control-unit.md` §“page answers its registers and faults on
   the rest” must be corrected in place, including the #291 dated blockquote that claimed the whole 256-byte
   window; record the 64-byte law and its evidence (both oracles + A1–A6; `$FF8941` still faults). Update
   `check-ste-identity` expected counts/labels and `check-io-widths` pinned counts if any.
4. `sound-oracle-probes.tsv`: update `page.hole.8902/8926/893f` (ours `00FF`, agree) and
   `page.write.8940_byte` (ours `BERR`, agree); `page.read.8941` stays agree.

### #375 — SNDCS page byte lanes and SAMPMOD mask (10 rows)

Source: `Sound.Page` (`Sound.cs:563-645`), SCU SNDCS branch (`SystemControlUnit.cs:1662-1685`), and shared
byte semantics with `Sound.Register`; `CheckView.cs:1124/1132` calls `Sound.Page` directly.

1. **SAMPMOD mask `& 0x83`** (bits 0–1 rate, bit 7 mono; bits 2–3 do not exist). `Sound.cs:576` currently
   `&0x8F` (copied from Hatari); Steem `shifter.cpp:897` and `design/sound-path.md` §5.3 say `&0x83`. Rows
   `samp.mask_0f`, `samp.byte_8921_ff`, `samp.word_8920_ff87`.
2. **U401 byte writes duplicate.** U401 has A1–A6/CS/R/W only; no UDS/LDS and no A0 (`design/board-inventory.md`
   §3.5). A 68000 byte write presents the byte on both halves: `$FF8920-$FF8925` byte writes must build
   `(value & 0xFF) * 0x0101` and write it into the 16-bit register (SAMPMOD low byte then `&0x83`; Microwire
   mask word = duplicated bytes; Microwire data word = duplicated bytes and starts a transfer only if not busy
   per #376). `Sound.Page` currently has no size/lane argument; either extend the signature (update the two
   SCU call sites `SystemControlUnit.cs:1468,1683` and `CheckView.cs:1124,1132`) or let the SCU branch apply
   byte duplication/lane selection around `Page`. Do not change word-write semantics.
   Rows: `samp.even_byte_8920`, `samp.byte_8921_ff`, `samp.word_8920_ff87`, `mw.mask_odd_byte`,
   `mw.mask_even_byte`, `mw.mask_even_from_reset`, `mw.mask_odd_from_reset`, `scn.mw.byte_data_lane`; after
   this fix expected word masks: ABCD word then odd EF byte -> EFEF (matches Steem); even byte EF -> EFEF;
   from reset even/odd AB -> ABAB; SAMPMOD byte writes -> mode `value & 0x83`.
3. **Byte reads select the lane.** A byte read at even address returns the high byte of the 16-bit register;
   odd returns low. `mw.idle_mask_word_bytes` must answer `ABCD 00AB 00CD`; mask byte rows and SAMPMOD byte
   reads follow the same rule. In SCU, byte reads are low-lane normalized by the CPU convention: the SNDCS
   branch must pick the high half for even `lane==0` and low half for odd `lane==1` before returning; Page
   should not return the full word as if it were a byte. `CheckView` direct `Page` calls pass word values.
4. **SAMPMOD `$FF8920` high lane.** Keep the implemented SAMPMOD value as the low byte (`_sampleMode` masked
   `&0x83`); do not alias index `0x20` to the mode byte on a read. The high byte at `$FF8920` is an unused lane:
   keep the model's current `$00` high-lane value (Hatari `$00`, Steem `$FF` open split) and return it for the
   even byte read, while `$FF8921` returns the low byte; word read returns `0x00 | mode`. Do not add a
   high-byte storage law without an owner ruling; leave `samp.reset`/`samp.word_0003` open splits and update the
   `ours` cells for the fixed rows as above.
5. Existing checks: `IoWidthChecks.Blocks.cs:341-379`:
   - `sndcsBench` writes `$FF8921=0x81` byte -> duplicate -> mode `0x81` (81&83=81), byte read 81, word read
     `0x0081` (high byte 0), word write `0x0087` -> mode `0x83`, byte `$FF8921`=83; update expected values
     (`0081`, `0083`) and labels (mask now `0x83`).
   - `microwireBench` word mask `F0F0`, low byte `F0`, word write data, mask write abort stay valid; if any
     byte read row expects low-at-even, update it.
   - `MicrowireChecks`/`BlockChecks`/`RequesterChecks` mostly write words or values in bits 0–1/7; compile and
     update any byte-lane expectations.
   - `CheckView.Sound` direct `Page` calls at `:1124` (mask word) / `:1132` (data word) stay word writes; if
     `Page` signature changes, update them to pass the word path.

### #376 — Microwire shift read-back and busy data writes (2 rows)

Source: `Sound.cs` `Page` data branch (`:582-590`), `MicrowireData` (`:1512-1522`),
`StartMicrowire` (`:1399-1410`), `MicrowireChecks.cs` header/`TheShift`.

1. `MicrowireData` must return `(ushort)((_mwWord << bits) & 0xFFFF)` while `0 < bits < 16` and `0` when
   `bits >= 16`/idle; the mask rotation (`MicrowireMask`) is already correct. Update the XML comment and
   `design/sound-path.md` §5.1 wording that calls it an “unshifted remainder” (the oracles shift left and the
   physical register is MSB-first). Update `MicrowireChecks.TheShift` header (lines 11-13) and its mid-shift
   assertion; `mid != 0` and `end == 0` still hold, add the explicit `word << bits` value if useful.
2. Gate the `$FF8922` write on `_mwStart < 0`: a data write while a transfer runs is ignored (no
   `StartMicrowire`, no transfer count increase, word unchanged), matching Hatari `dmaSnd.c:1205-1215` and
   Steem's deny window. Keep `Sound.Page` byte duplication/word construction from #375 before the gate. Keep
   the mask-write abort path (`_mwStart >= 0` -> `_mwAborts++`, `_mwStart=-1`, mask updated) unchanged;
   `MicrowireChecks.TheAbort` and `IoWidthChecks.Blocks` abort row stay green.
3. Update `scn.mw.shift_orientation` `ours` to `mask=rotated data=left-shift` (agree), `scn.mw.data_during`
   `ours` to `transfers=1 mask=0FFE shift=off` (agree), `scn.mw.mask_during` stays **ours-right**
   (`transfers=1 aborts=1 mask=0000 shift=off`), `scn.mw.late_530` stays **hatari-right**, and
   `scn.mw.byte_data_lane` becomes `stored=duplicate read=left-shift` (matches Steem; oracle split vs Hatari
   remains because of Hatari's lane model). Update `sound-oracle-scenarios.tsv` verdicts/notes accordingly.
4. Run `check-sound`/`check-sound-oracles` after #375 and #376 together; the byte-data scenario depends on both.

### #377 — empty frame with repeat=1 (1 row)

Source: `SystemControlUnit.Sound.cs:121` (`AtSoundBoundary`), `:302-332` (`SoundSlot`), `:336-360`
(`SoundBoundary`), `StopIfNothingToPlay` (`:264-272`).

1. When `SoundEnabled` and `_soundFrameBase == _soundFrameTop` and `SoundRepeats`, the held boundary must not
   be detected as a frame boundary on enable/first slot: the counter fetches the first word from `_soundAddress`
   and advances; no `SoundBoundary`, no `SoundInterrupts++`, no `SoundFrameEnd` records. The empty frame keeps
   playing/advancing through the counter (both oracles document the real-STE 'A Little Bit Insane'/lazer
   behaviour) — `SoundFetches` advances while repeat stays `$03`. Do not touch repeat=0 empty stop
   (`StopIfNothingToPlay` clears SCNTL bit0, no fetch, no pulse; `IoPollChecks` row must stay green) or normal
   non-empty one-shot/repeat boundaries/pulses (check-sound-boundary 32-word rows stay green).
2. Update `scn.dma.empty_loop_sint` `ours` to `sint=0 interrupts=0` (becomes agree with both oracles). Check
   `SoundChecks`/`IoPollChecks` for an empty-repeat assertion; add a `check-sound-boundary` or suite row if
   needed to lock “counter advances, no SINT, SCNTL stays `$03`”.

## §2 — final bar and close-out

- `check-sound-oracles` prints **`sound-oracles PASS — ...`** with 0 FAIL; update all affected `ours` cells and
  verdicts in `sound-oracle-probes.tsv` / `sound-oracle-scenarios.tsv`; remaining `DIFF` rows are only open
  high-lane splits if any, and `SPLIT` rows have a verdict/note. Quote the final summary (`agree/diverges-both/
  split` counts) in the close comment/record.
- Existing checks after their necessary row updates: `check-sound-boundary` PASS, `check-sound` PASS,
  `check-ste-identity` PASS (new 64-byte rows), `check-io-widths` PASS (new page/SAMPMOD rows and updated
  registry), `check-io-poll`/`check-tone`/`check-view` PASS (check `IoPollChecks` stopped counter row stays
  green; `CheckView` direct Sound.Page callers compile), Debug **and** Release builds 0 warnings/0 errors.
- `TMPDIR=/opt/data/cache/scratch-sound-cpu-fixes bash scripts/validate.sh` PASS on the clean tree. If the
  sound fixes move the boot pair (`run.digest`/`run.stream`/`_frclock` or the SCU/MFP trace chains), report both
  boots (branch and parent on the same host) and ask the owner for the bless; never self-bless
  `EXPECT_DIGEST`/`EXPECT_STREAM`/`EXPECT_MONO_DIGEST`/`EXPECT_MONO_STREAM`. Run `scripts/cpu-shape-check.sh
  origin/main` on a quiet tree if the machine path moves.
- Commit per ticket or coherent pair (PSG #370/#371; DMA #372/#373; page/SNDCS #374/#375; Microwire #376;
  empty #377) with the updated `sound-oracle` TSVs in the same commits; amend design/sound-path.md,
  design/system-control-unit.md, `design/board-inventory.md` if a pin prose changes, and the suite check
  comments per slice. Every commit must leave the suite PASS.
