# #182 after the desktop's face: the window was 87 frames too short, and the machine was right

Written 2026-12-08 UTC, at the end of the session the ticket's search was handed to. Every number
below is measured on this host (`870297b033e658`, i7-12700H) with the command that produced it, on
the shas it names.

**The ticket's premise was false.** No VDI text or bitmap copy fails: the desktop's four titles, its
two drive icons, the Trash and the Printer are painted at frames 1 009–1 024, and the boot's settle
window shut at 936 — before the first glyph. `_vdi_v_gtext` is not "called and bails out"; it is not
called at all in a run that ends there. What the ticket measured was the AES's shell tree and the
desktop's pattern, both of which the AES draws *before* it hands the screen over.

## 0. Where the tree is

```bash
cd /opt/data/the-st-wt/182-text        # off origin/main's 3915cad; /opt/data/the-st is another session's checkout
git log --oneline -3
git status --short                     # clean but for research/vendor (a symlink, never staged)
```

| commit | what |
|---|---|
| `9a439ae` boot(#182) | the settle window's anchor (the desktop's own `_evnt_multi`), `--click` moved with it, the screen's face counted into the report and `run.state`, `validate.sh`'s two face rows, and three instruments (`--vdi-log`, `--watch`, `--peek`) |

## 1. What landed, and the mechanism each piece answers

- **The window.** `desktopFrames` (786) is `_deskstart`, the frame the AES *hands the screen over*.
  The desktop app then spends 241 frames in TOS's own floppy timeouts — three probes of `A:` for
  `EMUDESK.INF` at 1.2–1.5 s each on an empty drive — before it draws. That cost is the owner's
  NoDisk ruling of 2026-11-28 (`design/disk-path.md` §5: no media, no index, the command never
  completes and TOS's timeout ends the poll), so it stays. What was wrong was the window's anchor:
  it counted 150 frames from the hand-over and stopped at frame 936.
  The window now counts from the desktop's own `_evnt_multi` — the first call of the app's event
  loop, i.e. the paint is finished and the app waits on the keyboard (frame 1 027 here) — with the
  hand-over kept as the fallback for an image that carries no such symbol.
- **The reading.** `boot`'s report now carries the screen's face: the 32 000 bytes at `_v_bas_ad`
  decoded at the low-res layout, and the pixels that are neither palette 0 nor the pattern's 2, in the
  menu bar's ten rows and in the desktop's own area (rows 11–199). It is a count of what the guest
  wrote, beside `check-picture`'s row that the paint is that RAM; `run.state` carries `face_bar`,
  `face_desktop` and the new `paint_frame`.
- **The rows.** `validate.sh`'s existing boot step now passes `--screen-out` and asserts the two
  counts (≥ 200 in the bar, ≥ 500 in the desktop's area). No second boot: the row was already paying
  for one, and the face is read from it.
- **`--click`.** It posted its press at `desktop + 20` = 806, while the menu bar's owner was still in
  start-up. It now posts at `paint + 20` = 1 047 and the release 40 frames later, which is what
  "dumped while the button is held" always meant.
- **The instruments**, kept because each named a fact the search could not otherwise get:
  `--vdi-log PATH` (the caller's CONTRL/INTIN/PTSIN read *inside* the VDI routine, at the `.sym`
  entries), `--watch SYM[,SYM]` (any `.sym` names at their entry, with the caller and sixteen words of
  the stack) and `--peek ADDR:LEN` (guest memory at the end of the run, words beside their ASCII).

## 2. The witnesses, before and after

`boot --frames 1400` (Debug, from the worktree root), both sides on this host:

| reading | `3915cad` (before) | `9a439ae` (after) |
|---|---|---|
| frames the run kept (`frames_run`) | 936 | 1 177 |
| `frames_to_desktop` (`_deskstart`) | 786 | 786 |
| the desktop's paint (`_evnt_multi`) | — (never inside the window) | 1 027 |
| `face_bar` — bar rows, pixels neither 0 nor 2 | **0** | **389** |
| `face_desktop` — rows 11–199, same rule | **72** (the pointer alone) | **1 307** |
| `run.digest` | `6ab0d3ca06481630…` | `5d3389ceff4a6448…` |
| `run.stream` | `7e1efb50c6fd9711…` | `05ff0dc3629261db…` |
| `batches` | 21 803 865 | 26 335 955 |
| `instructions` | 6 207 381 | 7 332 834 |
| the screen's sha256 (`--screen-out`) | `2a63c182c1d622ef…` | `927dd1f2894d733f…` |

The sharpest proof is not the pair and not the count — it is the *menu drop*. `boot --frames 1080
--keep-frames --click 40 5` (press at 1 047, dump while held) reads 3 pointer events posted, 11 IKBD
mouse records, `buttons left=down`, `face_bar` 616 and `face_desktop` 1 624, and decodes to the Desk
menu open with its "Desktop info…" item under the title. The ticket had tried the same click at frame
830 and seen nothing; the press was landing on a desktop that did not exist yet.

The VDI entries, over the after-run's own log (`--vdi-log`, whole run): opcode 8 (`v_gtext`)
dispatched **10** times, opcode 121 (`vrt_cpyfm`) **8** times, `_vdi_vsf_interior` 6 — and on the
before-tree's window, 0 and 0. The text is not one call: four titles and four icon labels, one
`gsx_tblt` each.

## 3. What the ticket's own numbers were measuring

- **`_v_gtext`'s "282 instructions"** was a count of instructions *inside a `.sym` range* on an
  800-frame trace — the neighbouring functions' code — not of entries into the routine. Entered, it
  is a handful of instructions: `vdi_v_gtext` is `output_text(vwk, CONTRL[3], INTIN, -1, NULL)` and
  the caller has not drawn yet.
- **The AES's text is `v_string` (opcode 31) in the AES's own poll** — 732 dispatches here, all with
  `CONTRL[3] = 2` and `INTIN = 0xFFFF, 0` — which is `gsx_char()`'s non-blocking key read, not text.
  A search that reads opcode 31 as "the AES asked for text" reads the event loop as a draw.
- **`_app_blddesk` running** was true and proved nothing: the app builds its trees at 1 000 and paints
  at 1 009–1 024.

## 4. Beside the ticket, and where each finding went

- **The desktop's start-up costs 241 frames (4.8 s of emulated time) and almost all of it is floppy
  timeouts.** `_floprd` is never called; the accesses come through GEMDOS (`_dos_load_file` →
  `floppy.o`), and the NoDisk ruling is why each one burns TOS's full timeout. Not a defect, but the
  reason any window anchored on the hand-over is wrong by ~240 frames — it belongs in
  `design/disk-path.md`'s consequences, and it is quoted in §1 rather than filed.
- **`--aes-log` was built and removed in the same session.** `_disp` is not the AES's dispatcher for
  application calls (the desktop's own `evnt_multi`/`appl_*` bindings are in its text, and the AES's
  calls reach `_screen`), so the flag measured 73 lines of the event loop and nothing about the
  desktop. An instrument that measures nothing is worse than none: it is not in the diff.
- **The desktop's icon blits are `vrt_cpyfm` (121), not `vro_cpyfm` (109).** #165's brief says the
  menu drop is `vro_cpyfm` with `Blitmode(1)`; the *icons* are the transparent copy. Both go through
  `_normal_blit` (26 entries here), which is the same core the pointer uses.

## 5. The traps that were real

1. **A settle window anchored on a start-up milestone measures the wrong program.** Two frames
   called "the desktop" differ by 241 frames here; a row that reads pixels must anchor on the state
   the pixels describe, not on the earliest frame that mentions the desktop.
2. **A `.sym` range is not an entry.** The trace count per symbol range includes whatever the linker
   put next to it; only the entry's own address, watched, says the routine ran. `--watch` exists for
   that.
3. **The AES's own strings are not text calls.** `INTIN = 0xFFFF, 0` with `CONTRL[3] = 2` is
   `gsx_char`, 6 times a frame, forever; a histogram of VDI opcodes with no view of the arguments
   reads it as drawing.
4. **The bootstrap cost is the disk, and it hides in "the desktop is up".** Three floppy probes at
   1.2–1.5 s each sit between `_deskstart` and the first glyph; nothing in the report said so until
   `paint_frame` was added.
5. **Capstone's m68k decoder cannot be trusted for this ROM.** It returns `$aaaaaaaa` for an
   absolute-long `$0000909a` on some instructions and drifts the stream (`-$5556(a7)` where the
   vendor's own bytes are `$10(a7)`). Every disassembly quoted here was cross-checked against the raw
   bytes; `research/vendor/m68000`'s decode is the tree's authority, not a Python package.

## 6. The pair, and what it costs

The run is 241 frames longer, so both digests move by construction — this is a **bless**, not a
main-line landing, and the PR does not touch `EXPECT_DIGEST`/`EXPECT_STREAM`. The instruction and
batch counts move with it: +1 125 453 instructions and +4 532 090 batches are the desktop's start-up
and its paint, which the old window never saw. `frames_to_desktop` does **not** move (786), and
`paint_frame` is a new reading rather than a moved one.

The mono pair moves with the same cause: `--monitor mono` reads `65a4ca59… / dc2c47a1…` against the
blessed `bc8a5a3e… / 914d81a2…`, desktop executed at 776 both sides, 7 162 780 instructions and
40 302.8 pops a frame.

**Blessed and landed**: the owner's word of 2026-12-08 ("bless the folds"), merge `738e72a`, and
`dd51e23 bless(#182)` sets `EXPECT_DIGEST`/`EXPECT_STREAM`/`EXPECT_MONO_DIGEST`/`EXPECT_MONO_STREAM`
in `scripts/cpu-shape-check.sh` with the cause and the four numbers in the script's own comment block.
Proved on the merged tree with fresh boots, both machines: the colour run reads
`5d3389ceff4a6448… / 05ff0dc3629261db…` at 1 177 frames, desktop 786, paint 1 027,
7 332 834 instructions, 26 335 955 batches, 37 650.5 pops; the mono one
`65a4ca5937f5301d… / dc2c47a1a02a1668…` at 1 163 frames, desktop 776, paint 1 013, 7 162 780
instructions, 30 768 637 batches, 40 302.8 pops.

The shape check on the blessed tree (`scripts/cpu-shape-check.sh 738e72a`, stamp
`runs/20261208T233411Z`): **corpus, both folds and the interface PASS** — `5d3389ce… / 05ff0dc3…`
desktop 786, `65a4ca59… / dc2c47a1…` desktop 776 — and G8 red on its absolute sub-row alone (parent
7.92 / 7.48 / 7.38 vs child 7.11 / 7.76 / 7.20 ms, delta median −0.13 ms on the desktop over 390-frame
windows a side and 37 650.5 pops each; the parent is above the budget on its own, and this host is
carrying this session's own runs). The stamps were copied to the main checkout's `runs/` with the bulk
streams dropped: `runs/20261208T222313Z-182/`, `runs/20261208T223034Z-182/`, `runs/20261208T233411Z-182/`
and `runs/182-desktop-182/` (the two screens).

**And the dump is valid**: `--keep-frames` at frames 1 250 and 1 400 both read
`927dd1f2894d733f…` — the desktop is static, and it is the same screen the settle run dumps.

The shape check's G8 row is red for a *host* reason and not for the window: the script builds the
parent with the child's harness (`parent harness: the child's, so both sides of G8 are one
instrument`), so both sides ran the new window — 390 frames a side, 37 650.5 pops a frame each, the
workload identical. The deltas are −0.28 / −0.15 / +0.06 ms, median **−0.15 ms** on the desktop, the
child's desktop window 6.48 / 6.41 / 6.36 ms against the parent's 6.76 / 6.56 / 6.30 — and the row is
still red because the *absolute* sub-row reads the child's whole-run median at 7.04 ms of a 6.7 ms
budget, with the parent itself at 6.87–7.29 ms. A sibling session's harness was booting beside it
(`/opt/data/cache/scratch/bins/186-spikeN/validation-harness`, 116 % of a core, loadavg 1.18 at the
last pair), so the absolute is a host reading: it wants a quiet re-measure, it is not a regression,
and it is not a licence to merge either.

## 7. The gate as it stands

Cheap checks on `9a439ae`, each PASS, none of them reading the boot: `check-picture` 14 assertions,
`check-video` 32, `check-blitter` 98, `check-view` 80, `check-palette` 13, `check-scu-trace` 9 (its
scripted traces and the boot's wake chain).

The shape check on `9a439ae` (`scripts/cpu-shape-check.sh 3915cad`, stamp `runs/20261208T222313Z`) — its
own table, quoted:

| verdict | measured | bar | status |
|---|---|---|---|
| corpus mame | 317 500 / 317 500 state, 317 500 exact-clock, 127 files | 317 500 both columns, 127 files | **PASS** |
| folds | digest `5d3389ce…` / stream `05ff0dc3…`, desktop executed 786 (779, sampled 788), 37 650.5 pops a frame | `6ab0d3ca…` / `7e1efb50…`, desktop executed 786 | **FAIL** — the bless |
| mono fold | digest `65a4ca59…` / stream `dc2c47a1…`, desktop executed 776, 7 162 780 instructions, 40 302.8 pops a frame | `bc8a5a3e…` / `914d81a2…`, desktop executed 776 | **FAIL** — the same bless |
| G8 | parent 7.29 / 6.87 / 6.92 vs child 7.31 / 7.03 / 7.04 ms; deltas −0.28 / −0.15 / +0.06, median **−0.15 ms** on the desktop; on the desktop 6.76 / 6.56 / 6.30 vs 6.48 / 6.41 / 6.36 (390 vs 390 frames a side); pops a frame 37 650.5 both | parent + 0.3 ms on the desktop window, never above 6.7 ms | **FAIL on the absolute sub-row only** — the child's whole-run median 7.04 ms of 6.7, the parent's own 6.87–7.29, with a sibling session's harness at 116 % of a core |
| interface | `cpu-surface` PASS (frozen); `gen.py` Sync+Folded, Release build ok | the freeze test or a documented skip | **PASS** |

`frames_to_desktop` is unmoved in the fold row (786), the mono machine's is its own (776), and the pops
a frame moved with the window as they must — 39 142.8 over the old 936 frames, 37 650.5 over the new
1 177, the extra frames being the desktop's idle start-up (both measured on this host, Debug).

`scripts/validate.sh` on the same tip (stamp `runs/20261208T223034Z`): **1 284 assertions `ok`, one
row red** — G8's absolute, 7.55 ms a frame of 6.68 (7.05 on the desktop, n 1 176, 37 650.5 pops),
taken while a sibling session's mono boot held a core (`tools/validation-harness … --monitor mono`,
100 % of a CPU, loadavg 1.10–1.43). The same tree's desktop window reads 6.48 / 6.41 / 6.36 ms in the
shape check's own pairs against the parent's 6.76 / 6.56 / 6.30, so the red is the host and not the
change; it is not a licence to merge either. Everything else in the gate is green, including the
boot's G5/G6, the two face rows, G9's four typed boots and `check-scu-trace`'s wake chain.

## 8. The next ticket

**#165** — "the decode flip: `$FF8A00–$FF8A3F` answers, and the desktop is pixel-identical". It was
blocked on "a boot blits" and on having a painted desktop to compare: both are now in the boot's own
window, at `--screen-out` and `--frame-out`, with `face_bar`/`face_desktop` as the quick reading that
the comparison is worth making. Its own gate — the desktop pixel-identical across the flip — is
taken between two trees with the *same* window, so the pair this ticket moves must be blessed first.
