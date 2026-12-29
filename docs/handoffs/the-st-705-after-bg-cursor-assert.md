# #705 — after: the SCU's grant-chain cursors across an idle gap

> **Record, 2026-12-28** (host wslc, 12th Gen Intel i7-12700H × 20). Brief executed as it stands on
> `origin/main` `8059c8ad`; branch `705-bg-cursor-assert` cut off `8059c8ad`, code commit **`5559ddcc`**.
> **Merged as `fd98266f` (`Merge #716`, first parent `fa9bf6a7`) on the owner's word 2026-12-28.**
> `origin/main` moved four times above the base and each was merged with `--no-ff`: `12a2908a` (#685's
> landing, PR #712, and #686's A3 fix `c8ec30c0` in `Blitter.cs`) as `0d70ea86`; `78b401ed` (#690's
> ruling, PR #713) as `7fde6f46` (the gate's tree); `fa9bf6a7` (#283's Blitter NFSR landing — the
> machine row — plus #719's `boot --pexec`, #698's desktop script, #701's host disk row and #690's
> residue) as **`0f8b1a47`**, the graded tree of the landing. `src/TheST.Machine` on `7fde6f46` =
> `bf7e83ec…`, on `0f8b1a47` = `41e8c90b…` (base `8059c8ad` = `fd0764ab…`: this ticket's `ArmBurst`,
> #686's and #283's landed Blitter rows). This record, the closing brief, the #707 successor brief and
> the skill correction are the docs commit `3f7c49ed`, which rode PR #716 above `7fde6f46`.
>
> **Verdict: A1 reproduced at frame 900 (cursor seq 175592655, oldest held 229451967, 3204 overwritten);
> A2 fixed in `ArmBurst` — the two cursors re-anchor to their log's newest record when the FIFO is
> published; A3 the Debug driver passes frame 1300 with no assertion and the Release flow still reaches
> the editor (`A:\TEST`, `hello` typed); A4 `check-disk` 64 → 68 (red on the base's library: 2 FAIL);
> both EmuTOS folds byte-identical, no bless owed. The gate's one red row is G8 (the box's — the parent
> reads over the budget in all three A/B pairs at identical pops).**

## 1. The witnesses, before and after

| witness | before | after |
|---|---|---|
| TOS 1.62 UK mono launch of `WORDPLUS.PRG`, headless driver **Debug** (`scratch-705/driver`, pointer posts at fixed frames, disk `718297d3b38e787b`) | frame **900** — `ASSERTION 8 failed — BG: a cursor at seq 175592655 is below the window (oldest held 229451967, 3204 overwritten) — the scan would silently skip what it lost (#43 rule 3; design/scheduler.md §4)`, thrown at `ValueLog.OnCursor` (`ValueLog.Debug.cs:41`) ← `IndexAfter` (`ValueLog.cs:169`) ← `SystemControlUnit.ConsumeGrantChain` (`:1065`) ← `SCU.Run` (`:282`) | no assertion to frame **1300**; `firstFault=-1`, 15 116 948 instructions; at frame 1293 `DiskBursts` 5312 = `BurstGrants` 5312 (every burst one grant), bg ring overwritten 13 636, rdy 10 368 (measured on `7fde6f46`; `5559ddcc` identical) |
| the same launch, headless driver **Release**, branch `5559ddcc` against the parent `8059c8ad` (built in `/opt/data/the-st-wt/705-parent`), 2402 frames | frame 1939: `DiskBursts` 11936 = `BurstGrants` 11936, newest BG seq 535997349, bg overwritten 29528, newest RDY seq 535997361, rdy overwritten 23616; end: 26 994 466 instructions, no fault | **identical to the digit** — the same five counters at frame 1939, 26 994 466 instructions |
| the #687 probe-shell flow, driven deterministically in the Release driver (`scratch-705/driver-editor`) | — | desktop paint frame 678 → `WORDPLUS.PRG` double-click at 801 → FILE SELECTOR by frame 1980 → `TEST` typed in the selection field → OK at (402,305) at frame 2074 → alert `This file does not exist. Do you want to create a new file?` OK/CANCEL (frame 2140) → OK at (260,252) → editor `A:\TEST` at frame 2150, ruler drawn → `HELLO` typed → document shows `hello` at frame 2300 (`scratch-705/driver-editor/out/screen-2300.png`) |
| `check-disk` (new rows, base **library** `8059c8ad` with this branch's harness) | **66 ok, 2 FAIL** — `ASSERTION 8 failed — BG: a cursor at seq 1699290 is below the window (oldest held 5220533, 88 overwritten) …` | **68 ok, 0 FAIL** (was 64) |
| EmuTOS 1.4 colour `boot --frames 1400` (Debug, `7fde6f46`) | `82335cea…` / `8c4f675e…`, desktop 1121 | **identical** (`82335cea…` / `8c4f675e…`, desktop 1121, 68 251.5 pops) |
| EmuTOS 1.4 mono `boot --frames 1400 --monitor mono` (Debug, `7fde6f46`) | `12c25539…` / `7ab87ff8…`, desktop 1191 | **identical** (`12c25539…` / `7ab87ff8…`, desktop 1191, 73 460.0 pops) |

**The fold pairs do not move, so no bless is owed.** The fix only moves two cursors when a FIFO is
published, and no harness boot arms a burst with a cursor outside its window (else the Debug gate
would have thrown); the EmuTOS boot arms none at all.

## 2. A1 — the two ends read

A per-frame probe on the driver (Debug, base `8059c8ad`) printing the SCU's own counters and the
`BG`/`RDY` logs' newest `Seq`, only when they change:

```
PROBE frame 110: DiskBursts=23 BurstGrants=23 newestBgSeq=30070009  bgOverwritten=0 newestRdySeq=30070012  rdyOverwritten=0
PROBE frame 111: DiskBursts=32 BurstGrants=32 newestBgSeq=30129694  bgOverwritten=0 newestRdySeq=30129697  rdyOverwritten=0
PROBE frame 627: DiskBursts=40 BurstGrants=40 newestBgSeq=172117537 bgOverwritten=0 newestRdySeq=172117550 rdyOverwritten=0
PROBE frame 628: DiskBursts=64 BurstGrants=64 newestBgSeq=172285797 bgOverwritten=0 newestRdySeq=172285800 rdyOverwritten=0
PROBE frame 639: DiskBursts=75 BurstGrants=75 newestBgSeq=175446003 bgOverwritten=0 newestRdySeq=175446012 rdyOverwritten=0
PROBE frame 640: DiskBursts=96 BurstGrants=96 newestBgSeq=175592655 bgOverwritten=0 newestRdySeq=175592667 rdyOverwritten=0
```

- frames 110–111: the boot's own disk reads, 32 bursts (up to seq 30 129 694).
- frames 627–640: the A: mount read, 40 → 96 bursts; the newest `BG` record at frame 640 is
  **seq 175592655 — the frozen cursor** — with the ring not yet overwritten. The burst that ended the
  mount (`Disk.cs:531` `Serve`'s whole-transfer `ArmBurst`, `Disk.cs:563` `DisarmBurst`) left
  `_grantSeq` 175592655 and `_rdySeq` 175592667.
- frames 640 → 900: no burst; `RDY`/`BG` are unsubscribed, nothing reads the cursors, and the blitter's
  and CPU's grants trim the 256-record BG ring (bg overwritten 0 → 3204, oldest held 229451967).
- frame 900: the launch's first burst (`Disk.cs:588` `Flush` → `ArmBurst`, RDY asserted) wakes the SCU
  with `_burstFifo != null`; `ConsumeGrantChain` calls `grant.IndexAfter(175592655)` — the assertion.
  `WORDPLUS.PRG` was double-clicked at frame 801; `pc e01124`.

## 3. A2 — the fix

`src/TheST.Machine/Chips/SystemControlUnit.cs`, `ArmBurst`: when the FIFO is published, both cursors
advance to their log's newest record (`_readyLog[^1].Seq`, `_grantLog[^1].Seq`; an empty log leaves a
`long.MinValue` cursor alone). `ArmBurst` is the only code place: a cursor that falls behind *while* a
burst is in flight is the real overrun rule 3 of #43 exists for, and the assertion is untouched.
`ValueLog` is untouched. The Release scan over a trimmed window is repaired by the same clamp (see §5).

## 4. A4 — the row (`tools/validation-harness/CheckDisk.cs`, `BurstAfterIdleGap`)

One program-driven Read Sector (32 bursts), an idle gap of 140 one-word HOG blits (each a `BG` grant
edge up and down) that overwrites the BG ring (`Overwritten` 88), then a second Read Sector staged on
the model (the `Acsi` section's `Disk.Register` pattern). Four rows: the first transfer's 32 bursts
and idle chain; the gap trims the BG ring with no burst in flight; the second transfer runs its 32
bursts with no cursor below the window and no stale grant (64 = 64 = 64); the second sector's 512 bytes
in RAM. `check-disk` 64 → 68, 0 FAIL. Red proof — parent library, harness and rows left in place:
**66 ok, 2 FAIL** with the same assertion text (`seq 1699290`, oldest held `5220533`, 88 overwritten).

## 5. What the session found beside the ticket

- **The brief's §1 "the Release path is wrong too" is a latent defect, not an observed one — and this
  run measured it inert.** On the parent Release the 256 held `BG` records are walked as edges, but
  `ServeGrant` returns on its first guard (`_burstWanted` false): the `RDY` log still holds its record,
  so `ready.IndexAfter(_rdySeq)` returns −1 and no stale `RDY` latches `_burstWanted`. Measured: the
  parent and the branch are identical to the digit (table §1). It would have fired had the ready ring
  trimmed too; the same clamp repairs both. No second ticket.
- **The skill trap that told the session to route around the abort was wrong** — "Run scratch drivers
  in Release … treat the Debug abort as the instrumentation's own". The abort was a machine defect;
  `the-st-machine-debugging` (profile copy and `.hermes/skills/` mirror) is corrected in this docs
  commit: the trap row now states the #705 fix and that the throw's own seq and window are read first.
- #685's `SeamSession`/`KeyResolver` landing and #686's `Blitter.cs` fix arrived above the brief's base
  and were merged; their own checks on the merged tree: `check-resolver` 92 ok, `check-input-post` 44
  ok, `check-blitter` 108 ok (was 106 — #686's two rows), 0 FAIL each.

## 6. The bar

- `scripts/validate.sh` on the clean tree `7fde6f46`, stamp **`runs/20261228T203521Z`**: **4 190 `ok`
  rows, 1 FAIL — G8 only**: `G8: 12.64 ms a frame of 20.03 (budget 11.50, 11.76 on the desktop) —
  n 1399, 12th Gen Intel(R) Core(TM) i7-12700H × 20, 68251.5 pops a frame (2.36 a bus cycle)`. The
  box was held by sibling gates through the run (loadavg sampled 2.4–8.7). Alternating Release
  `boot --frames 1400` pairs, branch `7fde6f46` vs parent `8059c8ad` (each tree's own harness),
  `pops_per_frame` **68 251.5** and desktop frame **1121** in all six:

  | pair | loadavg (branch / parent) | branch ms | parent ms | desktop branch | desktop parent |
  |---|---|---|---|---|---|
  | 1 | 2.38 / 3.24 | 14.31 | 12.62 | 12.39 | 11.53 |
  | 2 | 3.41 / 3.50 | 12.31 | 11.82 | 10.98 | 10.93 |
  | 3 | 3.39 / 3.30 | 11.84 | 11.78 | 10.79 | 10.90 |

  The **parent itself reads over the 11.50 budget** in all three pairs (11.78 / 11.82 / 12.62 ms) at
  the same pops; the desktop delta is +0.86 / +0.05 / −0.11 ms (median +0.05, inside the 0.6 ms slack).
  The brief's quiet-box reading on this tree was 11.28 / 10.92 ms (desktop) against the parent's 10.79.
  **The G8 row is the host's and the merge waits on the owner's word.**
- the seven §0 readings on `7fde6f46` (Debug): `check-arbitration` 29, `check-blitter` 108,
  `check-disk` 68, `check-scu-trace` 9, `check-window` 13, `check-boot-image` 27, `check-host-loop` 27 —
  0 FAIL each; `check-resolver` 92, `check-input-post` 44.
- the folds on `7fde6f46` (Debug `boot --frames 1400`): colour `82335cea…` / `8c4f675e…`, desktop 1121,
  68 251.5 pops; mono `12c25539…` / `7ab87ff8…`, desktop 1191, 73 460.0 pops — `EXPECT_*` equal; the
  mono boot exits 1 on G5/G6 against the colour catalogue (inherited, as on the base).
- the red proofs: the Debug driver on `8059c8ad` (assertion at frame 900); `check-disk` on the base's
  library (2 FAIL).
- traps that were real: (1) the window's cursor is a reader too — an idle gap longer than a 256-record
  ring is not an overrun, an in-flight gap is; (2) Release's `IndexAfter` below the window returns 0, so
  a trimmed-window scan is silent there — this run's Release parent was inert only because the RDY ring
  had not trimmed; (3) `ArmBurst` is called before `RDY` is driven on every path
  (`Disk.cs:531/588/653/696`), which is what makes the clamp safe at the arm point.

## 7. The landing

- Merged as **`fd98266f`** (`Merge #716`, first parent `fa9bf6a7`, second `0f8b1a47`) on the owner's
  word of 2026-12-28 ("ignore the G8 row … merge"); the trailing docs commit names the landing.
- Merged-tree proof on `0f8b1a47` (the machine there is ours + #283's + #686's Blitter rows): Debug
  folds equal `EXPECT_*` — colour `82335cea…` / `8c4f675e…`, desktop 1121, 68 251.5 pops; mono
  `12c25539…` / `7ab87ff8…`, desktop 1191, 73 460.0 pops; `cpu-tests --corpus mame` 317 500 / 317 500,
  0 failed, exact-clock 100.0 %; Release `boot --frames 1400` 11.81 ms mean, 10.87 on the desktop,
  68 251.5 pops at loadavg 2.27; readings on the merged harness: `check-arbitration` 29,
  `check-blitter` 114 (#283's +6), `check-disk` 68, `check-scu-trace` 9, `check-window` 13,
  `check-boot-image` 27, `check-host-loop` 27, `check-resolver` 92, `check-pexec` 11 — 0 FAIL each.
  No new bless owed.
- Residue: #707 (brief `the-st-707-page-key-positions.md`, filed beside this record).
