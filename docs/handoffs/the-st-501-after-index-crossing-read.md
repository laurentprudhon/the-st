# the-st — #501 after: the index-crossing read's early data start — anchored to the ID's revolution

> **Closing state written 2026-12-22; merged as `df9abb78` on `main`** (branch `501-index-crossing-read`:
> `480d365e` fix + `1342e4d8` record/brief; PR #515). The graded numbers were taken on `480d365e`
> (sources sha256 `c0fbefc9de1a1c011f341ceabd9e0d003d883134eab9b67df37f73f44ed7f662`). The merge's first
> parent is `19734c74`, which carries the #492 ball-section fix (`a3d5cb4e`:
> `SystemControlUnit.Raster.cs`, `SystemControlUnit.cs`, `CheckBeam.cs`) and #505 docs, so the merged
> tree's sources hash is `2e514a19…`; this ticket's three paths are byte-identical between `480d365e`
> and `df9abb78` (`git diff --stat` empty), the merged tree re-read `check-stx` **69 ok** and
> `check-write` **71 ok**, and `boot --frames 1400` on `df9abb78` is byte-identical to the same boot
> on the inbound tip `19734c74` alone: colour digest `90dd15a9…` / stream `d9c67e7d…`, desktop 1 121,
> 68 221.3 pops (stamps `/opt/data/cache/scratch-briefs/boot-merged` and `boot-inbound`). Ticket
> **#501** is closed by PR #515; filed beside #494 (Xenon II disk 2) as that landing's residue.
> `date -u` = 2026-12-22T07:40Z.
> **Session**: defect fix, two `check-stx` rows, write-gate rows amended, no bless owed (folds and both
> tubes measured unmoved).

## 1. Root cause and what landed

One mechanism, in `Floppy.Search`'s data-start instant.

- `Search` (`src/TheST.Machine/Chips/Floppy.cs:2127`) scans for an IDAM at circular
  `offset = (head + step) % length`, finds the data mark with `DataMark(offset + 7, …)` (a circular
  offset) and then asked `NextByteInstant(dam + 1, at)` for the data start. `NextByteInstant` is
  "the first instant at or after `at`", so whenever the head sat between the found ID and its data
  mark, the answer was *this pass's* byte `dam + 1` — ahead of the ID it belongs to. The sector
  started a revolution early; the bytes and the status stayed clean because the transfer fetches
  by offset.
- The fix anchors the instant on the scan: the ID mark is `step` bytes past the head, the data mark
  is `(dam − offset) mod length` bytes after it on the circle, and the data starts one byte later:
  `dataStart = ByteInstant(head + step + markGap + 1, at)`. `ByteInstant` already rolls an offset
  past the track's end into the next revolution; `NextByteInstant` is untouched for its four other
  callers (`Seek` verify, `ReadTrack`, `WriteTrack`, `ReadAddress`). `dataMark` stays the circular
  offset the callers read.
- The rule is in `Search`'s own doc comment (no design doc carries the `Search` rule; none changed).

Landed in `480d365e`:

| file | change |
|---|---|
| `src/TheST.Machine/Chips/Floppy.cs` | `Search`: `markGap = (dam − offset + length) % length`; `dataStart = ByteInstant(head + step + markGap + 1, at)`; doc comment states the anchor (+11 −1) |
| `tools/validation-harness/CheckStx.cs` | `IndexCrossing()`: two rows (wrapped head byte 0, linear sector 2 head byte 690) asserting `DataByteInstant(0)` (+21) |
| `tools/validation-harness/CheckWrite.cs` | `TheGateAndErase()`: the two gate-refusal scenarios and the two landing scenarios now issue the write command before sector 3's ID (at the IDAM's own instant, 29 bytes ahead of the window) instead of at the window start (+23 −13) |

### The scope sentence was wrong — corrected here (measured on the fixture)

