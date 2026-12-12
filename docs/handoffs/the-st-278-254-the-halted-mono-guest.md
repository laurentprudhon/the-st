# `#278` `#254` — the halted mono guest, and the page that cannot see it

**Briefed 2026-12-12 by the session that closed `#262`, on `main` at `666ccf8`** (this host, Release
build; the numbers below re-taken there, not inherited). Two tickets in one file because they are one
phenomenon seen twice: **`#278`** is the machine (a guest on the SM124 that stops retiring instructions
~12 s after its desktop), **`#254`** is the page's inability to say so (the picture counter climbs, the
instruction count freezes, nothing names which). `#279` — the mono frame cell dividing by the colour
period — is the small, independent alternative if the halt wants more than one sitting.

**What the tickets did not know, and this file does: the halt reproduces in the harness.** `boot
--monitor mono` stops at the same instruction count as the page, in eleven seconds, with an `--out`
directory of state. The whole search is available as one command.

## 0. First, before anything else

```bash
cd /opt/data/the-st && git fetch && \
  git worktree add -b 278-mono-halt /opt/data/the-st-wt/278-mono-halt origin/main && \
  cd /opt/data/the-st-wt/278-mono-halt && \
  cp -a /opt/data/the-st/roms/. roms/ && \
  export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
         DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 && \
  dotnet build TheST.sln -c Debug && dotnet build TheST.sln -c Release && \
  tools/validation-harness/bin/Release/net11.0/validation-harness \
      boot --monitor mono --frames 1600 --keep-frames --out /tmp/mono && \
  tools/validation-harness/bin/Release/net11.0/validation-harness \
      boot --frames 1600 --keep-frames --out /tmp/colour
```

Four readings, with what they say on `666ccf8` — **the first two are the ticket, the last two are the
machine that works**:

| reading | mono (`--monitor mono`) | colour |
|---|---|---|
| `instructions` in `run.state` | `7951032` — **frozen** | `8475549`, still climbing |
| `pc` | `e0080c` (= `_int_timerc+4`) | `e13ca2` (the AES's wait loop) |
| `_frclock` / `vbl` | `2051` / `2283` | `1593` / `1600` |
| `frames_to_desktop` | `780` | `789` |

The corpus symlinks (`tests/680x0/mame`, `tests/680x0/full`) and `scripts/fetch-m68000-microcode.sh`
are **not** needed for this ticket: no corpus row and no decode walk is on its path. `roms/` is, and it
is not in a fresh worktree.

## 1. What the tree hands you

| the mechanism | where it is | the row that grades it |
|---|---|---|
| the SM124 as a start-up input: `Monitor.Mono`, the 640 × 400 raster, `GPIP7` inverted so TOS takes its own mono path from the first frame | `#180`; `Machine`'s constructor, `Video.Raster`, `--monitor mono` | `check-view` (the SM124's picture), the mono boot's own rows |
| the raster clock: 448 896 ticks = 14.028 ms, `Ticks.Frame` 640 000 for the harness's slice | `Chips/SystemControlUnit.Const.cs`'s `LinesPerFrame`/`LineTicks`, `design/validation.md`'s frame row | `check-phases`, G5's rates |
| the engine's suspension bookkeeping, per run: `queue_count`, `read_suspensions`, `stale_wakes`, `subscriptions`, `bus_cycles`, `bus_faults` | `run.state` from any `boot` | none — reported, never gated |
| the boot's instruments: `--ring` (last 40 retired instructions), `--peek ADDR:LEN`, `--watch sym,sym`, `--vdi-log`, `--trace` (every instruction, Debug), `--screen-out` | `tools/validation-harness/BootCommand.cs` | the rows they were built for (`#182`, `#178`) |
| the seam's projections: `machine-identity` and `status` both write `framePeriodMs` (`Seam/Projections.cs:160`, `:178`); `screen-geometry` (`ScreenGeometryJson()`, `:101–147`) does **not** | `TheST.Emulator/Seam` | `check-seam` (recorded session), `check-geometry` |
| the page's period, the one place it is read: `geometry.framePeriodMs ?? 20.032` — the value is on the wire in `status`, and the page reads the projection that does not carry it, so the fallback is always taken | `ui/main.js:504` | nothing headless — M1's (`design/validation.md` §5) |
| the mono fold's blessed bar: `EXPECT_MONO_DIGEST=c53961fa`, `EXPECT_MONO_STREAM=2f53134c`, `EXPECT_MONO_DESKTOP=780`, taken at `FOLD_FRAMES=1400` | `scripts/cpu-shape-check.sh:298–316` | itself |
| the ROM's Timer C handler: `_int_timerc` at `$e00808` = image offset `0x808` of `roms/emutos-1.4/etos256uk.img` (load base `$E00000`), `_hz_200` at `$4ba`, `_timer_c_sieve` at `$35c4` | the image and its `.sym` | the boot's G6 (`_frclock`, `_hz_200`) |

