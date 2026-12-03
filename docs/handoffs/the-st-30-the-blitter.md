# the-st — next: `#30`, the blitter's design (a grilling, not a build)

**Repo**: `/opt/data/the-st` (`origin/main` = the tip this file lands on, `e409aae`; `date -u` = 2026-12-03).
Work in a worktree — another session loads this host.
**Next ticket**: **`#30`** — *Design the blitter path: operation model and bus negotiation* (`wayfinder:grilling`,
`Part of #1`; verified on the tracker 2026-12-03: **open**, 0 assignee, **2 comments**, nothing blocks it). U101
is the machine's **last absent chip**, and its absence is a *decode* decision, not a stub (§5.2).

## 1. The map's frontier now

- **#30** — free. The only chip-design ticket left; everything around it is measurement or resolver work
  (#16 the generic method, #18 the pin-event rate, #23 the multi-driver nets, #95 the disk's "bus master"
  restatement, #101 the peripherals' `/RESET`).
- **#12** — free; the host layer's design (display, input, audio) — a grilling of another subject.
- The disk map `#120` closed with `#153` (a TOS disk boots; 2026-12-02) and the book campaign `#104` closed
  (Part 6B + the verification sweep). Neither is in front of this ticket.

## 2. Suggested skills

`the-st-virtual-chips` (the chip discipline — read `references/engine-seams.md` and `references/boot-regression.md`
before designing the first seam) and `the-st-68000-core` (§6: the worktree, the gate, and **the pair's rules** —
a wired bus master can move the boot's digest and only the owner may bless that). `wayfinder-github` for the
artefact conventions, `grilling` for the interview shape. The study is the primary source and is in the tree:
`research/blitter-implementation.md` (727 lines) — §1, §4.1–§4.7, §6 and §8 are the session's reading list.

## 3. Paste-ready kickoff prompt

```bash
cd /opt/data/the-st && git fetch origin && git worktree add /opt/data/the-st-wt/30-blitter -b 30-blitter origin/main
cd /opt/data/the-st-wt/30-blitter
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
tok=$(git remote get-url origin | sed -E 's#.*x-access-token:([^@]+)@.*#\1#'); echo -n "$tok" > /opt/data/cache/scratch/ghtok
GH_TOKEN=$(cat /opt/data/cache/scratch/ghtok) /opt/data/bin/gh issue edit 30 --repo laurentprudhon/the-st --add-assignee @me
# read first: #30's two comments (they correct three of its own premises), research/blitter-implementation.md
# §1/§4/§6/§8, design/virtual-chips.md §8, design/crossings.md §5, design/subsystems-spec.md §1–§3,
# docs/adr/0004 + 0007 + 0008 §5 + 0009 + 0015 §1.1
# baseline: bash scripts/validate.sh (see §4 for the numbers) — the tree's own witness before any change
```

Deliver: **the seven decisions answered by the owner** (§7's order), each with a home in a design document, and
the **build tickets created from them** — not a slice of code. Record order: the answer as a comment on `#30` →
an update to `design/virtual-chips.md` §8 and `design/crossings.md` §5's three rows → close `#30` → one line in
`#1`'s *Decisions so far* → stamp this file → the successor's brief is the first build ticket.

## 4. Environment (verified 2026-12-03)

- Tip `e409aae`; gate stamp `runs/20261202T235322Z` (the #153 tree, `scripts/validate.sh`, every row green
  except G8). SDKs under `/opt/data/.dotnet` (11.0.100), no ICU, 20 cores. `gh` at `/opt/data/bin/gh`; the token
  is in the clone's origin URL.
- The gate's counts on this tip, so a later session can tell a regression from another tree: `check-fdc` **61**,
  `check-disk` **52**, `check-drive` 89, `check-write` 70, `check-cadence` 32, `check-view` 66, `check-loader` 91,
  `check-window` 13, `check-resolver` 77, `scu-registers` 18, `phases` 14, `address-path` 16, `ipl` 19,
  `sound-boundary` 22, `gpip-channels` 16, `mfp-corners` 15, `timer-a` 17, `gpip-port` 18, `acia` 40,
  `controllers` 59, `video` 17, `layers` 11.
- The boot pair on this tip is **`c637ed7a…` / `bfff33b1…`**, `frames_to_desktop=1123` — **#147's, awaiting the
  owner's blessing**. `scripts/cpu-shape-check.sh`'s `EXPECT_*` deliberately still carry the parent pair, so the
  fold row is red on purpose. Do not "fix" it, and do not land a pair that moved without the owner's word.
- G8 read **11.05 ms of 11.00** at n 799 on an idle host (the budget's edge — compare validate with validate,
  never with a standalone `boot`); a red G8 is the host's load, so measure the parent series at the same load and
  quote both.

## 5. Facts established (do not re-derive)

**5.1 The decode floor — the single most important fact.** EmuTOS decides the machine *has* a blitter from one
byte read: `bios/machine.c:303` `detect_blitter()` tests `BLITTER_CONFIG1` = `$FFFF8A3C`
(`bios/machine.h:24`), and `bios/vectors.S:1389` `_check_read_byte` returns 1 whenever the read **does not
bus-error** — the value is never examined. A decoded register block therefore makes the OS take the VDI's
hardware-raster branch (`vdi/vdi_raster.c:359`, `aes/geminit.c:428`) on blits that must actually complete. **The
model's floor is: the day `$FF8A00–$FF8A3F` decodes, the boot must still reach the desktop.**

**5.2 What the model has today.** `$FF8A00–$FF8A3F` **faults** (`Chips/SystemControlUnit.cs`, `AccessIo`'s
first branch — walking-skeleton §1's decision, the same choice as the disk's stub). `Wires.BlitterDone`
("BINT") is declared and used by nobody. The CPU core's arbitration pins exist as literals —
`Cpu/M68000.Pins.cs` returns `false` for `BR`/`BG`/`BGACK` with the comment *"the campaign keeps arbitration out
of scope (ADR 0015 §1.1)"*. There is **no bus-ownership instrument and no second bus master**: the disk's burst
is *mediated* (`RDY` → the System Control Unit relays into `BR`), and `check-resolver` is the **input** resolver
(#148), not an arbiter. `tools/validation-harness/BusDriver.cs` is the idiom for driving a scripted bus.

**5.3 The register block** (`design/subsystems-spec.md` §2's row, from Atari's manual and the drawings):
`$FF8A00–$FF8A1E` halftone RAM (16 words) · `$FF8A20/$22` source increments · `$FF8A24` source address ·
`$FF8A28/$2A/$2C` endmasks 1/2/3 · `$FF8A2E/$30` destination increments · `$FF8A32` destination address ·
`$FF8A36` words per line · `$FF8A38` lines per block · `$FF8A3A` halftone op · `$FF8A3B` log op ·
`$FF8A3C` **control: bit 7 BUSY (write 1 = start, 0 = pause; read 1 = running), bit 6 HOG, bit 5 SMUDGE,
bits 0–3 the halftone line number** · `$FF8A3D` skew. `$FF8A01` is **inside the halftone pattern** — it is not
the busy bit (#30's second comment).

**5.4 The cost arithmetic — a "word" is not a bus cycle.** One word = source read → 32-bit skew buffer → HOP →
LOP → endmask merge → destination write, at **4 clocks per access**, with **1–3 accesses per word** (a fill 1, a
copy 2, a masked or destination-dependent LOP 3): fill 4 clocks/word, copy 8, masked copy 12. A full-screen
320×200×4 copy is 16 000 words = 32 000 accesses = 128 000 clocks = **16 ms in HOG mode** and about twice that
non-HOG — **it does not fit in one frame**, and that is the machine, not a defect.

**5.5 The window and the grant chain.** Non-HOG releases every **64 accesses** (measured: 63 data accesses, 65
total on an STE, 66 on a Mega STE; `design/emulator-limitations.md` B1 with the mechanism quoted). The blitter is
a **station** in the grant chain, not a leaf: CPU → **U101** (`BGI` 28 in, `BGO` 37 out) → U400, taking `BGACK`
back through its relay (`BGACK` 29 out, `BGKI` 40 in); `BR` is the blitter's own pad **30** — the drawings and
Cwik's RTL both say so (`limitations` B3/B4). **`BR` and `BGACK` are wired-OR (open drain) on both segments** —
which is also #23's answer for these nets. Start-up: **4 clocks to acquire, 4 of latency before the request**
(during which the CPU still runs — the documented overlap that makes a `MULU` after the start write partly free),
4 per access, 4 to release.

**5.6 There is no line mode.** No line bit, no octant, no accumulator: the "line" is `SMUDGE` + the halftone line
number driven with `X COUNT = 1` (`X COUNT = 0` means 65 536). `SMUDGE` still applies HOP.

**5.7 The interrupt.** U101's `INT` → U400 → `BINT` (U400.60) → MFP `GPIP3` (source 3), a **level** that *is* the
BUSY bit — software must take it as an **edge** (`AER` bit 3), because a level cannot interrupt twice.

**5.8 The oracles and the harness.** `hatari/src/blitter.c` (four worked examples, `Blitter_BusArbitration`, the
`BUS_MODE_*` constants), `steemsse-V4.2.0_R10/steem/blitter.cpp`, `neost/`; the three drawing revisions and the
gate list under `research/blitter-silicon/` (`TA-4021`, `ST-4051`, `ST-4082` "BLT Cell"); and
**`hatari/tests/blitter/blitemu.c` is already in the tree** — it is the program the remaining measurements
(`limitations` B5, B7, B8) would run, and a natural template for a TOS-side acceptance program.

**5.9 The two things the study leaves open that the design must *name and carry*, not solve.** B5 (the right
end-mask off-by-one — Atari's table against its own prose; ours to settle against NeoST's etalons or a TOS fill),
and B8 (what a bus error does mid-blit). B7 (`xcount = 1` with `NFSR`) has Cwik's rule but no published coverage.

## 6. Stale premises this brief corrects

- **`design/crossings.md` §5's last line** says cooperative mode is *"a release between words"*, "expressible as
  a second transfer". **Wrong since 2026-11-28**: non-HOG is a **64-access window**, so a cooperative blit is one
  transfer that changes owner `ceil(accesses/64)` times and the blitter's state survives the hand-over (the
  release can fall inside a word's read-mix-write). Correct that line with a dated note when §5 is edited.
- **"Six wakes per ownership transfer"** is right for *arbitration* and wrong as this chip's cost model: the
  blitter's own arithmetic is 4 acquire + 4 latency + 4/access + 4 release.
- **Any document that puts BUSY at `$FF8A01`** — it is bit 7 of `$FF8A3C`; `$FF8A01` is halftone data.
- **#23 does not block #30.** Until the inventory exists every wire is tristate and a multi-driver net is reported
  as a bus *conflict* — noise while debugging ownership, not a wrong answer. Fold #23's two blitter rows
  (`BR`, `BGACK`) into #30's design and let #23 close with them.
- **`M68000.Pins.cs`'s "arbitration out of scope"** is about the **core's frozen public surface** (ADR 0015 §1.1,
  the `cpu-surface` gate row) — it is not a ruling against the machine having a second bus master. Reusing the
  core's pins to carry the protocol is what would trip the gate.

## 7. How to slice it — the grilling, in the order that unblocks the build

Put **one decision at a time** to the owner, each with: both mechanisms in a sentence, what each changes in
*observable* terms, and the falsifier that would show the choice wrong. Silence is not approval.

1. **The bus contract.** Is the blitter's ownership transfer *the same primitive* as the disk's, parameterised by
   the relay and the 64-access window, or a second one? What does the *model* add: a `BR`/`BG`/`BGACK` wire set
   with a wired-OR resolver, a grant relay **inside the Blitter chip** (it passes `BG` on to U400), and one "bus
   owner" cell in the System Control Unit that the CPU's own cycles already respect. Decide where the 4-clock
   acquire/release latencies live (computed, never scheduled — ADR 0008's rule).
2. **The per-word loop.** One coroutine per access (a fill is 2 wakes a word, a copy 3, a masked copy 4) or a
   computed region? State the wake cost of a 16-pixel line and check it against `design/crossings.md`'s class-1
   budget — and say how each access appears in the digest (a record on the address/data wires, like any master).
3. **The operation model.** The 16 HOP/LOP ops as one truth table; the skew (31 stages, 0–15); the three end
   masks and B5's off-by-one (carry it as `ours` with an experiment, or settle it in software now); the source
   increments including the negative, common and in-place cases.
4. **The window.** HOG vs non-HOG as a *schedule*, not a flag: what a HOG blit does to every other chip's delivery
   cadence (a timing consequence, so it belongs to the design), and what the guest observes at the hand-over.
5. **The registers.** Which are value logs, which are arithmetic between anchors, which are the CPU's view only;
   writes during a running blit; and BUSY's own timing — Atari's manual says it is *set after all the other
   registers have been written* and that the interrupt line *is* the bit, so the design must say what a read
   between the start write and the first access answers.
6. **The absent/stub contract.** What may be true before the build: `$FF8A00–$FF8A3F` must **keep faulting**
   until the blit path can *complete*; once it decodes, the boot's desktop is the floor (§5.1). State which is
   which — a stub that reports completion without moving data is a wrong machine for any program that depends on
   the copy.
7. **The artefacts.** `design/virtual-chips.md` §8 (the chip's state, pins, ordering), `design/crossings.md` §5's
   three rows (`BR`, `BG`, `BGACK` — wired-OR, the two grant segments), `design/subsystems-spec.md` §3 (the cost
   table), and an ADR **only** where a standing rule changes (the resolver inventory, or the scheduler's ordering).

Then create the build tickets from the answers — **create, then name**: the tracker hands out ids, and a document
that predicts one sends the next reader to someone else's ticket.

## 8. Pitfalls

- **A boot that reaches the desktop is the first acceptance, not the last.** The four self-tests in
  `hatari/tests/blitter/blitemu.c` and a TOS fill/copy are what prove a blit moved the right pixels.
- **A wired blitter can move the boot pair.** Run `boot --frames 800` after every slice that touches the machine,
  say whether the folds moved and why, and **stop and ask** if they did — the pair is the owner's to bless, and
  #147's is still pending.
- **`boot` must run from the repo root** (the harness resolves `roms/` from the cwd). Release for experiments
  (~15 s), Debug for the record (~13 min).
- **The comments-in-code rule.** A slice is not landed until the reading is in the handler: the class's own state
  names, the registers that drive the loop, the access count as one worked record, and a comment at each fault
  return.
- **The tracker's vocabulary trips people.** The chip is **U101**; the ticket is **#30**; **#101** is the
  *peripherals' `/RESET`* ticket, and three of the blitter study's commits carry `(#101)` in their subject by
  mistake. The part is `C101643` PLCC68.
- **Long ticket bodies and comments go in a file** (`gh issue comment --body-file`): this domain's prose
  (`RESET`, `HALT`, a reboot) inside a shell command can be refused by the command guard without saying why.
- **Another session may be grading at the same time** — `ps -eo pid,args | grep validation-harness` before you
  believe a G8, and never edit the tree while `validate.sh` runs.

## 9. Done criteria

1. Seven owner-answered decisions, each with a sentence, an observable consequence and a home in a design
   document (or an ADR, where a rule changed).
2. A **16-pixel line** and a **full-screen 4-plane copy** walked end to end in the design with their access and
   clock counts, and the 4+4+4k+4 arithmetic quoted against `design/crossings.md`'s class-1 budget.
3. The bus exchange expressed in ADR 0004/0007's vocabulary — a resolver per net, the ordering key, one ownership
   transfer — naming exactly what the model must add and what it must *not* (no priority, no scheduling of the
   latencies, no protocol on the CPU's frozen surface).
4. The first build slice specified so that decoding `$FF8A00–$FF8A3F` keeps the boot green, with the check that
   will prove it (the row's name, the bench and the count).
5. `#23`'s two blitter rows folded in; the build tickets created and named from the tracker, not predicted.
6. Record: `#30`'s resolution comment → the design-doc edits → close → one line in `#1`'s *Decisions so far* →
   this file stamped → the successor brief is the first build ticket's.

## Executed — 2026-12-03

All four definition-of-done items landed, and the session became an eight-question grilling because the brief's
own stale premises and the bus contract they hid were load-bearing.

- **The rulings, verbatim**, in the ticket's answer comment and in `handoffs/30-rulings.md` (workspace): one
  transfer primitive with the disk migrated and the protocol as the silicon describes it (the CPU → `U101` →
  `U400` chain, the relay modelled, `BR`/`BGACK` wired-OR with two real drivers, no priority rank); the CPU's
  half as the manual's own state machine — seven states, seventeen transitions, tabulated, in the core's **BUS CONTROL** block; the part **discrete**, not folded
  into `U400`; one suspension per **bus access**; one function over the die's two tables with the sixteen rows
  readable as comments; the **64-access window as the master's own `AS`-edge counter**; the decode flip gated on
  a **pixel-identical desktop**; and one new ADR.
- **ADR 0019** wrote the rules; **`design/blitter.md`** is the chip; the corrections landed **before** the
  sentences they contradict in `design/virtual-chips.md` §8 (pins, "4 per word", `$FF8A00–$FF8A3E`, `U101.13`,
  "disk DMA is the only mediated burst"), `design/crossings.md` §5 (the three rows and the "release between
  words" sentence), `design/subsystems-spec.md` §3 (the chain's order, the disk's burst, the window),
  `research/blitter-implementation.md` §4.1 (`FXSR`), and `design/emulator-limitations.md` (B5 closed as a
  *caller's* formula — the chip never computes a mask — with B11 and B12 added).
- **The build**: [#162](https://github.com/laurentprudhon/the-st/issues/162) the core's arbitration unit — brief at
  [`the-st-162-the-core-arbitration-unit.md`](the-st-162-the-core-arbitration-unit.md) —,
  [#163](https://github.com/laurentprudhon/the-st/issues/163) the wire set, the relay station and the disk's
  burst made real, [#164](https://github.com/laurentprudhon/the-st/issues/164) U101's engine with no decode,
  [#165](https://github.com/laurentprudhon/the-st/issues/165) the decode flip. #30 closed, #1 carries one line,
  #23's two arbitration rows answered.
- **Two forks the record closed instead of the owner**: B5 (the end masks are the guest's; the one-pixel
  argument belongs to the model's helper, `ours`, with #103 test 4) and the register file's shape (the counts
  *are* the counters, the addresses are the adder's register, no lockout, word-only).
- **A finding handed on**: `Disk.BurstTicks = 32` ticks is **1 µs** on this timebase while its comment and
  `check-disk:438` call it 4 µs at 125 ns (4 µs is 128 ticks). It was unobservable behind the silent `BR`;
  #163 settles it and stops `check-disk` asserting the constant against itself.
