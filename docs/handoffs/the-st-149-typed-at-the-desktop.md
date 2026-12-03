# the-st — after #147: wire the keyboard, type at the desktop, and close the map

> **EXECUTED — #149 is CLOSED (2026-12-03).** The map's destination row landed in four commits on
> `3bf3e61` (`6ab2a2e` wire, `b600556` boot, `0b99208` gate, `9d842d3` witness), rebased onto `e409aae`
> (#127/#153's disk landings) and onto `74e5210` (a handoff document). Gate `runs/20261203T001825Z`:
> **911 `ok` rows, one red — G8 12.30 ms at n 799**, measured while a peer session's harness held a core
> (`ps` showed a second `validation-harness` at 103 %, `loadavg` 0.7 → 2.9); the interleaved parent series at
> `--frames 800 --keep-frames` (both sides n 799, load 1.2–1.3) is parent **11.00 / 11.32 / 11.09** vs child
> **11.45 / 11.82 / 11.58** ms, i.e. **+0.49 ms median and both sides above 11.0 on this host**. The record is
> https://github.com/laurentprudhon/the-st/issues/149#issuecomment-7363342126 and the issue is closed.
>
> **The pair this brief predicted would move did move, and the blessing is the only thing outstanding**: the
> canonical boot pair is `6aa71a0e…` / `d3e853f3…`, `frames_to_desktop` 1 123 → **787**, `instructions`
> 8 751 319 → **6 203 510**, digest words 30 282 927 → 21 790 369, bus cycles 20 921 735 → 14 730 748, pops a
> frame 40 486.2 → 39 077.2 — **identical on the pre-rebase and post-rebase tips**. **The owner blessed it on
> 2026-12-03** (*"bless the folds"*, on #149's ask): the constants are `6aa71a0e` / `d3e853f3` / `787` in
> `84268cf`, and `scripts/cpu-shape-check.sh 3bf3e61` (`runs/20261203T220640Z`) grades **folds PASS**, corpus
> PASS, interface PASS and **G8 FAIL** — median delta **+0.40 ms** over the parent against the owner's
> `parent + 0.3 ms` slack, and the median frame 11.23 above the 11.0 budget. **The owner re-cut G8 to 12 ms the
> same day and both gates are green on it** (`ef795c4`): `cpu-shape-check` now decides the delta on the
> **desktop window** (149 frames a side, the same guest phase), alternates the pair order, and reads
> `runs/20261203T231054Z` — corpus PASS, folds PASS, **G8 PASS** (11.39 ms median against 12.0), interface PASS,
> exit 0; `validate.sh` `runs/20261203T225916Z` — **912 ok, exit 0**, G8 11.46 ms (12.59 on the desktop, reported
> and never gated). What the link costs is now measured: 37–62 ns a wake, 0 B allocated, and **+0.31 ms median on
> the desktop window** over six pairs — the delta is reported and the budget decides, in the row's own words.
>
> Rows: `check-controllers` **61** (from 59; row 9 is the wiring row, three assertions), `check-acia` 40,
> `check-resolver` 77; G9 is four boots in `scripts/validate.sh` and a row in `design/validation.md` §3; both
> fold witness chains re-blessed (`boot-scu-wakes.txt` 4 153 323 → 4 035 452 wakes; `boot-mfp-wakes.txt`
> 82 967 → 129 801). Successor: **`docs/handoffs/the-st-152-the-input-views.md`** (the free parallel stage);
> the next frontier is **#12**, a grilling session that needs the owner.
>
> **Two predictions this brief got wrong, stated rather than rewritten.** (1) It named the handshake's
> transmitter as the pair's cause; that is only the *first* divergence (tick 6 531 176, frame 10, `_bcostat4+$4`
> — the ACIA's status byte, `$02` → `$00`). The desktop moved 336 frames because EmuTOS reads its clock over
> the same link (`clock.c:985`'s `$1C`) and the stub's silence had been costing two 2 s waits — the brief's §6
> "the desktop must still arrive" is true and the *direction* was not namely predictable. (2) It said a
> `--type` posts "one character at a time"; a burst at one instant comes back in the scan's *phase* order
> (`abc` → `c b a`), so the harness types one character a **frame**. Both are written into
> `design/input-path.md` §7.


**Repo**: `/opt/data/the-st` (clone of `github.com/laurentprudhon/the-st`) — `date -u` at writing
**2026-12-02T23:20Z**, `origin/main` = **`1e4b9d8`**.
**Ticket handed over**: **`#149`** — *"Typed at the desktop: the acceptance row"*, wayfinder:task, **0
blockers now** (`#145`, `#146`, `#148` all closed). It is the map's destination row: the chip goes into
`Machine`, the boot is typed through the resolver, and the desktop reads the keys.
**Session type**: a build (autonomous), one sitting. **`#152` (the input views) is the free parallel stage** —
`TheST.Emulator` + one sample accessor, no machine code.

---

## 0. The paste-ready kickoff prompt (for #149)

```
Work the-st's input-path build, the acceptance row: ticket
https://github.com/laurentprudhon/the-st/issues/149 ("Typed at the desktop: the acceptance row"), on map #144.

cd /opt/data/the-st && export GH_TOKEN=$(git remote get-url origin | sed -n 's#.*x-access-token:\([^@]*\)@.*#\1#p')
gh issue edit 149 --add-assignee @me            # claim first
git worktree add /opt/data/the-st-wt/149-typed -b 149-typed origin/main
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1

Read first: #147's resolution comment (the seam table as built — the chip's members, the pacing, the port
block), design/input-path.md §7 and §9 (events, instants, determinism; the crossings), ADR 0017 §3.3 and
§4.5 (the resolver's emit rule, and "the host offers events; the machine owns instants"), then
tools/validation-harness/BootCommand.cs (the harness's own shape) and CheckResolver.cs (#148's join, the
input this row feeds).

Skills: the-st-virtual-chips (references/engine-seams.md: a bus write cannot wake a chip that awaits a date;
references/host-view.md if #152 is taken too) and the-st-68000-core (the worktree, one commit per green gate,
the boot pair's discipline).

The deliverable: `Machine.Controllers` stops being the stub — `new Controllers(Engine, Machine.ControllersId,
"Controllers", Timers)`, `Engine.Add`, and `Launch()` in `Machine.Start` — the SCU's `Register` call gains the
machine's drained instant, and the boot's own handshake runs on the part. Then `boot --type "abc"`: the
harness posts the host's characters at a fixed frame boundary through #148's resolver into `Controllers.Press`
(one character at a time, stamped with the machine's drained instant), and the row reads TOS's keyboard buffer
back through the booted image's `.sym`. Two images (etos256uk, etos256fr) type the same host characters and
produce the image's own characters. **The canonical pair moves again and this is the owner's re-bless** — #147's 3 instructions (the port
block's DIP probe) were blessed on 2026-12-02 and `EXPECT_DIGEST`/`EXPECT_STREAM` carry that pair; this
stage's movement is the transmitter's, so quote both new shas, the counts and frames_to_desktop on #149.

Record: resolution comment on #149 with the check's own lines pasted from runs/<stamp>/, close, one line on
#144's Decisions so far (the map's destination reached), a comment on #152 naming what it inherits, stamp
this handoff and write the successor (the map is then done; the next frontier is #12's host layer).
```

---

## 1. The map's frontier, counted 2026-12-02T23:20Z

| ticket | type | blocked_by | takeable |
|---|---|---|---|
| **#149** typed at the desktop | task | 0 | **yes — first, and it closes the map** |
| **#152** the input views (owner's instruction, 2026-12-02) | task | #147 (built), #149 (for a live window) | **yes, parallel — `TheST.Emulator` only, no machine code** |
| #147 the pointer and the joystick | task | — | built; **waits on the owner's blessing** of the pair |
| #12 the host layer | grilling, HITL | 0 | yes, interactive; prose questions, never the `clarify` form |
| #143 a 6801 core + the ROM image | defer | — | not work |

## 2. Environment (verified 2026-12-02T23:20Z)

- `origin/main` `1e4b9d8`; below it `b6aa42f` (the docs corrections) and `f68f751` (the code). Worktrees
  `147-pointer` and `147-parent` can be removed.
- .NET **11.0.100** at `/opt/data/.dotnet` (not on PATH); invariant globalization; `nproc` 20.
- **Gate `runs/20261202T224912Z`**: **808 `ok` rows, one red — `G8: 12.74 ms`** at n 799 under another
  session's load (`loadavg` 3.5–4.0 during the row; `pops_per_frame` 37 500.9 unchanged). Parent series at the
  same load: 11.58 / 11.09 ms against the child's 11.28 / 11.20 — both sides above the 11.0 budget.
- **The canonical pair, blessed by the owner on 2026-12-02**: `c637ed7a…` / `bfff33b1…`,
  `frames_to_desktop=1123`, `instructions=8751319`, 40 486.2 pops a frame, on `boot --frames 1400`. The
  parent `4d9f931` was `4b4900b8…` / `721b7cae…` with 8 751 322 (the `#147` port block's 3 instructions).
  `scripts/cpu-shape-check.sh`'s `EXPECT_DIGEST`/`EXPECT_STREAM` carry the blessed pair — **#149 moves it
  again and owes its own ask** (a real transmitter: the boot's second `$80 $01` write spins 40 960 ticks).
- `check-controllers` prints **59** assertions and ends `controllers PASS`; `check-acia` **40**;
  `check-resolver` is #148's (`d141ce8`, all 22 layouts).
- The corpus: `tests/680x0/mame` is not in a fresh worktree — symlink it
  (`ln -s /opt/data/the-st/tests/680x0/mame tests/680x0/mame`) or the shape check's corpus row reports
  "no corpus". With it: 317 500 / 317 500 state and exact-clock, 127 files.

## 3. Facts already established (do not re-derive)

1. **The chip is complete and green**: `src/TheST.Machine/Chips/Controllers.cs` — the two ACIAs, the
   transposed firmware, the matrix walk, the pointer's pairs, the stick, the reset window's latches, the port
   block. `Machine.Controllers` is `ControllersStub` and #149 is the swap.
2. **The seam, as built** (#147's comment): `Register(offset, value, isWrite, instant)` on the ACIAs;
   `PortBlock(address, size, value, isWrite, out faulted)` for `$FF9200`–`$FF9217` and `$FF9220`/`$FF9222`;
   `Press`/`Release` (a cell), `Move` (counts), `Stick` (four levels + trigger), each stamped
   `Math.Max(instant, Engine.MachineTime)`; `QueueReport` with the ring's whole-report rule.
3. **The pacing**: one byte a character (`_transmitAt = Clock + CharacterTicks`, `RingEmpty => RingUsed == 0`).
   Without it a burst loses a third of its bytes at the ACIA (measured: 34 of 105).
4. **A real transmitter changes the boot**: the stub's `$02` is the `TDRE` the ROM's `ikbd_writew($8001)` waits
   on today; a part with a 40 960-tick transmitter makes the second write spin, and `$F1` arrives a character
   later. Expect `instructions` and `frames_to_desktop` to move; **the desktop must still arrive**.
5. **The keyboard ACIA's `IRQ` is `GPIP4` → MFP source 6**, wired through `IGpipPins`; `TimersAndEvents`
   implements it (`DrivePin`), so the chip's constructor takes the machine's `Timers`.
6. **The port block already moved the boot** (EmuTOS's `detect_dip_switches` reads `$FF9201`): before the
   wiring, the pair is `c637ed7a…` / `bfff33b1…`. Wire first, measure after — one blessing covers both if the
   owner agrees.
7. **#148's resolver** is a pure function in `TheST.Emulator` (`CheckResolver.cs` shows the shape: character +
   block + held modifiers → the bytes to send), 22 layouts, `check-resolver` green. #149 consumes it; it does
   not re-cut it.
8. **The boot's typing point is the harness's, never the host's**: a fixed frame boundary, the same script
   twice, identical `digest_sha256` — G1/G2's rule.
9. **The check's rig for the chip** is `check-controllers`' bench (`Engine` + chip + `IGpipPins` double); the
   wired machine is a second rig (`boot --type`) and the two must not be confused: the bench drives the
   registers, the boot drives the CPU.

## 4. Stale premises this handoff corrects

- A handoff's `6eb496a1…` / `383024f4…` pair and `--frames 800`: the bar is now `c637ed7a…` / `bfff33b1…`
  (pending the blessing), desktop **1123**, `--frames 1400`.
- "The port block is silent in a boot": false — EmuTOS reads `$FF9201`.
- "#149 does not need #147": it does now — the acceptance row types on *this* chip.
- "The resolver is the next stage": it landed from a peer session (`d141ce8`); the map's next is #149.

## 5. How to slice #149

One commit per instrument:

1. **The wiring** — `Machine.Controllers` becomes the real chip (`Controllers`), constructed with the engine,
   the id, the name and `Timers`; `Engine.Add` + `Launch`; the SCU's `Register` call gains the instant;
   `check-controllers`' stub row becomes the wiring row (the boot pair is the proof). Rows: the boot still
   reaches the desktop; `check-controllers` green.
2. **`--type`** — the harness posts characters at a fixed frame boundary through #148's resolver into
   `Controllers.Press/Release`, breaks included, and the run is identical twice (G1/G2's rule).
3. **The read-back** — TOS's buffer at the probe address, read through the booted image's `.sym`; the row
   asserts the three characters of `"abc"`.
4. **The second image** — `etos256fr` types the same host characters and produces the image's characters.
5. **The record** — the pair's ask (with #147's, or one for both), the closure comment, #144's line, the
   stamp and the successor.

If a slice does not fit one sitting, the split is (wiring) then (typing + read-back), not (code) then (test).

## 6. Pitfalls that bite this stage

- **A wired chip is a machine that changed.** `frames_to_desktop` will move; a desktop that does not arrive is
  the failure. Keep the untyped boot's figure beside the typed one and quote the cause.
- **The stub's `$02` was a fiction the ROM's loop relied on**: with the real ACIA, `TDRE` is set one character
  after a write. If the boot hangs, read the ROM's `ikbd_writeb` loop first (`roms/emutos-1.4/src/bios/ikbd.c`).
- **`Machine.cs` names `ControllersStub`** in its member type and its doc comment; the swap touches both, and
  `check-controllers`' row 9 asserts the stub's `$FFFC00 $02` — that row becomes the wiring row, with its
  count delta stated (59 → N).
- **The events must be stamped with the machine's drained instant** (`Math.Max(at, Engine.MachineTime)`), and
  posted between runs: the harness drives the CPU, so a post at a frame boundary is the only reproducible
  injection point.
- **A typed boot's digest is a measurement of the machine, not of the host**: no wall-clock, no thread.
- **`--type` must leave no key stuck**: every make gets its break, including on the last frame (ADR 0017
  §3.3's last rule).
- **The pair is the owner's**: measure it on the tip you are about to push, post both shas with the counts and
  the desktop frame, and do not edit `EXPECT_DIGEST` yourself. The witness chains are the session's — re-bless
  them with the summary quoted if the wiring moves them.
- **`TreatWarningsAsErrors`**, `scripts/validate.sh`'s `set -u` on an address in a `step` string, and the
  Release `Digest`/`ASSERTION` greps are unchanged.
- **Never run the gate in `/opt/data/the-st`**; G8 reads 11–18 ms under another session's load — quote the
  parent series and the `loadavg`.

## 7. Done criteria (numbered, ending with the record order)

1. `boot --type "abc"` reaches the desktop, and the three characters are at TOS's buffer (address from the
   booted image's `.sym`), asserted in a new or grown check with one printed row per #149 Done-when row.
2. The run is byte-identical twice (G1/G2), with the harness's jitter allow-list on.
3. The desktop frame is reported beside the untyped boot's, with the cause named.
4. `etos256fr` types the same host characters and yields the French image's characters.
5. Debug and Release build with 0 warnings; the Release assemblies carry no `Digest` member and no
   `ASSERTION` literal.
6. The pair's ask: both shas, the word counts, `frames_to_desktop`, posted on #149 with the parent's own
   boot — #147's ask is spent (blessed 2026-12-02), this one is the transmitter's.
7. The gate's stamp, its `ok` row count and any red row's parent series.
8. Record order: the check's lines pasted from `runs/<stamp>/`; the closure comment on #149; close; one line
   on #144's *Decisions so far* naming the destination reached; the stamp on this file; the successor handoff
   (the map closes — the next frontier is #12, and #152 remains the free parallel stage).