The issue says the early start "only shows on an index-crossing field". The predicate is wider:
**`dam` lies behind the head in the revolution `at` is in while the IDAM was found at or after the
head** — a linear field hits it whenever the head sits between the found sector's IDAM and its data
mark (the search finds that IDAM only after a full wrap, but `NextByteInstant(dam + 1, at)` answers
with this pass's byte). Measured on `IndexCrossing()`'s linear sector 2 (IDAM 689, data mark 733;
`dataStart − at` in bytes):

| head byte | model before | expected | |
|---|---|---|---|
| 660 | 74 | 74 (734 − 660) | ✓ |
| 690 | 44 | 6 294 | early (IDAM 689 at step 6 249, mark 733, byte 0 at 6 294) |
| 700 | 34 | 6 284 | early |
| 710 | 24 | 6 274 | early |
| 720 | 14 | 6 264 | early |
| 730 | 4 | 6 254 | early |

Arc head 690..733 on the fixture = 44 phases = 0.70 %, the same 44 as the 6 295-byte image's two
wrapped arcs (0..17 and 6 269..6 294). Both arcs are one predicate, fixed by the same anchor.

### The write path shares `Search` — five `check-write` rows rested on the bug

`WriteSector` takes `dataStart` from the same `Search`. `check-write`'s `TheGateAndErase()` issued
its write command at the window start (byte 1 332 of sector 3, after its IDAM at 1 303), so the old
answer opened the gate 16 bytes later in the same pass and the drive's 18 ms / 100 µs rules refused
at 11.6 ms after the step and 3 µs after the side change. With the anchor those commands wait for
the next ID pass, past both deadlines, and the write lands: on the branch before the amendment
`check-write` read **5 FAIL** (`status = $81`, `Interrupts 1 → 1`, `chip 0, drive 0`; the side-change
pair alike). The four commands are now issued at the sector's IDAM instant (29 bytes ahead of the
window), so the controller finds the ID in this revolution and the gate opens where the test says
it does. `check-write` **71 ok** on `24bbbf44` and on the branch; its row count is unchanged.

## 2. Witnesses before / after

| witness | base `24bbbf44` | branch `480d365e` |
|---|---|---|
| `check-stx` new rows (run on the base tree with the rows, fix reverted by `git stash`) | 2 FAIL: wrapped `byte 0 at +18 bytes, expected +6268`; linear `byte 0 at +44 bytes, expected +6294`; total **67 ok** | 2 ok; `check-stx` **69 ok** |
| `#494` rows | green (unchanged) | green: byte 0 at 21,778,432, CRC at 22,303,360, status `$80`, 512 payload bytes in order |
| `check-write` | 71 ok | 71 ok (rows amended as above) |
| quick readings | — | `check-probe 42`, `check-trace-diff 18`, `check-fdc 83`, `check-phases 14`, `check-bus 24`, `check-reset 25`, `check-host-reset 23` — unchanged; `check-stx` 67 → 69; `check-write` 71 |

