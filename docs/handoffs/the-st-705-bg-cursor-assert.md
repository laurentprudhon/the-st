# #705 — closing state: the SCU's grant-chain cursors re-anchor when a burst opens

> **Executed and closed 2026-12-28 — merged as `fd98266f` (`Merge #716`, first parent `fa9bf6a7`)** on
> the owner's word ("ignore the G8 row … merge"). `origin/main` **`7fde6f46`** (the merge of #713, #690's
> ruling, above `0d70ea86`, the merge of #685's landing, which sits above `8059c8ad`, the brief's base)
> was the gate's tree; the landing's graded tree is **`0f8b1a47`** (the merge of `fa9bf6a7` — #283's
> Blitter NFSR landing plus #719, #698, #701 and #690's residue — into the branch). Branch
> `705-bg-cursor-assert`, code commit **`5559ddcc`**, host wslc. Every count below was re-taken on
> `7fde6f46`; `src/TheST.Machine` = `bf7e83ec…` there and `41e8c90b…` on `0f8b1a47` (base `fd0764ab…`:
> this ticket's `ArmBurst`, #686's and #283's landed Blitter rows). This file was the brief and is now
> the closing state; the record is `the-st-705-after-bg-cursor-assert.md`, and the record, this file,
> the successor brief `the-st-707-page-key-positions.md` and the skill correction are the docs commit
> `3f7c49ed` that rode PR #716 above `7fde6f46`. **#705 is done.**

**In one paragraph.** `SystemControlUnit.ArmBurst` now re-anchors the burst's two grant-chain cursors —
`_rdySeq` and `_grantSeq` — to their log's newest record when the FIFO is published. Between bursts
`RDY` and `BG` are unsubscribed and nothing reads those cursors, so a cursor left where the previous
burst ended sat below the 256-record BG ring's window after an idle gap (the boot's A: mount read left
`_grantSeq` 175592655; 260 frames of blitter and CPU grants trimmed 3 204 records); the launch's first
burst then asked `IndexAfter` for a record the window had dropped — the Debug assertion at frame 900,
and in Release a walk of the 256 held records as if they were live edges. The clamp touches nothing
else: a cursor that falls behind *while* a burst is in flight is the overrun rule 3 of #43 exists for,
`ValueLog` is untouched, and both EmuTOS fold pairs are byte-identical (no bless owed).

## 1. what the tree hands you (re-taken on `7fde6f46`)

- **The fix** (`src/TheST.Machine/Chips/SystemControlUnit.cs`, `ArmBurst`): `if (_readyLog.Count > 0)
  _rdySeq = _readyLog[^1].Seq;` and the same for `_grantLog`/`_grantSeq`, with the paragraph naming the
  idle gap as the reason. `ArmBurst` is called before `RDY` is driven on every path
  (`Disk.cs:531/588/653/696`), so the clamp discards only the idle gap. `ConsumeGrantChain` and
  `ValueLog.Debug.cs` are unchanged.
- **The row** (`tools/validation-harness/CheckDisk.cs`, `BurstAfterIdleGap` + `Bench.Blit`): one
  program-driven transfer (32 bursts), 140 HOG blits so the BG ring overwrites (88), a second transfer
  staged on `Disk.Register`; 4 rows. `check-disk` **68 ok, 0 FAIL** (was 64); on the base's library the
  same harness reads **66 ok, 2 FAIL** (`a cursor at seq 1699290 is below the window (oldest held
  5220533, 88 overwritten)`).
- **The witnesses** in `docs/handoffs/the-st-705-after-bg-cursor-assert.md` §1: the Debug driver on
  `8059c8ad` throws at frame 900, on `7fde6f46` it reaches frame 1300 (`firstFault=-1`, 15 116 948
  instructions, DiskBursts 5312 = BurstGrants 5312); Release parent vs branch identical to the digit
  (26 994 466 instructions both, 11936 = 11936 bursts/grants at frame 1939); the Release editor flow
  reaches `A:\TEST` and types `hello`.
- **The folds**: colour `82335cea…` / `8c4f675e…`, desktop 1121, 68 251.5 pops; mono `12c25539…` /
  `7ab87ff8…`, desktop 1191, 73 460.0 pops — `EXPECT_DIGEST/STREAM/DESKTOP` and `EXPECT_MONO_*` equal.
- **The counts**: `check-blitter` 108 (was 106: #686's two rows, inbound in `12a2908a`), `check-disk`
  68, the rest of the seven unchanged (29 / 9 / 13 / 27 / 27); `check-resolver` 92, `check-input-post` 44.
- **The gate** (`runs/20261228T203521Z` on `7fde6f46`): 4 190 `ok` rows, 1 FAIL — G8 only (`12.64 ms a
  frame of 20.03`, budget 11.50, 11.76 on the desktop, 68 251.5 pops); the box held by sibling gates,
  and the alternating A/B pairs read the parent itself over the budget (11.78 / 11.82 / 12.62 ms mean)
  at identical pops — the record §6 carries the six rows.
- **The landing's merged tree** (`0f8b1a47`, our machine + #283's and #686's Blitter rows): Debug folds
  equal `EXPECT_*` (colour `82335cea…` / `8c4f675e…` desktop 1121, 68 251.5 pops; mono `12c25539…` /
  `7ab87ff8…` desktop 1191, 73 460.0 pops); `cpu-tests --corpus mame` 317 500 / 317 500, 0 failed;
  Release `boot --frames 1400` 11.81 ms mean, 10.87 on the desktop, 68 251.5 pops at loadavg 2.27;
  readings `check-blitter` 114 (#283's +6), `check-disk` 68, `check-pexec` 11, the rest unchanged,
  0 FAIL — the record §7.
- **The skill trap that misled the earlier sitting is corrected**: `the-st-machine-debugging` no longer
  says to treat this abort as the instrumentation's (profile copy and `.hermes/skills/` mirror).

## 2. residue that is not #705's

- **#707** — the page still drops every no-character key but the three modifiers (`ui/main.js`; filed
  from #685's sitting). Its brief is `the-st-707-page-key-positions.md`.
- **#702 / #703** — the batch brief `the-st-702-703-disk-loads.md` is another session's (a placed
  `.stx` field's size code; EmuTOS's `cur_track` cache against a raw-FDC guest).
- **#698** — the harness's launch door; #686's A3 witness still waits on it (`698-desktop-script` has a
  branch in flight).
- **#695** (`origin/695-os-incompatibilities` has no PR), **#701** (PR #701 open, waiting), **#686/A3**.

## Next ticket

**#707** — `ui/main.js` only, one mechanism (`keyEvent`'s `character === null` branch posts only
`MODIFIER_SLOTS`; the grid names every other no-character key and the seam already routes a position
stroke since #685). Its brief is `the-st-707-page-key-positions.md`; #705's mechanism answers nothing
for it — it is the frontier's cheapest next sitting and moves no compiled source.
