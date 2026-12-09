# the-st — #182 closed: the desktop's face was 87 frames past the window, and #165 is next

**Repo**: worktree `/opt/data/the-st-wt/182-text` off `origin/main`'s `3915cad`, **2026-12-08**,
host `870297b033e658`. The numbers below were re-taken on `3915cad` (before) and `9a439ae` (this
branch) — the ticket's own figures were taken on `9af15cd`/`40fa933` and are superseded.
**Ticket**: [#182](https://github.com/laurentprudhon/the-st/issues/182) — `aes: the VDI's text and
bitmap copies draw nothing`. **Landed**: PR #187 merged as `738e72a`, the pairs blessed by the owner's
word of 2026-12-08 in `dd51e23` ("bless the folds").
**The session's own account**: `the-st-182-after-the-desktop-s-face.md`, beside this file.

## 1. What the ticket turned out to be

The VDI draws. The desktop's four titles, its two drive icons, the Trash and the Printer are painted
at frames 1 009–1 024 of `boot --frames 1400`; the settle window shut at **936**, 87 frames before
the first glyph, because it counted 150 frames from `_deskstart` (786 — the frame the AES hands the
screen over) while the app spends **241 frames** in TOS's own floppy timeouts before it draws (three
probes of `A:` for `EMUDESK.INF` on an empty drive; the NoDisk ruling of 2026-11-28,
`design/disk-path.md` §5, so the cost is correct).

Every screen quoted against this ticket was the AES's shell tree and the desktop's pattern.

## 2. What the tree hands you

- **The window anchors on the paint**: the desktop app's own `_evnt_multi`, first call, frame 1 027 —
  with the hand-over as the fallback when an image carries no such symbol. A `--frames 1400` boot now
  runs to 1 177 and its screen is the desktop's face.
- **`boot`'s report counts the face**, from the 32 000 bytes at `_v_bas_ad`: `face_bar` (bar rows 0–9)
  and `face_desktop` (rows 11–199), pixels that are neither palette 0 nor the pattern's 2 — plus
  `paint_frame` in `run.state`. On `3915cad`: **0 and 72**. On `9a439ae`: **389 and 1 307**.
- **`validate.sh` asserts both** (≥ 200, ≥ 500) in the boot step it already runs, with `--screen-out`.
- **`--click` posts at the paint**, not at the hand-over: `boot --frames 1080 --keep-frames --click
  40 5` drops the Desk menu ("Desktop info…") and dumps it while the button is held.
- **Three instruments**: `--vdi-log PATH` (the caller's CONTRL/INTIN/PTSIN inside the VDI routine),
  `--watch SYM[,SYM]` (any `.sym` name at its entry, with the caller and sixteen stack words),
  `--peek ADDR:LEN` (guest memory at the end of the run, words beside ASCII).
- **The VDI's own entries, whole run**: opcode 8 (`v_gtext`) 10 dispatches, opcode 121 (`vrt_cpyfm`)
  8, `_normal_blit` 26. On the old window: 0 and 0.

## 3. What is left, in this order

1. **The bless — done** (`dd51e23`). Kept here because it is what the next session must not re-derive:
   the run is 241 frames longer, so `run.digest`/`run.stream` moved
   (`6ab0d3ca…/7e1efb50…` → `5d3389ce…/05ff0dc3…`, batches 21 803 865 → 26 335 955, instructions
   6 207 381 → 7 332 834, `frames_to_desktop` unmoved at 786). `EXPECT_DIGEST`/`EXPECT_STREAM` in
   `scripts/cpu-shape-check.sh` are **not** touched by this branch, and the mono pair
   (`--monitor mono`) moves with the same cause — one `bless(#182)` commit after the owner's word,
   quoting the cause and every unchanged count. The mono pair reads `65a4ca59…/dc2c47a1…` (desktop
   776) and moves for the same cause — one bless covers both machines. The shape check's G8 row is
   red on its *absolute* sub-row (child whole-run median 7.04 ms of 6.7) while the delta is −0.15 ms
   median on the desktop over 390-frame windows a side and 37 650.5 pops each: a host reading, taken
   with a sibling session's harness at 116 % of a core — it wants a quiet re-measure, not a fix, and
   it is not a licence to merge.
2. **The comments**: #182's closing comment with the four rows and the bless; #165's saying a boot now
   blits and that its pixel-identical baseline can be taken from this boot's own screen.
3. **G8's absolute row is a host reading this session** — `scripts/validate.sh` (stamp
   `runs/20261208T223034Z`) reads 1 284 `ok` and that one row red (7.55 ms of 6.68, 7.05 on the
   desktop), with a sibling session's mono boot holding a core; the same tree's desktop window is
   6.36–6.48 ms in the shape check's pairs against the parent's 6.56–6.76. Re-measure on a quiet
   host before reading it as anything.

## 4. Traps that stay true

1. **An anchor on a start-up milestone measures the wrong program.** "The desktop" is 786 by the
   hand-over and 1 027 by the paint; a row that reads pixels anchors on the state the pixels describe.
2. **A `.sym` range is not an entry.** The ticket's `_v_gtext` "282 instructions" was the code next
   to it; entered, the routine is a handful of instructions and it is not entered at all before 1 009.
3. **The AES's `v_string` (opcode 31) is not text**: `CONTRL[3] = 2`, `INTIN = 0xFFFF, 0` is
   `gsx_char()`, six times a frame, forever.
4. **Capstone's m68k decoder drifts on this ROM** (`$aaaa` and `-$5556(a7)` for bytes that are
   `$909a` and `$10(a7)`); cross-check every quoted disassembly against the raw bytes.
5. **The disk is the boot's own cost**: three probes at 1.2–1.5 s each sit between `_deskstart` and
   the first glyph, and only `paint_frame` makes them visible.

## 5. Reading list

- #182's body and this session's record — the measurement, the falsified premise, the witnesses.
- `design/disk-path.md` §5 — the NoDisk ruling that sets the 241 frames.
- #165 — the decode flip; its gate is the desktop pixel-identical, which now has a baseline.
- `design/validation.md` §3 — G5/G6/G8 and what a boot's window is for.
