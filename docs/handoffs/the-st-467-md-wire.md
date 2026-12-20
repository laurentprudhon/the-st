# #467 — the internal slot's answer still costs six clocks: the shared `MD` wire and the video's group deliveries

> **Brief for the session that takes #467, written 2026-12-20 on `origin/main` `67f62bc0`** (after #452's
> landing `3f77b73b`, #447's `a47d4558` and #456's `67f62bc0`; `src/TheST.Machine` is byte-identical
> between `a47d4558` and `67f62bc0`, and the trace in §1 was taken on `a47d4558`; the §0 readings were
> re-taken on `67f62bc0`). Ticket **#467**, the residue #452's closing session filed. **No branch exists
> for it** — §0 creates `467-md-wire`. Evidence outside scratch: `/opt/data/cache/stuck2-452/` (Hatari
> oracle, sitting-1/2 traces) and `/opt/data/cache/scratch-467/` (this brief's trace and clock dump).
> `gh issue edit 467 --add-assignee @me` when this file lands.
> **Small alternative:** #461 (catalogue gaps and packed-Pea call shapes, analysis-only) or the S5 sound
> residues #450 / #451; the owner picks between them and #467.

## 0. The one thing first — copy-paste

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-467; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 467-md-wire /opt/data/the-st-wt/467-md-wire origin/main
cd /opt/data/the-st-wt/467-md-wire

# the two corpus links and the vendor tree are git-ignored, not tracked: a fresh worktree has none
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh            # prints "have <file>" when the symlink reaches the shared copy; fetches at the pin otherwise
cp -a /opt/data/the-st/roms/. roms/          # the TOS image and its .sym are not tracked; every boot and trace check needs both

dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=./tools/validation-harness/bin/Debug/net11.0/validation-harness
$H cpu-tests --corpus mame | grep -E "passed|opcode files|exact-clock tests"
        # cpu-tests: 317,500 / 317,500 passed, 0 failed
        #   opcode files            127
        #   exact-clock tests       317,500 (4 x bus + internal == length: 100.0 %)
$H check-phases | tail -1     # phases PASS
$H check-bus    | tail -1     # bus PASS
$H check-video  | tail -1     # video PASS
$H check-picture | tail -1    # picture PASS
$H check-blitter | tail -1    # blitter PASS
```

Every line above was run on `67f62bc0` (the block is the brief's own throwaway worktree, executed and
removed; the readings are re-taken, not inherited from the ticket). A red `cpu-tests` row before you change
anything is not this ticket's; a red `check-*` is the tree you actually have.

## 1. The defect in numbers (machine of `a47d4558` = `67f62bc0`)

### 1.1 What the answer rule is now, and why two clock counts still show

`SystemControlUnit.AckStrobe(assertion)` (`src/TheST.Machine/Chips/SystemControlUnit.Phases.cs:131`),
after #452:

```
answer = earliest instant ≡ SlotTicks (8) mod CycleTicks (16)  at or after  assertion + CycleTicks
```

- An assertion already standing in the **external slot** (phase 8 of the 16-tick window) is answered
  16 ticks (4 clocks) later — the zero-wait cycle.
- An assertion standing in the **internal slot** (phase 0) loses that slot and is answered 24 ticks
  (6 clocks) later. That is design §3's "a slot's worth of waiting costs 250 ns = two clocks".

Every answer lands at phase 8 (the rule snaps it there). An instruction's entry timestamp reads phase
8 in 52 256 of the 52 585 trace lines and phase 0 in 329 (register-only instructions whose preceding
2-clock internal state left the chip at phase 0). Internal states cost whole clocks; the only way the
phase moves is a **2-clock internal state = 8 ticks**, so:

| internal clocks since the last answer | next assertion's phase | the access costs | excess |
|---|---|---|---|
| 0 (or any multiple of 4) | 8 | 4 clocks (answer at phase 8, 16 ticks on) | 0 |
| 2 (or 6, 10 — ≡ 2 mod 4) | 0 | 6 clocks (answer at phase 8, 24 ticks on) | +2 |

Two such 2-clock states in one instruction (one before each of its two accesses, as `leax0`…`leax4`
does) pay twice.

So the law the session is removing is: **every bus access that follows an odd number of 2-clock internal
states since the previous answer pays +2 clocks** (a 4-clock internal state keeps the phase at 8).

The two M68000 scripts that make the demo pay, read at `src/TheST.Machine/Cpu/M68000.Scripts.cs`:

- `LEA (d8,PC,Xn),An` (`leax0…leax4`, `LeaAsync` :6944, the dais case :6997–7023): `await IdleAsync()` (2) → `await FetchAsync()`
  (the index word: asserted at phase 0 → 6) → `await IdleAsync()` (2) → the trailing fetch (phase 0 → 6)
  = **16 clocks**, corpus 12 (bus 2, internal 4). Both accesses of that form pay.
- `DBcc` (`DecrementAndBranchAsync` :7623): `await IdleAsync()` (2) → read (phase 0 → 6) → read
  (phase 8 → 4) = **12 clocks**, corpus 10 (bus 2, internal 2).
- `BRA.S *` (the idle spin `$213D0 60fe`, the `Bcc` family): 2 internal + read at phase 0 (6) + read (4)
  = **12 clocks**, corpus 10 (bus 2, internal 2) — the single biggest payer in the field (§1.2).
- `LEA (d16,PC),A1` (`43e9`), `ADDI.W #,D6` (`0646`), `ADDQ.W #2,An` (`5449`), `MOVE.L A1,(xxx).W`
  (`21c9`), `MOVE.B #,(xxx).W` (`11fc`) and the other loop instructions have no 2-clock state in front
  of a read: they read their table figure (8 / 8 / 8 / 16 / 16).

Corpus figures above are from `cpu-tests --corpus mame --clocks /opt/data/cache/scratch-467/all-clocks.tsv`
(columns `file name length our_bus our_internal our_total … vector`; keep `vector == 0` rows — the
others are the fault-path lengths of the same opcodes: `205a` reads 12 clocks on its clean row and 58
on its fault row).

### 1.2 Per field (VBL → VBL), one fixed machine, four consecutive fields

Trace: `/opt/data/cache/scratch-467/tr/trace.txt` (52 585 lines, frames 7730–7734, taken with the probe
of §6 on the braindamage replay).

| reading | measured (`a47d4558` = `67f62bc0` machine) | Hatari 2.6.1 (sitting-2 log) |
|---|---|---|
| instructions a field (VBL→VBL) | 10 508 / 10 508 / 10 513 / 10 530 | 10 347 / 10 366 / 11 270 |
| `$213D0 bra.s *` spins a field | 5 435 / 5 438 / 5 427 / 5 408 | ≈4 600 |
| field length | 160 256 clocks (641 024 ticks) | — |
| heavy path `$21634` → `$2168c rte` | **83 276 clocks** | — (the log carries the PC stream, not the `rte`) |
| VBL (`$0c3062`) after the heavy entry | **+36 904 clocks** | the VBL is a raster instant: Hatari reaches it 1 236 instructions in |
| instructions from the heavy entry to the VBL | **1 181** | **1 236** (identical stream) |
| first stream difference from hit 5's `$21634` | at index 1 181: our `$0c3062` (VBL), Hatari's `$021734` | — |

The heavy entry is `hit 1` at clock **4 954 740 456** (frame 7730), line 235, cyc 510 (`tbe 6264`,
`dec 1545973`, `der 3091946`); the next hits are 641 024 ticks apart (one field). The VBL handler's own
`rte` is at `$21604`, 460 clocks after the VBL. The stream is identical for all 1 181 instructions, so
the index gap is **time**, not code: the wait states of §1.1 (plus §1.6) make each instruction dearer.

### 1.3 The `$21718` loop — the one place where every clock is visible

75 iterations a field (375 entries in five frames). One iteration, measured entry-to-entry
(the clock column is ticks; `dur / 4` is clocks):

| pc | opcode | instruction | measured | corpus | excess |
|---|---|---|---|---|---|
| `$21718` | `205a` | `movea.l (a2)+,a0` | 12 | 12 (bus 3) | 0 |
| `$2171a` | `36fc` | `move.w #imm,(a3)+` | 12 | 12 | 0 |
| `$2171e` | `26d8` | `move.l (a0)+,(a3)+` | 20 | 20 | 0 |
| `$21720` | `36d8` | `move.w (a0)+,(a3)+` | 12 | 12 | 0 |
| **`$21722`** | **`41f0`** | **`lea (d8,pc,xn),a0`** | **16** | **12 (bus 2, int 4)** | **+4** |
| `$21726` | `21c8` | `move.l a0,(xxx).w` | 16 | 16 | 0 |
| `$2172a` | `21c9` | `move.l a1,(xxx).w` | 16 | 16 | 0 |
| `$2172e` | `31fc` | `move.w #imm,(xxx).w` | 16 | 16 | 0 |
| `$21734` | `11fc` | `move.b #imm,(xxx).w` | 16 | 16 | 0 |
| `$2173a` | `5449` | `addq.w #2,a1` | 8 | 8 (bus 1, int 4) | 0 |
| `$2173c` | `5448` | `addq.w #2,a0` | **168** | 8 | **+160 (blit §1.6)** |
| `$2173e` | `21c8` | `move.l a0,(xxx).w` | 16 | 16 | 0 |
| `$21742` | `21c9` | `move.l a1,(xxx).w` | 16 | 16 | 0 |
| `$21746` | `31fc` | `move.w #imm,(xxx).w` | 16 | 16 | 0 |
| `$2174c` | `11fc` | `move.b #imm,(xxx).w` (starts blit 2) | 16 | 16 | 0 |
| **`$21752`** | **`43e9`** | **`lea (d16,pc),a1`** | **172** | **8 (bus 2)** | **+164 (blit §1.6)** |
| `$21756` | `0646` | `addi.w #imm,d6` | 8 | 8 (bus 2) | 0 |
| **`$2175a`** | **`51cf`** | **`dbf d7,$21718`** | **12** | **10 (bus 2, int 2)** | **+2** |

Iteration: **568 clocks measured** = 238 nominal instruction clocks + 320 for the two blits + 6 wait
states + 4 on the second blit. 75 × 568 = **42 600 clocks a field**, of which 75 × 6 = 450 are the
phase-0 wait states and 75 × 4 = 300 the second blit's extra four clocks.

### 1.4 The wait-state bill of a field

Measured directly, the two certain items:

- **the idle spin**: 5 435 × `12` instead of `10` = **10 870 clocks** (6.8 % of the 160 256-clock field);
- **the `$21718` loop**: 75 × 6 = **450 clocks**;
- the remaining instructions that read one clock over their corpus figure (the same +2 rule: `swap`,
  `move.w (d8,a2,xn),d3`, register shifts …, all rare) add a few hundred: a decode-accurate census is the
  session's if it wants the exact total (a naive opcode join against the `--clocks` dump does not work —
  the dump keys by family file and name and 1 276 of the 10 507 instructions of a field are not in it;
  instructions carrying a blit stall dominate the residuals; see §6's warning).

So the order of magnitude is **~11 400 clocks a field, ≈7 %**, and the idle spin alone is ~91 % of it.
Removing it is what moves our stream toward Hatari's 1 236 instructions in the same 36 904 clocks.

### 1.5 The one collision that makes the rule 6 clocks: the shared `MD` wire

`Wires.Md` has **two writers**: the System Control Unit's bus answer and the video's group delivery —
both `Write(instant, Wires.Md, 0xFFFF, value)`:

- **the CPU's read data**: `SystemControlUnit.PerformBusCycle` writes the read word on `Wires.Md` and
  then the `Wires.Answer` record at the same instant (`src/TheST.Machine/Chips/SystemControlUnit.cs`,
  lines 787 (interrupt acknowledge) and 806 (ordinary access); consecutive statements, no `await`
  between them, so the two records are adjacent in sequence).
- **the video's fold**: `SystemControlUnit.DeliverGroup` (`Chips/SystemControlUnit.Raster.cs:809–819`)
  writes **four** `Wires.Md` records and then one `Wires.Group` record at the group's instant, every
  `GroupTicks = 4 * CycleTicks = 64` ticks, on a phase-0 instant (instants ≡ 16 mod 64, i.e.
  `PhaseInWindow == 0`).

The two consumers read `MD` differently:

- the **Shifter** reads its four words **by sequence** — `Video.ProcessGroup`
  (`Chips/Video.cs:958–966`): `int last = md.IndexBefore(record.Seq); int first = last - 3;` — and
  `FetchTimelineProjection.Of` (`src/TheST.Emulator/View/FetchTimeline.cs:195–220`) does the same;
  both are immune to another writer at the same instant;
- the **CPU** reads its data **by instant** — `M68000.EndCycle` (`Cpu/M68000.Bus.cs:328`):
  `ushort data = access.IsWrite ? (ushort)0 : _mdLog.ValueAt(answerInstant);` — and so does the
  harness's bus bench (`tools/validation-harness/BusDriver.cs:184–190`: `IndexAtOrBefore(answerInstant)`
  and an `Instant == answerInstant` equality test). `ValueLog.ValueAt(t)` returns the **last** record at
  or before `t` (`ValueLog.cs:128`), so when a CPU read's answer instant coincides with a group
  delivery instant the CPU (or the bench) can read the video's word instead of its own: the ring holds
  five `0xFFFF`-masked records at that instant.

