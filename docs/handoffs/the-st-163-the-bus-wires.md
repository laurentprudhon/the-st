# the-st — next: #163, the bus's wire set, the relay station and the disk's burst made real

> **EXECUTED — #163 is CLOSED** (2026-12-06). Landed on `main` as `2a10eb7` (the wires, the relay,
> the SCU's half, the disk's migration and `check-bus`) and `7c8e9ee` (the record: dated notes in
> `crossings.md` §5, `disk-path.md` §3, `system-control-unit.md` §14, and the two method references
> the retirement made stale). **Gate** `runs/20261206T080950Z`: 1 117 `ok` rows, **G8 6.43 ms** of
> the 6.66 bar. **Boot pair** `0eb8eb6f…` / `39b7a60b…` — the same pair `origin/main` read before
> this ticket (`716dfd3`), and the one #171 blessed; instructions, bus cycles, pops, desktop and
> batches identical. `cpu-tests --corpus mame` 317 500/317 500, exact-clock 317 500. The record is
> the closure comment on the ticket. **The successor is `the-st-164-the-blitter-engine.md`.**
> Two things this brief predicted wrongly, for the next reader: the burst's six records are
> `BR → BG → BGACK` to acquire and `BGACK`/`BR` to release **with the grant falling on the
> acknowledge** (`G` after `A`), i.e. `BR=1, BG=1, BGACK=1, BG=0, BGACK=0, BR=0`; and the SCU's
> two extra wakes had to be armed for a transfer only — watching them on every wake cost +1.2 ms a
> frame on a chip that wakes 24 700 times (see the closure comment and `ArmBurst`).

**Repo**: `/opt/data/the-st` (clone of `github.com/laurentprudhon/the-st`) — `date -u` at writing
**2026-12-05**, `origin/main` = **`338683b`** at the time of writing, plus this document's own commit (#162's landing and
its record, #170's wasm record, the G8 bar at 6.66).
**Ticket handed over**: **#163** — *"The bus's wire set, the relay station, and the disk's burst made real"*,
`wayfinder:task` on map **#30**, **0 blockers**, no assignee; one comment (2026-12-05) carrying exactly what
#162 leaves it. Part of #1.
**Session type**: a build (autonomous), one to two sittings. It touches the System Control Unit, `Disk`, a
**new** `Blitter` chip of pads only, `Machine.cs`, and the harness.

---

## 0. The paste-ready kickoff prompt

```
Work the-st's bus build: ticket https://github.com/laurentprudhon/the-st/issues/163 ("The bus's wire set,
the relay station, and the disk's burst made real"), on map #30 (build #162/#163/#164/#165; #162 landed).

cd /opt/data/the-st && export GH_TOKEN=$(git remote get-url origin | sed -n 's#.*x-access-token:\([^@]*\)@.*#\1#p')
gh issue edit 163 --add-assignee @me                       # claim first
git worktree add /opt/data/the-st-wt/163-bus -b 163-bus origin/main
ln -s /opt/data/the-st/tests/680x0/mame tests/680x0/mame   # or the corpus row says "no corpus"
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1

Read first: the ticket body (its Done criteria are the row list), then docs/adr/0019-the-bus-is-owned-in-turns.md
§1-§3 and §5-§7 (the protocol, the chain, the no-rank rule, one cycle per suspension, the window, computed
latencies), design/crossings.md §5 (the four rows and the 2026-12-03 correction), design/blitter.md §6 (the
handshake and the pads), and §1-§7 below — they name every line of code you will touch and the order it bites in.

Deliver, in this order:
 1. the wires: BR, BG, BGACK as Channels in src/TheST.Machine/Wires.cs, with their resolvers — BR and BGACK
    wired-OR from two drivers, BG point-to-point in two segments, a third asserted driver at one instant a
    REPORTED conflict (ADR 0007), never a priority;
 2. the System Control Unit's half: Pads.BR driven on RDY's behalf (SystemControlUnit.Surface.cs:344 is the
    `=> false` placeholder), the grant arriving on BGKI 40, the acknowledge on BGACK, and the owner select
    live: SourceAt (SystemControlUnit.AddressPath.cs:116) answers the master that holds BGACK, and a CPU
    cycle is not answered while another master owns the bus;
 3. the relay: a `Blitter` chip in src/TheST.Machine/Chips/ with pads only — BR 30, BGI 28, BGO 37,
    BGACK 29, BGKI 40 — registered in Machine.cs (its header says the Blitter is absent; that sentence is
    yours), no register file, no decode, $FF8A00-$FF8A3F keeps faulting;
 4. the disk's migration: Disk.Flush() (Disk.cs:463-490, and the write direction at :549-562) stops calling
    SCU.PerformDiskBurst/ReadDiskBurst; a burst becomes a real transfer — RDY -> BR -> grant through U101 ->
    BGACK -> eight word cycles -> release, one bus cycle per resume; settle BurstTicks (32 ticks is 1 µs on
    this timebase; 4 µs is 128) and stop CheckDisk.cs:431/439 asserting the constant against itself.

Then: check-bus (Program.cs case + scripts/validate.sh row) with the four rows the ticket names; check-disk 52,
check-drive 89, check-cadence 32 (and fdc 61, write 70) green; the boot pair byte-identical; a mutation per new
rule, each red; the G3 assertions silent through the gate.

Record: resolution comment (the rows pasted from runs/<stamp>/, the BurstTicks correction with its dated note in
design/crossings.md §5 and design/disk-path.md §3), close, one line on #1's decisions list, a stamp on this file,
and a comment on #164 (the engine) and #165 (the decode flip) naming what each inherits.
```

