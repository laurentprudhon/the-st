# the-st — #140, the device answer: the FDC completes, the ACSI probe retires, and `GPIP5` can be wired

**Repo**: `/opt/data/the-st` (clone of `github.com/laurentprudhon/the-st`) — `date -u` at verification
**2026-12-01 06:45 UTC**. `origin/main` = **the tip this file lands on** — this session's four commits
(`5513479` the combiner, `28dff34` the sound channel and its three pins, the closure the document edits ride
in, and the comment sweep, both after them) on top of `f1149b5`. `#135` closed on the same day; `#94`'s CPU session is landing on the same `main` and moving the
pair — read §6 before quoting any sha.
**Ticket**: [#140](https://github.com/laurentprudhon/the-st/issues/140), `wayfinder:task`, **open, 0 open
blockers**, assigned nobody. It blocks `#137`'s second half. Its body is the spec; `design/timers-and-events.md`
§7 and `design/chips-silicon.md` §4.3 are the review test.
**Session type**: a build (autonomous), one ticket, **three commits — A1 the FDC answers · A2 the ACSI face ·
A3 `GPIP5` and the multiplexer**. The boot is the falsifier for all three, and **the pair is the owner's at
every step**: a slice that moves it posts both shas, the word counts and the frame before it is pushed.

---

## 1. The map's frontier now (#131)

| ticket | state | blocker |
|---|---|---|
| **#140** | open, unassigned | **0** — this one |
| **#137** | open — the port's second half | **#140** (and A3 is what unblocks it) |
| #132, #133, #134, #135, #136 | **closed** | — |

Both campaigns' build tickets are closed except these two. `#131`'s *Decisions so far* carries one line per
closed ticket; `#135`'s is the last one, and it names the pair this session leaves.

## 2. Skills, by name

- `the-st-virtual-chips` — the chip conventions; `references/engine-seams.md` (the awaiter, the subscription,
  why a cursor loses silently), `references/boot-regression.md` (**this ticket's instrument**: `boot --trace`
  and the first differing instruction), `references/wd1772-notes.md` (the controller's dossier — the status
  map, the type-I command map, the delays), `references/ticket-handoff.md` (this file's shape).
- `the-st-68000-core` — the worktree, one commit per green gate, `validate.sh`'s rows, G8's parent method.
- `the-st-perf-measurement` — G8's pair protocol, if a slice touches the frame (A1 and A2 will: they change
  what a poll answers, so they change when the guest runs).
- `design/chips-silicon.md` **§3** is what the witness cannot see, and **§4.3** is the MFP's `GPIP5` row this
  ticket closes.

## 3. Paste-ready kickoff

```
Work ticket #140 "The device answer: the FDC completes, the ACSI probe retires, and GPIP5 can be wired" on
the-st.

This is a BUILD ticket (wayfinder:task on map #131), the last device ticket of the two campaigns and the one
that unblocks #137's port. Read, in this order: the ticket body, then #137's closure comment (its last two
paragraphs name the two notes this ticket turns into assertions), then design/timers-and-events.md §7 (the
port: the latch, the buffers, the read multiplexer) and §2's FDINT row, then design/chips-silicon.md §4.3,
then the skill's references/wd1772-notes.md ("Status register", "The numbers, in one place", "Force
Interrupt: the two branches"), then the code — src/TheST.Machine/Chips/
Disk.cs and DiskDrive.cs, then Fdc.cs, then SystemControlUnit.cs's AccessIo.

REPO / WORKSPACE
- NEVER work in /opt/data/the-st (another session writes there).
    git -C /opt/data/the-st fetch && git -C /opt/data/the-st worktree add /opt/data/the-st-wt/device -b 140-device origin/main
  `git add` exact paths; never `commit -a`.
- export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
- Claim first: gh issue edit 140 --add-assignee @me (token from the clone's origin URL; the exported GH_TOKEN
  is stale).
- Baseline: dotnet build both configs, then check-disk, check-gpip-port (12 + 2 notes), check-mfp-corners,
  check-counters, check-ipl, check-sound-boundary — and the boot (`boot --frames 800 --out runs/base/boot`),
  whose run.state is the falsifier: frames_to_desktop=602 and the pair in §4.

WHAT LANDS
1. A1 — the FDC answers. Every command it accepts reaches a completion the DMA can see; the status read
   retires INTRQ; disk_fdc_running settles at rest. Instrument: check-disk's rows plus a boot whose `waits=`
   carries no 4-second stall.
2. A2 — the ACSI face. $FF8600 answers as the port does on a machine with no hard disk (a time-out the probe
   retires), not as the FDC. Instrument: the same boot, with `fdc0w0r` in the ACSI stall's place.
3. A3 — GPIP5 and the multiplexer. GPIP's read answers the data register for outputs and the input buffers
   for inputs; DrivePin writes only the buffers; check-gpip-port's two `note` lines become assertions.

MOVEMENT
- The boot is the falsifier for every slice, and this ticket's own body says the pair is the owner's at every
  step. Post both shas, the word counts and the frame on #140 before pushing an unblessed pair.
- scripts/cpu-shape-check.sh's EXPECT_DIGEST/EXPECT_STREAM and every *.md that quotes the pair move in the
  same pass the blessing lands (§4 lists the six files).

FINISH
- check-disk's new rows registered in Program.cs and scripts/validate.sh; check-layers.sh green; bash
  scripts/validate.sh green with G8's parent series (three interleaved pairs) and the load average; both
  builds 0 warnings.
- gh issue comment 140 with the movement and the gate; close it; #131's Decisions-so-far line; a comment on
  #137 (the blocker it has been waiting for); then the successor handoff.
```

## 4. Environment (verified 2026-12-01 06:20 UTC)

| fact | value |
|---|---|
| `origin/main` | `f1149b5` + three (`5513479`, `28dff34`, the closure) — `git log --oneline -4` names the tip |
| the pair (**blessed**) | `digest_sha256=9237fee60585d7d4573ea5375061d74d7499139c5e8bee3c5b8e29006aa9a316`, `stream_sha256=3b63f6b8f03bb41aff87943489360230a328be9f0ae4d850487661bb3a23c54a`; **4 151 993** instructions, 10 385 890 bus cycles, 88 650 694 records over 15 299 269 batches; desktop text first executed at **602** (`desktop_frames_sampled=640`, never gated), `frame_n` 751, 34 335.2 pops a frame |
| the witness's goldens | scu-scripted `4aaebd97…` (15 112 lines, 494 668 bytes gzip), mfp-scripted `999b7e2e…`, boot-scu `0d6ecf36…` (3 505 393 wakes), boot-mfp `fe53ad8b…` (41 217) |
| check counts (gate log) | layers 11 · disk 28 · loader 91 · view 66 · scu-registers 18 (0 gaps) · phases 14 · address-path 16 · refresh-walk 11 · counters 10 · **ipl 19** · **sound-boundary 22** · gpip-channels 16 · mfp-corners 15 · timer-a 17 · gpip-port 12 (+2 notes) · cpu-surface 0 divergence |
| G8 (Release, n 751) | see the gate stamp quoted on #135; the host is the same, and the sound channel's rows do not touch the frame (nothing drives `SREQ`) |
| toolchain | `dotnet` SDKs 8.0.425 / 10.0.402 / **11.0.100** at `/opt/data/.dotnet` (not on PATH); `gh` 2.63.2 at `/opt/data/bin/gh`; `nproc` 20; 15 GB RAM |

**The files that quote the pair, and move in the same pass the blessing lands**: `scripts/cpu-shape-check.sh`
(`EXPECT_DIGEST`/`EXPECT_STREAM` and its dated comment), `design/cpu-silicon.md` (twice: §6's bar and the
folds row), `design/chips-silicon.md` §4's "the pair since #134", `design/system-control-unit.md` §15's
history chain and §16's row, `docs/adr/0015-the-core-is-the-silicon.md` (twice), and `tests/680x0/FINDINGS.md`'s
pair row (twice).

## 5. Facts already established — do not re-derive

**The disk path, as it stands** (`Chips/Disk.cs`, `DiskDrive.cs`, `Fdc.cs`): U300's register window at
`$FF8600`–`$FF860F` forwards to the WD1772 behind it; `PerformDiskBurst` runs the eight-word burst from this
chip's own counter; `Disk.Interrupt(asserted)` writes `Wires.FloppyDone` **active low** (`0` = asserted);
`disk_fdc_running`, `disk_fdc_ignored`, `disk_interrupts`, `disk_bursts` and `disk_sector_count` are the
state's own counters and are what the ticket's measurements quote.

**`GPIP5` is one line with two drivers on the board**: `FDINT` (the WD1772's `INTRQ`) and `HDINT` (the ACSI
header's `_IRQ`) are NORed into `*DISKINT` = the chip's `DINT` pin, into the MFP's `I05` (`GPIP` bit 5,
source 7). That is why the line cannot be wired while only one of the two paths exists — the other's probe
reads it as its own answer.

**The measured trap, from the ticket and from #137**: with `GPIP`'s read answering the pins, this machine
never reaches the desktop — `boot --frames 1600` stalls in a 4-second retry loop repeating every ~331
frames (`waits=f131-330@e02fe4/4000ms/fdc0w0r; f462-661@e02fda/4000ms/fdc9w0r; …`), `disk_fdc_running=busy`
at rest and `disk_interrupts` 24 for 34 commands. `timeout_gpip` (`bios/mfp.c`) is the poll; `bios/floppy.c`'s
`do_command` is `set_fdc_reg → irq_delay → timeout_gpip`; `bios/acsi.c` uses the same poll.

**What #135 landed that this ticket touches** (all of it in `Chips/SystemControlUnit.*`):

- **`Pads.FDINT` now inverts** — `!Level(Wires.FloppyDone)`, because the wire is active low. It read the raw
  level until `check-ipl` drove the line and found it answering "not asserted" at the instant Disk asserted.
  A harness step that stages `StepKind.DiskDone`/`Pin` must write **0 for asserted**.
- **`FDINT` owns no `IPL` lane.** The combiner's six lanes are `EINT7/5/3`, `MFPINT`, `VINTB`, `HINT`; the
  four nets that enter the package and leave by another chip's line (`FDINT`, `HDINT`, `DISKINT`, `BINT`) are
  named and silent, and `check-ipl` asserts it. So `FDINT`'s only destination is the MFP's port.
- **`SINT` is a 15-tick pulse pair** the SCU now drives on `Wires.SoundFrameEnd` (`1` = the line high, then
  `0` fifteen ticks later), and it is `TAI`'s input 128 ticks behind the rise (#137's constant). A check that
  stages `Sink` steps and also enables the sound channel sees **both** in the same log.
