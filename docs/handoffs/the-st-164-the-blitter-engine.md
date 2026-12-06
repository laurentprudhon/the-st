> **EXECUTED — #164 is CLOSED** (2026-12-06). The engine landed in six commits: `f93a66f` (the
> register file, the loop and the window, with `check-blitter`), `921a216` (the byte fields on their own
> strobes — a premise the ticket and design §2 had wrong), `1d2d7ea` (the class-1 figure beside the
> timetable), `52169fd` (the line-end Y row and the byte row the mutation campaign found green — `9464957` before the rebase),
> `c71a294`/`87867b1` (the record and the stamp).
>
> **The gate**: `runs/20261206T133528Z`, the script's own `PASS`, **1 218 `ok` rows**, G8 **6.18 ms** a
> frame (budget 6.66, 6.57 on the desktop) at load 1.37 when it started — 39 077.2 pops a frame at 2.49
> a bus cycle, so the guest's work is the parent's. `check-blitter` **98 assertions**, `check-bus` 17,
> `check-arbitration` 29, the corpus **317 500 / 317 500** (`runs/20261206T133528Z/corpus.log`).
>
> **The boot pair did not move — and this brief's figure was already stale when it was written.** The
> tip reads **`abaa6970…` / `781ad6cc…`**, `instructions` 6 203 508, `bus_cycles` 14 730 751, `pops`
> 36 615 308 (39 077.2 a frame), pc `e0a2ba`, desktop **787**, `batches` 21 791 253 — which is exactly
> what `scripts/cpu-shape-check.sh` carries (`EXPECT_DIGEST=abaa6970`, `EXPECT_STREAM=781ad6cc`,
> `EXPECT_DESKTOP=787`). Two blessings had landed between this brief and the session: #171's
> (`0eb8eb6f…`/`39b7a60b…`, quoted in §2 below and in #162's brief) and then, on the same day, #154's
> (*"the merged digest — abaa6970 / 781ad6cc, and main carries it"*, `14bec05`/`c614cb8`) with #81's
> MOVEM decode. The lesson is the handoff's own: **read `EXPECT_*` on the tip, never the pair a brief
> quotes** — a pair is a measurement of one commit, and `main` moves under a growing repo.
>
> The record is the ticket's closing comment; the successor's brief is
> `docs/handoffs/the-st-165-the-decode-flip.md`.

# the-st — next: #164, U101's engine — the register file, the loop and the window

**Repo**: `/opt/data/the-st` (clone of `github.com/laurentprudhon/the-st`) — `date -u` at writing
**2026-12-06**, `origin/main` = the landing of #163 plus this document.
**Ticket handed over**: **#164** — *"U101's engine: the register file, the loop and the window (no
decode)"*, `wayfinder:task` on map **#30**, **0 blockers** since #163 closed; one comment carries what
#163 leaves it.
**Session type**: a build (autonomous), two to three sittings. It touches the Blitter only, plus the
harness; the boot must not move.

---

## 0. The paste-ready kickoff prompt

```
Work the-st's blitter engine: ticket https://github.com/laurentprudhon/the-st/issues/164 ("U101's
engine: the register file, the loop and the window (no decode)"), on map #30. #163 landed the pads,
the relay and the bus handshake; #164 builds what sits behind the pads.

cd /opt/data/the-st && export GH_TOKEN=$(git remote get-url origin | sed -n 's#.*x-access-token:\([^@]*\)@.*#\1#p')
gh issue edit 164 --add-assignee @me
git worktree add /opt/data/the-st-wt/164-blitter -b 164-blitter origin/main
ln -s /opt/data/the-st/tests/680x0/mame tests/680x0/mame
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1

Read first: the ticket body (its Done criteria are `check-blitter`'s row list), design/blitter.md
§2–§7 (the surface, the register file, the loop, the window, the handshake, the interrupt),
research/blitter-implementation.md §3.7/§4.1/§4.4–§4.7, and §1–§5 below — they name the seams
already in the tree and the traps in the order they bite.

Deliver, in this order:
 1. the register file behind `Chips/Blitter.cs` (31 words + the 16 halftone words), answered at the
    bus cycle's instant — still *not* decoded: `$FF8A00–$FF8A3F` keeps faulting;
 2. the loop: one iteration per access, the 16-entry LOP table + 4-entry HOP merge, the read set
    derived from the same table, the skew, the end masks;
 3. the window: the 7-bit AS-edge counter, opened by the BUSY write, timeout at 64, HOG gating the
    timeout only; and the interrupt, `INT` = BUSY as a level;
 4. a bench `check-blitter` with the ticket's rows, a `scripts/validate.sh` row, its `usage:` line.

Then: check-bus/check-arbitration stay green (the handshake is not yours to change), the boot pair
unchanged, `cpu-tests --corpus mame` 317 500/317 500, G3 silent, one mutation per new rule.

Record: resolution comment, close, one line on #1's decisions list, a stamp on this file, and a
comment on #165 (the decode flip) naming what it inherits.
```

