---
name: the-st-machine-debugging
description: "Use when debugging the-st machine behaviour against a demo."
version: 1.0.0
author: Hermes Agent
license: MIT
metadata:
  hermes:
    tags: [the-st, debugging, machine-behaviour, replay, hatari, oracle, probe]
    related_skills: [the-st-handoffs, the-st-68000-core, the-st-boot-instruments, the-st-analysis-toolchain]
---

# Debugging the-st machine behaviour against a demo

The loop the braindamage sessions converged on (#434 → #440 → #452 → #467, recorded in
`design/machine-debugging.md` and ticket #472): from "the demo does something wrong" on the owner's
live page to a deterministic replay, a Hatari-oracle compare, a mechanism named in the machine, and
a two-sided witness. The instruments live in the tree — use them, do not rebuild them in scratch.

**One rule: an instrument observes; it never moves the machine.** The probe's instruction observer
and (Debug-only) cycle observer read state between instructions; they add no record, no wire write,
no wake, no fold. An analysis/instrumentation ticket leaves `src/TheST.Machine` untouched
(`git diff --stat <base> HEAD -- src/TheST.Machine` empty), and the boot's digest, both tubes' folds,
the two wake chains and G8 stay exactly where they are.

## When to Use

- A demo or game does something wrong on the machine (crash, freeze, flicker, wrong timing) and you
  need to reproduce it, compare it with Hatari at a guest anchor, and find the mechanism.
- Extending or running `analysis-cli probe` (`--state-csv` / `--lines-at F` for the SCU's own
  per-frame and per-line state), `trace-diff`, `trace-spans` (the ticks between an occurrence of
  one PC and the next of another in a trace), `ram-diff` (two dumps: changed bytes/pages/cells
  with signed deltas, byte or word grain), `ReplayProbe`, `scripts/hatari-oracle.py`,
  `scripts/hatari-shots.py` (the screenshot + 1 MiB `savebin` ladder at chosen hit numbers) or
  `scripts/decode-bank.py` — all in the tree now; do not rebuild them in scratch.
- Writing a replay/bench witness for a machine-behaviour defect.
- Measuring what a game draws on a screen no input can reach (a name entry, a level select, an
  epilogue): a scratch driver outside the repo over the tree's `Machine` + `Controllers` +
  `MachineDebugger` — `Machine.PokeBytes` at a frame boundary to set the game's own variables (no
  pause needed), the `keys` loop to inject stick/scancode records, `VideoView.DecodePlanar(<the
  game's own screen_base>)` for the picture. Recipe and traps: the-st-game-revival skill, its
  guide-writing reference ("Measuring the screens the code alone describes").
- The owner has played a demo or a game on the host page and reported sentences — serve the page
  (`references/process.md` §0), reproduce each sentence headlessly on the same store image, and
  file one ticket + brief per finding (`the-st-handoffs`). **A guest crash (an EmuTOS panic on the
  page) is triaged from the panic's own numbers first:** `pc` sits just past the faulting instruction,
  so disassemble `text+<offset>` over the seam (pause first) and resolve any pointer the guest
  dereferenced against `roms/emutos-1.4/etos256*.sym` — a chain into EmuTOS's own bytes is an
  OS-compatibility limit, not a chip fault. The ladder is `the-st-host-layer`'s
  `references/handing-the-page-to-the-owner.md` §11.

## Serving the page for the owner's sitting

Build `src/TheST.Host` in Release and run it from the tree root on port 8080 with
`--store /opt/data/the-st/store`; the server prints the one URL that carries its token (a request
without the token answers 403). **The token is a credential:** read it from the server's own output
when you need the page URL, and never repeat it in a reply, a saved note or a commit — name the port
("the host on 8080"), not the URL. Run from the tree root: the default TOS image, the keyboard layout
and the store are cwd-relative, and `ui/` must sit beside the binary (the csproj copies it). Keep
the process alive across turns; when the owner says stop, kill its pid and check the port is free
before answering. The block is `references/process.md` §0; the store's images are the same files
the headless probe takes with `--floppy`.

## Justifying a machine rule against the silicon

When the owner asks whether a fix is silicon-plausible — "is this a plausible behaviour on a real
machine, and not a hack to align with Hatari (which may be wrong)?" — answer from the design's own
falsifier and the documented silicon, never from agreement with an emulator: Hatari is a peer
oracle.

- **Match the silicon, not the emulator's functional behaviour** (his instruction: "as close to
  silicon as possible", not Hatari's functional emulation). A model behaviour that no silicon
  document can source — a carve-out a register listing or an emulator implies — is deleted, not
  imitated. The test is the written net and its reader: `research/gstmcu-silicon-implementation.md`
  §5.3 and §5.5 step 4 give `$FF8201`/`$FF8203`/`$FF820D` one reader, the counter's reload path,
  gated by `FRAME` (sheet 20) — "the value written is invisible until the next frame boundary". No
  per-line read, no "immediate during the vertical blank": both were emulator lore the model had
  coded (`if (!_v) _frameVaBase = VideoBase`). A rule needs a reader in the drawings; "the
  emulator does it this way" is not one.
- **The ADR's falsifier first.** When the design already states what the machine must do (ADR
  0011's Falsifier 1: an uncontended RAM read answers at exactly 4 CPU clocks — 16 ticks — after
  the assertion, for every assertion alignment), a machine that misses it broke the rule it was
  built from, whatever an emulator reports.