**The mono image is the same ROM as the colour one.** `etos256uk.img` is one program; `--monitor mono`
changes the Shifter's mode and the `GPIP7` level TOS reads, so a mono-only halt is *state and path*, not
another image.

## 2. The measurement, and what it already rules out

One `--monitor mono` boot, 1 600 frames (`--keep-frames`), the probe timeline every 25 frames:

| frame | `pc` | `sr` | `instructions` | `_hz_200` | `tc` | `irq` | `isrb`/`iprb` | `ipl` |
|---|---|---|---|---|---|---|---|---|
| 1400 | `e01056` | `2319` | 7 834 980 | 5575 | 5575 | 5596 | `00`/`88` | 0 |
| 1500 | **`e0080c`** | `2600` | **7 951 032** | 5745 | 5976 | 5767 | `20`/`a8` | 2 |
| 1600 | `e0080c` | `2600` | 7 951 032 | 5745 | 6376 | 5767 | `20`/`a8` | 0 |

So it runs for 700 harness frames past the desktop and dies between 1400 and 1500, at 12 s of emulated
time. At the halt: **Timer C is pending in the MFP** (`IPRB` bit 5 = `$20`, `IMRB` = `$60` has it
enabled) and keeps expiring (`tc` 5976 → 6376 while `irq` stays 5767), the raster keeps coming (`vbl`
2283 — and `_frclock`, the guest's own VBL counter, frozen at 2051), and the CPU is **inside a Timer C
interrupt**, one instruction in:

```
$e00808  52b8 04ba          addq.l  #1,($04ba).w      ; _hz_200++      ← retired
$e0080c  e7f9 0000 35c4     rol.w   ($35c4).l         ; _timer_c_sieve ← never retires
```

`--ring`'s last retired instruction is `$e231f8` (`beq.s`), i.e. the ring's tail is *before* the
handler's entry: the exception entry happened and the handler's first instruction retired, then nothing.

**Ruled out by the numbers already in hand** — do not spend the sitting re-deriving them:

- **Not a `STOP` the guest asked for.** `probes.log` carries no `HALTED` line and `Cpu.Emulator.Halted`
  is false, so the engine's halt detector is silent: the CPU is inside an instruction whose accesses
  never complete, not parked in `stop #$2600`. `sr = $2600` is the handler's own level, not a stop word.
- **Not a dangling wake.** `queue_count = 0` at the end of both boots, and `bus_faults = 15` on both
  tubes — neither the queue nor the fault path is what stopped it.
- **Not a dead machine.** `vbl`, `tc` and `machine_time` all keep moving; only the guest's own counters
  freeze. That is what makes the page look alive (see `#254`).
- **Not "after the desktop".** The desktop is at frame 780; the halt is ~720 frames later.

**Not yet known, and it is what §4 decides:** whether the `rol.w` hangs *inside the core* (a memory-shift
RMW suspended on its second read and never resumed), in *the machine's grant path* (a request taken
between the RMW's cycles and released nowhere), or in *the guest's own state* (an exception frame pushed
to a stack pointer that is no longer a stack — `A7`'s first words read `2300 00e1`, which looks like
code).

## 3. The asks, split so each has one witness

**A1 — `#278`, the halt.** One sentence: *on the SM124 the machine retires instructions for the whole
run, and the Timer C handler's `rol.w (_timer_c_sieve).l` completes.* The witness is the same two boots
as §0 with `instructions` at frame 1600 ≥ 8 000 000 on both tubes and `pc` no longer at `$e0080c`; the
row is §5's.

**A2 — `#254`, the page.** The status projection says what the CPU is doing. Today `status` carries
counters (`Seam/Projections.cs:178`) and the page derives "alive" from `pictureFrame` climbing; a guest
that stops is indistinguishable from an idle one. Deliverable: one field with three values the machine
can actually answer (`running`, `stopped`, `stuck` — the last one is the state §0 reproduces), the page
reading it instead of guessing, and a `check-seam` row over a recorded session. **`#254` does not wait
for `#278`:** the projection can name a halted CPU before the halt has a cause, and that is what makes
the next look diagnosable.

**A3 — `#279`, the small one.** `screen-geometry` carries `framePeriodMs` (the projection the page keeps
in a variable), the SM124's status cell reads `14.0 ms` and its percentage stops being 43 % high, and
`check-geometry` gets the row. Independent of A1 and A2; take it if the halt is still unexplained at the
end of the sitting, because it leaves the tree better with no risk to the machine.

## 4. Suspects, in the order they are cheapest to kill

1. **The core's `rol.w (xxx).l` — a memory-shift RMW.** It is three bus cycles (read, read, write) on
   the same long address, and the core has an address temporary and a suspension for exactly this shape.
   *Confirm:* a Debug boot (`--ring --trace`) whose last line is `$e0080c e7f9` and whose `--trace` file
   ends there; then a bench row (the `check-blitter`/`check-bus` idiom) running a `rol.w` with a grant
   landing between its two reads and asserting the instruction completes.
   *Kill:* the same boot with `-c Debug` runs past it (then it is a Release/instrument artifact), or
   `--trace` shows the pc moving.
2. **The machine's grant/suspension path.** If a request (blitter window, disk burst) is taken between
   the RMW's reads, the CPU's own read must be re-armed. *Confirm:* the bus log's last records and
   `blitter_grants`, `blitter_yields`, `disk_bursts` frozen after the halt while `machine_time`
   advances; `Engine.QueueCount` sampled mid-run rather than at the end.
   *Kill:* those counters still moving after the halt.
3. **The exception frame / SSP.** `A7`'s memory reads words that look like code, so either the frame was
   pushed at a bad address or `A7` was clobbered before the interrupt. *Confirm:* `--peek` around `A7`
   at a frame before the halt and compare with the group-0 frame's layout (`ADDRESS_ERROR`/interrupt
   frame, `the-st-68000-core`'s `references/bus-cycle-instruments.md`); a well-formed frame at
   `A7+6` kills it. **Careful:** the probes' `stack=` line prints `PeekLong(A7 + 4k)`, not the frame —
   read `A7` itself (`--peek` at the value the `.sym` names, or `--watch`) before concluding.
4. **A guest-side loop the SM124 drives into.** EmuTOS's mono path differs in the AES's screen and
   cursor code. *Confirm:* the same ROM at `--monitor colour` with the mono *screen* base does not halt,
   and `_timer_c_sieve`'s value at the halt is one a 16-bit rotate cannot loop on (it cannot — one
   instruction cannot iterate). *Kill:* the ROM's own `bios/` source for `_int_timerc` showing no other
   loop at that address, which it will.

