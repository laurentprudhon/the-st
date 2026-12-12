# `#272` `#273` `#274` — after-record: the page's second look, executed

**Executed 2026-12-12** from `main` `95c24a7` (the brief's own merge; `origin/main` was still there at the last
fetch), branch `272-274-pointer-mono-voice` in `/opt/data/the-st-wt/272-274`. Its brief is
`the-st-272-274-the-pointer-the-mono-and-the-drives-voice.md`; one PR, three commits, one ticket each.

## The commits, and what each was allowed

| commit | ticket | files | what moved |
|---|---|---|---|
| `036295e` | #272 | `ui/main.js`, `ui/style.css`, `design/host-layer.md` §5's pointer paragraph, §6's port-0 bullet | the pointer is locked and the page arms on the first move |
| `98d7a92` | #273 | `ScreenGeometry.cs`, `design/host-layer.md` §5 (rule, table row, pointer cell), `check-geometry` | a mono pixel costs 2Z × 2Z: Z is the largest even integer, never below 2 |
| `34e9fc2` | #274 | `ui/drive-sound.js`, `ui/main.js`, `check-drive-sound`, `check-host-loop`, `design/host-layer.md` §7.1, `scripts/validate.sh`'s two step titles | `silence()`/`wake()`, and the page follows the machine's state |

No file under `src/TheST.Machine` moves, so the boot's pair and desktop frame are the brief's own — and they
were re-read on both trees rather than assumed (below).

## The witnesses

| ticket | before | after | the sharpest proof |
|---|---|---|---|
| #272 | a page loaded with the cursor already on the picture never armed: `body.capturing` stayed empty and every `pointermove` was dropped | a bare `pointermove` on the canvas arms it and posts `{dx:40, dy:10}`; 48 synthetic 12 × 6 moves moved the guest's arrow (1 152 canvas pixels between (357, 260) and (580, 387), colour tube) | the fresh-load move — the exact state he reported as "not captured any more, even if I refresh the page" |
| #273 | canvas **672 × 416** (Z 1) in a 2560 × 1300 window — drawing area 2048 × 780 | canvas **1344 × 832** (Z 2), `screen-geometry`'s `device` 1344 × 832 | the same window, the same page, two builds of the shell |
| #274 | the spindle's loop stopped only on `motor-off`, which a machine that is off never sends | `motor-on` at 53 701 ms started the loop; `power off` at 53 946 ms stopped it, with **no** `motor-off` ever on the wire | the *absent* message — the quiet is the state's |

The pointer lock itself cannot be granted by a hidden document (`WrongDocumentError: The root document of this
element is not valid for pointer lock`), so the browser's own lock behaviour stays the owner's eyes; the page's
state machine was driven directly instead — `pointerlockchange` with the canvas as `document.pointerLockElement`
sets `body.capturing`, and to null clears it.

## The traps that were real

1. **A refused `requestPointerLock` un-armed the page.** The first cut cleared `capturing` on the promise's
   rejection — so a browser that refuses (a hidden document, a lost gesture) left the picture deader than before
   #272. A refusal is *no lock*, not *no pointer*: `pointerlockchange` is the only authority, and `pointerlockerror`
   changes nothing.
2. **The CDP injection accumulates.** `Page.addScriptToEvaluateOnNewDocument` re-registered on every probe
   doubled the audio log (two `start`s for one `start`, two `stop`s for one `stop`): read the log's *shape*, never
   its count.
3. **A mono canvas that does not change is not the pointer's verdict** — see the finding below: the mono guest
   halts, so the arrow cannot move whatever the page posts. The first "the arrow moved in mono" reading was the
   desktop being drawn.
4. **`--monitor mono` and the selector are two different machines** in one respect only: both halt. What differs
   is when the page asks its geometry, which is what §5's new row measures.

## The bar

`scripts/validate.sh` on a clean tree at `34e9fc2` — stamp `runs/20261212T165628Z`, **1 577 `ok`, one `FAIL`**:
G8, `7.67 ms a frame of 20.03 (budget 7.00, 7.21 on the desktop), n 1179, 37648.3 pops a frame` — taken while a
sibling session was running **two** `boot --frames 1400` of its own (`/opt/data/the-st-wt/262-double/…`, 100 % of a
core each, `loadavg 3.06`).

Re-taken alone, interleaved against the branch's base `95c24a7` in a detached worktree (both trees' Release
harness, the same `boot --frames 1400`, the owner's live shell on 8080 the only consumer, named):

| round | load before → after | branch | parent (`95c24a7`) | pops a frame |
|---|---|---|---|---|
| 1 | 0.16 → 0.29 | 6.64 ms (6.14 on the desktop) | 6.83 ms (6.36) | 37 648.3 both |
| 2 | 1.02 → 1.16 | 7.19 ms (6.59) | 6.87 ms (6.40) | 37 648.3 both |
| 3 | 1.04 → 1.11 | 6.79 ms (6.33) | 6.75 ms (6.28) | 37 648.3 both |

The deltas (−0.19, +0.32, +0.04 ms) change sign across the three pairs and the work count is identical in all
six runs: that is the instrument's floor, not a regression — the same sentence #269's G8 was settled with. The
gate's own red row is the sibling's two boots, and its stamp is quoted above rather than replaced.

**The pair and the desktop frame, on both trees** (`boot --frames 1400`, Debug, `--out` in scratch):

| tree | `digest_sha256` | `stream_sha256` | `frames_to_desktop` | `pops_per_frame` | `batches` |
|---|---|---|---|---|---|
| `272-274` (`34e9fc2`) | `a92b5f47…` | `53ce4ce5…` | 789 | 37 648.3 | 26 427 560 |
| base `95c24a7` alone | `a92b5f47…` | `53ce4ce5…` | 789 | 37 648.3 | 26 427 560 |

Both equal `scripts/cpu-shape-check.sh`'s `EXPECT_DIGEST` / `EXPECT_STREAM` / `EXPECT_DESKTOP`. **No bless is
owed.** `face_bar` 389 and `face_desktop` 1307 are the boot rows' own and unmoved.

Rows re-read and re-stamped deliberately: `check-geometry` 30 → **34** assertions (mono in 672 × 480 is Z 2, the
floor, and it overflows by design; 3840 × 2160 is Z 4 and not 5; a new row holds his own 2048 × 780 area in both
tubes), `check-drive-sound` 7 → **10**, `check-host-loop` 24 → **27**.

## Found beside the tickets

- **The mono machine halts after its desktop** — `status.instructions` freezes at exactly **7 951 032** on both
  trees while `pictureFrame` keeps climbing, and the guest's arrow and keyboard do nothing. Measured on `main`'s
  own binary before filing; out of this branch's scope (nothing under `src/TheST.Machine` moves here). Filed as
  **#278**.
- **The frame cell divides by 20.032 on the SM124** — `screen-geometry` has never carried `framePeriodMs`, so
  `ui/main.js:504`'s fallback is the only value the cell ever sees and the mono ratio reads 43 % high. Filed as
  **#279**; it is a projection shape's decision, not a two-line page edit, so it stayed out of this branch.

## Answering "what is next"

The three tickets are closed with this merge, so the residue is theirs alone: #278 (the mono guest) is the one
that blocks any further SM124 look — #273's own witness ("the pointer moving the guest's arrow one GEM pixel per
two host pixels") cannot be taken on the SM124 while the guest is halted, and this record quotes the halt instead
of inventing the reading. #279 is a small, independent display fix.