- **The documented finding, not a guess.** `research/gstmcu-silicon-implementation.md` §5.4:
  `DTACK` is the output of a flip-flop clocked on `ICLK8B`, its set term a combinational gate fed
  by the cycle comparator (no slot term in the set path); §2: `ICLK8B` is the 8 MHz clock — 125 ns
  = 4 phases — so its edges are the CPU clock's 4-tick grid, not the 8-phase external-slot boundary.
- **The ISA gate for instruction timing is the MAME corpus** (`cpu-tests --corpus mame` 317 500 /
  317 500, exact-clock) — the microcoded core, not Hatari.
- **Say what has no measurement** (no scope on `DTACK`/`AS`): the falsifier is the falsifiable
  position, not a settled oscilloscope reading; name the check that would falsify the rule.
- **A brief's or previous record's number about the oracle is a hypothesis — measure the oracle's
  side with its own instrument before inheriting the premise.** In the contention study the brief
  assumed Hatari's render ran a few per cent long; `e CycleCounter` at Hatari's own PCs read
  24 clocks over 154 724 (0.016 %) and refuted it, which moved the answer from the render to the
  section's entry state. Refuting a premise is a result: say so in the record's first paragraph,
  with the oracle's numbers, and correct the earlier record's sentence in place.
- **The second oracle is Steem SSE** (vendored at `/opt/data/the-st/steemsse-V4.2.0_R10/steem`): when
  the owner asks what another emulator does, or a frame-timing rule needs a second opinion beside
  Hatari, read its scheduler instead of paraphrasing — `glue.cpp` `TGlue::GetNextVideoEvent` (the
  event roster), `TGLue::Vbl` / `VBLInterrupt` / `update_ipl` (the pending flag and the level-4 trap),
  `run.cpp` `event_start_vbl` / `event_trigger_vbi` (the counter's reload and the VBL pending),
  `headers/parameters.h` (`GLU_*` constants; `TICKS8` = 4 on a 64-bit build). Two oracles agreeing on an
  ordering while the model differs is the finding; where they differ from each other on an *instant*
  (a sub-line cycle, a reload three lines early) name that as a residue, not a graded defect, when the
  witness does not depend on it. Numbers: the sibling skill `the-st-handoffs`, its
  `reference-emulator-oracle.md` reference.
- **When the two oracles disagree on an instant, align their coordinate frames first, then weigh
  the evidence.** Steem's cycle numbering for the colour horizontal table is Hatari's (and ours)
  plus 8 — Steem's `GLU_DE_ON_PAL` is 64 and HSYNC on 472 where Hatari/the-st have DE 56 and HSYNC
  460 (Steem's own note: "we shifted other timings by 8 instead: old emulator cycle 56 is now 64") —
  so Steem's `GLU_RELOADVC_50` 70 is 62 here against Hatari's `RESTART_VIDEO_COUNTER_CYCLE_STE` 60:
  a two-clock disagreement, not a different mechanism. A constant with a stated measurement beats a
  bare one: Hatari's `RESTART_VIDEO_COUNTER_CYCLE` is "calculated using sttiming.s on a real STF",
  split per model (STF 56, STE 56+4), given a 60 Hz offset, and re-checked against demos in its
  release notes (`Sprite32`, `RESTART_VIDEO_COUNTER on line 310/260`); Steem's is uncommented,
  `GLU_RELOADVC_70 0 //14` (a value changed silently), its 60 Hz row derived with the author's own
  `//?`. When the owner asks which instant is the most credible, answer from that hierarchy. And
  when he says "follow X for the TWO reload instants", take every instant that oracle defines (both
  counter reloads), not only the one the symptom sat on.
- **After a timing landing he asks for the whole comparison, in this order**: (1) the model's raster
  terms against the oracle's table at **all three refresh frequencies** (50 Hz, 60 Hz, 71 Hz mono),
  (2) the **latch instant** of each video register, (3) how each rule maps — or not — to
  `research/gstmcu-silicon-implementation.md` (`documented` / derived / nothing: an oracle- or
  community-only rule is written down as a declared reading, not dressed as silicon). Measure (1)
  with a scratch probe (`references/tools.md`), write the table in the after-record and the study
  column beside it; the landed example is `docs/handoffs/the-st-492-after-the-vbl-request.md` §1c–§1d.
- **When he asks what to keep as it is and what to align on Hatari, weigh the oracle's own evidence,
  not the size of its table** (his framing: Hatari's "extensive history of community compatibility
  fixes"). A Hatari value whose comment or release notes name the fix it is ("Improved timing when
  setting Vsync signal", `RestartVideoCounter` on line 310/260, the STE scroll/prefetch fixes) is the
  strongest class of evidence an emulator offers; a value its own source flags `FIXME … not verified`,
  unreachable (`VSync_On_Line_Hi = 501` in a 501-line field) or missing ("no blank in mono mode ?") is
  no evidence at all; a per-line palette table is the renderer's granularity, not the pins. Our declared
  readings and community measurements (Troed's page) stand where no oracle value carries a fix history.
  Give the answer as a keep/align table with the source line beside each call, then — at his word — file
  the agreed subset as its own ticket and land it with its own witnesses, red-on-parent proof and
  re-bless, rather than appending it to the comparison record.

## The loop

1. **Freeze the live failure before restarting** — take the `dotnet-dump` of the Release host while
   it is still broken; read the named fields (`references/process.md` §1.1 says which).
2. **Turn the report into a deterministic replay** — boot the demo-relative replay with the right
   media at the right frame (`--floppy A --insert-at 2300:B`), or a tiny literal fixture when the
   defect is a state interaction. Never trust the owner's absolute frame/instruction numbers.
3. **Compare against Hatari at a natural guest anchor** — the timer-B heavy-path entry `$21634`
   (`--call-lo/--call-hi` on the probe; a `:N :trace :once :file` breakpoint ladder in Hatari),
   and for the sections after the 3D part the VBL handler `$0c3062` — but its hit drifts from
   the demo frame (~60 by the late 3D section): anchor on demo state (screen bank phase, counter
   read at the flip), never on `hit + 6 216`, and never Hatari's `e VBL` (see Traps). Read the
   SCU's own state per frame with `analysis-cli probe --state-csv` (and per raster line with
   `--lines-at F`) instead of a scratch csproj; the demo's own counters are the anchor.
4. **Bisect the first divergence in bytes, then in instructions** — 1 MiB RAM dumps at each ladder
   hit, diffed by address class (`trace-diff --ram-a --ram-b`) or cell by cell with
   `analysis-cli ram-diff A B --words` (changed bytes, pages, signed deltas — the animation-counter
   hunt); then the PC streams across the bracket (`trace-diff --st-trace --hatari-log`). A span's
   duration (a render, a wait) from the same trace: `analysis-cli trace-spans --trace t --from HEX
   --to HEX` (count, min/median/max ticks, the rows). Separate an independent pre-existing
   difference from the first symptom-class difference.
5. **Localize the mechanism in the machine, not the symptom** — read the design doc's own sentence
   and the chip's await/subscription/record rules; three of the four braindamage defects were a
   rule's own doc comment being broken by one caller.
6. **Prove it with a small bench before touching the demo** — unit row red before the fix, green
   after; the 9 000–12 000-frame replay is the final witness, not the debugging loop. **Prove the
   row red on the base in the same worktree** by stashing only the model file (`git stash push -q --
   <model-file>`), rebuilding the harness project (read its own build for `error CS`, not the
   solution summary), running the check for its FAIL lines, then `git stash pop`: the rows stay in
   place while the model reverts, so a new row's red needs no detached base worktree. **A
   timing/instant defect's witness must assert the model's own instant** (`DataByteInstant`, a
   completion tick), never only payload bytes, CRC or status — a transfer fetched by offset
   delivers the right bytes and a clean status even when its instant is a revolution early, so a
   bytes-only row passes on the base. **A fix in a shared search or byte-clock helper re-times another
   check's scenario:** `Floppy.Search` serves Read Sector *and* Write Sector, and an existing row can
   issue its command after the sector's ID has passed (at the window start), so it only opened the gate
   in the same pass under the old early start. Run the whole `scripts/validate.sh` — the seven quick
   readings do not include `check-write` — and re-set such rows in the same branch, keeping their
   assertions: issue the command before the sector's ID (at the IDAM instant, one gap ahead of the
   window) so the gate still opens at the instant the drive rule grades.
7. **Verify both sides, then bless and record** — unit/row witnesses red→green, replay witnesses on
   the demo (crash gone, lag-4 digest repeat gone, RAM agreement with Hatari at the ladder hits),
   then folds/wake chains/G8 and the landing rules (`the-st-handoffs`).

## The owner's input report: the ladder

An "I press X and nothing happens" sentence is four questions in order, each with one instrument;
each answer eliminates every layer above it. Do not start in the guest's code (recipe in
`references/tools.md`):

1. **Did the page post it?** Wrap `WebSocket.prototype.send` in the page and press — the page emits
   `{"type":"post","events":[{"kind":"stick","port":1,"levels":128,…}]}` (levels: bit 0 up, 1 down,
   2 left, 3 right, bit 7 trigger). The poller runs on `requestAnimationFrame`: a hidden tab
   (`document.hidden` true) posts nothing, so zero posts is the tab — `cdp('Page.bringToFront')`.
2. **Did the seam take it?** `post-ack` carries `accepted/acted/ignored`; `acted 0` is the seam
   refusing (a socket the seam does not call `joystick` has no pad — send `port1 joystick` first).
3. **Did the IKBD put a byte on the wire?** A throwaway second `WebSocket('/seam?token=…')` from
   the page's JS takes `hello` then `{"type":"projection","kind":"debug-input"}`: the answer's
   `bytesReceived` and the last bytes with `receivedAt`/`readingPc` are the keyboard ACIA's ledger.
   A frozen `bytesReceived` (no new `receivedAt`) means the machine's transmitter sends nothing —
   keyboard, mouse and pad share the one ring, so *nothing* reaches the guest, and the cause is a
   guest command that pauses output (or a mode the model did not enter), not the fire button. A
   `$FF`/`$FE` header plus its data byte, or a make/break pair, with a guest `readingPc` means the
   bytes arrived *and a guest instruction read them*; the question is then inside the guest.
4. **What did the guest do with it?** `readingPc` names the ISR that drained the ACIA. Read its code
   live over the seam — `{"type":"command","name":"debug-disasm","arg":"1E630:40"}`
   (`<addr>:<instruction count>`) and `debug-mem <addr>:<len>` (≤ 256 bytes) answer from the running
   machine with no probe run. A game's IKBD ISR usually dispatches the header through a table of
   (byte count, buffer offset) and appends the data bytes to a buffer its main loop polls: the same
   `readingPc` for the header and the data proves delivery, never that the main loop acted.
5. **What does the guest's own code read?** When the bytes arrive and the guest still does nothing,
   leave the ISR and find the cell's readers in a RAM dump (`--ram-at F` at the screen in question):
   grep the 1 MiB image for the cell's long absolute address (`00 01 E5 E9` for `$1E5E9`) and for
   every bit test against it. The set of bits the guest tests IS the answer: a byte tested for bits
   0–3 only is a direction-only reader — a fire bit delivered and never tested anywhere is the
   finding, and the start must come from another path: the keyboard table, another record slot, a
   duplicated ISR's tables, or a **header** cell — a record-completion path can copy the header's low
   two bits (the `$F8`–`$FB` mouse header's `& 3`) into a cell the main loop tests as its fire, and on
   the hardware a joystick's trigger closes the same DR2 line a mouse button does (see the fourth fact
   below). Recipe and disassembly pitfalls in `references/tools.md`.

Machine facts this ladder turned up — all four have **landed**; the rows named beside them now grade
it, so a red one is a regression, not a discovery: the 6301's command handlers all tail-jump into
`$F91B`, the `$11` resume epilogue, so `$14`, `$15`, `$17`, `$19`, `$12`, `$1A`, `$16`, `$1B`, `$1C`,
`$07`–`$10` clear the pause (`$CB` bit 3) too — only `$13` itself sets it, and the handlers that exit
through `$F929` without the epilogue (`$13`, `$20`, `$80`, the status family `$87`–`$9A`, the silent
paths of `$0D` and `$16`) leave it as they found it, with `$16` answered only in the Events and
Interrogation modes (`check-controllers` row 30); `$17`'s monitoring first byte is `%000000xy` with
joystick 0's fire in bit 1 (`$02`) and joystick 1's in bit 0 (`$01`) (`$F778–$F793`, Hatari's
`IKBD_SendAutoJoysticksMonitoring` agrees; `check-controllers` `TheInterrogation`'s `$17` clauses and
`check-controllers-cpu` row 10); and for "the border goes black only on the lines whose palette 0 is
rewritten" the tube keeps a per-line border-edge table whose slot 0 at tick 0 is the carried colour —
a new edge dedupes on `base + count − 1` and appends at `base + count`, because written at `count − 1`
it overwrote the base slot, left slot 1 as `at = 0, colour = 0`, and the line's unpainted cells read
black for the whole line (`check-beam` row 15); and a joystick's trigger is the mouse's button line —
the firmware's Read Mouse reads `DR2 & $06` into `$C0` at `$FB9E` (`$FB8E`'s routine) and `$F568`/`$F581`
shift it into the `$F8` record's header, so a pad's fire reports **twice in the same pass**: the mouse
record (`$F9` for port 1, `$FA` for port 0 — bit 0 the right button or port 1's trigger, bit 1 the left
button or port 0's trigger, the model's `Controllers.ButtonState`) ahead of the stick's own
`$FF`/`$FE` bit 7. A program that reads its fire off the mouse header (its completion path copies
`header & 3` into a cell, the main loop tests bit 0) therefore sees a pad only through that record
(`check-controllers` 15b; rows that press a trigger with the mouse on read the leading mouse record —
`check-controllers` 21/22/22b, `check-controllers-cpu`, `check-input-view`, `check-input-inject`).