The order is the price: (1) is one boot and one row; (2) needs the log; (3) needs a frame layout read;
(4) is there because a mono-only difference has to be explained before the fix is believed.

## 5. The row that would have caught it — and the one that nearly did

`scripts/validate.sh`'s boots are all the colour tube: G1/G2, G3, G5, G6, G8 and G9 run
`etos256uk.img` at the default monitor, so a machine that dies on the SM124 passes the gate green. But
the shape check **does** carry a mono fold, blessed by the owner on 2026-12-08 — and it is taken at
`FOLD_FRAMES=1400`:

```
EXPECT_MONO_DIGEST=c53961fa   EXPECT_MONO_STREAM=2f53134c   EXPECT_MONO_DESKTOP=780   @ 1400 frames
```

The halt is between frames 1400 and 1500 (at 1400 the guest is at 7 834 980 instructions and moving; at
1500 it is dead). **The blessed mono bar escapes the defect by about 100 frames**, and it compares a
record-stream digest, which says nothing about whether the guest is still retiring instructions: a
machine that dies at 1450 would still match the pair if the stream's last records land before it. So the
row this ticket leaves behind is not a new boot but a second, longer bar — the mono fold at
`--frames 1600` (a bless of its own, the owner's) or, cheaper and headless, a liveness assertion beside
the existing one:

```bash
harness Debug boot --monitor mono --frames 1600 --screen-out … --out …
# assertions: the desktop is reached (frames_to_desktop ≈ 780),
#             instructions at the end > 8 000 000,
#             _frclock advanced over the frames on the desktop (±1, as G6's row does),
#             the screen's ink count is a desktop's (the mono face, not the colour one)
```

`_frclock` is the right counter for this and `instructions` alone is not: a guest can be busy without
ticking and ticking without being busy, and `#254`'s whole point is that the page confuses the two.
Cost: one more Debug boot (~10 min at 1 600 frames) — put it beside G9's, not in the middle of G8.

## 6. What a fix costs, in pair terms, before the first line of code

- **A1 in the core** (`TheST.Machine/Cpu`): the folds move and the owner's bless is owed — quote
  `boot --frames 1400`'s digest and stream beside **both** pairs, the colour one
  (`a92b5f47…`/`53ce4ce5…`) and the mono one (`c53961fa…`/`2f53134c…`), and say which of the four moved.
  A mono-only fix moving the mono pair alone is the expected shape and the most useful sentence in the
  record.
- **A1 in the machine** (grant, arbitration, the engine's `WaitFor`): the pair moves only if a wake or a
  record changes; measure before claiming, and if the fix only restores a *suspended* cycle the digest
  will move and the stream may not — that pair is the tell and it is worth a sentence in the record.
- **A2 / A3 in the host or the page**: nothing in the pair, nothing in the corpus. The bar is
  `check-seam`/`check-geometry` and the boot pair unmoved.

Whatever it is, the gate on this tree is `scripts/validate.sh` (colour only) plus `cpu-shape-check.sh`
(both tubes, at 1400 frames) — and both are green today because the mono machine dies *after* the bar
is read. §5's longer bar is the gap this ticket leaves behind if it fixes the halt without it.

## 7. Traps

1. **`--ring` shows *retired* instructions.** Its tail is the instruction *before* the one that never
   retires, so a tail of `beq.s` with a `pc` at `$e0080c` means "an exception entry happened and the
   handler's second instruction never completed", not "the guest is looping at `$e231f8`".
2. **`Halted` false is a datum, not a nuisance.** It says the engine's `STOP` path is not involved. Do
   not add a watchdog to make the page look right; the state is a stuck instruction and it has a cause.
3. **`sr = $2600` is the handler's level, not a stop word.** `stop #$2600` would put `pc` *after* a
   `4e72` that is not there (`$e0080c` holds `e7f9`). Read the bytes, not the SR.
4. **The mono image is the colour image.** A mono-only halt is a path through the same ROM; "TOS's mono
   code" is not a second program to go looking for.
5. **The probes' `stack=` is not the frame.** It prints six longs at `A7 + 4k`; a frame layout is at
   `A7` and `A7+2`, and the supervisor bit is in `sr`'s bit 13. Check before calling the stack corrupt.
6. **`_frclock` frozen with `vbl` climbing is the signature** of this class of bug (guest not ticking,
   raster ticking). Both halves are needed; either one alone reads as a page bug.
7. **A Debug boot's assertions are not a witness here.** The seven assertions are about the record
   stream's ordering; a stuck instruction can be silent. Run one Debug boot anyway — it is the cheapest
   way to learn whether the stall is instrument-visible.
8. **Two tickets, two commits.** `#254`'s projection field is landable before `#278` has a cause; do not
   hold it behind the fix, and do not close `#278` on `#254`'s row.

## 8. Reading list

- `#278`'s body (the page-side measurement, `status.instructions` at 9 s, colour vs mono) and `#254`'s.
- `#180` — the mono tube as a start-up input, and the raster's numbers; `docs/handoffs/the-st-180-*`.
- `design/emulator-limitations.md` — the register; a halt of this shape belongs in it if it turns out to
  be the machine's, and B1's window/`AS`-edge rule is where a suspension bug will be argued.
- ADR 0019 (the bus, the grant chain, `crossings.md` §5) — the arbitration `#163` built and `#164` uses
  is the half of this ticket that is not the CPU's.
- `the-st-68000-core`'s `references/bus-cycle-instruments.md` (frame layouts, the address error, the
  RMW's cycles) and `references/internal-clock-placement.md` — the RMW's three bus cycles are a stated
  shape, so a row can assert them.
- `design/host-layer.md` §5–§7 — the projections and what the page is owed; `check-seam`'s recorded
  session is where `#254`'s field gets graded.
- `roms/emutos-1.4/etos256uk.src` and the `bios/` source in `roms/emutos-1.4/` — `_int_timerc`'s own
  text, the `rol.w` included.

**Next ticket after this pair:** the frontier file's residue (`#279` if it is not taken here, then the
page/disk queue `#269` `#268` `#267` `#266` `#261` `#264` `#253` `#252`), and `#283` whenever a demo or a
game turns up that draws through `NFSR` with `SKEW ≠ 0` — that one is not a sitting until its artifact
exists.