**The sharpest proof** is the base run of the new rows beside the branch's 69 `ok`: the bytes, the
status and the payload were already clean in the wrong phase (the base's own `#494` rows pass), so
only the instant row can go red before and green after — it reads `+18 × ByteTicks` for an expected
`+6 268 × ByteTicks` and `+44` for `+6 294`. The source delta is three files, 55 insertions and
14 deletions (`Floppy.cs` +11 −1, `CheckStx.cs` +21, `CheckWrite.cs` +23 −13).

## 3. Found beside the ticket

- **Fixed in `480d365e`**: `check-write`'s gate-refusal rows (above). They encoded the same early
  start on the write path; the amendment keeps each assertion but puts the command where its gate
  would open inside the drive's rule. The brief's bar line "`git diff --stat … names only Floppy.cs
  and CheckStx.cs`" was a forecast the tree refuted — the delta names `CheckWrite.cs` too.
- The corrected scope above: a linear field from a head between its ID and data mark hit the same
  early start; the ticket's "index-crossing only" sentence is wrong and is corrected here (the
  brief's §1 carries the linear table too). No extra code: same predicate, one anchor.
- Nothing else found.

## 4. Traps that were real

1. **The witness must read the model's own instant.** Bytes, status and payload are identical
   before and after (transfer fetched by offset); only `DataByteInstant(0)` (and the completion
   instant it drives) moves. A row that compares payload bytes or `Fdc.Status` passes on the base.
2. **`step` can exceed one revolution** under the write-to-read inhibit: the `$88` bench has
   `_readValidFrom = MinValue` and cannot see it. The formula uses `head + step + markGap + 1`
   (never a `dam <= offset` circle comparison), so an IDAM found in a later revolution is anchored
   where it was actually found.
3. **`NextByteInstant`'s contract is load-bearing** for four other call sites; the fix lives in
   `Search` (using `ByteInstant` with an offset past the track's end, which rolls into the next
   revolution), and the helper is untouched.
4. **A check that issues a Write Sector after the sector's ID has passed is now a revolution away.**
   `check-write`'s gate rows used the window start as the command instant and relied on the early
   start to open the gate inside the 18 ms / 100 µs deadlines; the corrected Search waits for the
   next ID pass, so the rows now issue the command at the IDAM instant. Any future row that grades
   a gate rule must place the command before the ID it writes.
5. **A folded pair can be forecast wrong in both directions.** Measured: colour `90dd15a9… /
   d9c67e7d…` desktop 1 121, 68 221.3 pops; mono `f51dbedf… / fd8dcfd0…` desktop 891, 66 575.3
   pops — both tubes equal `EXPECT_*`, so **no bless is owed**.
6. **G8 is a marginal host reading on this box today** — see the bar below; the child's whole-run
   median sits above the 11.50 ms budget while the desktop delta stays inside the +0.6 slack and
   the pops are identical, and the unchanged parent alone read 12.59 ms under the #492 sibling's
   load.

## 5. The bar, stamped

- **Shape check** on `480d365e` (working tree clean; stamp
  `/opt/data/the-st-wt/501-index-crossing-read/runs/20261222T071022Z/shape`; parent `24bbbf44`):
  **corpus** 317 500 / 317 500 state and exact-clock, 127 files — **PASS**; **colour fold**
  `90dd15a9… / d9c67e7d…`, desktop executed 1 121, 68 221.3 pops a frame — **PASS**; **mono fold**
  `f51dbedf… / fd8dcfd0…`, desktop executed 891, 13 894 488 instructions, 66 575.3 pops — **PASS**;
  **interface** PASS (cpu-surface frozen, comment-states 0, gen.py Sync+Folded + Release build);
  **G8 FAIL** (absolute sub-row): parent `11.42 / 11.53 / 11.46` vs child `11.72 / 11.63 / 11.87` ms
  over the run, desktop deltas `+0.38 / −0.07 / +0.46` (median **+0.38 ms on the desktop**, within
  the +0.6 slack), on the desktop `10.40 / 10.75 / 10.19` vs `10.78 / 10.68 / 10.65` (278 vs 278
  frames a side), pops `68 221.3` both; the failing sub-row is the child's whole-run median **11.72**
  > 11.50 budget, while the parent's own median **11.46** sits 0.04 ms under the budget on this
  host; and the **parent alone** on `24bbbf44` (worktree
  `/opt/data/the-st-wt/501-parent`, Release `boot --frames 1400`) read **11.66 ms of 11.50** on the
  quieter box (stamp `/opt/data/cache/scratch-501/parent-alone2`: desktop 10.59, 1 400 frames,
  `68 221.3` pops, `g8=red`; loadavg 1.71) and **12.59 ms of 11.50** earlier under the #492 sibling's
  load (`/opt/data/cache/scratch-501/parent-alone`: desktop 11.40, `68 221.3` pops, `g8=red`; its
  `/opt/data/cache/scratch-492/vprobe/…` pid 1598851 at 100 % CPU and Hatari `scratch-492` at 53 %,
  loadavg 2.55). No regression; folds and pops unmoved: **no bless owed**. G8 red is the host
  reading; the hand-back carries both series and the parent alone.
- **`scripts/validate.sh`** (clean tree `480d365e`, stamp
  `/opt/data/the-st-wt/501-index-crossing-read/runs/20261222T071920Z`): **3 637 `   ok` rows, 1 FAIL
  — G8 only**: `11.79 ms a frame of 20.03 (budget 11.50, 10.61 on the desktop) — n 1399, 68 221.3
  pops a frame`. `write PASS` (the amended gate rows are green); the #492 sibling's
  `check-seam-debug` harness was running at the end (loadavg 2.14).
- **Quick readings on `480d365e`**: `check-probe 42`, `check-trace-diff 18`, `check-fdc 83`,
  `check-phases 14`, `check-bus 24`, `check-reset 25`, `check-host-reset 23`, `check-stx 69`,
  `check-write 71`.
- **Source delta**: `git diff --numstat 24bbbf44 480d365e -- src tools tests` = `Floppy.cs` `11 1`,
  `CheckStx.cs` `21 0`, `CheckWrite.cs` `23 13`; nothing else.

## 6. What is left

- Nothing for #501: merged as `df9abb78` (PR #515) on the owner's word, ticket closed with the graded
  table; the G8 red stayed a host reading (unchanged parent alone 11.66 ms of 11.50, quoted above).
- Next sitting: **#490**, the **#485–#487** asset decoders, **#479**, **#450/#451** — briefs filed in
  `docs/handoffs/` on 2026-12-22; **#492**'s remaining sections are with its own session
  (`the-st-492-after-the-frame-base.md` records the ball-section slice landed this day).