---

## 1. The frontier, counted 2026-12-05

| ticket | what | blocked_by | takeable |
|---|---|---|---|
| **#163** the wires, the relay, the disk's burst | task | **0** | **yes — this file** |
| #164 U101's engine: the register file, the loop, the window | task | #163 (needs the pads and the grant) | after |
| #165 the decode flip: `$FF8A00–$FF8A3F` answers, desktop pixel-identical | task | #164 | after |
| #12 the host layer | grilling, HITL | 0 | interactive only, not this file's work |

#162 closed 2026-12-05: the CPU's arbitration unit is in `M68000.Arbitration.cs` — the manual's Figure
5-18(a) machine, seven states and seventeen transitions, `check-arbitration` 29 rows. **It is inert until this
ticket's wires exist**, which is the whole point of the order.

## 2. Environment (verified 2026-12-05)

- .NET **11.0.100** at `/opt/data/.dotnet` (not on PATH); invariant globalization; `nproc` 20; no ICU.
- **The corpus is not committed**: `tests/680x0/mame` must be symlinked from `/opt/data/the-st/tests/680x0/mame`
  (255 files, 127 opcode files), or `cpu-tests --corpus mame` reports "no corpus".
- **Gate**: `bash scripts/validate.sh` — about **10–11 minutes** on this host, ~1 067 `ok` rows, writes
  `runs/<stamp>/`. **G8's bar is 6.66 ms** (3 × realtime, `cc235f8`, 2026-12-05); the machine reads **5.58–5.64
  ms** median on a quiet host and 6.3–7.3 when peer sessions gate it — when a wall-clock row reds, quote a
  paired series (ten alternating Release pairs, `--frames 1400`, load sampled beside each) before blaming code.
- **The boot pair** (canonical, `--frames 1400`, Debug): **`d96821e9…` / `39b7a60b…`**, instructions 6 203 510,
  bus cycles 14 730 748, pops 36 615 302 (39 077.2 a frame), pc `e0a2ba`, desktop 787, 21 790 369 batches.
  A ROM boot never touches the disk, so **a moved pair means the migration is not instant-preserving**.