---

## 1. The frontier, counted 2026-12-06

| ticket | what | blocked_by | takeable |
|---|---|---|---|
| **#164** U101's engine | task | **0** | **yes — this file** |
| #165 the decode flip | task | #164 | after |
| #12 the host layer | grilling, HITL | 0 | interactive only, not this file's work |

#163 closed 2026-12-06: `Wires.Br`/`.Bg`/`.Bgack` with `BusGrant`'s resolvers, `Chips/Blitter.cs` as
a pad surface with the combinational relay, the System Control Unit's half of the exchange and the
disk's real burst (`check-bus`, 17 rows). **The handshake is graded now** — re-inventing it inside the
blitter is the one way to break two checks at once.

## 2. Environment (verified 2026-12-06)

- .NET **11.0.100** at `/opt/data/.dotnet` (not on PATH); invariant globalization; `nproc` 20.
- **The corpus is not committed**: `tests/680x0/mame` symlinked from `/opt/data/the-st/tests/680x0/mame`.
- **The ROMs are not committed either, and a fresh worktree checks them out empty** (0 bytes): copy
  `roms/` into the new tree (`cp -a /opt/data/the-st/roms/. <tree>/roms/`) or `boot` fails with
  "is not the image the manifest names".
- **Gate**: `bash scripts/validate.sh` — ~11 minutes, 1 088 `ok` rows on #163's landing, writes
  `runs/<stamp>/`. **G8's bar is 6.66 ms**; #163's landing read **6.03 ms** in the gate and its
  paired series read parent 6.00 / #163 6.13 at load 1.85–2.15 (eight alternating Release pairs,
  `--frames 1400`). This host is shared — a wall-clock row measured alone means nothing.
- **The boot pair** (canonical, `--frames 1400`, Debug): **`d96821e9…` / `39b7a60b…`**, instructions
  6 203 510, bus cycles 14 730 748, pops 36 615 302 (39 077.2 a frame), pc `e0a2ba`, desktop 787,
  batches 21 790 369.
- **The host is shared**: work in `/opt/data/the-st-wt/164-blitter`, never in `/opt/data/the-st`.

## 3. What #163 leaves in the tree, line by line

- **`src/TheST.Machine/Chips/Blitter.cs`** — the chip: five pads (`BR` 30, `BGI` 28, `BGO` 37,
  `BGACK` 29, `BGKI` 40) and **no coroutine**: `Machine` constructs it but never `Engine.Add`s it.
  `Pads.BGO => BGI && !BGACK` is the relay. `Pads.BR`/`.BGACK` read this chip's own entry in the
  resolver (`Grant.Br.AssertedBy(Id)`), so the moment the engine drives them the pads follow.
- **`src/TheST.Machine/BusGrant.cs`** — `WiredOr.Drive(chip, instant, asserted)` is how a chip pulls
  `BR`/`BGACK`; `BusGrant.Bg` is a `PointToPoint` the CPU drives. A second driver on `BGACK` is a
  reported conflict (`Conflicts`, record bit 15) — the blitter and the SCU are the two drivers.
- **`check-bus`** (`tools/validation-harness/CheckBus.cs`, 17 rows) — the relay's pass-through, the
  conflict lane, the owner select, and a disk burst's six records. `TheRelay()` reads `Pads.BGO`
  directly: **#164 must keep those rows green**, including "a master consumes the grant".
- **The System Control Unit's burst** (`SystemControlUnit.cs`, `ServeReady`/`ServeGrant`/
  `BurstCycle`/`EndBurst`) — the shape a second master should copy: request on the level's edge,
  take the grant off `Pads.BGI`, acknowledge, **one word cycle per resume** through `NextEvent`,
  release in the manual's order (acknowledge first, request with it).
- **`ArmBurst`/`DisarmBurst`** — the subscription guard. `RDY` and `BG` are watched only while a
  transfer is published, because this chip wakes 24 700 times a frame and **each extra input cost
  ~0.6 ms a frame** (measured; see §5.1). The blitter will want the same shape for its own window.