**This is the whole reason a phase-0 answer is 6 clocks**: answering at `assertion + 16` (phase 0) is
legal for the flip-flop (see §3.B) and physically consistent with the state table, but it puts the
CPU's read-data record at a phase-0 instant — the same instant a group delivery can land on. §4 is
what happened when that rule was tried without touching the readers.

### 1.6 The two blit stalls: 160 and 164 clocks against Hatari's ~537-clock iteration

The `$21718` loop's two sprite blits are 20-word HOG blits, `LOP=3` (per word: one source read, one
destination write): `design/blitter.md` §2–§4, `Chips/Blitter.cs:59–65`: `ClocksPerAccess = 4`,
`AccessTicks = 16` ticks, `WindowAccesses = 64`; 20 × 2 × 4 = **160 clocks** — the first stall measures
**160** exactly (the instruction `$2173c addq.w #2,a0` reads 168 = 8 + 160).

The second stall measures **164** (`$21752 lea (d16,pc),a1` 172 = 8 + 164): four clocks more than the
same 160-clock blit. This is a separate, unproven thing: candidates are the grant/relinquish handshake
(`Request`/`Take`/`Yield`, `Blitter.cs:436–514`, 630–695; `_requestAt = instant + AccessTicks`,
`_takeAt = Clock + AccessTicks`; the CPU's `ReturnBusAsync`, `M68000.cs:212–230`) and the phase at
which the two control writes (`$FF8A3C` via `11fc` at `$21734` and `$2174c`) start the blit. **The
model's own law is the authority for the blit cost** (`design/blitter.md`, `check-blitter`); Hatari is
an oracle for the guest's visible behaviour, not a cycle-exact blitter. Measure the two stalls with the
trace before touching the blitter, and keep any blit change a second commit.

## 2. What the tree hands you — the sites, one line each (at `67f62bc0`; unchanged from `a47d4558` for these files)

| mechanism | site | what it is |
|---|---|---|
| the answer rule | `Chips/SystemControlUnit.Phases.cs:118–131` (`AckStrobe` and its comment) | the formula of §1.1 and the doc comment that states the phase-8 rule ("cannot land inside the slot the CPU is driving … at phase 8") |
| the assertion → answer step | `Chips/SystemControlUnit.cs:436–459` (`ConsumeBusRecords` :436; `_answerInstant = AckStrobe(record.Instant)` at :453) | reads the four `Wires.Bus` records of an assertion, holds the exchange by sequence, dates the answer |
| the answer's records | `Chips/SystemControlUnit.cs:719–810` (`PerformBusCycle` :719) | writes `Wires.Md` (read data, or the vector) then `Wires.Answer`; the fault path writes only `Answer` |
| the video group | `Chips/SystemControlUnit.Raster.cs:784–819` (`FetchGroup` → `DeliverGroup`) | 4 × `Wires.Md` + 1 × `Wires.Group` at phase-0 instants every 64 ticks (`GroupTicks`, `SystemControlUnit.cs:45`) |
| the CPU's read | `Cpu/M68000.Bus.cs:310–335` (`EndCycle`), `:380` (`WaitFor(Answer)`); `Cpu/M68000.cs:147` (`_mdLog`) | `ValueAt(answerInstant)` at :328 — the instant read; `_answerSeq` already held from the `Answer` record at :316 |
| the Shifter's read | `Chips/Video.cs:958–966` (`ProcessGroup`, `IndexBefore(record.Seq)`) | by sequence — safe as is |
| the timeline view | `src/TheST.Emulator/View/FetchTimeline.cs:154`, `:195–220` | by sequence — safe as is |
| the harness's bench read | `tools/validation-harness/BusDriver.cs:148–195` (`Access` :148; the instant read at :184–190) | the same instant read as the CPU — every bench that reads `MD` goes through it |
| the log | `src/TheST.Machine/ValueLog.cs` (`DefaultCapacity = 256`, `ValueAt` :128, `IndexAtOrBefore` :111, `IndexBefore` :195) | a ring of 256 records per channel; `ValueAt` returns the last record at or before the instant; `IndexBefore(seq)` is the last record strictly before a sequence |
| the design's words | `design/system-control-unit.md` §3 lines 137–146 (the bullet "An answering instant is on the slot grid") and §5 line 190 (the CPU row of "clients and their answering instants") | the two sentences §3.A2 corrects |
| the blitter | `Chips/Blitter.cs:59–65`, `:436–514`, `:630–695`; `design/blitter.md` §2–§5 | the blit loop, the grant relay, the 64-access window |
| the rows that encode the old rule | `tools/validation-harness/PhaseChecks.cs:193–232` (`TheAcknowledge` :193; `wanted` at :209, `earliest` at :221–222, the two checks at :225 and :231); `CheckBus.cs:462–480` (the S5 row, `halves >= 8`) | the answer's formula and the "phase 8" assertion are recomputed there from the design's words |
| the corpus | `validation-harness cpu-tests --corpus mame` | the single-step path (its own bus stub, 4 clocks an access) — the control that must not move |

## 3. The asks, in order, each with its witness

### A. Remove the phase-0 slot loss (the ticket's substance)

Three candidate shapes; pick one in the first commit and say why in its message:

1. **Reader by sequence (recommended, smallest).** `M68000.EndCycle` reads the read word as the `MD`
   record immediately before the `Answer` record's sequence — `_answerSeq` is already in hand at :316
   (`md.IndexBefore(_answerSeq)`; the `Md` write and the `Answer` write of `PerformBusCycle` are
   adjacent, §1.5; use it only when the answer is not a fault — a faulted cycle writes no `Md`).
   Do the same in `BusDriver.Access` (the bench's `IndexAtOrBefore` + instant equality at :186–190: the
   record before the `Answer`'s seq). **Then** `AckStrobe` = the earliest instant on the CPU-clock grid
   (`TicksPerCpuClock = 4` ticks; the flip-flop `ICLK8B`'s edges are every 4 ticks) at or after
   `assertion + CycleTicks`:

   ```
   ((assertion + CycleTicks + 3) / 4) * 4      // = assertion + 16 for every assertion on the 4-tick grid
   ```

   Phase-8 assertions stay at 16 ticks (4 clocks); phase-0 assertions become 16 ticks (4 clocks) instead
   of 24 (6).
2. **Separate the channels**: give the video's fold its own wire (or a distinct mask/record class for
   the four words) so `MD` has one kind of reader. Larger (a new channel record is a digest-stream
   change in the machine's own vocabulary and touches `design/crossings.md` and the log readers), the
   one to take only if (1) turns out to leave a collision somewhere.
3. **Order the writes**: cannot work as stated — `DeliverGroup`'s five records are contiguous, but the
   CPU's `Md`+`Answer` can interleave with them at the same instant either way round; the sequence read
   is the one formulation that is direction-free.

**Witness for A**: on the same probe trace (`$21722` `16 → 12`, `$2175a` `12 → 10`, `$213d0` spin
`12 → 10`, iteration `568 → 558`); per-field instructions rise from 10 508 (measure the new number —
the guest idles more spins); the first stream difference from hit 5's `$21634` against Hatari's log moves
past index 1 181 toward Hatari's 1 236; `cpu-tests --corpus mame` stays 317 500 / 317 500 both columns;
`check-phases` and `check-bus` PASS.

### B. Correct the design reading the old rule rests on

`design/system-control-unit.md` §3's bullet says the answer "is the external-slot boundary (phase 8 of
the four-clock grid) at or after one full bus cycle past its assertion" and the `AckStrobe` comment says
the answer "cannot land inside the slot the CPU is driving". Read against the machine:

- the flip-flop is clocked on `ICLK8B` (8 MHz): its edges are every 4 ticks — phases 0, 4, 8, 12 — so a
  phase-0 answer is on a legal edge;
- the 8-state table (`Cpu/M68000.Bus.cs:177–226`, `BusPhaseAt`): S6/S7 are the last two halves of the
  answer span. A 4-clock cycle asserted at phase 0 and answered 16 ticks later transfers at phases
  12–16 of the window — the external slot. A cycle asserted at phase 8 and answered 16 ticks later
  transfers at phases 4–8 — the internal slot. The phase-0 answer is at least as consistent with the
  state table as the phase-8 rule.

Rewrite the §3 bullet and the §5 CPU row in place (and the `AckStrobe` doc comment): "the answering
instant is one full bus cycle past the assertion on the CPU clock's own 4-tick grid; an assertion on
the 4-tick grid is answered 16 ticks (4 clocks) later". Keep the study §5.4 sentence about a slot's
wait (it is still what a granted master or a contended slot costs, and the reference for the sound
slot's 4-word burst). If the session finds the contention story no longer has a slot-lost case for the
CPU, say so in the same commit — do not leave a sentence that describes a wait state that no longer
exists.

**Witness for B**: `check-phases` (`TheAcknowledge` — the formula's `wanted` and the `earliest` clause:
assert `measured − assertion >= WindowTicks` and `measured` on the 4-tick grid; rename the check's own
title from "every answer lands on a window's phase 8"; the assertions list at :201 covers 0, 1, 4, 7,
16, 23, 100, 4 093, 79 928); `check-bus` (`halves >= 8`, its comment at :462–467); `check-clocks` (G4)
and `check-beam` stay as they are.

### C. Re-run the gates, the bless ask, the record

A machine-side change moves the boot pair and the wake chains again, and the workload
(pops a frame) rises with the speed — the G8 budget (11.00 ms, set on 2026-12-20, `7e3be6d2`) will
likely be exceeded again. The procedure (`the-st-handoffs`, `references/fold-blessing.md`):
`scripts/cpu-shape-check.sh <parent>` + `scripts/validate.sh` on the clean committed tree; quote both
trees' boots (colour and mono pairs, desktop frames, pops a frame) and both wake chains
(`check-scu-trace --boot-only --re-bless`, `check-mfp-trace --boot-only --re-bless`) and ask the owner's
word for the folds and the budget in the same turn the PR opens. **Measure G8 on a quiet host** and
say which series is the quiet one; if a sibling session is building/booting (`ps -eo pcpu,args`), the
parent's own absolute is the tell — do not re-cut a budget on a loaded box.

Also re-check the two rows that are pinned to the boot's desktop frame: `check-disk-mediach`
(`DesktopFrame = 1 400`, its comment gives the measured 1 124 / 1 304 settle) and any fixture that
counts `dbra` iterations (`check-palette` `BusDelay = 16_895`, `check-assets` `Delay(13_700)` —
`dbra` stays 12 clocks = 48 ticks, so those stand unless the boot path changes).

## 4. The trap that already bit: the naive formula reds the boot

Tried in #452's session before the MD collision was understood: `AckStrobe(assertion) = ((assertion +
CycleTicks + 3) / 4) * 4` (a 4-clock answer for every assertion, 4-tick grid), **no reader changed**:

- `boot` never reaches the desktop (800 frames); TOS panics — 480 exceptions, 467 bus faults, 0
  interrupts taken;
- `check-io-widths` FAILs with the cheap tell: `$FF9203: $00FF → $0000 after a store of $5A` (the
  bus bench read `$0000` at an instant where its read data shared the instant with a group delivery);
- `check-reset` fails too (the same bench);
- the `Wires.Md` log at the failing answer instant shows the video's four records and the CPU's record
  at one instant, `ValueAt` returning the last writer.

So: **do not change `AckStrobe` alone.** The reader comes first or in the same commit as the formula.

Second trap from the same session: the answer is *also* read by the harness's own `BusDriver`
(`tools/validation-harness/BusDriver.cs:184`) — a fix in `M68000.Bus.cs` alone leaves every bench
(`check-video-oracles`, `check-palette`, `check-io-widths`, …) on the instant read.

## 5. The bar to reproduce (on `67f62bc0`, before any change)

- `cpu-tests --corpus mame`: **317 500 / 317 500** state, 317 500 exact-clock (100.0 %), 127 files; the
  single-step path is the control and must stay exact (its bus stub charges 4 clocks an access).
- `check-phases` PASS, `check-bus` PASS, `check-video` PASS, `check-picture` PASS, `check-blitter` PASS,
  `check-beam` PASS, `check-clocks` G4 PASS (all run on `67f62bc0`; the §0 block leaves `check-beam` and
  `check-clocks` out only for speed — run them in your own worktree).
- the probe trace (§6): fields 10 508 / 10 508 / 10 513 / 10 530 instructions, 5 435 / 5 438 / 5 427 /
  5 408 spins, 160 256 clocks each; heavy entry at clock 4 954 740 456 (frame 7730, line 235, cyc 510);
  heavy path → `$2168c rte` = 83 276 clocks; VBL at +36 904 clocks with 1 181 instructions since the
  entry; loop iteration 568 clocks with `$21722` 16, `$2175a` 12, `$2173c` 168, `$21752` 172, `$213d0`
  spin 12 clocks.
- the blessed folds (`c35a9b7a`): colour `654642d0… / 7288a4c4…`, desktop 1124, 66 450.5 pops a frame;
  mono `309aa22f… / 3ce6c8c7…`, desktop 894, 64 862.5 pops — these will move with your fix; quote them
  as the before.
- after the fix, the three readings that say A landed: iteration **558** (loop wait states gone),
  spin **10** clocks, and the first stream difference against Hatari's log beyond index 1 181.

## 6. Instruments

**The probe** (`stprobe`, in `/opt/data/cache/stuck2-452/probe/`: `Program.cs` + `stprobe.csproj`;
copy to `/opt/data/cache/scratch-467/probe`, repoint the csproj's `ProjectReference` to your
`467-md-wire/src/TheST.Emulator/TheST.Emulator.csproj`, `dotnet build -c Release` — ~0.5 s — the
probe lives outside the tree):

```sh
S=/opt/data/cache/scratch-467/probe/bin/Release/net11.0/stprobe
$S --floppy /opt/data/the-st/store/9079582d5988370c.msa \
   --insert-at 2300:/opt/data/the-st/store/e5afa1ae565c150c.msa \
   --frames 7735 --no-digest --call-lo 21634 --call-hi 21634 --call-max 8 --call-from 7600 \
   --trace 7730:7734 --out /opt/data/cache/scratch-467/tr
```

`trace.txt` is `frame clock pc opcode` (clock in ticks, 4 per CPU clock; `opcode` is the word at PC;
the trace stamps at instruction entry), `calls.txt` the `$21634` hits with
`line cyc lineTicks tbe dec der`. Other flags: `--frames-csv` (per-field digests),
`--ram-hit a,b,c` (1 MiB dumps at the hit numbers), `--picture-at F,…` (PPM of the committed tube),
`--peek F:ADDR:LEN`, `--fdc-log`, `--trace F0:F1`. Pitfalls: `--call-from F` renumbers hits from 0
(compare dumps only from the same `--call-from`); `--picture-at` needs the probe's snapshot (it takes
one itself now); a Debug probe is ~6× slower — use Release for replays.

**The clock dump** (`cpu-tests --corpus mame --clocks <file>` — a file path, never a directory):
`file name length our_bus our_internal our_total frame_pc fetch_ptr pc_counter ir_addr refetched
trailing vector`. Rows are keyed by family and name (`MOVE.l`, `… 26d8`); filter `vector == 0` for the
clean length. It is not a per-opcode table for arbitrary code (see §1.4's warning) — use it for a
specific opcode, not for a census.

**Hatari** (vendored 2.6.1-devel, the oracle of record for the guest's visible behaviour):
`/opt/data/cache/hatari-build/src/hatari`, `LD_LIBRARY_PATH=/opt/data/cache/sdl-prefix/lib`,
`SDL_VIDEODRIVER=dummy SDL_AUDIODRIVER=dummy`, `--machine ste --memsize 1 --cpuclock 8 --sound off
--vsync off --tos /opt/data/the-st/roms/emutos-1.4/etos256uk.img --disk-a <A> --control-socket <sock>`
(realtime only; swap the disk with `hatari-option --disk-a <B>` when `$F01FE == $C60A`). The existing
reference stream for the PC diff is `/opt/data/cache/stuck2-452/sit2/hatari-trace-hit5-hit9.log` (4
fields, hits 5→9); parse lines by `^0*([0-9a-f]{6}) ([0-9a-f]{4})` between the `> trace cpu_disasm` and
`> trace none` markers. The sitting-1/2 drivers are in `/opt/data/cache/stuck2-452/probe/*.py`.

**Other tools**: `check-phases`'s own assertions are the readable specification of the current rule;
`scripts/microcode-walk.py --op <hex>` walks MAME's microcode for one opcode (needs the vendor tree);
`validation-harness cpu-surface` is the freeze row.

## 7. Traps

1. **Change the reader or the channels before the formula**, or the boot panics (§4). The cheap tell is
   `check-io-widths` `$FF9203` reads `$0000`; the full one is the boot's 480 exceptions / 0 interrupts.
2. **The harness's `BusDriver` reads `MD` by instant too** (`tools/validation-harness/BusDriver.cs:184`):
   fix it in the same commit or the benches stay blind to, or red on, the collision.
3. **`ValueLog.IndexBefore(seq)` cannot be asked about a record the ring has dropped** — the 256-record
   ring: guard as the Shifter and `FetchTimeline` do (`ValueAt`/`IndexBefore` return −1 / 0). The CPU
   runs immediately after its own answer, so the record is there; a bench that lost it must read 0 the
   way the old code did.
4. **The 8-state display (`BusPhaseAt`) is computed from the two instants, not stored** — changing the
   answer's phase does not require changing `BusPhaseAt`, but check the `check-bus` S5 row's half count
   still reads `halves == 8` (a 4-clock cycle has 8 halves).
5. **The boot's desktop frame is a timeout machine** (EmuTOS's floppy probe waits out 1.5 s / 3 s
   `_timeout_gpip` timeouts chosen from the `flopvbl` MOTORON latch): a faster guest can flip one
   attempt's bit and move `_deskstart` by a whole timeout (~150 frames). Expect the folds (both tubes)
   and the wake chains to move; `check-disk-mediach`'s `DesktopFrame = 1 400` and the other timing
   fixtures (`check-palette` `BusDelay`, `check-reset` `Delayed(4_500)`, `check-assets` `Delay(13_700)`,
   `check-video-oracles` `lineStart − 8`, `check-timers-interrupts` (c) HBL handler) are calibrations, not
   laws: re-measure rather than patch a number.
6. **G8**: the corrected CPU makes the guest execute more records a frame (the fix raises pops a frame
   again); the budget is 11.00 ms (`7e3be6d2`, `G8_BUDGET` / `BootCommand.cs BudgetMs` /
   `design/validation.md` G8 row — change all three together only on the owner's word). Measure on a
   quiet host, three interleaved Release pairs (`boot --frames 1400`, parent in a worktree with this
   tree's harness); the shape script does that itself and quotes the parent's series beside the child's.
   A sibling session building or booting the box inflates **both** sides — say so and quote both.
7. **The `runs/` bulk**: every gate run leaves ~100 MB boots under `runs/<stamp>/`; prune
   `find runs -type f \( -name run.digest -o -name run.stream -o -name run.batches -o -name run.tail \) -delete`
   before a grading run (disk full aborts G8/L1).
8. **`--out`/`--failures` take a file path, never a directory**; `check-*` rows are Debug-only (the
   Release harness answers "Debug only" and that is the check's design, not a red).
9. **`--call-from F` renumbers hits** (pitfall in §6); a `--trace` run without `--call-from` on a
   boot that reaches 7 700 frames is slow — install the observers at a frame before the trace window.

## 8. Reading list

- Issue **#467** (this ticket's body, filed with the mechanism); issue **#452** and its close comment
  (the numbers before this one); `docs/handoffs/the-st-452-after-the-clock.md` (sitting 2's record — the
  witnesses, the calibrated rows, the boot's desktop move) and `docs/handoffs/the-st-452-3d-flicker.md`
  (its closing state).
- `design/system-control-unit.md` §3 (lines 135–146: the answer rule and the throughput cap), §4 (the
  owner equation, internal slots), §5 (the clients table, line 190).
- `design/blitter.md` §2–§5 (the loop, the grant relay, the 64-access window); `design/cpu-core.md` §5
  (clock laws); `design/validation.md` G4/G8 rows.
- `src/TheST.Machine/Chips/SystemControlUnit.cs` (`ConsumeBusRecords`, `PerformBusCycle`),
  `Chips/SystemControlUnit.Phases.cs` (`AckStrobe`), `Chips/SystemControlUnit.Raster.cs` (`DeliverGroup`),
  `Chips/Video.cs` (`ProcessGroup`), `Cpu/M68000.Bus.cs` (`EndCycle`, `BusPhaseAt`), `ValueLog.cs`.
- `the-st-68000-core` (the gate, the clocks' law) and `the-st-handoffs` (fold blessing, the record,
  landing) skills; the sitting-2 brief's §5 tooling notes are superseded by §6 here.