## The bar

- an instrument ticket: `src/TheST.Machine` diff empty; `scripts/check-layers.sh` PASS; Debug,
  Release and the harness build 0 warnings / 0 errors; the affected checks green with their counts.
  **When every changed file is off the boot path** (`Analysis/`, a harness check, `tools/`, a script)
  the owner's ruling applies and no full `validate.sh` / shape gate is owed: prove it with the tree
  hash (`git ls-tree -r HEAD -- src/TheST.Machine | sha256sum` equal to the base's), the
  non-`Analysis` Emulator files named and shown off the boot path, `the-st-handoffs` §11. When the
  change does touch the boot path — or when you run the gate anyway — quote the boot's constants
  (`EXPECT_DIGEST`/`EXPECT_STREAM`, the mono pair, the two wake-chain goldens), G8 and
  `scripts/validate.sh` PASS with its stamp, `ok`/`FAIL` and G8; a G8 red whose parent reads over the
  budget with `pops_per_frame` unchanged is the host's — quote the series and take the quiet Release
  `boot --frames 1400` alone as the third reading (the-st-handoffs, its gate-traps reference §9). Do not spend a second forty-minute gate on a tools-only
  branch hoping G8 drops: check `ps` for a sibling's build or gate first.
- a machine fix: unit witnesses red→green *and* replay witnesses on the real demo (crash gone,
  flicker gone, RAM agreement with Hatari), with the folds/wake chains quoted or blessed by the
  owner's word in the same turn as the PR (`the-st-handoffs`).

## Traps index (all real; the mechanism of each is in the reference)

| trap | what bites | where |
|---|---|---|
| single-sided decodes | `/opt/data/cache/stuck2-440/braindamage_*.st` are half-disks; boot the store `.msa`s or the 839 680-byte `_ds.st` | `braindamage-map.md` |
| `--insert-at` | `--floppy` alone cannot swap; frame 2300 is canonical; no `:PATH` remounts `--floppy`; the demo spins at `$07FD54` if B is not in at the poll | `process.md` |
| Hatari is realtime only | `--fast-forward` loops the AMEN starfield; control-socket commands need `hatari-debug`/`hatari-option` prefixes; `:1` is invalid; hex needs `0x`/`$`; screenshots `.bmp` only | `process.md` |
| probe clock | instruction-entry `Emulator.Observer(Clock, opcode, _at)` in model ticks (4 per CPU clock); the single-step corpus proves the core's timing, so extra trace gaps are machine-path signals | `process.md` |
| a collision is not a formula bug | a zero-wait phase-0 answer collides with the video's group deliveries on `MD`; change readers together (`M68000.Bus.cs` and `BusDriver.cs`); `check-io-widths` `$FF9203` is the quick tell | `braindamage-map.md` |
| hangs need wall-clock guards | a synchronous coroutine spin never returns and prints no FAIL (#434) | `process.md` |
| absolute owner counts | anchor demo-relative; `--call-from` renumbers hits | `process.md` |
| Hatari's VBL number is not the demo frame — and the `$0c3062` hit drifts from the demo frame too | the hit is exact early (hit 2 284 ↔ frame 8 500, still agreeing in state at 15 000) but ~60 handler executions out by the late 3D section (the `$0A` screen-bank phase is Hatari hit 11 884 vs the-st 11 944–11 951): anchor on demo state (bank phase, counter read at the flip), never on `hit + 6 216` past mid-demo, and never label a Hatari screenshot with its `e VBL` (19 019 at hit 12 784) | `braindamage-map.md`, `process.md` §3 |
| a demo's own timeline can drift between the machines — the offset enters in transitions, not in locked loops | the demo counts **fields**: `jsr $100` (`clr.w $14; tst.w $14; beq; rts`, the VBL handler writing `$14` at every tick) or a hook-cleared flag put each per-frame loop on the next VBL boundary, so a locked loop takes its scripted field count on both machines whatever the per-field work costs (a measured dot-sphere render: the-st 154 724 clocks vs Hatari 154 748, 0.016 %, loop still locked). A flag-wait loop *can* free-run if a render overruns the boundary, but an offset does not prove one — **measure the loop's span and both machines' per-field counters before blaming a render**. In braindamage the 22 fields are +10 before the ball section and +12 in the dot-sphere entry, where the script runs inside the VBL chain (main parked in `bra.s $213D0`) and a step at the field edge slips one field on the slower core. Measure with the per-hit `m w` probe (`scripts/hatari-fields.py`) and `--peek`, not hit arithmetic, and never "fix" the phase by slowing the model to match Hatari | `braindamage-map.md`, `tools.md` |
| Hatari `screenshot` cannot show a scanline palette | it converts the screen with the palette current at capture; a split-screen section's BMP colours are not what the beam painted — compare geometry, colours from the tube picture only | `process.md` §3 |
| a frame-boundary RAM dump sees a beam-timed renderer mid-flight | a section that draws while the beam scans is still drawing at the probe boundary (the fills end at field line ≈115, the boundary is ≈106): a sparse bank there is not a failed draw — read the picture, or mint a dump at a chosen line with `probe.Machine.Engine.Run(F·Ticks.Frame + n·Ticks.Line)` inside `FrameCompleted` before `DumpRam()` | `tools.md` |
| a counter store mid-display is delayed and persists (landed) | `WriteVideoCounter` holds a store inside the display / right border in `_vaPendingDelta`, applies it at `EndRasterLine` after the line's step, keeps the shift across lines until the frame reload and answers the delayed value on a read; before the fetch window (or on a blanking line) it moves at once and persists. Witness: `check-counters` `TheCounterWrites` mid-window store row (red on the parent, `check-counters` 15) | `braindamage-map.md` |
| the probe's frame boundary is the END of its slab | `ReplayProbe` calls `Engine.Run(frame * frameTicks)`: `--ram-at F` and the trace rows tagged `F` cover `(F−1)·641 024 … F·641 024` ticks; the trace's tick 0 is not the field origin — derive its field line from the counter (`(va − base)/stride + 63`), never from a remembered constant | `tools.md` |
| a Hatari `:once` timing marker fires at the first execution after arming | in a transition frame that can be mid-loop; arm the next marker from the flip's `:file`, and parse `e HBL`/`e LineCycles` output as `= %… #(dec) … $hex` — match `#(\d+) \(dec\)`; the `:file` output goes to the log, count `Reading debugger commands from` for marker progress | `process.md` §3 |
| the demo's loop ends in `STOP #$2300` | the `$0c3062` VBL handler resumes it at the flip (`$255C6`): the handler entry (HBL 0 / cycle 136) is not the frame job; the flip is HBL 5 / cycle ≈456 and the frame job `$2015C` follows it | `braindamage-map.md` |
| the late 3D drawing is a beam race in both machines | Hatari's flip→wait entry runs 120.8 lines (finishes display line ≈64), the-st 109.5 (≈52.5); "the fills are not in the displayed bank at the field's start" is not a defect by itself | `braindamage-map.md` |
| a screen bank decoded 'planar' gives convincing bars | the low-res banks are group-interleaved — per 256-byte row, 20 groups × 4 plane words, plane p at word `4·g + p` — and decoding them plane-major (plane·20 + w) turns the spans into vertical bars that look the same on both machines; decode, then check the wireframe comes out as thin diagonals and count wall pixels (palette index 10: ≈15 500 in a drawn bank, ≈100 wireframe-only) | `braindamage-map.md`, `scripts/decode-bank.py` |
| the video-base rule (landed) | `$FF8201`/`$FF8203`/`$FF820D` are latches read only at the `FRAME` pulse — the field's wrap (`EndRasterLine`), which is the counter's reload; `BeginRasterLine` samples nothing, `Launch()` opens the field with the reload. A base store anywhere in the field (top border included — the late-3D flip at line ≈5.8) is invisible until the next wrap, so the flip lands on the next field and the beam reads the bank the job completed. Witness: `check-counters` `TheVideoBaseLatches` (17 ok, then 19 with the VBL-wrap row). | `braindamage-map.md` |
| the VBL request is raised at the field's wrap, after the reload (landed) | `VBLANK` (line 308 at 50 Hz / 258 at 60 Hz, cycle 502) is the window term, **not** the interrupt: `VINTB` (level 4) is raised in `EndRasterLine`'s wrap block *after* the counter reloads from the base latches. A request raised at `VBLANK` arrives five lines before the reload and the reload erases any counter store a VBL handler makes — the guest's per-field screen walk (`$FF8205`/`$FF8207` from the VBL handler over a ring of banks) then shows the stale base buffer for ever (the "completely broken" static mosaic; the credits mis-timed). Hatari asserts its VBL at HBL 0 and reloads the counter there. Witness: `check-counters` `TheVblRequestAtTheWrap` (19: level 0 1 000 ticks into the VBLANK, 4 after the wrap, a store at line 2 after the wrap reads `$050180` at line 65), `check-ipl`'s 60 Hz pair (20, re-based: VBLANK quiet, the request at the wrap) | `braindamage-map.md` |
| the counter reloads **twice** a field (landed) | the wrap on the VBL line **and** three lines before the field's end — line 310 (50 Hz) / 260 (60 Hz) at cycle 60, Hatari's intermediate HBL (`RestartVideoCounter`, `RESTART_VIDEO_COUNTER_CYCLE_STE` 56+4, "only in low/med res": hi-res keeps the wrap alone). `BeginRasterLine` schedules it (`ReloadCycle`), `NextEvent` brings the tick, `RunTests` applies `ReloadVideoCounter()` before the tests of that instant, the wrap calls the same helper. A counter store in lines 310–312 is now erased by the second reload as in both oracles. Witness `check-counters` `TheSecondReload` (22 ok: line 310 cycle 59 walks `$057D40`, cycle 61 reads the base `$067840`, hi-res keeps its store through line 500; red on the parent at cycle 61). Cost: one wake a field with no records → **digests move, streams do not**; the wake-chain golden moves | `braindamage-map.md` |
| the VSYNC/VBLANK instants and the hscroll latch (landed) | **VSYNC** rises at the field's second reload in colour — line 310 (50 Hz) / 260 (60 Hz), cycle 60 — and its fall is written at the wrap (`_vsync` is the field's assertion: `BeginRasterLine` must not clear it, or the wrap's off-write never runs and the wire stays 1 for ever — read the wire via `view.Wire(Wires.Vsync)`, not the flag). `VBLANK` spans the wrap: set 308/258, released at line 25 (50 Hz) / 16 (60 Hz) (Hatari's check lines 24/15 — the first OFF line); the high-res field has no intermediate reload and keeps VSYNC and VBLANK at line 466, the wrap clearing both. The shared 4-bit hscroll latch (`$FF8264/$FF8265`) changes at once when written at or before `DE` opens on a display line (or on a line with no display), else at the next line's boundary (Hatari `Video_HorScroll_Write`); a `$FF8264` write carries the prefetch flag already pending, not the effective one, and the readers take an instant (`ScrollAt`/`PrefetchAt`/`PixelPhaseAt`) because the SCU's PRELOAD wakes before the Shifter's own task runs. Kept (not aligned): the 71 Hz mono table (Hatari's `FIXME: 34 is not verified`, `VSync_On_Line_Hi = 501` unreachable in a 501-line field, `VBlank_On_Hi_CheckLine = 501` "no blank in mono mode ?"), the per-pixel palette, the one-clock FREQ lag. Witnesses: `check-beam` sections 13 and 14 (46 ok; red on the parent 8 of 10) | `braindamage-map.md`, after-record §1c–§1d |
| a trace golden moves with only its `reason` field | `reason.Seq` in `check-scu-trace`/`check-mfp-trace` is the **engine-global** record number (`Engine._recordSeq++`), so one wire record added or moved anywhere — an SCU VSYNC fall now written — shifts every later line's `#seq` in the other chip's trace too (1 125 `mfp-scripted` lines, the `reason` field alone, same instants and values) while the boot wake count can read equal and its hash move. Confirm by comparing the record values at the same instants (equal, a constant seq offset), then re-bless both traces; never go hunting for an MFP behaviour change | `tools.md` |
| a witness that calls a new public member cannot be proved red on the parent by stashing the model | the harness stops compiling (`error CS1061` on the member the parent lacks) and the check then runs the previous binary, printing the last tree's verdict. Save the edited harness file to scratch, shim the new call sites to the parent's names (`\.PixelPhaseAt\([^()]*\)` → `.PixelPhase`, `\.PrefetchAt\([^()]*\)` → `.Prefetch`, a new reader → the old one or a literal), build, read the FAIL lines, then restore the saved file and `git stash pop`; a new reader on the model is fine — only the parent build needs the shim | `process.md` |
| a boundary counter read is mid-line | `VideoAddressAt` at a probe boundary is `base + 43 × 160` (`$2B0E`) in the 50 Hz low-res field — the beam's own line, not the screen start; the screen is the base latch. A per-line counter is not the display address (and the reload of any store is at the wrap). Hatari's `m w 0xff8201-0xff8209` prints 16-bit words at odd byte addresses: `8201` high, `8203` mid (base), `8205/8207/8209` the counter — read it that way, not as byte pairs | `braindamage-map.md` |
| a bench that writes the video base after launch reads the old base | the base latches are read at the field's wrap only: a bench that writes `$FF8201/03/0D` at instant ≈0–5 and asserts at line 63 of the same field sees base 0. Write the latches **before the machine runs** (`Launch()` reloads; `CounterChecks.Bench` launches at its first `RunTo`, `CheckBeam.Bench.Setup` writes before running, `CheckView` always did) or move the read one field later (60 Hz 263×2 032 = 534 416 ticks; 50 Hz 641 024). Expect this in every `check-*` that drives the bus directly | `braindamage-map.md`, `process.md` §6 |
| a Hatari `:file` breakpoint that does a long `savebin` kills the control socket | Hatari's socket thread reports `ready control socket with 0 bytes available -> close socket` and the driver's next send tears the run down; send the gate, close the client socket at once (the `:file` chain then runs in Hatari alone), or keep the `savebin`s for the last marker | `tools.md` |
| Debug vs Release | Debug probe ~6× slower; `CycleObserver` is Debug-only; the Release cycle-watch refusal is named | `tools.md` |
| EmuTOS boot timing | desktop frame can jump ~150 frames when guest speed changes — and a five-line VBL shift flips the mono tube's empty-drive timeout (+300 frames, 891→1191) while colour stays 1121: re-measure both tubes, do not treat either as a law; `validate.sh` L1's 700–1000 window is the row that reds, re-base it with the reason in its comment | `braindamage-map.md` |
| a fold boot's digest write is heavy | a 1400-frame mono boot's `run.digest` is ~850 MB; the writer now streams (`DigestArtifacts.WriteWords`), before that one `StringBuilder` + `ToString` spiked 4–6 GB and OOM'd whenever a sibling boot was in flight (three attempts). Run the folds alone where you can; sibling gates also void G8 — quote the quiet series and the parent's own reading | `tools.md` |
| G8 and sibling load | measure on a quiet host; quote the quiet series; the budget is the owner's constant in `scripts/cpu-shape-check.sh` (`G8_BUDGET`, 11.50 ms after the answer-rule landing) | `process.md` |
| a timing landing vs game witnesses | after a bus/timing change re-run the earlier boot witnesses (Gods disk 1 → "PLEASE INSERT DISK 2", Xenon II disk 1 → the splash, braindamage → past the 3D part); a protected loader halts again with every supporting check row green — bisect by building candidate trees, and the only Machine diff in the range names the culprit; when the named landing is silicon-correct, the defect is the guard the new timing reaches (next row) | `process.md` §2.5 |
| a bisect names a landing, not the defect | a corrected timing rule (answer grid, slot rule) is right; the same guest instructions now arrive at a different phase of a device handshake or interrupt window, and a condition that happened to hold before now fails. Compare the two trees' decrypted memory and the chip-seam event log; never revert the silicon-correct timing to restore the old behaviour | `process.md` §2.5 |
| a DRQ cancel in the byte gap | `DRQ` is a *level* over the data field (true record at its first byte, false at its end); `DataRequest(at)` is the byte handshake and reads false after a block was taken and before the next byte is due. A cancel (Force Interrupt, new command, `/RESET`) that releases the level only when `DataRequest(at)` is true leaves it up when it lands in that gap; the Disk's `Serve()` carries no per-block transfer re-check (unlike `Supply()`), so it drains the dead transfer at bus speed into the caller's buffer with the data register's stale byte. Predicate the release on the published span (`[start, end)`) and date the falling record at the cancel instant | `process.md` §2.5 |
| a halt's reading | `probes.log` ends `frame N HALTED halted at pc=… sp=…` while `run.state` can still read `cpu_state=running` (with `frames_run` = the frame it stopped on) — quote the HALTED line and `frames_run` | `process.md` §2.5 |
| `runs/` bulk | prune `run.digest`/`run.stream`/`run.batches`/`run.tail` before grading | `process.md` |
| `--out`/`--failures` | always a file path; `boot --frames 300` fails its settle cut — use 1400 | `process.md` |
| line geometry ±4 | `LineGeometryAt` can differ by ±4 for the same clock; trace frame boundaries are not raster line 0 | `braindamage-map.md` |
| `M68000.PC` is the adder | a `bra.s *` parked at `$31A` reports `$31E` (the opcode is at `pc − 4`); at a tick boundary the sample is the adder — the instruction stream's read position mid-instruction (a loop count in the shifts/MUL/DIV) and the faulting instruction's leftover inside an exception entry (a vector-4 entry of an interrupt storm read `000008`), never an executing address; the instruction's own address is `_at` (the corpus's `ir_addr`) | `braindamage-map.md`, `the-st-analysis-toolchain` pitfall 11 |
| a fixture guest that unmasks every interrupt level with only `$70` installed storms | the SCU raises the horizontal blank (level 2, autovector `$68`) on all 313 lines (`design/crossings.md`); a guest with no `$68` handler vectors through the unset cell (ROM long 0) to `$000000` and loops through vector 4 (the reset-vector words run as `ORI.B` + an illegal word), pushing a six-byte frame per pass; the level-4 handler still runs from the storm (mask 2 < 4), so a counter row says nothing — mask level 2 (`move.w #$2200,sr`) or install `$68` | `tools.md` |
| inertia | a probe must not alter boot digest, folds, wake chains or G8; `check-probe`'s neutrality section is the local witness | `tools.md` |
| literal fixture | a fake ROM plus direct guest hardware access boots without EmuTOS; a `h = 1` FDC read before the drive's 480 ms spin returns RNF; poll BUSY rise then fall; assert the guest's bytes in RAM, not only file existence | `tools.md` |
| working directory | `boot`, `probe` and `run` default the TOS image to the cwd-relative `roms/emutos-1.4/etos256uk.img`; from any other cwd they abort (DirectoryNotFoundException) — run from the worktree root or pass `--rom`/`--tos` | `tools.md` |
| an STX sector field across the index | a track image whose hidden-sync bytes give no decodable field is rebuilt from `bitPosition`; a descriptor near the image end has its data field wrapped to byte 0..531 — the placement must be circular (`DiskFormat.WriteFieldCircular`) and `DiskLayout.Describe` attributes a data mark to the ID ahead of it on the circle; a dropped field reads RNF every 4 revolutions (40 frames, `fdc.txt` only `$80`) | `design/disk-loader.md` §5.4 (#494) |
| head position on a long track | `Floppy.ByteTicks` (1 024) is exact only on a 6 250-byte track; place a head at `index + pos × RevolutionTicks / length` or the sampled byte is 33 further on by the end of a 6 295-byte image | `tools.md` |
| a seam script's projection argument is `arg`, never `argument` | `SeamCodec.Decode` reads the projection's argument from the `arg` member; a request carrying `argument` decodes as no argument and `debug-mem` then answers the bytes at the CPU's PC — a plausible-looking dump that is not the address you asked for. | `Messages.cs` `SeamType.Projection` |
| the seam's multi-byte stroke is reported in the scan's phase order | the IKBD scan walks one column per wake and reports simultaneous cell changes in its phase order (`design/input-path.md` §7's measurement); a resolver answer such as `$AA` (cut Shift) then `$08` (make) posted at one instant reaches TOS in either order — about one frame in three TOS reads the make while Shift is still down and prints `&` for `7`. `SeamSession` offers a stroke's switches one full matrix pass apart (`Controllers.ColumnTicks × Columns`) on a monotonic cursor, so the guest reads the resolver's order; a check row on the ACIA ledger then expects resolver order (`AA 08`, `88 2A`), and per-tick bytes are one pass apart. | `SeamSession.cs` `PostSwitches`, `CheckInputPost` 5b |
| `check-input-post` is a Debug desktop boot (~6–9 min) | it boots EmuTOS to the desktop in Debug and ticks 1 300+ frames (~0.29 s a frame); run it with `background=true` and read its log, never assume a stall. Its rows read the ACIA ledger through the `debug-input` projection (`bytesReceived` + the last 16 bytes). | `CheckInputPost.cs` |
| a fixed search instant re-times another check's scenario | a check that issues a command after the sector's ID has passed (e.g. `check-write`'s gate-refusal rows at the window start) only opened its gate in the same pass under the early start; with the anchor the command waits for the next ID pass, the gate opens a revolution later and the row reads status `$81`, no INTRQ. Issue the command before the sector's ID (at the IDAM instant, 29 bytes ahead of the window) so the gate opens at the instant the drive rule grades; `check-write` is a `validate.sh` row, not one of the seven quick readings | `process.md` |
| `VideoView.DecodePlanar()` reads TOS's `$44E` | a game that double-buffers at its own `screen_base` and flips bit 15 is blank there — decode `PeekLong(screen_base)` and `^ 0x8000` and take the page the game shows; a polled input loop is read once per its own cycle (hold the stick for the loop's period, verify by peeking the state byte); `dbranch`/`dbf` runs its body count + 1 times | the-st-game-revival skill, its guide-writing reference |
| a Debug driver aborts on `ASSERTION 8` (`BG: a cursor … is below the window`) | fixed in #705: the SCU's grant-chain cursors were anchored only where the last burst ended, so a burst after an idle gap longer than the 256-record `BG` ring asked for a record the window had trimmed — `SystemControlUnit.ArmBurst` now re-anchors `_rdySeq`/`_grantSeq` to their log's newest record when the FIFO is published; a cursor that falls behind *while* a burst is in flight still throws. Read the throw's own seq and window before calling it the instrumentation's | `ValueLog.Debug.cs`, `SystemControlUnit.ConsumeGrantChain` |

## References

- `references/process.md` — the seven steps expanded, with the commands (`dotnet-dump`, replay,
  probe, Hatari protocol, trace-diff, gates, bless), §0 the owner's sitting (serving the page) and
  §2.5 the tree bisect (a boot witness across landings).
- `references/braindamage-map.md` — the demo map (disks, timeline, timer B, vectors, heavy path,
  display list, work buffers, crash chain, flicker witness, the later sections' VBL-handler anchor,
  its drift and the late 3D corridor's raster routine) and the machine laws (#434, #440, #452, #467,
  #492 and the landed counter-store law) with the pointers into `design/`.
- `references/tools.md` — the instruments in the tree and in scratch, `ReplayProbe` and
  `analysis-cli probe`/`trace-diff` file and JSON formats, `scripts/hatari-oracle.py` flags, and the
  witness counts.
- `references/evidence-map.md` — what lives where under `/opt/data/cache/stuck2-*` and
  `/opt/data/cache/scratch-*`.
- `scripts/hatari-fields.py` — per-VBL handler-entry word probe: one breakpoint
  (`b pc = $c3062 :trace :file cmds.txt`, no count, no `:once`) with `m w` dumps gives every field's
  words in one run (`<out>/fields.json` keyed by hit); needs the tree's `scripts/hatari-oracle.py`.
- `scripts/decode-bank.py` — decode one 4-plane low-res screen bank (group-interleaved) out of a
  1 MiB RAM dump into a PNG; the tree's `scripts/decode-bank.py` is the authority (#541: `--stride`
  160/256 and an inline palette) and this copy tracks it.
