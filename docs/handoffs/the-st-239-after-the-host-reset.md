# #239 — after the host's reset: the wire's second driver, and the boot it needed

**Repo**: `/opt/data/the-st-wt-239` (worktree, branch `239-reset`), **2026-12-12 UTC**, this WSL host.
Base: `origin/main` `0e70696` (the merges of #213, #232 and #214's bless — this branch was rebased onto it
after the brief). The session's commits are §1's table; the gate's stamp is §5.
**This file** is the after-record of
[#239](https://github.com/laurentprudhon/the-st/issues/239); the brief it closes is
`docs/handoffs/the-st-239-reset-driver-v1.md`, rewritten as a closing state in the same commit.

## 1. What landed, by slice

| commit | what it is |
|---|---|
| `859e5b4` | **machine** — `ResetNetwork : Chip` at id 9 (`Machine.ResetId`), `/RESET`'s second declared driver; `BusGrant.WiredOr` gains a `mask` so the net keeps its one lane `0x0001`; `Machine.Reset()` (assert, run the 496-tick hold, release) and the low-RAM vector mirror in `LoadRom` |
| `04590db` | **cpu** — the instruction drives the net (`DriveReset`), `_resetPending` latched by the network at the release and sampled at the loop head, `ResetSequenceAsync` re-entered there; `Wires.Reset` added to the STOP wait |
| `20309aa` | **host** — `MachineHost.Reset()` (warm, refused while paused), the seam's `reset` answering `{"reset":"warm"}`, and `_gate`, the lock that serialises the engine against the frame pump |
| `30e23f8` | **harness** — `check-reset`'s writer row split in two (24 → 25 `ok` on the merged base; 17 → 18 on `2b65182`), the new `check-host-reset` (21 `ok`), `scripts/validate.sh`'s step |
| this commit | the three design rows, this record, the brief |

The shape the ticket asked for, settled in the order the brief gave it: **(a) a part at id 9** — not an
id-only overload and not `CpuId`, because `Record.Driver` is folded into `run.digest` and a host reset must
carry an id that is not the instruction's; **the net is the resolver already in the tree**, `/RESET` **not**
`_exclusive` (two pullers is normal operation on this wire, as on `BR`); **the hold is run, not queued** —
the release's *value* is the OR of both lanes at its instant, which a queued write cannot know; **the CPU's
entry is a latch at the release**, one bool at a boundary that already existed.

## 2. Witnesses, before and after

The base is the merged `origin/main` (`0e70696`): the four commits under this answer were rebased onto it
after #213 and #232 landed, and every reading below was re-taken on the rebased branch.

| witness | merged main | this branch | what it says |
|---|---|---|---|
| `boot --frames 1400` digest | `a61f107a342501b3a9e7ade41c652b885a95df404346180256a65d768dfa97cc` | identical | the machine's own path did not move |
| `boot --frames 1400` stream | `17fb76c076c8186447e5287390a73a32f32c63bf4410e81dc3bcf82963389531` | identical | the guest's work did not move |
| `frames_to_desktop` / `face_desktop` | 786 / 1307 | 786 / 1307 | the desktop is the same frame, drawn the same |
| `pops_per_frame` | 37 646.5 | 37 646.5 | **the boundary check costs no pop** — the ticket's trap 3 |
| `check-reset` | 24 `ok` | **25 `ok`** | the writer row split; every other row unmoved |
| `check-host-reset` | — | **21 `ok`** | the new file (the brief's §2.2, §2.3, §2.5) |
| `check-view` / `check-input-view` | 90 / 45 | 90 / 45 | the projections did not move |
| `scripts/check-layers.sh` | 16 `ok` | 16 `ok` | no edge up, no web stack below the Host |
| the neighbouring checks | — | `check-fdc`, `check-input-post`, `check-seam`, `check-host-loop`, `check-bus`, `check-arbitration`, `check-disk` all `PASS` | the rebase's semantic check: #213's FDC receiver, #232's `post`, the bus's nets and the host's loop all still green with a second `/RESET` driver |

**The sharpest proof is the pair, and it is sharp because EmuTOS executes `RESET` itself**: the MFP's wake
trace puts the instruction's own assert at instant **1416** of the boot (`boot-mfp-wakes.txt`'s `first=` line
is `1416 wire:RESET#298`), so the plain boot drives the *new resolver* inside its first frame and still folds
to the base's pair byte for byte. A driver that never fired would have proved nothing; this one fires inside
the boot's first 1.5 ms and writes the same two records.

**The page's witness, taken on the live host** (`TheST.Host --port 8099`, Release, EmuTOS colour): at the GEM
desktop, `reset` re-boots the picture to the EmuTOS screen (screenshot at t+0.6 s) and back to the desktop,
the guest's instruction count climbing 9 422 846 → 17 672 590, the socket opened **once** for the session
(one `wire … negotiated` line in the console), the dropped-frame count unmoved at 523. The status bar's
*picture* number keeps counting across the reset — the Shifter has no reset pin (`check-reset`'s row (e)), so
the correction to the brief's §2.4 witness is that the machine's own frame counter does not restart; nothing
in the picture does.

## 3. What the session found beside the ticket

### 3.1 `check-scu-trace`'s boot golden was red before this branch — and a sibling re-cut it first

`check-scu-trace --boot-only` was red on `2b65182`, on `b5c298d` and on this branch's first tree with **the
same run hash** (`fb8babd5…`, 4 042 403 wakes) against a golden `97f24a82…` — a detached worktree at each of
the two inbound tips, one Debug build each, the same command. #239 moved nothing there: the golden was last
blessed at `41511c0` (`#165`) and went stale between it and `b5c298d` (ladder agreed to rung 3, first moved
at rung 6; wakes, samples and the `first`/`last` lines unchanged — a *state* difference inside the boot's
first six frames). This session re-cut it in a commit of its own; while the branch was being rebased, #213's
landing blessed the same value (`d0b5ace`), so the rebase dropped the commit as already applied. **The merged
main's golden now reads exactly `fb8babd5…`/`a970a66c…`** and `check-scu-trace` is green there.

### 3.2 The host ran the engine on two threads, and the reset is what made it visible

`MachineLoopAsync` ticks the engine on the `PeriodicTimer`'s thread while a page's command runs it on the
socket's; `run-ticks` and `step-instruction` already did, and the engine is single-threaded by design (ADR
0008: one scheduler, no locks inside the machine). The first live attempt at the page's reset left the guest
with **frozen** instructions and `PC $0000000C`: two concurrent `Run`s corrupt the queue. `20309aa` puts the
serialisation at the one object that owns the machine (`MachineHost._gate`) — one monitor a frame against
20 ms of work — and the page's reset then worked on the first press. This was **not** the reset's defect and
it is not a machine change: `check-seam` and `check-host-loop` are serial and could never have caught it.

### 3.3 Register M9 came due: a warm reset must find vectors at `$000000`

A warm reset clears the receivers and does **not** re-arm the ROM overlay — `design/emulator-limitations.md`
§5.1 already says so ("the overlay latch at address zero is left as it stood — whether the pin re-arms it is
`read`, and no row claims it") — and the model's low RAM held **zeros** at `$000000` (measured: `boot --frames
200 --peek 0:8` printed `0000 0000 0000 0000`). The processor therefore re-entered at a zeroed vector and
halted: the first version of this branch reset a machine that died. `Machine.LoadRom` now mirrors the image's
first two longwords into `$000000`/`$000004`, which is the oracle's own documented behaviour (*Mirror ROM boot
vectors*, `hatari/src/stMemory.c:251-252`, already quoted in M9) and the only licensed answer — re-arming the
overlay has no source. **It moves no record**: the boot reads those eight bytes from ROM while the overlay
answers and the guest never reads them after; the pair in §2 is the proof.

### 3.4 The brief's `check-reset` numbers were its base's, twice over

`2b65182` read **17** before any change of mine (the brief's own re-read on `8e5147e` says the same), and the
merged `origin/main` this branch was rebased onto reads **24** — #213's FDC rows landed in `check-reset` after
the brief's last re-read (#214's four keyboard rows are inside that 17). The split's own row makes it **25** on
this branch. A session that quotes the brief's `13` or `17` against a merged tree would read its own base as a
regression; the closing rewrite carries the merged numbers.

## 4. The traps that turned out to be real

1. **A queued release carries a value, and this wire's value at the release is a lane OR** (the brief's
   §2.3). Trap 6 of the brief is the same mechanism seen from the guest's side: `check-host-reset`'s puller
   row shows the guest's `RESET` inside the host's hold producing **two** records, not four, with the rising
   edge carried by the **CPU** because it was still holding the line — and no conflict counted, because
   `/RESET` is not `_exclusive`.
2. **`HoldTicks` is 496 and the machine's own clock decides it** — the assert lands at the machine's instant
   and the release exactly 496 ticks later, whether or not the machine has any event in between (an idle
   machine jumps straight to the release's instant; a STOPped one runs no tick at all).
3. **`ResetSequenceAsync` needs the pin high before it starts.** The latch is set where the release is
   *driven*, which can be a few hundred ticks before the release *lands* (the machine's clock is behind the
   hold's end), so the boundary test is `_resetPending && !Pads.RESET` — the level read only while a reset is
   pending. Without the second half the sequence would start inside the hold.
4. **A STOPped part does not hear a wire it does not wait on.** `WaitForStop`'s wait had four inputs and the
   fourth was the `default, 0` pad; `/RESET` had to become the fourth (`default` disappears), or a reset
   under a `STOP #$2700` sets the latch and waits for ever.
5. **The low-RAM mirror must be in `LoadRom`, not the constructor** — the image arrives after the machine is
   built (ADR 0010's provisioning path), and the harness's benches call it too.
6. **`git stash pop` after a rebase is not a merge you can skip reading**: `design/emulator-limitations.md`
   had been re-cut by #213/#214 in the same table this ticket edits, and the pop resolved to *this branch's*
   older text. The resolution is upstream's M3 with the #239 clause appended (§3.1's row and M9's are the same
   table).

## 5. The bar, as it stands

`scripts/validate.sh` — **PASS**, stamp `runs/20261212T102136Z` (2026-12-12, 10:21–10:36 UTC), 1 503 `ok`
rows and no `FAIL`: `reset: 25 assertions`, `host-reset: 21 assertions`, and G8 **green** this time —
`6.97 ms a frame of 20.03 (budget 7.00, 6.54 on the desktop) — n 1176, 37 646.5 pops a frame`.

Both folds unmoved from the merged main (§2's table), `check-view` 90, `check-input-view` 45, `check-layers`
16, Release builds with 0 errors (warnings are errors), and the page's reset reaches the desktop on the socket
it already had.

**G8 is the row to read carefully, because it is the host's and not this ticket's.** The gate's own reading was
green on a quiet box; the nine-sample table below was taken while the box was loaded by two sibling sessions'
gates (load 1.7 → 0.2 during the session), and it is there because a G8 red says nothing until the same
command has been run on the tree the branch merges into. `pops_per_frame` is 37 646.5 on both trees, to four
decimals, so nothing in this ticket's work moved; the owner ruled on this row for #231 ("ok with G8",
2026-12-11) and the bar is his to re-cut.

| run | this branch `frame_mean_ms` | merged main `frame_mean_ms` |
|---|---|---|
| 1 | 8.03 | 8.08 |
| 2 | 8.02 | 7.67 |
| 3 | 7.63 | 7.56 |
| 4 | 7.67 | 7.19 |
| 5 | 7.17 | 7.09 |
| 6 | 7.04 | 7.00 |
| 7 | 7.13 | 7.13 |
| 8 | 7.10 | 6.96 |
| 9 | 6.78 | 7.00 |

The quiet readings (7–9) straddle: `+0.00`, `+0.14`, `−0.22` ms — inside the instrument's own floor, with
`frames_to_desktop` 786 and the same pops on both. The gate's later green reading (`6.97`, on a box at load
0.2) is the same instrument, quieter.

## 6. Residue, and the next ticket

**Not this ticket's, and unchanged by it** (the brief's "not here" list, re-read against the tree):

- **M3's residue** — the ACIA and the blitter's `XRESET` as `/RESET` receivers, each with its own line
  (`design/emulator-limitations.md` M3, re-cut by #213/#214); the blitter's `XRESET` crop.
- **`#238`** — the IKBD's reset window is one character here and 502 000 cycles in the reference (open,
  untouched here).
- **V2's debugger** reset and cycle stepping, and the page's button styling.
- **M9's "which part"** — the model presents the vectors from the low RAM (the oracle's answer); a board
  reading still settles which part drives the decode. Nothing depends on it.

**The next ticket.** #232 and #213 are closed; the open tracker's next is **#233** (sound, `V1: sound`) then
**#234** (`V1: disks`), with **#235** (M1 — the owner's look) the one only he can grade, and **#238** the
IKBD's window. Two things in this landing are the next session's to know: `MachineHost` serialises every
engine advance behind `_gate` (a verb that steps the machine must take it), and `reset` is warm now, so a
guest's state survives it — which is what the hardware does, and what any row about "after a reset" must be
written against.