- **The sound slot service wakes the SCU once per window** while `SREQ` stands outside the display window and
  `SCNTL`'s enable is set — one word a slot, `SLOAD` at the slot's +2 phase. A harness that leaves `SREQ`
  high with the channel playing pays 128 wakes a line; one that leaves it high with the channel stopped pays
  none.
- **The sound page answers now**: `$FF8901`, `$FF8903/05/07`, `$FF8909/0B/0D` (read only) and `$FF890F/11/13`
  are the channel's, so a probe of `$FF8900–$FF89FF` no longer sees the idle image.

**The witness's sensitivity, measured**: a change in the *number* of records re-blesses all four goldens (the
reason column carries the bus record's `seq`); a change in a record's *payload* moves the pair with every
count identical (#134's refresh anchor, #135's `SCNTL` read); a change in *when* the guest runs moves
`instructions` too (#135: 466 fewer, first divergence at `_check_read_byte`).

## 6. Stale premises this handoff corrects

- **"#140's falsifier is `01dd3918…` / `f4b8d6ff…`, desktop 603"** — the ticket's own body says so, and it is
  three pairs ago. The pair is `9237fee6…` / `3b63f6b8…`, desktop **602** (executed; 640 sampled), 4 151 993
  instructions, 34 335.2 pops. Quote the ticket's *method*, never its shas.
- **"#135 is the next ticket, blocked by #133"** — closed 2026-12-01; #140 is the frontier and nothing blocks
  it.
- **"the boot chain is `25b324eb…`"** — it is `0d6ecf36…` at the same 3 505 393 wakes; `SCNTL`'s answer moved
  it in frames (1, 2].
- **"`SINT` is a level, or a slot-wide pulse"** — it is a 15-tick pulse pair (468.75 ns against the memo's
  480), and `check-sound-boundary` asserts the pair.
- **"the sound counter takes a word a line"** — the slot service replaced that grain; `check-counters`'
  standing-request row now asserts a *zero* with the channel stopped.
- **"`FDINT` answers the raw level"** — it inverts, as of `28dff34`.
- **"a red witness row is my change"** — build the parent in a worktree and run the row there first; #135
  inherited nothing but proved that a payload change and a timing change read differently (`instructions` is
  the discriminator).

## 7. How to slice it — three commits, in this order

**Commit 1 — A1, the FDC answers.** Find why an accepted command never completes (the ticket's numbers:
`disk_fdc_ignored` growing, 24 interrupts for 34 commands), make the status read retire `INTRQ`, and settle
`disk_fdc_running`. Instrument: `check-disk`'s rows plus a boot at 800 frames — the `waits=` field must carry
no `4000ms` stall, and the pair is measured afterwards.

**Commit 2 — A2, the ACSI face.** `$FF8600`'s decode must answer the ACSI port's silence (a time-out the
probe retires) rather than the FDC's registers. Instrument: the same boot, with `fdc9w0r` gone from the
ACSI stalls, and `check-disk`'s ACSI rows.

**Commit 3 — A3 and the closure.** `GPIP5`'s driver lives in the MFP's port (`DrivePin(5, …)`), `check-gpip-port`'s
two `note` lines become assertions, `design/timers-and-events.md` §2's FDINT row is updated with its date, and
the map's #137 comment is written.

## 8. Pitfalls that will cost time — each with its mechanism

- **A read path is landable only when the software that polls it can be satisfied.** The whole ticket exists
  because a datasheet-correct `GPIP` read broke the machine that reads it. Before landing A3, answer three
  questions in the commit: which device drives the line, what the program does with the value, and whether
  the device can retire it. A "correct" answer the guest waits on for four seconds is a fabricated input.
- **One line, two devices.** `GPIP5` carries the floppy's and the hard disk's interrupt; wiring it needs both
  paths to retire or TOS's ACSI probe reads a floppy interrupt as a hard-disk answer. Land the paths first,
  the line second, and say in the record which half landed.
- **`boot --trace` is the instrument, not the digest.** `boot --frames 40 --trace` on both trees, `diff`,
  and read the first hunk: the same PC with a different register is a value; a different PC is the branch.
  Then decode the site from the ROM's own source (`roms/emutos-1.4/emutos-src-1.4.tar.gz` to scratch, never
  into the tree).
- **`waits=` is the loop fingerprint.** `f131-330@e02fe4/4000ms/fdc0w0r` is frames 131–330, PC `e02fe4`, a
  4000 ms stall, no FDC access — a retry loop with a constant duration. `probes.log` prints PC and the MFP
  registers every 25 frames and shows a run sitting in one band.
- **Never work in `/opt/data/the-st`**; `git add` exact paths; fetch → rebase → gate → push; and after any
  `--amend` or `reset --soft` run `git log --oneline -3` and `git status --short` before moving on.
  `git rebase --continue` needs `GIT_EDITOR=true` on this host.
- **`set -u` and a `$FF8xxx` inside a double-quoted string**: `validate.sh`'s step lines are shell. Escape it
  (`\$FF8xxx`) or keep the address out of the quoted text.
- **A new file in `Chips/` is not exempt from the ADR 0014 boundary row** (`validate.sh` greps for
  `\b(Ram|Rom|MachineBytes)\b` and excludes only `Chips/SystemControlUnit.cs`): write "the store" in a new
  file's comments, never the type names.
- **A check that runs the machine is Debug-only**: `#if DEBUG` around the `case` in `Program.cs`, a message in
  Release, or the Release build fails and the gate re-runs the previous binary.
- **`TreatWarningsAsErrors`**: an assigned-but-unread field is CS0414; an unused private method is a smell —
  name the clock's reason instead. And a member named `…Digest` fails ADR 0008's Release row, not the build.
- **A harness driver that issues a word access to an odd address writes the neighbour, silently.** The bus
  carries no address bit 0; the byte's lane rides the control word. `$FFFA1D` word-written reaches
  `$FFFA1C`.
- **The harness's bus write lands at the chip's instant, not the harness's** — so a check asserts periods,
  deltas and orders, not absolute instants computed from its own clock.
- **A harness chip must be `Engine.Add`-ed before it can suspend**, and `WorkloadDriver` stages its whole
  script before the run begins: a step added after `Launch` throws inside the driver coroutine and every
  later step silently never runs (found the hard way by #135's `check-sound-boundary`).
- **The System Control Unit wakes 38 002 times a frame, so 20 ns of per-wake work is 0.8 ms of the frame.**
  #135's first landing put three pieces of it in the loop — a wire lookup, a second `SoundSlotAt()`, and an
  armed subscription plus a log scan for a request nothing raises — and G8 read **10.36/10.36/10.40 against
  a parent's 9.68/9.53/9.54** at the same `n`, consistently, three pairs. The fix is three lines: test the
  field before the wire, compute the strobe once, and arm nothing for a channel that is off. Re-measured at
  load 0.29–0.68: parent 9.65/9.48/9.46 against 9.61/9.93/9.48, median **+0.02 ms**. So: measure G8 before
  believing a change is free, and read a *consistent* three-pair offset as the change rather than as noise.
- **G8 is the campaign's cost centre.** A row that is red needs no culprit: sample `loadavg` *during* the row
  (`runs/<stamp>/g8/run.state`'s mtime dates it), build the parent in a worktree and alternate three pairs at
  the same `frame_n`, and quote both series with the load. Do not soften the budget.
- **Do not re-litigate**: the phase model as one macro cell, `IMR` as a second enable on the MFP, the MFP's
  `$FFFA30` mirror, the boot pair's ownership, the refresh anchor's restoration (2026-11-30), the pen and the
  paddle (out of scope), `BINT`'s purpose (a pass-through to `GPIP3`, ruled not modelled).

## 9. Definition of done

1. Every command the FDC accepts reaches a completion the DMA sees, the status read retires `INTRQ`, and
   `disk_fdc_running` is not `busy` at rest — with the boot's `waits=` quoted beside it.
2. `$FF8600` answers the ACSI port's silence for a machine with no hard disk, and the ACSI probe's stalls
   name the port rather than the FDC.
3. `GPIP5` is wired, `check-gpip-port`'s two `note` lines are assertions, and the boot reaches the desktop.
4. The boot pair quoted with its reason and the owner's blessing written into `FINDINGS.md`'s pair row,
   `design/cpu-silicon.md`, `scripts/cpu-shape-check.sh`, `docs/adr/0015`, `design/chips-silicon.md` and
   `design/system-control-unit.md` — the six files §4 lists.
5. `bash scripts/validate.sh` green with G8's parent series and the load average quoted; `check-layers.sh`
   green; both builds 0 warnings.
6. `gh issue comment 140` → **close** → #131's *Decisions so far* line → a comment on **#137** (the blocker
   it has been waiting for, and which of its notes are now assertions) → the successor handoff.