- **The host is shared**: peer sessions work `/opt/data/the-st-wt/*` and run their own gates. Work in your own
  worktree (`/opt/data/the-st-wt/163-bus`), never in `/opt/data/the-st` (a peer's `commit -a` sweeps it).
- Traps this host has already cost: after restoring a file you edited for a measurement, `touch` it — `dotnet
  build` compares mtimes and will silently reuse a stale `.dll`; and `<cmd> > file 2>&1` in a foreground call
  hides the exit code (`echo $?` on its own line, or `; echo "exit=$?" >> file`).

## 3. What is already in the tree, line by line

- **`src/TheST.Machine/Wires.cs`** — every channel is `static readonly Channel X = Make("name")`, numbered in
  `design/crossings.md`'s catalogue order. **There is no `BR`, `BG` or `BGACK`.** The ones that matter here exist:
  `DiskReady` (`RDY`, one assertion per sixteen-byte burst), `FloppyRequest` (`DRQ`), `FloppyDone` (`FDINT`),
  `BlitterDone` (`BINT`, **no driver yet**), `Bus`, `Answer`, and the five selects.
- **`SystemControlUnit.Surface.cs:337`** — `Pads.RDY => Level(Wires.DiskReady)`; **`:344`** — `Pads.BR => false`
  with the comment that says exactly what #163 replaces: "the burst is performed here without a granted bus, so
  the relay's six class-1 records … " . This is the placeholder, not a stub to preserve.
- **`SystemControlUnit.AddressPath.cs:116`** — `SourceAt(instant)`: the four select terms in one place.
  `cpuSelect = !Pads.RDY` is the term that must become "the CPU answers only while it holds the bus". Its only
  callers are the muxes' own path and **`AddressPathChecks.cs:208-209`** (`check-address-path`, 16 rows): the
  external row reads `SourceAt(0)` / `SourceAt(SlotTicks)` directly, so that row changes with the protocol.
- **`SystemControlUnit.cs:818`** — `PerformDiskBurst(instant, words)`: the eight word cycles are **computed inside
  one call**, `instant` is discarded, `_dmaAddress` advances 16 bytes, `DiskBursts++`. Its doc comment already
  states the contract #163 breaks ("the CPU is off the bus for the whole grant (`BGACK` held), so no chip can
  observe a byte in flight — which is why the cycles are a computation here and not eight wakes"). Its twin
  `ReadDiskBurst` is the write direction.
- **`Disk.cs:463-490`** (`Flush`, read direction) and **`:549-562`** (write direction): `Write(now, DiskReady, 0)`
  → `_scu.PerformDiskBurst(now, words)` → `Write(now + BurstTicks, DiskReady, 1)`, `Bursts++`, `CountBlock()`.
  Both sites are called from inside a `WaitFor` loop over the transfer's blocks. `_sectorCount == 0` sets
  `_dmaError` and drops the block (the dropout path, covered by `check-disk`'s rows): it must survive.
- **`Disk.cs:61`** — `public const long BurstTicks = 32;` with the comment "8 words at 4 clocks = 32 clocks = 4 µs
  at 8 MHz". Both halves are right and the constant is in the wrong unit: 32 **clocks** = 4 µs, but a tick is
  31.25 ns (32 MHz), so 32 ticks = **1 µs** and the 4 µs the design means is **128**.
  **`CheckDisk.cs:431/439`** asserts `ready[i+1].Instant - ready[i].Instant == Disk.BurstTicks` and prints
  "4 µs at 125 ns": the row asserts a constant against itself and cannot fail for the right reason.
- **`Machine.cs`** — seven chips, ids `CpuId 10` … `ControllersId 16`, and a header sentence saying **"the
  Blitter is absent by design, so it appears nowhere"**: that sentence changes here. `Controllers.Keyboard` and
  `.Midi` are added as their own coroutines after `Controllers`, so a second chip per id is precedented but an
  id of its own is cleaner for the relay.
- **`M68000.Arbitration`** (#162, `src/TheST.Machine/Cpu/M68000.Arbitration.cs`) — `Br`, `Bgack` (inputs),
  `Grant` (`BG`), `OwnsBus`, `CycleBegins`/`StrobesAsserted`/`CycleEnds` (the guarded machine path) and
  `OpenWindow`/`AssertStrobes`/`Sample`/`Decide` (the unguarded primitives). `Pins.BR`/`BG`/`BGACK` already read
  them. **The wires drive `Arbitration.Br`/`Arbitration.Bgack`**; `OwnsBus` is the predicate a cycle's start
  asks; `Cycle`'s lead-in comment names this ticket as the owner of that wait.

## 4. The design, where each sentence lives

- **ADR 0019 §1** — ownership is *transferred, never shared*: the CPU relinquishes at the end of a bus cycle, and
  the master performs one bus cycle per resume.
- **§2** — the chain: CPU → `U101` (`BGI` 28 in, `BGO` 37 out) → `U400` (grant in, `BGACK` 26 back); the
  blitter's `BR` is pad **30**, wired-OR with the GSTMCU's; `BGACK` wired-OR; the grant passes *through* the
  relay, which is why a disk burst's grant arrives via the blitter.
- **§3** — no priority rank and no encoder: the manual's "the processor is at a lower bus priority level than
  the external devices" and the blitter's own politeness (`canRequest`: it asks only while `BR` is free).
- **§5** — the unit of suspension is the bus cycle: one cycle per resume, never a computed region.
- **§6** — the window is the master's own 7-bit counter of `AS` falling edges (64 accesses); a non-HOG blit is
  `ceil(accesses / 64)` ownership changes.
- **§7** — the four acquire/release latencies are **computed intervals, never scheduled**: no wake and no clock
  charge for them. `check-arbitration`'s rows and the corpus's exact-clock column are the witnesses.
- **`design/crossings.md` §5** — the four rows (`BR`, `BG`, `BGACK`, `RDY`), the resolvers (wired-OR ×2,
  single-driver per segment, `RDY` single-driver), **six class-1 wakes per ownership change** (three to acquire,
  three to release), and the 2026-12-03 correction: the disk's six records per burst stop being catalogue-only.
  `RDY`'s rate is ~39 bursts a frame = **234 records**, and "the System Control Unit's part is a relay into `BR`;
  the relay adds no wake".
- **`design/blitter.md` §6** — the handshake's pads and the one sentence a test will check: the chip "takes the
  bus 4 clocks after the grant (the CPU's cycle finishes first, which is the window in which part of the next
  instruction runs)" — #103 test 2's falsifier, and #162's `CycleEnds` is where that window comes from.

## 5. The traps, in the order they will bite

1. **Order.** The wires first, then the relay's pads, then the SCU's half, then the disk. A burst that is made
   real before the owner select is live will write RAM behind a competing CPU cycle and the boot pair will move
   in a way that looks like a timing bug.
2. **`BurstTicks` is a unit error with two victims**: the constant (32 ticks = 1 µs) and `check-disk`'s row that
   asserts the same constant. The ticket asks for the **shape** to be asserted (the burst's eight cycles inside
   the window the design draws), not the number against itself — and for the number to be **128** wherever the
   design means 4 µs, with a dated note in `design/crossings.md` §5 and `design/disk-path.md` §3.
3. **The boot pair is the instant-preservation witness.** A ROM boot never touches the disk: if it moves, the
   migration changed the machine's timing, not just the disk's.
4. **Two drivers, and the conflict is reported, not arbitrated** (ADR 0007's own sentence: an instant with `BGACK` asserted by two devices is a **reported conflict**, not a silently arbitrated win).
   The precedent for a multi-driver resolver in code is `SystemControlUnit.Combiner.cs:120` (the `IPL` level,
   taken as a `max()`), and `Wires.Ipl`'s consumers read it as a level. A wired-OR is an OR over the drivers in
   the instant; **a third asserted driver at one instant is a named conflict in the trace**, which means the
   resolver must be able to see who drove — the channel's writers, not a second copy of the level.
5. **`SourceAt` is read by a check directly.** `check-address-path`'s external row (`AddressPathChecks.cs:208`)
   takes `SourceAt(0)` and `SourceAt(SlotTicks)`; once the owner select is "whoever holds `BGACK`", that row
   must state the new contract, not be made to pass.
6. **No computed region, and no wake added on the relay.** Eight word cycles per burst is the *point* of the
   ticket; the relay passes the grant, it does not schedule anything (crossings §5: "the relay adds no wake").
   If the burst's eight cycles each need a resume, that is eight resumes — the six class-1 records are per
   ownership change, not per word.
7. **Both directions.** `Flush` (read) and the write path's twin are the same shape; a migration that fixes only
   `Flush` leaves the write direction calling `ReadDiskBurst` behind a silent bus.
8. **The dropout path.** `_sectorCount == 0` sets `_dmaError` and drops the block *before* any bus work; keep
   that order — a dropout must not become a grant with no data.
9. **The CPU's unit stays free when nothing asks.** #162's guard (`Arbitration._engaged`) is exact: `top` with
   both inputs low is the identity. Do not add a per-cycle clock charge or a wake to it when wiring `Br`/
   `Bgack` — the corpus is exact-clock and G8 is 6.66 ms.

## 6. Done criteria, and who witnesses each

| what | witness |
|---|---|
| the acquire sequence `BR → BG → BGACK` and the release | `check-bus`, new; the six records per change, in order, at the design's instants |
| the relay's pass-through with the blitter idle | `check-bus` — `BGI` in, `BGO` out, no register file touched |
| a disk burst's grant arriving through `U101`'s `BGO` | `check-bus`, and `check-disk`'s rows still 52 |
| the wired-OR's two-driver record set (and a third = conflict) | `check-bus` |
| the owner select live: the CPU is not answered while another master holds the bus | `check-address-path`'s external row, restated; `check-bus` |
| `$FF8A00–$FF8A3F` still faults | `check-disk`/the boot — the decode is #165's |
| the machine did not move | the boot pair `d96821e9…`/`39b7a60b…` byte-identical; `cpu-tests --corpus mame` 317 500/317 500 |
| nothing added to the frame | `validate.sh` green (G8 6.66), the G3 assertions silent, no new wake in the digest |
| each new rule is a falsifier | one mutation per rule (the relay's pass-through, the wired-OR's conflict, the owner select, `BurstTicks`), each red |

## 7. What #164 and #165 inherit

- **#164 (U101's engine)** — the pads and the relay logic exist from this ticket; the register file, the 16-entry
  `LOP` table + 4-entry `HOP` merge, the end masks, the counters-as-storage and the 64-access window (ADR 0019 §6,
  `design/blitter.md` §3-§5) are its own. The one thing it must not re-invent: the bus handshake — it already
  exists and is graded by `check-bus`.
- **#165 (the decode flip)** — `$FF8A00–$FF8A3F` answering is the last clause of the map, and its witness is the
  desktop being **pixel-identical** (M1, the owner's eyes, is never automated). Nothing in #163-#164 should make a
  register reachable; if it does, the decode leaked into the relay.