- **`M68000.Arbitration`** (#162) — the CPU's half, unchanged by #163 except that its inputs now come
  off the nets (`PinsToUnit`) and its grant is published (`PublishGrant`). `OwnsBus` is what a cycle
  asks before it begins; `ReturnBusAsync` is the wait, and a **stopped** part still serves the bus
  (`ServeBusWhileStoppedAsync`) — which is why a blit will complete while the guest sits in a STOP
  loop.

## 4. The design, where each sentence lives

- **`design/blitter.md` §2** — the surface: pads, and `$FF8A00–$FF8A3D` + the 16 halftone words.
- **§3** — the register file: one storage each, the counts *are* the counters, the addresses the
  adder's register, word-only, no lockout, `BUSY` at the end of the control write.
- **§4** — the loop: one iteration per **access**, 1/2/3 accesses per word from the LOP/HOP tables,
  the read set derived from the same table (plus `mask ≠ $FFFF`, plus `NFSR`).
- **§5** — the window: the 7-bit `AS`-edge counter, opened at the `BUSY` write, timeout at 64;
  `HOG` gates the timeout only; a release may fall inside a word and the state survives it.
- **§6** — the handshake: **built** (#163). The chip requests only while `BR` is free (politeness),
  and takes the bus 4 clocks after the grant.
- **§7** — the interrupt: `INT` = `BUSY` as a level, through `BINT` to `GPIP3` (software edges it).
- **`the-st-virtual-chips`' `references/bus-ownership.md`** — the chip's rules, and the window as the
  chip's own counter.
- **ADR 0019 §5** — one bus cycle per resume, never a computed region: a blit is a loop of accesses
  at 16 ticks each, and the whole point of #163 was to make that shape possible.

## 5. The traps, in the order they will bite

1. **Adding a coroutine to the Blitter costs wakes, and G8 is 0.7 ms from its bar.** The chip is
   1 400 frames of boot with nothing to do; the moment it subscribes to `Wires.Bus` (or to `BG`) it
   pays the same per-wake registration the SCU pays. Subscribe only while `BUSY` (the window's own
   start), exactly as `ArmBurst` does for the disk — and measure with **alternating Release pairs**,
   never a single run: this host drifts a millisecond between neighbours.
2. **The counter is the window's, and it counts `AS` falling edges** — the CPU's accesses inside the
   4-clock start latency count as the blitter's, which is why B1's published measurement is 63 of 64.
   A model that counts only its own accesses answers 64 and looks right.
3. **`BUSY` is not a scheduler deadline.** The timeout is a counter, `HOG` gates it, and nothing is
   pre-armed: a `nextDeadline` for the window is the mistake ADR 0019 §6 rules out.
4. **The read set is derived, not declared.** `FXSR` forces a source read only when the operation
   reads the source (B11 — the study's §4.1 says otherwise and is wrong: gate it), and the
   destination read is the op's dependence on it plus `mask ≠ $FFFF` plus `NFSR`. Two copies of that
   table is the bug the ticket's falsifier names.
5. **The decode stays shut.** `$FF8A00–$FF8A3F` faults in `SystemControlUnit.AccessIo`, and EmuTOS
   detects the blitter *by that bus error*. Do not widen the range, do not answer a register from the
   chip, and do not let the harness's entry points become a path the boot can reach. #165 flips it,
   and its witness is the owner's eyes.
6. **The boot pair is the witness that the block is inert**: a ROM boot never blits, so a moved pair
   means the new state is being read by something it should not be. `cpu-tests` is the same claim at
   scale.
7. **`SystemControlUnit.AccessIo` still faults the block before the chip sees a cycle** — the gap
   between "the chip has a register file" and "a guest can write it" is deliberate; keep it.

## 6. Done criteria, and who witnesses each

| what | witness |
|---|---|
| the 16 × 4 sweep: value **and** access count, per row | `check-blitter` |
| the three end masks, a single-word line, `SKEW` 0/15 with `FXSR` on a fill | `check-blitter` |
| `NFSR`'s added destination read, the negative/zero/in-place increments | `check-blitter` |
| the window: 63/64 with a CPU access inside the latency; stop/resume from the same word | `check-blitter` |
| a line's 64/128/192 clocks; the full-screen timetable (8/16/24 ms HOG) | `check-blitter` |
| the handshake unchanged | `check-bus` 17, `check-arbitration` 29 |
| the machine did not move | the boot pair `d96821e9…`/`39b7a60b…`; `cpu-tests` 317 500/317 500 |
| nothing added to the frame | `validate.sh` green (G8 6.66), G3 silent |
| each new rule is a falsifier | one mutation per rule, each red |

## 7. What #165 inherits

- **The decode flip** — `$FF8A00–$FF8A3F` answering is the last clause of the map, and its witness
  is the desktop being **pixel-identical** (M1, the owner's eyes, is never automated). Nothing in
  #164 should make a register reachable: if it does, the decode leaked into the engine.
