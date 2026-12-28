# The Blitter (U101): a loop of reads, a window of its own, and a register file that is the chip

The part is a bus master that copies words. Its design in this model is one loop iteration per **bus
access**, a 16-entry operation table plus a 4-entry halftone merge, a 31-stage skew window, three
end-mask registers the *guest* computes, a 7-bit window counter of its own `AS` edges, and a grant relay
it passes to the System Control Unit. It owns no line mode, no mask arithmetic and no priority.

**Status**: design note (2026-12-03), from ticket
[#30](https://github.com/laurentprudhon/the-st/issues/30)'s rulings and
[ADR 0019](../docs/adr/0019-the-bus-is-owned-in-turns.md). **As built 2026-12-06 (#164)**: §2–§7 are
the code (`src/TheST.Machine/Chips/Blitter.cs`) and `check-blitter` grades them row for row; §8's
decode is still #165's. Study:
[`research/blitter-implementation.md`](../research/blitter-implementation.md) §1, §3, §4, §6, §8.
Board: [`design/board-inventory.md`](../design/board-inventory.md) §3.2. Open measurements:
[#103](https://github.com/laurentprudhon/the-st/issues/103).

## 1. Why it is a chip, and what that costs

The board this model *is* fits a discrete `U101` (`C101643`, PLCC68). The later CA4003290 revision folds
the same function into `U400` and does not fit `U101`; **the model chooses the discrete board** — that is
the owner's ruling of 2026-12-03 — because with the function inside the memory controller the grant
relay, the wired-OR request and the 64-access phase between two masters have no wires to be seen on.

What it costs: the register block is a crossing, the blit's accesses are 16 000–48 000 bus cycles for a
full screen (1.4–4.2 ms of host time, measured per the boot's ~88 ns a pop), and four pads exist only to
pass a grant. What it buys: `#103` tests 1 and 7 have a referent, and a HOG blit halting the CPU and a
disk burst pre-empting a blit are observable rather than internal policy.

## 2. The surface

The programmer's model is the manual's register map and nothing else: **31 word locations**, `$FF8A00` to
`$FF8A3D`, of which the first sixteen are the halftone RAM words (`$FF8A00`–`$FF8A1E`, even addresses).

| addresses | register | storage |
|---|---|---|
| `$FF8A00`–`$FF8A1E` | halftone RAM, 16 words | 256 bits, **dual-ported** (a write is visible to a blit in flight) |
| `$FF8A20`/`22` | source X/Y increment | latch, 15-bit sign-extended at use |
| `$FF8A24` | source address | the address adder's register |
| `$FF8A28`/`2A`/`2C` | end masks 1/2/3 | latches |
| `$FF8A2E`/`30` | destination X/Y increment | latches |
| `$FF8A32` | destination address | the address adder's register |
| `$FF8A36` | words per line (`X COUNT`) | **the counter itself** — reading returns what is left |
| `$FF8A38` | lines per block (`Y COUNT`) | **the counter itself** |
| `$FF8A3A` | halftone op (`HOP`) | latch, bits 0–1 |
| `$FF8A3B` | logic op (`LOP`) | latch, bits 0–3 |
| `$FF8A3C` | control: `BUSY` 7, `HOG` 6, `SMUDGE` 5, line number 0–3 | latches; a read returns the live byte (line number included) |
| `$FF8A3D` | `FXSR` 7, `NFSR` 6, `SKEW` 0–3 | latch |

**The strobes are the decode.** A **word** write lands both halves of its location. A **byte** write
lands only on the four byte fields — `$3A` `HOP`, `$3B` `OP`, `$3C` the control byte, `$3D`
`FXSR`/`NFSR`/`SKEW` — because the die's own selects give each of them its strobe (`stBlitter.sv`:
`if (SEL[REG_1A] & !UDSn) HOP <= …; if (SEL[REG_1A] & !LDSn) OP <= …`), and a byte write to a **word**
register is dropped, because that select needs both (`wrWordSel = !LDSn & !UDSn`). A **byte read is
answered**: the read mux drives the whole word for either strobe (`csRdSel`), so the CPU takes the lane
it asked for and `tas $FF8A3C` reads the live status byte — which is exactly EmuTOS's wait loop
(`vdi_raster.c`: `lea 0xFFFF8A3C,a0 / tas (a0) / jbmi`).

> **Correction — 2026-12-06 (#164).** This paragraph said *"**Word-only.** A byte access to any of these
> is dropped … That is why the part has `UDS` and `LDS` at all"*. The premise was a misreading of the
> strobes: on the die `UDS`/`LDS` **select which byte of a shared word is written**, and only the word
> registers need both. The live path settles it without a board — EmuTOS declares the four fields as
> `UBYTE` (`include/blitter.h`: `hop`, `op`, `status`, `skew`) and polls with `tas` — so a model that
> dropped byte accesses would leave `LOP`/`HOP`/`SKEW` unwritten and read `BUSY` as zero. The doors
> landed with the engine, and `check-blitter` grades both halves: a word register's byte write is
> dropped, the four byte fields take their own, and the status byte answers a byte read.

`$FF8A3E`/`$FF8A3F` are not registers. The decode window that refused `$FF8A00`–`$FF8A3F` until 2026-12-09
(#165) is gone — the block answers from the register file — and inside the window the die's last select
answers zero (`4'hF: ioOut = '0`).

## 3. The register file

- **One storage per register.** The counts *are* the counters and the addresses *are* the adder's
  register (`BLTADD`), which is why a read mid-blit answers the remaining count and the current pointer,
  and why `BUSY` 0 → 1 resumes from the same word with no reload.
- **`BUSY` is set at the end of the control write.** A read between that write and the first access
  answers `BUSY = 1`, the counts full and the addresses at their start values — and that read is a bus
  access, so the window counter (5) counts it.
- **No lockout.** A mid-blit write takes effect; only the control byte's bit 7 carries a meaning
  (stop/resume). In practice such a write can only land in the CPU's own window.
- **The halftone RAM is dual-ported on the die**, so a mid-blit write to it changes the pattern the blit
  is using. That is a behaviour, not an edge case.

## 4. The loop: one iteration per access

A word costs **4 clocks when nothing is read, 8 when one operand is read, 12 when both are**, and every
access is 4 clocks of the bus. The loop resumes once per access — the bus cycle is the unit of suspension
(ADR 0019 §5) — so a word is 1, 2 or 3 iterations, and a line of 16 words is 16, 32 or 48.

**The read set is derived, not declared.** The destination is read iff the operation's result depends on
it (or the end mask is not `$FFFF`, or `NFSR` adds the line's last destination read); the source is read
iff the operation names it. That is the same table the value comes from, so the clock cost cannot disagree
with the value. The derivation reproduces Hatari's sixteen declared flags row for row (`blitter.c:697`),
which is the witness that the table is the manual's:

| `LOP` | expression | reads S | reads D |
|---|---|---|---|
| 0 | `0` | — | — |
| 1 | `S ∧ D` | ✓ | ✓ |
| 2 | `S ∧ ¬D` | ✓ | ✓ |
| 3 | `S` | ✓ | — |
| 4 | `¬S ∧ D` | ✓ | ✓ |
| 5 | `D` | — | ✓ |
| 6 | `S ⊕ D` | ✓ | ✓ |
| 7 | `S ∨ D` | ✓ | ✓ |
| 8 | `¬(S ∨ D)` | ✓ | ✓ |
| 9 | `¬(S ⊕ D)` | ✓ | ✓ |
| A | `¬D` | — | ✓ |
| B | `S ∨ ¬D` | ✓ | ✓ |
| C | `¬S` | ✓ | — |
| D | `¬S ∨ D` | ✓ | ✓ |
| E | `¬(S ∧ D)` | ✓ | ✓ |
| F | `1` | — | — |

`HOP` is the four-way pre-merge of the destination operand's source side: `0` all ones, `1` the halftone
word, `2` the skewed source, `3` source AND halftone. The die is one `BITBLT` macro with a 16-entry and a
4-entry table and 50 conditional-inversion cells; the code is one function over the two tables, with the
sixteen rows written out as named comments so a reader can check them against the manual.

**Skew.** 31 stages, `SKEW` 0–15, a 32-bit remainder primed by the line's first source word; `FXSR`'s
extra read at each line's start **only when the operation reads the source** (the study's "even when it is
not needed" is corrected: Hatari `blitter.c:732` and Steem SSE `blitter.cpp:249` both gate it, and the
manual's sentence is "a read will only be performed if it is required") and it steps the source pointer by
X, always (`blitter.c:736`). `NFSR` suppresses the line's last source read and, in exchange, forces that
line's last destination read. At every word with `x_count == 1` and `NFSR` set the model follows Hatari's
corner by the owner's ruling of 2026-12-28 (`design/emulator-limitations.md` B7): the only word of a one-word
line performs its source read, the last word of a longer line has it suppressed, and at both the remainder
shifts and fills from the last bus word before the LOP and again after the write (`blitter.c:762-766`,
`:782-786`) — Zietz's hardware capture at `SKEW 0`, Hatari's model and not the chip's at `SKEW ≠ 0`; on
`#262`'s longer line the corner produces the same six words (§8.1).

**End masks.** The chip never computes one: the guest writes the three, and the chip selects by position —
mask 1 for a line's first write, mask 3 for its last, mask 2 between; `X COUNT = 1` makes the first write
the only one, so mask 1 applies. The merge is `(op & mask) | (destination & ~mask)`, and a mask other than
`$FFFF` costs a destination read. The *formula* for building a mask is a caller's (`ours`: `k+1` bits for a
line ending at pixel `k`, the published table read as indexed by the pixel after the last,
`design/emulator-limitations.md` B5).

**Addresses.** Each access steps the pointer by the 15-bit sign-extended increment; the negative,
zero (common) and in-place (`source == destination`) cases are the same arithmetic, and the in-place case
reads before it writes because the read is part of the same word.

## 5. The window

`BUSY`'s write opens a **7-bit counter of `AS` falling edges** — the blitter's own, not a scheduler
deadline. It times out at 64, at which point the chip releases `BGACK` and re-requests. The CPU's accesses
inside the 4-clock start latency count too, which is why the published measurement is 63 data accesses and
not 64 (B1). `HOG` gates the timeout only: it keeps the CPU's share, and it does not stop the disk from
pre-empting, at an access boundary.

The blit's state — pointers, remainder, counters, the halftone line — survives the hand-over, so a release
can fall inside a word's read-mix-write.

## 6. The handshake

`BR` (pad 30) wired-OR with the System Control Unit's; the CPU's grant arrives on `BGI` (28) and leaves on
`BGO` (37) for `U400`; the acknowledge leaves on `BGACK` (29) and the System Control Unit's acknowledge
comes back on `BGKI` (40). The chip requests only when `BR` is free — the published politeness rule — and
takes the bus 4 clocks after the grant (the CPU's cycle finishes first, which is the window in which part
of the next instruction runs).

## 7. The interrupt

`INT` (41) is `BUSY` duplicated as a **level**, through `XBLTINT` and `U400.60` to the MFP's `GPIP3`. A
level cannot interrupt twice, so software takes it as an edge (`AER` bit 3); the model presents the level
and lets Timers and events apply its own edge rule.

## 8. The absent/stub contract, and the decode flip

`$FF8A00–$FF8A3F` **faults** today, and EmuTOS detects the blitter *by that bus error*: decode it before
the path can complete and the AES believes in a blitter it must use. So the block keeps faulting while the
core's arbitration unit, the wire set and the chip's internals land, and the chip is exercised through the
harness's own entry points in the meantime.

The flip is its own commit and its witness is a **pixel-identical desktop**: the same TOS, before and
after, draws the same frame, and a difference localises the bug by its shape — a whole column is the end
mask, the last word of every line is B5, a diagonal edge is the skew.

> **What the flip inherits — 2026-12-06 (#164).** The engine is graded and the register file answers as
> §2's correction says, so the flip is a decode and not a build. Four facts its session needs first: the
> AES's live path is **no-HOG** (`BLITTER->status = BUSY`, the `HOG` bit clear) and it **polls with
> `tas $FF8A3C`**, so the window's yield-and-re-request and the status byte's read are on the critical
> path, and the CPU's poll loop is what pumps the counter; `op`, `hop`, `skew` and `status` reach the
> part as **byte writes**; `$FF8A3E`/`$FF8A3F` answer zero inside the window; and the line to remove is
> `SystemControlUnit.AccessIo`'s `$FF8A00–$FF8A3F` fault branch. One instrument moves with it too —
> `check-scu-trace`'s absence probe names this range and asserts a bus fault, so it must be re-pointed
> at a range that is still empty. And the boot pair **will move**: a detection that succeeds is a guest
> taking a different path, and the pair is re-blessed after the owner's eyes, not before.

> **Landed 2026-12-09 (#165), and what the flip cost.** The branch is gone; U101 answers `$FF8A00–$FF8A3F`
> and counts every access through the door (`RegisterAccesses`). The guest's behaviour differs **at the
> detection and nowhere else**: TOS's `_check_read_byte` (`$E00C44`) no longer faults, `_has_blitter`
> becomes 1, the VDI takes its no-HOG start and the AES's text and icons are drawn by the blitter —
> **5 transfers, 400 accesses, 10 grants, 5 yields** in the colour boot, 2 transfers on the mono tube.
> Costs: one fewer bus fault (16 → 15), the bus-error frame not walked (2 348 fewer instructions, 2 256
> fewer bus cycles), and six more exceptions — the `INT` level (BINT through `GPIP3`) once per transfer
> plus one. The witness held: `boot --frame-out` on both sides is 840 × 284 with the same sha256,
> **0 of 238 560 pixels differ** — the AES's drawing by U101 *is* the desktop the CPU drew, which is the
> evidence that the loop, the masks and the LOP agree with the die over these transfers. The absence probe
> moved from `$FF8C00` (which answers: it is inside the Shifter/DMA window) to `$FF9600`, and
> `boot-scu-wakes` was re-blessed with the pair: 4 042 404 → 4 042 403 wakes, top rung
> `5d6f8bc2…` → `97f24a82…`.
>
> **One defect the flip found, in U101's own loop.** `Run()` drains `Wires.Bus` before it reads its
> command, so the first blit after an idle period asked a cursor 301 645 records behind the ring
> (assertion 8, `cursor 137 589 565` against `137 891 210`) — no boot had ever reached the path, because
> no boot had ever blitted. An idle part has no window open (`Start` re-anchors the cursor at the `BUSY`
> write), so the leftover cursor is a number the next `Start` overwrites; the fix is that one branch, and
> it is the flip's first commit.

## 8.1 As built (#164), and the choices the code had to make

> **Landed 2026-12-06 (#164).** `Chips/Blitter.cs` holds §2–§7; `check-blitter` (95 assertions) grades
> them, the boot pair is **unchanged** (`0eb8eb6f…` / `39b7a60b…`, `instructions` 6 203 510, desktop
> 787), and the decode is still shut. What follows is what the prose left open, written down where the
> next stage reads it.

- **One word is one register-file location, and two byte registers are its halves.** `$FF8A3A` is
  `HOP` above and `LOP` below; `$FF8A3C` is `BUSY`/`HOG`/`SMUDGE`/line above and
  `FXSR`/`NFSR`/`SKEW` below — the RTL's own read mux (`stBlitter.sv`, `ioOut`). The die writes each
  half with its own strobe (§2's correction), so `Register` takes the **byte offset with its lane** and
  lands a byte write on those four fields only; a word write sets both halves at once, which is how a
  harness sets the control byte and the skew together.
- **The loop's per-word progress is state, not arithmetic.** Which access a word is on — `FXSR`'s
  extra read, the source read, the destination read, the write — is four flags that survive the bus
  going back, so a window's release may fall inside a word and the resume costs no second read
  (measured: `check-blitter`'s pause row, one source read across 0 → 1 → 0 → 1).
- **The window counts both masters' `AS` edges, and the yield waits for the counter to wrap.** The
  counter is reset only while `BUSY` is clear (`stBlitter.sv`: `if (!busy) tmoCntr <= 0`), so at 64 the
  chip gives the bus back and re-requests when the counter passes 128 — i.e. after the other master's
  own 64 accesses. Two consequences, both measured: a CPU access inside the four-clock latency makes
  the first window 63 (B1, `check-blitter`'s scripted-edge row), and a **halted** guest stalls a shared
  blit, which is why the manual's restart loop polls `BUSY` and a HOG blit completes behind a `STOP`.
  A pause resets the counter with `BUSY`.
  **Correction — 2026-12-09 (#193):** "behind a `STOP`" is the microcode's stop, not the part's ear.
  While it serves the bus a stopped CPU still hears its interrupt pads — the edge latch is the die's
  and is set by the transition, never by the boundary that would have taken it — so `IPL` is a wake
  source in the stopped part's bus service too, and the request waits for the release instead of being
  missed for the length of a blit (a HOG full screen is 512 000 ticks and 254 interrupt records; the
  wait had been armed on `BR`/`BGACK` alone).
- **The handshake's intervals.** `BR` goes up four clocks after the control write, `BGACK` four clocks
  after the grant, and the release four clocks after the last access — intervals computed from state,
  never a `nextDeadline` (ADR 0019 §7). Politeness is read off the net's level with this chip's own
  driver out of it, and the cursor is taken **before** the level is read so a release that lands in
  between is not missed.
- **A master's word cycles are not records.** The blitter performs its access through
  `SystemControlUnit.MasterWordCycle` — the same decode the CPU's cycles use, one word of RAM or ROM
  per access, a faulted cycle answering 0 — and publishes nothing on `Wires.Bus`, exactly as the disk
  burst's eight words go unrecorded (`design/crossings.md` §5). The crossings a blit costs are the six
  ownership records a window.
- **`INT` is a pin level, driven, never a wire.** `Pads.INT` answers `BUSY`, and every `BUSY` edge
  drives the MFP's `GPIP3` through `IGpipPins.DrivePin` (active low). The blitter never drives it while
  idle, which is why a machine that never blits cannot move.

**Two divergences between the sources, recorded rather than smoothed over.** (1) *`NFSR`'s exchange*:
the manual says the suppressed read is replaced by a destination read, and the design takes it (§4);
Hatari's table does not (`blitter.c:772`: *"Atari's doc wrongly states that NFSR can also do a RMW, but
only mask can"*), and the RTL's `haveRmDest` has no `Nfsr` term. The model follows the **manual** — a
documented sentence over a model's note — and the condition is the manual's own ("if the read is
suppressed"), so a fill with `NFSR` gains nothing. `check-blitter`'s suppressed-read row witnesses the
exchange as a *mix* (one source read, one destination read, four accesses) because the count alone
cannot tell it from two source reads. (2) *What a suppressed read leaves in the remainder*: the manual says nothing, the RTL
shifts at the *write* cycle (`nfsrCycle = bltActive & writeCycle & Nfsr & XC1`) and fills the half a
read would have filled from the bus latch, Steem SSE reproduces that latch verbatim (*"whatever
garbage is on the data bus is still latched into the skew buffer (stBlitter.sv, bugrepro.msa)"*,
`blitter.cpp:402`) while also shifting at the read (`:281`), and Hatari shifts at the read and fetches
its last bus word (`blitter.c:544`). **The model takes the latch and the shift together, and takes the
operand after the shift** — the suppressed word moves the remainder and the LOP sees the new window, with
`$FF8A3D`'s SKEW applied as it is to every other word. The three models differ in *where* in the cycle the
shift is sampled, not in whether the shifter moves, and the guest decides that: `#262`'s measurement is the
AES redrawing a desktop icon through U101 with `NFSR`, `SKEW 4` and a line two source words wide — with the
shift sampled *before* the operand the icon is drawn once and identical to the CPU path's own drawing;
sampled after it (the remainder simply untouched, which is what this model did until `#262`), the line's
last word repeats the previous word's window and the cell gains a band exactly one `SKEW` wide, 4 pixels at
its left edge, in all four planes. `check-blitter` grades that: three words a line, two source reads,
reversed, `SKEW 4`, a destination poked `$1234` so the latch is distinguishable from a zero fill and from a
repeat of the last read — `$4000 $3444 $1337 $2000 $1222 $0111`, its arithmetic written out in the row's own
comment. **The corner is Hatari's at every word with `x_count == 1`** — the owner's ruling of 2026-12-28
(`design/emulator-limitations.md` B7): the last word of a longer line (whose source read is suppressed,
Hatari's flag set at `x_count == 2`) and the only word of a one-word line (whose source read still happens
— the flag is never set). At that word
`SourceShift(); SourceFetch(true)` runs before the LOP and again after the write (`hatari/src/blitter.c:762-766`,
`:782-786`), each time filling the remainder from the last bus word — the destination read when there is
one, the source read otherwise — with no bus read. At `SKEW 0` that reproduces Zietz's hardware capture
(`blitemu.c` + `test_out.txt`: forward + `NFSR` writes the latch's own word, reversed + `NFSR` writes the
source words); at `SKEW ≠ 0` no hardware capture exists and this is Hatari's model, not the chip's — a
ruling, not a measurement. On `#262`'s three-word line the corner produces the same six words
(`$4000 $3444 $1337 $2000 $1222 $0111`; the destination poked `$1234` so the latch is distinguishable from a
zero fill and from a repeat of the last read) — Hatari agrees with the guest on the pre-LOP shift, and the
2026-12-12 note's aside that Hatari "fires nothing at all" on a longer line was a misreading of its gate.
The second shift is invisible inside a transfer (the next line's pre-LOP fill overwrites it) and shows only
in the remainder the next transfer reads; `check-blitter` grades it there (`$300F`, not `$400F`).
`X COUNT > 1` with `NFSR` still has no published coverage at all — B7's Q3 stays split: the guest's shape is
kept, the corner is Hatari's.

## 9. What this design does not do

- **No line mode.** `SMUDGE` with `X COUNT = 1` is the line case; there is no octant, no accumulator.
- **No mask arithmetic**: the guest computes the masks, the chip merges.
- **No priority**: politeness on `BR`, and the CPU yields by the manual's sentence.
- **No bus-error behaviour**: a `BERR` in flight is B8, still `open`; `busEnd`'s RTL reading terminates the
  cycle and nothing else in the record says anything.
- **No `XCS`/`XIDS` decision**: B9, the symbol has neither pin; the decode runs off `FC0–FC2` and the
  address.
- **No HOG flag inside the loop**: `HOG` is read by the window, not by the operation.
