#!/usr/bin/env bash
# ============================================================================================
# scripts/cpu-shape-check.sh — the campaign's one-command verdict (#84).
#
#   scripts/cpu-shape-check.sh <parent-commit>
#
# Every ticket of the silicon-shape campaign (#85–#94) is graded with this script, and nothing
# else: it is the whole of design/cpu-silicon.md §6 in one run. Five verdicts, exit 0 only if all
# five hold:
#
#   1. the corpus — MAME (the gate) 317 500 / 317 500 state AND exact-clock over 127 files.
#   2. the folds — **two** Debug `boot --frames 1400` runs from the repo root, run.digest / run.stream
#      against the blessed pair: the colour machine (the default tube) and, since #180, the mono one
#      (`--monitor mono`, the SM124's raster). Each with the frame the guest first executes the desktop
#      text (`frames_to_desktop`, #141) and the pops a frame quoted; the once-a-frame PC sample is
#      printed beside them, never gated. A mono boot has its own pair — a different GPU path, a
#      different raster length — so it cannot share the colour one.
#   3. G8 — two Release builds (the parent's in a `git worktree`), three interleaved pairs whose order
#      alternates, the delta judged on the **desktop window** (149 frames a side, the same guest phase),
#      the rule `parent + G8_SLACK` there (0.3 ms; 0.6 ms for #408 by the owner's word of 2026-12-18,
#      below) and never above `G8_BUDGET` — 11.50 ms since the owner's word of 2026-12-20 (#467,
#      below; 11.00 ms from 2026-12-20 (#452), 7.5 ms from 2026-12-18 (#408), 7 ms from 2026-12-09, with the 12 / 10 / 11 the row held
#      before #168/#169's async campaign).
#   4. the interface — #85's freeze test (`validation-harness cpu-surface`) if it exists, else a
#      documented skip; #94's comments checker (`scripts/comment-states.py --check`, which reads 0 or
#      the row is red); and always `tools/cpu-dissection/gen.py` plus a Release build of the two
#      generated variants.
#
# Everything it ran is under runs/<stamp>/shape/, beside validate.sh's own stamps, and the table
# it prints at the end is meant to be quoted into a handoff verbatim.
#
# Traps this script encodes (design/cpu-silicon.md §6, #84's ticket):
#   · a failed Release build leaves the previous binary and the G8 row then lies — the build log
#     is checked first, and a failed build fails G8 rather than reporting a number;
#   · a `validate.sh` stamp writes two run states — this script reads only the states its own
#     runs wrote, and quotes G8 from a Release boot's own run.state;
#   · every boot starts at the tree root (the harness resolves ROM/data paths against the cwd);
#   · a G8 figure is compared only against another G8 figure at the same frame_n, never against
#     a standalone boot or a validate.sh row (those run ~0.9 ms apart on this host).
#
# CLK was the second column until 2026-11-21: the owner retired it as a grading row (#84), because
# MAME is the source of truth for both columns and its 100 % gate turns any behavioural change red,
# while CLK's own red set is conventions and was never a work queue. The corpus and its analyses
# (FINDINGS/LENGTH/PLACEMENT/CONFORMANCE, the ceiling table) stay in the tree; only the row went.
# ============================================================================================
set -uo pipefail

root=$(cd "$(dirname "$0")/.." && pwd)
cd "$root" || exit 1

# ---- the bar, in one place (design/cpu-silicon.md §6) ---------------------------------------
# A re-bless edits these constants and nothing else in this file.
EXPECT_MAME_TOTAL=317500
EXPECT_MAME_EXACT=317500
EXPECT_MAME_FILES=127
# The blessed pair. Re-blessed 2026-11-30 for `#94`'s `LEA`/`PEA` port (`c01f065`): both files were
# exact-clock before and after, and the boot still moved, because the port moves *where inside an
# instruction* its accesses sit — the machine sees that as phase (an interrupt accepted at the previous
# boundary, an FDC status poll that sees the controller a few clocks later). Measured with this harness on
# both sides, the parent `6faa869` reads `c000eafe… / cfbf4845…`, desktop executed 602, 34 331.8 pops;
# this tree reads the pair below, 34 335.2 pops. (The pair before this landing — `01dd3918… / f4b8d6ff…`,
# desktop 603 sampled — was `#125`'s drive detection, `66d2dfb`; it was measured over a run that ended at
# a once-a-frame PC sample, which #141 removed from the bar.)
#
# The desktop figure is **the frame the guest first executes the desktop text** (#141): `frames_to_desktop`
# is that frame now, and the once-a-frame PC sample it used to hold is `desktop_frames_sampled`, reported
# beside it and never gated — it read 603 against 640 across two trees that both execute `e2b394` first at
# frame 602, i.e. it was measuring a sample grid. The run's own length keys on the executed frame too, so
# two trees of one machine run the same number of frames and G8's `frame_n` comparison is meaningful.
# (The pair this replaces — `01dd3918… / f4b8d6ff…`, desktop 603 sampled — was `#125`'s drive detection,
# `66d2dfb`; before that `b78fe7c2… / 4378575c…` was the MOVEM port's, `a3f8161`.)
#
# Re-blessed again 2026-11-30 for `#134` (the System Control Unit's counters) on top of the `#94`
# placement: the refresh anchor's payload became the counter's `RA9`…`RA0` at the owner's request
# ("Log the counter's real value"), so 232 line-start records carry a different value — a *record*
# that changed, which is the third shape a fold has: the records, batches, instructions, bus cycles,
# pops a frame and the desktop frame are all identical to `#94`'s row (`063181c8… / 29f97fa5…`), and
# only the bytes differ. Both movements are in this pair; the owner blessed it as one.
# Re-blessed 2026-12-01 for `#135` (the System Control Unit's two faces) on top of `#134`'s payload: `$FF8901`
# stopped answering the fabricated idle image (`0xFF`) and answers `SCNTL` (`0x00` at reset, the memo's state),
# which EmuTOS's DMA-sound/monitor probe reads (`_check_read_byte`, first divergence at tick 1 506 200, frame 1).
# A **load** that changed: the desktop text first executed at 602, 34 335.2 pops a frame, 10 385 890 bus cycles
# and 88 650 694 records are `#134`'s row's exactly, and the one divergent instant — SR 2708 → 2704 at tick
# 1 506 200 inside `_check_read_byte` — is 466 instructions fewer (0.011 %) over the run. The owner's word,
# asked with both shas before the commit.
# Re-blessed 2026-12-01 again, on the same day and the second time, for `#94`'s twelve one-shape families
# (the owner asked for the re-check when a concurrent session's bless landed underneath them). This is a
# **time** that changed and nothing else: 4 151 993 instructions and the desktop text first executed at
# 602 are `#135`'s row's exactly, and the two movers are both cycle placements — `STOP`'s status word is
# the decoder's queue word and no longer reads a bus cycle (2 300 records had one too many), and `DBcc`'s
# counter-expired arm costs 14 clocks with `dbcc5`'s wasted read where the handler charged 12 (invisible
# to the corpus: its 2 500 counters start at 40; `Steem SSE`'s table and the M68000UM both say 14). The
# 1 109 fewer bus cycles are those two net — one added per `dbra` exit, one removed per `STOP` — and
# 34 332.3 pops a frame against `#135`'s 34 335.2. Measured on the tree that pushes (`9383989` rebased),
# not quoted from the pre-rebase branch, whose pair (`4ce3a66f… / 3b91556c…`) is history.
# Re-blessed a second time on the same day for `#140` (the device answer), on the rebased tip. This one is a
# *machine* that changed, like `#125`'s: the port's read became the datasheet's multiplexer and `GPIP5` got its driver, so EmuTOS's
# device probing is honest and waits out its own probes — the floppy's on an empty drive and the ACSI
# port's silence. The desktop text is first executed at 1 123 (was 602), 8 751 322 instructions (was
# 4 151 993), 20 922 499 bus cycles (10 385 890), 30 274 560 digest words (15 299 269) and 40 487.4 pops
# a frame (34 335.2). `--frames 1 400` because an honest boot needs them; the run still stops 150 frames
# after the desktop (frame 1 273). **Blessed on the owner's word of 2026-12-01**, and re-measured once more
# on this rebased tip (the same desktop frame and 8 751 322 instructions, 764 fewer bus cycles from `#94`'s
# two placements, 30 284 013 digest words, 40 486.2 pops a frame).
# Re-blessed 2026-12-01 for `#138` (the short exception frame's write order), on the tip that carries the
# disk path (`a125e10`). An **ordering** moved and nothing else: the six-byte frame's words now go out
# PCL, `SR`, PCH — the order the corpus's `transactions` show on every `TRAP` record, and the die's own —
# where they went PCL, PCH, `SR`. 8 751 322 instructions, 20 921 735 bus cycles, 30 284 013 digest words,
# 40 486.2 pops a frame and the desktop text first executed at 1 123 are `#140`'s row's exactly; the parent
# `a125e10` reproduces `f5de0491… / ed9ba5d1…` in a detached worktree at `--frames 1 400`, and the two
# streams' first difference is batch 32 of 30 284 013 with the instant window unmoved. **Blessed on the
# owner's word of 2026-12-01**, asked with both shas and the parent's own boot.
# Re-blessed 2026-12-02 for `#150` (the bus address is 24 bits), on the point the chips campaign closed on:
# `7690250`, `#145`'s ACIA and `#130`'s video. That tip boots `abfac41f… / 527c8500…` — `#130`'s own
# movement, first differing from the previous pair at batch 67 720 (instant ~2.4 M ticks), which never
# reached these constants and left main's fold row red. This pair carries both: `#130`'s records and
# `#150`'s five. A **record** moved for `#150` and nothing else: the boot ROM's first frame drives five
# short absolutes at `$FF8001`/`$FF8006` (`$8001` sign-extended to `$FFFF8001`), and their address record
# now carries the pads' 24 bits — `00ff` where it carried `ffff`, which is what the reference records too
# (`TRAPV` record 1 reads `f6b54c` for the vector `86F6B54C`). The chip decoded the same address before
# and after (the System Control Unit masks the bus to 24 bits), so 8 751 322 instructions, 20 921 735 bus
# cycles, 30 284 013 digest words, 40 486.2 pops a frame and the desktop text first executed at 1 123 are
# `#138`'s row's exactly; `#150`'s first difference is batch 14 of 30 284 013 with the instant window
# unmoved. **Blessed on the owner's word of 2026-12-02**, asked with both shas and the parent's own boot.
# Re-blessed 2026-12-02 for `#147` (the port block decodes to Controllers), on `1e4b9d8`. A **load's
# answer** moved and nothing else: EmuTOS's `detect_dip_switches` probes `$FF9201` through
# `check_read_byte` (`roms/emutos-1.4/src/bios/machine.c:339`) and `setvalue_swi` reads `$FF9200`'s word
# (`:355`). The range used to answer **Sound's** flat register — `$00` at every address — which told the
# guest DIP bit 7 was off: it cleared `SND_8BIT` from the `_SND` cookie (`:445`) and named an **AJAX** FDC
# (`:491`). Corrected it answers the pulled-up idle `$FF` / the empty port, and the guest keeps 8-bit DMA
# sound and the WD1772. `instructions` **8 751 322 → 8 751 319**, `frames_to_desktop` 1 123, 20 921 735 bus
# cycles, 30 284 013 digest words and 40 486.2 pops a frame unchanged; the first difference is batch 55 559
# of 30 284 013 (instant ≈ 1 510 648), the `tst.b` after `check_read_byte($FF9201)` with Z set on the parent
# and N on the child. **Blessed on the owner's word of 2026-12-02** (*"bless"*, on #147, with both shas and
# the parent's own boot). `#149`'s wiring moves it again and owes its own ask.
#
# **Moved by `#149` on 2026-12-03, and blessed by the owner the same day** (*"bless the folds"*, 2026-12-03,
# asked with both shas and the parent's own boot on #149). The pair on the tip is
# **`6aa71a0e…` / `d3e853f3…`**, `frames_to_desktop` **787** (was 1 123), `instructions` **6 203 510** (8 751 319),
# 21 790 369 digest words (30 282 927), 14 730 748 bus cycles, 39 077.2 pops a frame — identical on the
# pre-rebase and the post-rebase tips. Two causes, both measured: the boot's own handshake meets a real ACIA
# (first divergence tick 6 531 176, frame 10, `_bcostat4+$4`, `d0` `$FFFFFF02 → $FFFFFF00` — the status byte's
# `TDRE`), and EmuTOS's clock read over the same link (`clock.c:985`'s `$1C`) answers where the stub's silence
# had cost two 2 s waits (`clock.o+$2f2`, frames 153–251 and 253–351 of the parent's boot) — which is the whole
# of the 336 frames the desktop moved.
# **Moved by `#157` on 2026-12-03, and blessed by the owner the same day** (*"bless the folds"*,
# 2026-12-03, asked with both shas, the parent's own boot and every count on #157). The pair on the tip is
# **`78e5823b…` / `040b1316…`**, and nothing else moved: `frames_to_desktop` **787**, `instructions`
# **6 203 510**, 21 790 369 digest words, 14 730 748 bus cycles and 39 077.2 pops a frame — all identical
# to the parent `eddd82e`. **One cause, measured**: the PSG became the YM2149, and EmuTOS shadows the
# port-A latch through the control address (`set_psg_porta`, `bios/floppy.c:1405-1420`: `PSG->control =
# PSG_PORT_A; old_a = PSG->control;`) — so at `$E05838`, whose nearest symbol in **this image's own**
# table (`etos256uk.sym`) is `floppy.o`+$C4, `d0` answers **`$0E → $87`**: the stub's stored select byte
# becomes R14's own content. The first differing record is batch 688 629 of 21 790 369 (instant 15 765 856,
# frame 24.6) and the SCU's per-wake chain first moves at frame 25 — one event, two instruments.
# **Moved by `#160` on 2026-12-05, and blessed by the owner the same day** (*"bless the folds"*, asked
# with both shas, the parent's own boot and every count on #160/#171). The pair on the tip is
# **`0eb8eb6f…` / `39b7a60b…`**. `run.stream` is **byte-identical** to the parent `a350fac`'s
# (`39b7a60b…`), and so is every count — `frames_to_desktop` 787, `instructions` 6 203 510,
# 14 730 748 bus cycles, 39 077.2 pops a frame — while the digest grows 21 790 369 words to
# **21 790 811** (+442). **One cause, measured**: the Sound chip commits its stereo block at the frame
# boundary now, and a wake that appends no record is one **empty** batch. The first differing batch is
# 24 635 (instant ≈ 640 040 — frame 0's end) and the child's fold there is the empty seed
# `cbf29ce484222325` against the parent's `d7312112…`; suppressing that one wake returns the parent's
# digest byte for byte (`27499fc1…` on the 300-frame boot), so the movement is the wake and nothing else.
# **This re-cut also carries `#158`'s step, which main had taken without one**: `d96821e9…` /
# `39b7a60b…`, the sound page's read answer at `$FF8921`, its blessing asked on #158 and never given —
# #170's record restates that pair for the tree #162 landed on. The constants below are therefore the
# third value, and both movements are named so that a later session can tell them apart. Filed, asked
# and closed as #171.
# **Moved by `#154`'s merge on 2026-12-06, and blessed by the owner the same day** — the second bless
# of that date, asked with both trees' boots. `#154`'s own tree (main `a350fac`) read
# `5d3f2ab4… / 781ad6cc…`, `main`'s carried `0eb8eb6f… / 39b7a60b…`, and the merged tree reads
# **`abaa6970… / 781ad6cc…`**: `run.stream` byte-identical to `#154`'s own, desktop executed 787,
# **6 203 508** instructions (main's 6 203 510, two fewer), 39 077.2 pops a frame — one cause, the
# boot's one illegal word (`0x7300`, EmuTOS's NatFeats probe) taking vector 4 now. `#81`'s session
# re-ran the boot on its own tree and reproduced the pair byte for byte.
# **Moved by `#173` on 2026-12-06, and blessed by the owner the same day** — asked with both trees' boots
# and the gate's stamp `runs/20261206T225032Z` ("bless #173"). The frame is
# the GSTMCU's vertical-sync period now: 313 lines = 641 024 ticks (20.032 ms, 49.92 Hz), where ADR 0001
# had chosen 640 000 (20.000 ms) for integral sample counts. Every frame-stamped instant moves, so both
# files move together — this is not the empty-batch signature of #160/#171. `main`'s tree before it
# (`998610ee… / e2b4fd2b…` — #177's pair, the tree this rebased onto; desktop 787, 6 203 508
# instructions, 14 730 751 bus cycles, 39 077.2 pops) against this one: **`6ab0d3ca… / 7e1efb50…`**,
# desktop executed **786**, **6 207 381** instructions (+3 873), **14 740 074** bus cycles (+9 323),
# 39 142.8 pops a frame (2.49 a bus cycle, unchanged — the guest's bill, not the emulator's). The
# one-frame desktop move is the frame's own: 787 × 20.000 ms and 786 × 20.032 ms are the same 15.74 s.
# The witness goldens moved with it, both re-blessed by the session with the summary quoted:
# `boot-scu-wakes.txt` 4 035 901 → 4 042 404 wakes over 100 frames (rung 1 `c1f0902d…`, rung 100
# `5d6f8bc2…`; the count was #173's, the top rung moved again when #177's fetch landed under it) and
# `boot-mfp-wakes.txt` 129 800 → 130 004 (the ladder first moved at frame 1); both scripted shas re-blessed.
# **The mono machine's own fold, blessed by the owner on 2026-12-08** (*"bless the folds"*, after #180
# landed the SM124's raster). A mono boot cannot share the colour pair: TOS reads `GPIP7` inverted from
# the reset frame, takes its own VESA-less high-res path, and the two rasters are different lengths
# (501 × 896 against 313 × 2 048), so every frame-stamped instant differs. Measured with both trees'
# boots, `boot --frames 1400 --monitor mono`, on the tree of `524fed0` (the border) and again on its
# rebase: **`bc8a5a3e… / 914d81a2…`**, desktop executed **776** (ten frames before colour: the high-res
# path is cheaper), **6 080 058** instructions against 6 207 381. The colour pair is unmoved by #180 —
# `6ab0d3ca… / 7e1efb50…`, desktop 786 — which is what the row beside this one still says.
# **Re-blessed 2026-12-08** for #182 ("bless the folds", the owner's word) — the boot's settle window
# now counts from the desktop's own paint instead of `_deskstart`, so every run is 241 frames longer and
# both pairs move by construction. **Nothing in the machine changed**: the CPU corpus is 317 500 / 317 500
# both columns over 127 files, `check-picture`/`check-video`/`check-blitter`/`check-view`/`check-palette`
# are the same rows, and `check-scu-trace`'s boot wake chain is unmoved.
#
# Why the window moved: `_deskstart` is the frame the AES hands the screen to the desktop app; the app then
# spends 241 frames in TOS's own floppy timeouts (three probes of `A:` for `EMUDESK.INF` at 1.2–1.5 s each
# on an empty drive — the NoDisk ruling, `design/disk-path.md` §5) before it draws. A window anchored on the
# hand-over ended at 936, 87 frames before the first glyph, which is the whole of #182. It now counts from
# the desktop's first `_evnt_multi` — paint finished, app waiting on the keyboard — and `run.state` carries
# that frame as `paint_frame`.
#
# Measured on the merged tree (Debug, this host), the parent being the tree before the merge:
#   colour  **5d3389ce… / 05ff0dc3…**, frames_run 1 177, desktop executed **786** (unmoved),
#           paint 1 027, 7 332 834 instructions (+1 125 453), 26 335 955 batches, 37 650.5 pops a frame
#           (2.49 a bus cycle, unchanged — the extra frames are the desktop's own idle start-up)
#   mono    **65a4ca59… / dc2c47a1…**, frames_run 1 163, desktop executed **776** (unmoved),
#           paint 1 013, 7 162 780 instructions, 30 768 637 batches, 40 302.8 pops a frame
# `frames_to_desktop` is the row that did *not* move, and the screen the boot now dumps is the desktop's
# face: `face_bar` 389 and `face_desktop` 1 307 against 0 and 72 before.
# **Re-blessed 2026-12-08** for #184 ("bless the fold", the owner's word) — `Sound` commits its block on
# the **raster's** frame instead of `Ticks.Frame`, so the instant the chip wakes at is the counter's.
# **The colour pair did not move**: `5d3389ce… / 05ff0dc3…`, desktop 786, 7 332 834 instructions,
# 17 815 297 bus cycles, 26 335 955 batches — the colour raster's frame *is* `Ticks.Frame`, so that
# machine's schedule is the one it always had. **The mono fold moved in its digest alone**:
# **`e0b21e33… / dc2c47a1…`**, `frames_run` 1 163, desktop executed **776** (unmoved), paint 1 013,
# **7 162 780** instructions and **17 658 603** bus cycles (both the parent's own), **30 767 709** batches
# against 30 768 637. The record stream is byte-identical — the block appends no record, so nothing the
# machine *says* moved, only when the chip is where — and the first differing batch is **92,169 of 30,768,637**,
# in the window `[2 820 696 .. 2 840 248)` against `[2 820 696 .. 2 840 224)`: the same instant, a batch
# boundary 24 ticks shorter, which is the 448 896-tick wake and not a guest event. The parent reproduces
# #182's bar exactly on this host (`65a4ca59… / dc2c47a1…`, 30 768 637 batches), so the difference is this
# landing's and nothing else.
# **Re-blessed 2026-12-09** for #165 ("bless the #165 folds", the owner's word) — the System Control Unit
# decodes `$FF8A00–$FF8A3F` to U101 instead of faulting, so TOS's detection succeeds and the AES draws
# with the blitter. **Both folds moved, and the stream with them** — where #184's only moved the digest,
# this changes the guest's own bus activity: one fewer bus fault (16 → 15), the bus-error frame not
# walked, and the blits that frame used to replace.
#   colour  **4c060260… / 59ceddae…**, frames_run 1 177, desktop executed **786** (unmoved), paint 1 027,
#           7 330 486 instructions (−2 348), 17 813 041 bus cycles (−2 256), 26 332 118 batches,
#           blitter **5 transfers / 400 accesses / 10 grants / 5 yields**, exceptions 11 470 → 11 476
#   mono    **b60344df… / b475e68b…**, frames_run 1 163, desktop executed **776** (unmoved), paint 1 013,
#           7 161 153 instructions (−1 627), 17 657 554 bus cycles, 30 766 081 batches, blitter 2 transfers
# The picture is the witness, and it is why this bless is safe: `boot --frame-out` on both sides gives
# 840 × 284, sha256 **`0caf2a5b…` on each — 0 of 238 560 pixels differ**. The AES's drawing *by U101* is
# the desktop the CPU drew, so the pair moved by a different route to the same frame.
# The witness golden moved too: `boot-scu-wakes.txt` 4 042 404 → **4 042 403** wakes, top rung
# `5d6f8bc2…` → **`97f24a82…`** (the ladder agreed to 1 frame and first moved at 3); the scripted shas
# did not move at all, and the one wake is the exception frame's bus write that no longer happens.
# Blessed **2026-12-11, on the owner's word**, asked with both pairs and every unchanged count (#205): the
# instruction file's bodies take the scripts' own block — the operand's read precedes the program fetch,
# which is the die's `pdcw1`/`pdcw2` shape, where `EaAddressAsync`+`ReadAtAsync` issued the fetch first.
# The pair moves because *where inside an instruction* an access sits is exactly what the record stream
# sees, and nothing that counts the work moved: `--clocks` byte-identical on 317 501 lines, `--reads`
# byte-identical on all 127 files (317 500 records), corpus 317 500 / 317 500 on both columns either way,
# G8 median −0.10 ms (child 7.31 / 7.14 / 6.96 against parent 7.11 / 7.12 / 7.21).
#   colour  **719611a3… / 17fb76c0…**, desktop executed **786** (unmoved), 37 646.5 pops a frame (unmoved),
#           26 332 117 batches (−1)
#   mono    **d24dd09b… / 01d7c9de…**, desktop executed **776** (unmoved), 40 301.3 pops a frame (unmoved),
#           30 766 062 batches (−19)
# The −1 and −19 batches are the reorder's own fingerprint: a batch is a delivery instant, and an access
# that moved within the instruction joins the instant before it. `pops a frame` identical on both sides is
# what says the guest did the same work, and the desktop frame — the frame each tree first executes the
# desktop text at — is unmoved in both tubes.
# Blessed **2026-12-11, on the owner's word** (#214): the IKBD takes `/RESET`. EmuTOS's own `RESET` at tick
# 1416 now reaches the part — the walk restarts there instead of keeping the power-on phase, and the boot
# state offers `$F1` into an ACIA that is still **unprogrammed** (`divisor 0`, measured), so the part drops
# it by `design/input-path.md` §5.6 rule 1. **Nothing the guest reads moved**: `run.stream` byte-identical
# in both tubes, `pops a frame` identical on both sides, the desktop frame unmoved, and `instructions`
# (7 330 486 / 7 161 153) and `bus cycles` (17 813 041 / 17 657 554) exactly the bar's own. The batches move
# by −1 830 (colour) and −1 057 (mono) — the walk's phase and one offered byte, not the guest's work.
#   colour  **a61f107a… / 17fb76c0…**, desktop executed **786** (unmoved), 37 646.5 pops a frame (unmoved),
#           26 330 287 batches (−1 830)
#   mono    **76952d36… / 01d7c9de…**, desktop executed **776** (unmoved), 40 301.3 pops a frame (unmoved),
#           30 765 005 batches (−1 057)
# The rows that carry the claim are `check-reset`'s four keyboard rows (13 → 17): the byte on the wire at the
# edge is lost and the same byte lands with no `RESET` in the program, the six BCD cells survive the edge, a
# byte written inside the hold lands, and the edge answers `$F1` with `$80`'s counter unmoved. A stream that
# stays byte-identical is also what a subscriber that never fired would produce; those rows are what says it
# fired. `design/emulator-limitations.md` §5.1's IKBD row carries the rulings (the receive side's clear is a
# date one character past the edge, the clock RAM kept, `$F1` as the warm greeting).
# Blessed **2026-12-12, on the owner's word** (#238, "bless the folds"): the IKBD's reset window is the boot
# timer now, 502 000 cycles (`ikbd.c:108`, `:617`, `:637-651`), instead of the one-character window this tree
# had inherited from §5.1. The greeting is the timer's own byte, so EmuTOS — which **waits** for `$F1` before it
# hands over — reaches the desktop three frames later, and the run's tail is a different phase of the machine:
# **both folds moved, and the stream with them**, unlike #214's digest-only movement.
#   colour  **a92b5f47… / 53ce4ce5…**, desktop executed **789** (+3), 37 648.3 pops a frame (+1.8),
#           26 427 560 batches (+97 273), 7 363 397 instructions (+32 911), 17 855 140 bus cycles (+42 099)
#   mono    **c53961fa… / 2f53134c…**, desktop executed **780** (+4), 40 332.3 pops a frame (+31.0),
#           30 882 100 batches (+117 095), 7 199 111 instructions (+37 958), 17 717 248 bus cycles (+59 694)
# What the movement is *not*: the window's silence is a refusal, not a delay (nothing queues and is replayed),
# and the cost is nil — at 2 400 frames this tree reads 7.47 ms a frame against the parent's 7.44. The rows that
# carry the claim are `check-controllers` 1/11/25/26/29 (the timer's instant, the break-then-greeting order, the
# latches on both sides of 62.75 ms, and a press inside the window refused and then reported as a make),
# `check-input-view`'s window row, and `check-reset`'s IKBD row. `design/emulator-limitations.md` §7's K4 row
# carries the ruling and §5.1's IKBD paragraph the reading.
# Blessed **2026-12-12, on the owner's word** (#291, "handle #291 in this session"): the `SNDCS` decode
# answers its eleven registers and faults on the rest of `$FF8900–$FF89FF`, so EmuTOS's Falcon probe
# (`check_read_byte($FF8941)`) bus-errors where it used to complete. `has_microwire` is 1, TOS runs
# `lmc1992_init`, and the mix leaves −80 dB — the guest's path changes with it, so **both folds moved**:
#   colour  **732cbf2f… / 3d590c59…**, desktop executed **789** (no move), 37 641.0 pops a frame (−7.3, which
#           is 0.02 %), 7 362 069 instructions (−1 328), 17 850 987 bus cycles (−4 153), and
#           **16 bus faults against the parent's 15** — the one fault is the Falcon probe
#   mono    **aae2d337… / 426f450d…**, desktop executed **780** (no move), 40 321.0 pops a frame (−11.3),
#           7 197 089 instructions (−2 022), 16 bus faults against the parent's 15
# Both parents were booted on this host the same morning (`e6333c9`, a detached worktree): the colour one
# reads the constants this block replaces, so the movement is this landing's alone. The witness rows are
# `check-ste-identity` (the two probes and every hole), `check-tone` (the BIOS opens the mixer; the disk
# writes no Microwire word) and `check-sound`'s 112, whose Microwire rows now speak TOS's word. Both trace
# chains moved with the stream and were re-blessed beside the pair: `boot-scu-wakes` 4 043 855 → 4 043 840
# wakes, `boot-mfp-wakes` 125 755 → 125 783 — a guest that takes an exception does different work, which is
# why these counts are not identical as a reorder's would be. `design/sound-path.md` §5.1/§7 carry the
# decode and the word's shape, `design/system-control-unit.md` the page's rule; the register's B8 (what a bus
# error does to a blit in flight) is a *master's* fault and is untouched by this one.
# Blessed **2026-12-13, on the owner's word** (#266): the empty drive's `WPRT`. EmuTOS's module comment is the
# rule — bit 6 high means "no diskette **or** write-protected" — and the model answered it from the tab alone, so
# an empty drive read `$04` and `flopvbl`'s latch could never set; `flop_mediach` answered MEDIANOCHANGE for
# ever, which is the desktop's "drive A is empty" after a mount. `Floppy.CommandStatus` now composes bit 6 from
# `Present`, and what the guest reads at boot moved with it — **both folds, in both tubes**, the guest's work
# unmoved to the digit.
#   colour  **1b8b3dc6… / c2da858b…**, desktop executed **789** (unmoved), 37 648.3 pops a frame (unmoved),
#           26 427 560 batches (unmoved), 30 disk commands (unmoved)
#   mono    **ef096f47… / 550459b7…**, desktop executed **780** (unmoved), 40 332.3 pops a frame (unmoved),
#           30 882 100 batches (unmoved), 7 199 111 instructions (unmoved), 17 717 248 bus cycles (unmoved)
# The witness golden moved too: `boot-scu-wakes.txt` 4 043 855 → **4 043 855** wakes — the count unmoved — top
# rung `ea296daa…` → **`a7288361…`** (the ladder agreed to 25 frames and first moved at 50). The chain records
# what the machine *answers*, so a corrected status byte is a moved rung with no instruction added.
# What the movement is *not*: not the guest's work (pops, batches, disk commands, instructions and bus cycles
# identical on both sides in both tubes), not the interrupt ladder (`check-mfp-trace` green), not the picture
# (the desktop frame is 789 / 780 on both sides). The rows that carry the claim are `check-drive`'s ladder
# (empty `$44`, disk `$04`, tab `$44` — measured red first) and `design/disk-drive-model.md` §5.3's chain.
# Blessed **2026-12-12, on the owner's word** (#238, "bless the folds"): the IKBD's reset window is the boot
# timer now, 502 000 cycles (`ikbd.c:108`, `:617`, `:637-651`), instead of the one-character window this tree
# had inherited from §5.1. The greeting is the timer's own byte, so EmuTOS — which **waits** for `$F1` before it
# hands over — reaches the desktop three frames later, and the run's tail is a different phase of the machine:
# **both folds moved, and the stream with them**, unlike #214's digest-only movement.
#   colour  **a92b5f47… / 53ce4ce5…**, desktop executed **789** (+3), 37 648.3 pops a frame (+1.8),
#           26 427 560 batches (+97 273), 7 363 397 instructions (+32 911), 17 855 140 bus cycles (+42 099)
#   mono    **c53961fa… / 2f53134c…**, desktop executed **780** (+4), 40 332.3 pops a frame (+31.0),
#           30 882 100 batches (+117 095), 7 199 111 instructions (+37 958), 17 717 248 bus cycles (+59 694)
# What the movement is *not*: the window's silence is a refusal, not a delay (nothing queues and is replayed),
# and the cost is nil — at 2 400 frames this tree reads 7.47 ms a frame against the parent's 7.44. The rows that
# carry the claim are `check-controllers` 1/11/25/26/29 (the timer's instant, the break-then-greeting order, the
# latches on both sides of 62.75 ms, and a press inside the window refused and then reported as a make),
# `check-input-view`'s window row, and `check-reset`'s IKBD row. `design/emulator-limitations.md` §7's K4 row
# carries the ruling and §5.1's IKBD paragraph the reading.
# **The re-bless of 2026-12-13 (#305/#306, the owner's word).** The drive's `MO` pin now rises on an empty
# drive and is dated nine nominal revolutions after the last `h = 0` command or the force interrupt that ended
# it (`Floppy.SpinUp`/`DropMotor`/`ForceInterrupt`), and the drive's own level is that pin ∧ `DS`. The pin is
# bus-visible — `Fdc.Status` bit 7 — so EmuTOS's `flopcmd` now picks `MOTORON_TIMEOUT` (1.5 s) where it used to
# pick `MOTOROFF_TIMEOUT` (3.0 s), and the guest's poll schedule, its instruction count and the frame the desktop
# arrives on all move with it:
#
#   colour  **6619156c… / c1df1cda…**, desktop executed **864** (857, sampled 869), **38 152.6** pops a frame
#   mono    **c671fda0… / 715f81fa…**, desktop executed **929**, 8 377 923 instructions, **41 215.8** pops
#
# **Blessed 2026-12-14, on the owner's word** (*"i tested your fix and it works like a charm ! bless the folds"*)
# for #330: the System Control Unit's Blitter window now selects the byte lane a byte load asked for before the
# CPU receives it in the low lane (`b17cd9c`, the fix for `tas $FF8A3C` reading `$FF8A3D`'s SKEW byte). It is
# guest-visible: the guest now **waits on BUSY** (EmuTOS's blitter wait loop) instead of racing past it after any
# FXSR blit, so its poll schedule and instruction count moved:
#   colour  **e61178aa… / 9801f85c…**, desktop executed **864**, **38 154.8** pops a frame
#   mono    **4e1e8334… / 088a7622…**, desktop executed **929**, **41 216.5** pops
# The old bar was `6619156c… / c1df1cda…`, 864, 38 152.6 / `c671fda0… / 715f81fa…`, 929, 41 215.8 (#305/#306).
# The rows that hold the new behaviour: `check-blitter`'s guest path (`move.b $FF8A3C` → `$0005`, red `$0085`
# before) and its chip-level `tas $FF8A3C` row beside it.
# **Blessed 2026-12-15, on the owner's word** (*"then bless the folds"*) for **#340**, the bus-cycle
# lane sweep. The SCU now maps the 68000's byte/word cycles onto the chips' byte lanes the way the
# oracles do (`design/system-control-unit.md` §18): an even-address byte takes its read mux's high
# half, a word cycle spans two byte lanes (`LaneByte`/Shifter pairs/PSG/ACIA), the MFP even byte
# faults only on a byte access, and `$FF8207/$FF8209` are routed on the bus. The guest-visible move
# is exactly **two word reads of `$FF8006`** in EmuTOS's early boot: `$00FF` (the old catch-all's
# byte-normalised answer, high lane zero) becomes `$FFFF` (both no-read-net holes, idle image `$FF`,
# Hatari STE's `IoMem_VoidRead` pair). `run.digest` and `run.stream` differ in only those two
# records; instructions, bus cycles, `pops_per_frame` and the desktop frames are identical:
#   colour  **6ab59f69… / ba2b2d98…**, desktop executed **864**, **38 154.8** pops a frame
#   mono    **a7714bb5… / 1fd9b6fd…**, desktop executed **929**, **41 216.5** pops
# The old bar (parent `b43f5fd`) was `e61178aa… / 9801f85c…`, 864, 38 154.8 / `4e1e8334… / 088a7622…`,
# 929, 41 216.5 (#330's bless). The rows that hold the new behaviour: `check-io-widths` (24 assertions,
# 9 named divergences; 12 FAILs on the parent), plus the witness's `scu-scripted.trace.gz` and
# `boot-scu-wakes` re-blessed through `check-scu-trace --re-bless`.
# **Blessed 2026-12-16, on the owner's word** (*"bless the folds and push"*) for **#370–#377**, the
# sound subsystem as the CPU sees it. The corrected PSG/DMA/Microwire/page answers EmuTOS samples during
# boot move the pair while every work count is identical: desktop executed 864 / 929, 7 959 723 / 8 378 085
# instructions, 19 271 354 / 20 515 451 bus cycles, 38 154.8 / 41 216.5 pops a frame, 28 451 192 / 35 538 342
# batches (parent `0bfdb56`, same host). Both wake chains were re-blessed (wake counts identical —
# 4 043 840 SCU, 125 783 MFP; ladders agree to 6 frames, first move at 12). Record:
# `docs/handoffs/the-st-370-after-sound-cpu-fixes.md`.
#   colour  **04b9ca02… / ac7c9a06…**, desktop executed **864**, **38 154.8** pops a frame
#   mono    **57ae3ca4… / 5ad06e5a…**, desktop executed **929**, **41 216.5** pops
# The old bar was `6ab59f69… / ba2b2d98…`, 864 / `a7714bb5… / 1fd9b6fd…`, 929 (#340's bless).
# **Blessed 2026-12-17, on the owner's word** (*"bless the folds"*) for **#395–#402**, the disk/FDC
# subsystem as the CPU sees it, re-measured after the merge onto main `2ceb7ce7` with #362–#369 MFP
# and #409 multiple-sector already landed. The corrected step rates (6/12/2/3 ms), 15 ms settle,
# Type I `u` bit and direction latch, Read Track, Read Address, Write Track, `$D4` and STX marks move
# the guest's floppy polling during boot (parent `2ceb7ce7`, same host: colour `425fd60b… /
# 30d278a4…`, desktop 938; mono `de944c24… / d898259c…`, desktop 929):
#   colour  **2fb604f8… / b6453e96…**, desktop executed **864**, 7 959 878 instructions,
#           19 270 599 bus cycles, 38 153.9 pops a frame, 28 441 378 batches
#   mono    **7e7f3c05… / acf5647a…**, desktop executed **929**, 8 381 896 instructions,
#           20 526 873 bus cycles, 41 234.3 pops a frame, 35 548 757 batches
# The old bar was `36310911… / 55ae2d10…`, 864 / `88a9ee04… / a629e487…`, 930 (#395–#402's first
# bless on the pre-merge lineage). The boot wake chains were re-blessed on the merged tree: SCU
# 4 043 773 → 4 044 275, MFP 125 781 → 125 772, ladders agree to 25 frames, first move at 50. The rows
# that hold the new behaviour: `tools/disk-fdc-audit` at PASS 87 / ORACLE-DIFF 8 / BUG 0, `check-fdc`,
# `check-disk`, `check-write`, `check-drive`, `check-stx`, `check-loader` and `check-drive-sound`.
# **Blessed 2026-12-18 for #378–#385**, the controllers subsystem as the CPU sees it (ACIA divisor
# pacing, one-bit TDRE and TDR overwrite, IKBD status family, guards, pause, BCD clock rollover,
# memory-load parser and zero threshold). Re-measured on the rebased tree against parent `9d23adf2`
# on the same host (parent: colour `2fb604f8… / b6453e96…`, desktop 864; mono `7e7f3c05… /
# acf5647a…`, desktop 929):
#   colour  **a5bf8950… / 9a8fc8a2…**, desktop executed **864**, 7 957 096 instructions,
#           19 266 884 bus cycles, 38 148.2 pops a frame, 28 439 376 batches
#   mono    **1471fd89… / fdef0320…**, desktop executed **929**, 8 374 500 instructions,
#           20 509 504 bus cycles, 41 233.4 pops a frame, 35 522 623 batches
# The old bar was `2fb604f8… / b6453e96…`, 864 / `7e7f3c05… / acf5647a…`, 929 (#395–#402's merged
# bless). Wake chains re-blessed on the same tree: SCU 4 044 275 → 4 044 123, MFP 125 772 → 125 839,
# ladders agree to 6 frames, first move at 12. The rows that hold the new behaviour:
# `check-controllers-cpu` at 89 assertions / 22 notes, `check-controllers`, `check-acia`,
# `check-io-widths`, `check-io-polls` and `check-input-view`. That pair was the bar on `origin/main`
# `e7c1d637` and is kept here as the old bar the #408 re-measure below replaces.
# **Blessed 2026-12-18, on the owner's word** (*"bless the folds"* and, for the wake chains,
# *"bless the wake chains too"*) for **#403 → #404–#408**, the beam raster, **re-measured on the
# #378–#408 merged tree** (`origin/main` `e7c1d637`, the controllers bless a5bf8950… / 9a8fc8a2…
# and 1471fd89… / fdef0320… carried into the merge; the merge moved the mono fold's desktop one
# frame, 930 → 929, and the colour work counts slightly, 38 571.1 → 38 572.2 pops). The screen is the tube's committed face (1024 × 758 colour, 896 × 555 mono), the field's
# line count emerges from the live GSTMCU tests (313 × 2 048 at 50 Hz, 263 × 2 032 at 60 Hz,
# 501 × 896 high res), the vertical compares run at cycle 502 of the line, and the Shifter reads DE
# from the wire log and paints per pixel at its own tick (record: `docs/handoffs/the-st-beam-raster.md`,
# LANDED note):
#   colour  **6b42ff6e… / 859b4816…**, desktop executed **939**, 38 572.2 pops a frame,
#           8 547 419 instructions, 20 665 639 bus cycles, 5 322 945 groups, 37 159 878 batches
#   mono    **bba91c42… / 1bcfebfc…**, desktop executed **929**, 41 207.8 pops a frame,
#           8 374 555 instructions, 20 509 781 bus cycles, 7 511 510 groups, 44 486 780 batches
# Both folds reproduced byte-identically on a second 1400-frame boot of the merged tree (colour),
# and the boot wake chains were re-blessed on the same tree: SCU 4 044 123 → 4 572 731 wakes, MFP
# 125 839 → 126 529, ladders agree to 0 frames, first move at 1; scu-scripted 15 116 → 29 842
# lines, mfp-scripted 4 977 → 5 223 lines (sha256 of the content 8b1fabdb… / 7cc4be79…).
# The old bar was `a5bf8950… / 9a8fc8a2…`, 864 / `1471fd89… / fdef0320…`, 929 (#378–#385's
# controllers bless on `e7c1d637`). The beam-raster pair blessed on the #395–#402 merged tree
# (`origin/main` 9d23adf2) was `a4b32e65… / 3b2f617f…`, 939 / `7e165e61… / 2f9aa99e…`, 930; the
# pre-merge pair (owner's "ok, so bless the folds" on the 26afa2a1-based tree) was
# `df54afbe… / 610ebd34…`, 939 / `ebba0230… / e8924c2a…`, 930.
# **Blessed 2026-12-20, on the owner's word** (*"bless the folds"*, asked with the two trace
# chains named beside them) for **#452**, the timer-B heavy path's bus cycle: the System Control
# Unit's answer is one full bus cycle past the assertion on the external-slot grid (was: rounded to
# the window plus a slot, 8 clocks a bus cycle). The guest's boot sees the corrected bus timing
# and the work counts move with the fix. Measured on the merged tree (`origin/main` `419e3717`,
# parent built in a worktree; the parent reads the constants this block replaces — colour
# `6b42ff6e… / 859b4816…`, desktop 939, 38 572.2 pops; mono `bba91c42… / 1bcfebfc…`, desktop 929,
# 41 207.8 pops):
#   colour  **654642d0… / 7288a4c4…**, desktop executed **1124**, 66 450.5 pops a frame,
#           16 623 189 instructions, 39 344 649 bus cycles, 7 003 interrupts, 16 bus faults
#   mono    **309aa22f… / 3ce6c8c7…**, desktop executed **894**, 64 862.5 pops a frame,
#           13 529 167 instructions, 32 563 117 bus cycles, 6 736 interrupts, 16 bus faults
# The desktop executes later in colour and earlier in mono because EmuTOS's floppy probe waits out
# 1.5 s (MOTORON) / 3 s (MOTOROFF) `_timeout_gpip` timeouts whose count follows the MOTORON bit
# `flopvbl` latches every 8th VBL; the guest's schedule inside the frame moved with the bus and one
# attempt's sampled bit flipped. The last probe timeout ends at frame 1304 (colour).
# Wake chains re-blessed on the same tree: SCU 4 572 731 → 7 179 095 wakes, MFP 126 529 → 211 784,
# ladders agree to 0 frames and first move at frame 1 (`boot-scu-wakes.txt` 091fded2… → 31dc978f…,
# `boot-mfp-wakes.txt` eff4b11a… → d74cbf07…).
# The old bar was `6b42ff6e… / 859b4816…`, 939 / `bba91c42… / 1bcfebfc…`, 929 (#403–#408's
# beam-raster bless on `e7c1d637`).
# **Blessed 2026-12-20, on the owner's word** (*"ok, bless the folds, add +0.5 to the G8 budget"*)
# for **#467**, the shared `MD` wire read by sequence and the answer on the CPU clock's 4-tick
# grid: `AckStrobe` answers an assertion on that grid 16 ticks (4 clocks) later whichever slot of
# the window it stood in (was: snapped to the external slot, 6 clocks from phase 0). The guest's
# schedule inside a field moves with the corrected clocks and the work counts move with it.
# Measured on the branch rebased onto `dca5b66f` (`60093372`, parent `8f2a93fd` built in a
# worktree; `src/TheST.Machine` byte-identical between the two, tree hash `5115bcdf…`; the parent
# reads the constants this block replaces — colour `654642d0… / 7288a4c4…`, desktop 1124, 66 450.5
# pops; mono `309aa22f… / 3ce6c8c7…`, desktop 894, 64 862.5 pops):
#   colour  **90dd15a9… / d9c67e7d…**, desktop executed **1121** (1119, sampled 1122),
#           68 221.3 pops a frame, 17 097 140 instructions, 40 467 379 bus cycles, 7 003
#           interrupts, 16 bus faults, 58 631 007 batches
#   mono    **f51dbedf… / fd8dcfd0…**, desktop executed **891**, 66 575.3 pops a frame,
#           13 894 488 instructions, 33 414 352 bus cycles, 6 716 interrupts, 16 bus faults,
#           53 357 076 batches
# Wake chains re-blessed on the same tree: SCU 7 179 095 → 7 134 899 wakes, MFP 211 784 → 218 858,
# ladders agree to 0 frames and first move at frame 1 (`boot-scu-wakes.txt` 31dc978f… → 404ac1b1…,
# `boot-mfp-wakes.txt` d74cbf07… → 166b6399…); scripted traces re-cut 29 842 → 29 804 lines and
# 5 223 → 5 225 lines (`--scripted-only --re-bless`, sha256 8b1fabdb… → 1a9f8e70…, 7cc4be79… →
# 4a096172…).
# **Blessed 2026-12-23, on the owner's word** (*"ok bless the folds, merge and push everything"*)
# for **#451**, the PSG register-file anchor: `Channels.PsgRegisters` (0x4B) carries one record per
# accepted data-port write (`Sound.Register` — register in bits 11–8, byte in 7–0, mask 0xFFFF;
# select and ignored writes append nothing; `PsgEnvelope` 0x4C is the arithmetic exception like
# `TimerD`). The folded record moves the pair while every work count is identical to the parent to
# the digit: one internal-channel record per write, no wake, no subscriber, no guest read.
# Measured on the merged tree `9f78e674` (branch `450-451-sound-records` merged with `origin/main`
# `a8c5f31e` — the #479/#485–#487/#492/#516/#517 landings above `664e40a0`; parent `a8c5f31e` built
# in a worktree — the parent reads the constants this block replaces — colour `90dd15a9… /
# d9c67e7d…`, desktop 1121, 68 221.3 pops; mono `f51dbedf… / fd8dcfd0…`, desktop 891, 66 575.3 pops):
#   colour  **ec6d726f… / 09ac2451…**, desktop executed **1121**, 68 221.3 pops a frame,
#           17 097 140 instructions, 40 467 379 bus cycles, 58 631 007 batches
#   mono    **7e4061c2… / e1657716…**, desktop executed **891**, 66 575.3 pops a frame,
#           13 894 488 instructions, 33 414 352 bus cycles, 53 357 076 batches
# Wake chains re-blessed on the same tree: SCU 7 134 899 wakes (hash `404ac1b1…` → `5fe5d73d…`),
# MFP 218 858 wakes (hash `166b6399…` → `09cd4d0d…`) — the wake counts identical to the parent's,
# the hashes moved by the first PSG writes in frames 6–12; scripted legs unchanged.
# **Blessed 2026-12-24, on the owner's word** (*"bless the folds, merge, push, close"*) for **#538**,
# the STE video timings aligned on Hatari: VSYNC raised at the field's second reload (line 310/260,
# cycle 60), its fall written at the wrap, VBLANK spanning the wrap (released line 25/16), the hscroll
# latch held to the next line when written after `DE` opened. Measured on `9da1afc3` (parent
# `origin/main`):
#   colour  **6c132185… / d059c301…**, desktop executed **1121**, 68 251.7 pops a frame,
#           17 103 054 instructions, 40 487 532 bus cycles, 58 633 304 batches
#   mono    **3e21ad1b… / 7bceed69…**, desktop executed **1191**, 73 460.1 pops a frame,
#           17 802 497 instructions, 42 175 417 bus cycles, 65 017 118 batches
# Both the digest and the stream moved (the VSYNC write instants are recorded); wake chains
# re-blessed on the same tree: SCU 7 134 840 wakes (`390c8933…` → `47433e34…`), MFP 218 905 wakes
# (`19b6a583…` → `3837fd09…`); scripted traces re-cut 29 807 lines (`5aa8fec7…` → `ceb186d6…`) and
# 5 225 lines (`90833001…` → `53565343…`, reason only).
# **Blessed 2026-12-26, on the owner's word** (*"bless, merge, and handle #528 here"*) for **#527**,
# `Colour60`'s line is 2 032 ticks (`Line60Clocks * CycleClockTicks`, was `60 * 4 + Ticks.Line`
# = 2 288) against the 508-clock line the SCU wraps (`Raster.cs:553`): Sound's block turnover wake
# is dated at the field's wrap instead of 67 328 ticks past it. Measured on `6820baa3` (parent
# `1e98a4d0`), re-booted fresh on the merged tree `159b7366` on each tube:
#   colour  **fde44afc… / d059c301…**, desktop executed **1121**, 68 251.7 pops a frame,
#           17 103 054 instructions, 40 487 532 bus cycles, 58 633 305 batches (+1)
#   mono    **be3e0e58… / 7bceed69…**, desktop executed **1191**, 73 460.1 pops a frame,
#           17 802 497 instructions, 42 175 417 bus cycles, 65 016 066 batches (−1 052)
# The digest alone moved in both tubes — the streams, desktops, pops, instructions and bus cycles
# are identical to #538's, because the moved date appends no record. Both wake chains unmoved
# (SCU golden `ceb186d6…`, 29 422 wakes; MFP `53565343…`, 4 840 wakes).
# **Blessed 2026-12-26, on the owner's word** (*"bless #528"*) for **#528**,
# `Sound.MicrowireLog`'s own slot 0x55 (`Channels.BlitterCommand` keeps 0x44; the two shared one
# `Engine` internal log by id). One boot Microwire record — EmuTOS's `dmasound_init` →
# `lmc1992_init` volume command through `$FF8922`, frames 6–12 — carries 0x55 instead of 0x44,
# and the channel id is folded into both digest and stream, so BOTH moved on both tubes; the
# desktops, instructions, bus cycles and batches are identical and pops fell 0.2 / 0.1 (the
# shared log's spurious cross-channel wake is gone). Measured on `179b1910`, re-booted fresh on
# the merged tree `c121171b` on each tube:
#   colour  **82335cea… / 8c4f675e…**, desktop executed **1121**, 68 251.5 pops a frame,
#           17 103 054 instructions, 40 487 532 bus cycles, 58 633 305 batches
#   mono    **12c25539… / 7ab87ff8…**, desktop executed **1191**, 73 460.0 pops a frame,
#           17 802 497 instructions, 42 175 417 bus cycles, 65 016 066 batches
# The SCU boot wake chain was re-blessed on the branch (hash `47433e34…` → `db10fffa…`,
# 7 134 840 wakes identical, first moves at frame 12); scripted leg and MFP chain unmoved.
# **Blessed 2027-01-01, on the owner's word** (*"bless the pair and merge"*) for **#738**,
# Timer D a live counter gated on source 4's enable (`IERB` bit 4): `TDDR` reads the live
# down-counter at the DS edge; while disabled its rollovers are closed-form arithmetic at the
# accesses that see them (no wake, anchor or pending: `SetPending`'s enable gate); while enabled
# `ExpireTimerD` sets source 4 / vector `$44`, anchors `Channels.TimerD` and re-arms from `TDDR`.
# Both folds moved by the **guest's own 167 Timer D interrupts** (EmuTOS 1.4 briefly enables
# source 4 in its early init, frames ~12), not by the disabled timer's arithmetic — the guest
# counters moved the same way in the always-armed first build; measured on `e6a126b2`:
#   colour  **b89e6db9… / 07382306…**, desktop executed **1121**, 68 249.9 pops a frame,
#           17 100 107 instructions, 40 486 928 bus cycles, 58 630 683 batches
#   mono    **6683cf56… / 9be8d6ec…**, desktop executed **1191**, 73 449.0 pops a frame,
#           17 796 652 instructions, 42 168 815 bus cycles, 65 010 742 batches
# Trace boot chains re-blessed on the branch: MFP `3837fd09…` → `32cb303e…` (219 062 wakes) and
# SCU `db10fffa…` → `912f83e3…` (7 135 545 wakes); scripted legs unmoved. Gate `validate.sh` on
# `e6a126b2`: PASS, 4 256 ok / 0 FAIL, G8 7.79 ms (runs/20270101T210838Z).
EXPECT_DIGEST=b89e6db9
EXPECT_STREAM=07382306
EXPECT_DESKTOP=1121
# The mono fold's bar: the SM124 tube, `boot --monitor mono`. Same shape, its own numbers.
EXPECT_MONO_DIGEST=6683cf56
EXPECT_MONO_STREAM=9be8d6ec
EXPECT_MONO_DESKTOP=1191
G8_SLACK=0.6
# The owner's word of 2026-12-18, on #408 ("ok, take the G8 ruling with these numbers"): the delta
# allowance on the desktop window is 0.6 ms for this landing. The beam-raster's tick-accurate tube
# paints per 32 MHz tick rather than per planned chunk, and its emission measured parent + 0.57 ms
# on the desktop window (probe, Release, 3x120-frame min CPU: child 4.57-4.70 against parent
# 4.00-4.03) after six emitter variants and a counter probe; the 3 800 block releases, 4 616
# advance entries and ~64 000 cell stores a frame are the scalar floor. The budget is 11.00 ms
# (the owner's word of 2026-12-20 below); the rule's shape is unchanged: within this slack of the
# parent's own median and never above the budget.
# The owner's word of 2026-12-09, on #87: "raise the G8 bar to 7 ms". That #87's run read 6.89 ms with its
# parent at 6.79 — both sides over the 6.68 the rule had held since 2026-12-05 (3 x realtime, #173's
# 20.032 ms frame) — and the sibling harnesses on this host put every side a few tenths above the quiet
# reading. The rule stays: the child's median desktop frame is within G8_SLACK of its parent's and never
# above this. The machine read 5.3–5.6 ms median on a quiet host before #168/#169's async campaign; 6.66
# while the frame was ADR 0001's 20.000, 6.68 since #173's 20.032.
G8_BUDGET=11.50
# The owner's word of 2026-12-20, on #467: "add +0.5 to the G8 budget" (11.00 → 11.50, asked with
# the quiet series beside it). The 4-clock answer grid makes the guest execute more per field —
# 68 221.3 pops a frame against the parent's 66 450.5 (+2.7 %; mono 64 862.5 → 66 575.3) — and the
# work is real, not a host regression. Three interleaved Release pairs (`boot --frames 1400`,
# parent `dca5b66f` in a worktree with this tree's harness, stamp runs/20261220T210109Z/shape):
#   whole run        parent 12.48 / 10.85 / 10.73 ms   child 11.31 / 11.31 / 11.36 ms (median 11.31,
#                    delta median +0.46; pair 1's parent is a first-run outlier)
#   desktop window   parent 10.64 /  9.82 /  9.82 ms   child  9.95 / 10.15 / 10.19 ms (275 vs 278
#                    frames a side; the delta row reports and waives itself — the desktop frame moved)
# The bar is 11.50 ms: 0.19 above the child's median, the owner's own "+0.5" on the 11.00 bar that
# was 0.25 above the #452 median.
# The owner's word of 2026-12-20, on #452: "re-measure G8 on the quiet host, and re-cut the
# budget according to the measure". The bus-cycle correction (#452) makes the guest execute more
# records per frame — 66 450.5 pops a frame against the parent's 38 572.2 (+72 %) — and the work
# is real, not a host regression. Measured on the quiet host in three interleaved Release pairs
# (`boot --frames 1400`, the parent at `419e3717` in a worktree with this tree's harness):
#   whole run        parent 7.23 / 7.05 / 7.09 ms   child 10.95 / 10.75 / 10.74 ms (median 10.75)
#   desktop window   parent 6.60 / 6.35 / 6.39 ms   child 10.11 /  9.74 /  9.79 ms
# The bar is 11.00 ms: 0.25 above the child's median, the shape of the 2026-12-18 ruling (median
# ~7.4 read, bar 7.5). The delta row reports and waives itself here: the desktop windows differ
# (390 vs 275 frames a side, because the boot's desktop frame moved) and the workload moved.
# The owner's word of 2026-12-18, on #408: "increase the G8 budget to 7.5 ms (the cost of the accurate
# per pixel screen rendering). ok with the new desktop frame, result of improvement work in other
# parallel sessions." The beam-raster's tick-accurate tube reads ~7.4 ms median frame on this host
# (parent 6.5-6.9); 7.5 ms is the bar for that cost (was 7.00 since 2026-12-09).
# The freeze test's mode: `audit` while the surface is still the pre-#85 one (a divergence list is
# reported and the row passes), `freeze` once #85 lands — and the commit that makes the surface ADR
# 0015 §1's flips this word, so a later rename can never pass as "mid-conversion". Flipped 2026-11-26:
# the surface is the manual's, 0 divergences.
SURFACE_MODE=freeze
G8_FRAMES=1400
FOLD_FRAMES=1400

usage() {
    echo "usage: scripts/cpu-shape-check.sh <parent-commit>" >&2
    echo "       the parent is graded against the working tree; e.g. \`git rev-parse HEAD~1\`" >&2
    exit 2
}

[ $# -ge 1 ] || usage
parent_ref=$1
parent_sha=$(git rev-parse --verify "$parent_ref^{commit}" 2>/dev/null) || {
    echo "cpu-shape-check: no such commit '$parent_ref'" >&2
    exit 2
}
parent_short=$(git rev-parse --short "$parent_sha")
child_short=$(git rev-parse --short HEAD)
if [ -n "$(git status --porcelain --untracked-files=no)" ]; then
    tree_state="working tree dirty — the numbers are not a commit's"
else
    # untracked files do not make a tree dirty for this purpose: every campaign worktree carries
    # `research/vendor` (a symlink the brief tells a session to create and never commit), so
    # `git status --porcelain` branded every stamp "dirty" including runs of an untouched commit.
    # What decides whether "these numbers are a commit's" is the *tracked* tree.
    tree_state="working tree clean"
fi

stamp=$(date -u +%Y%m%dT%H%M%SZ)
# absolute: every boot runs from its own tree's root, and an --out relative to the cwd would
# land inside the parent's worktree
out="$root/runs/$stamp/shape"
mkdir -p "$out" || exit 1

fail=0
fail_note=""

step() { printf '\n== %s\n' "$*"; }
ok()   { printf '   ok    %s\n' "$*"; }
bad()  { printf '   FAIL  %s\n' "$*"; fail=1; note "$*"; }
skip() { printf '   skip  %s\n' "$*"; }
note() { fail_note="${fail_note}    · $*
"; }

# ---- environment (the build host has no ICU) ------------------------------------------------
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1
if ! command -v dotnet >/dev/null 2>&1; then
    for candidate in /opt/data/.dotnet /opt/data/dotnet "$HOME/dotnet" /usr/share/dotnet; do
        if [ -x "$candidate/dotnet" ]; then PATH="$candidate:$PATH"; break; fi
    done
fi
if ! command -v dotnet >/dev/null 2>&1; then
    echo "cpu-shape-check: no dotnet on PATH" >&2
    exit 1
fi
export DOTNET_ROOT="${DOTNET_ROOT:-$(dirname "$(command -v dotnet)")}"
export PATH="$DOTNET_ROOT:$PATH"

echo "The ST — the core's shape check (#84)"
echo "  child  $child_short  ($tree_state)"
echo "  parent $parent_short ($parent_sha)"
echo "  runs   $out"

# A harness of one tree, run from that tree's root (the traps: ROM/data paths are cwd-relative).
harness_in() {
    local tree=$1 config=$2
    shift 2
    ( cd "$tree" && "./tools/validation-harness/bin/$config/net11.0/validation-harness" "$@" )
}

state_of() {
    local file=$1 key=$2
    [ -f "$file" ] || return 1
    grep -E "^$key=" "$file" | head -1 | cut -d= -f2-
}

# 317,500 → 317500 ; a blank stays blank.
count() { printf '%s' "$1" | tr -d ' ,' ; }
# 317500 → "317 500" for the table (the corpus's own figure, grouping the thousands by threes).
spaced() {
    local v=$1 rest=""
    while [ ${#v} -gt 3 ]; do rest=" ${v: -3}$rest"; v=${v:0:${#v}-3}; done
    printf '%s%s' "$v" "$rest"
}

# ============================================================================================
# build — the child (Debug for the corpus and the folds, Release for G8) and the parent (Release,
# in a worktree, for the A/B). A failed Release build is G8's verdict, not a number to explain away.
# ============================================================================================
step "build — child Debug + Release, parent Release ($parent_short in a worktree)"
build_child_debug=1
build_child_release=1
if dotnet build TheST.sln -c Debug >"$out/build-Debug.log" 2>&1; then
    build_child_debug=0
    ok "child Debug: $(grep -oE '[0-9]+ Warning\(s\)' "$out/build-Debug.log" | tail -1), $(grep -oE '[0-9]+ Error\(s\)' "$out/build-Debug.log" | tail -1)"
else
    bad "child Debug build failed — see $out/build-Debug.log"
fi
if dotnet build TheST.sln -c Release >"$out/build-Release.log" 2>&1; then
    build_child_release=0
    ok "child Release: $(grep -oE '[0-9]+ Warning\(s\)' "$out/build-Release.log" | tail -1), $(grep -oE '[0-9]+ Error\(s\)' "$out/build-Release.log" | tail -1)"
else
    bad "child Release build failed — see $out/build-Release.log (G8 has no binary of its own)"
fi

parent_tree="$out/parent-tree"
rm -rf "$parent_tree"
build_parent_release=1
if git worktree add --detach --quiet "$parent_tree" "$parent_sha" >"$out/parent-worktree.log" 2>&1; then
    # The instrument is the bar's, not the commit's. When the landing changes the harness itself — a row's
    # definition, a field the gate reads, the desktop rule a run's settle window keys on — the parent built
    # from its own commit is measured with the *old* instrument, and G8 then reads "frame_n differs" and
    # grades nothing. Copy the child's harness sources over the parent's (the machine under test stays the
    # parent's: the harness only references it) and build that.
    if ! diff -rq --exclude=bin --exclude=obj "$root/tools/validation-harness" "$parent_tree/tools/validation-harness" >/dev/null 2>&1; then
        cp -a "$root/tools/validation-harness/"*.cs "$root/tools/validation-harness/"*.csproj "$parent_tree/tools/validation-harness/"
        rm -rf "$parent_tree/tools/validation-harness/bin" "$parent_tree/tools/validation-harness/obj"
        copied_harness=1
        ok "parent harness: the child's, so both sides of G8 are one instrument"
    fi
    if ( cd "$parent_tree" && dotnet build TheST.sln -c Release >"$out/parent-build-Release.log" 2>&1 ); then
        build_parent_release=0
        ok "parent Release: built"
    elif [ -n "${copied_harness:-}" ]; then
        # The child's instrument names a member the parent's machine does not have (a row this landing
        # added). Then the two sides cannot share one instrument, and the parent's own is the only one
        # that compiles against it — G8 measures the same *machine*, which is what the bar is about.
        # **A landing that ADDS a harness source file leaves it untracked in the parent tree**, and
        # `git checkout --` restores the tracked files without removing it: the copied row still fails to
        # compile against the parent's machine and the fallback dies in the same place. Clean the
        # directory to the commit's own files first.
        git -C "$parent_tree" checkout -- tools/validation-harness
        git -C "$parent_tree" clean -fdq tools/validation-harness
        rm -rf "$parent_tree/tools/validation-harness/bin" "$parent_tree/tools/validation-harness/obj"
        if ( cd "$parent_tree" && dotnet build TheST.sln -c Release >"$out/parent-build-Release.log" 2>&1 ); then
            build_parent_release=0
            ok "parent Release: built with the parent's own harness (the child's names a member it lacks)"
        else
            bad "parent Release build failed — see $out/parent-build-Release.log (G8 cannot be subtacted from nothing)"
        fi
    else
        bad "parent Release build failed — see $out/parent-build-Release.log (G8 cannot be subtacted from nothing)"
    fi
else
    bad "git worktree add failed — see $out/parent-worktree.log"
fi
cleanup() {
    if [ -d "$parent_tree" ]; then
        git worktree remove --force "$parent_tree" >/dev/null 2>&1 || rm -rf "$parent_tree"
        git worktree prune >/dev/null 2>&1 || true
    fi
}
trap cleanup EXIT

# ============================================================================================
# 1. the corpus, both columns
# ============================================================================================
# The corpus directories are git-ignored, so they are named absolutely: a worktree does not carry
# them, and the parent's run must grade the same bytes the child's does.
mame_dir="$root/tests/680x0/mame"

corpus_summary() {
    # "cpu-tests: 317,500 / 317,500 passed, 0 failed" and the two column lines → tab-separated
    awk '
        /^cpu-tests: / {
            for (i = 1; i <= NF; i++) if ($i == "/") { passed = $(i-1); total = $(i+1) }
            sub(/,/, "", passed); sub(/,/, "", total)
        }
        /^  exact-clock tests/ { exact = $3; sub(/,/, "", exact) }
        /^  opcode files/      { files = $NF }
        END { printf "%s\t%s\t%s\t%s\n", passed, total, exact, files }
    ' "$1"
}

step "corpus — MAME (the gate), both columns: 317 500 state and exact-clock"
mame_measured="not run"
mame_verdict=FAIL
if [ "$build_child_debug" -eq 0 ] && [ -d "$mame_dir" ]; then
    harness_in "$root" Debug cpu-tests --corpus mame --dir "$mame_dir" --quiet \
        --out "$out/corpus-mame.txt" --failures "$out/corpus-mame.failures" \
        >"$out/corpus-mame.log" 2>&1
    IFS=$'\t' read -r m_passed m_total m_exact m_files <<<"$(corpus_summary "$out/corpus-mame.log")"
    m_passed=$(count "${m_passed:-}"); m_total=$(count "${m_total:-}")
    m_exact=$(count "${m_exact:-}"); m_files=$(count "${m_files:-}")
    mame_measured="$(spaced "$m_passed") / $(spaced "$m_total") state, $(spaced "$m_exact") exact-clock, $m_files files"
    if [ "$m_passed" = "$EXPECT_MAME_TOTAL" ] && [ "$m_total" = "$EXPECT_MAME_TOTAL" ] \
       && [ "$m_exact" = "$EXPECT_MAME_EXACT" ] && [ "$m_files" = "$EXPECT_MAME_FILES" ]; then
        mame_verdict=PASS
        ok "MAME: $mame_measured"
    else
        bad "MAME: $mame_measured — the bar is $(spaced "$EXPECT_MAME_TOTAL") / $(spaced "$EXPECT_MAME_TOTAL") state and exact-clock, $EXPECT_MAME_FILES files"
        echo "     the first failures:"; head -5 "$out/corpus-mame.failures" 2>/dev/null | sed 's/^/       /'
    fi
elif [ "$build_child_debug" -ne 0 ]; then
    bad "MAME: no Debug build to run it"
else
    bad "MAME: no corpus at $mame_dir (scripts/fetch-m68000-tests.sh fetches it)"
fi

# ============================================================================================
# 2. the folds — a Debug boot of 800 frames from the repo root
# ============================================================================================
step "folds — boot --frames $FOLD_FRAMES (Debug, from the repo root): run.digest / run.stream"
fold_measured="not run"
fold_verdict=FAIL
fold_state="$out/fold/run.state"
if [ "$build_child_debug" -eq 0 ]; then
    harness_in "$root" Debug boot --frames "$FOLD_FRAMES" --out "$out/fold" >"$out/fold.log" 2>&1
    fold_exit=$?
    if [ -f "$fold_state" ]; then
        digest=$(state_of "$fold_state" digest_sha256)
        stream=$(state_of "$fold_state" stream_sha256)
        desktop=$(state_of "$fold_state" frames_to_desktop)
        sampled=$(state_of "$fold_state" desktop_frames_sampled)
        frclock=$(state_of "$fold_state" _frclock_at_desktop)
        pops=$(state_of "$fold_state" pops_per_frame)
        fold_measured="digest ${digest:0:8}… / stream ${stream:0:8}…, desktop executed $desktop ($frclock, sampled $sampled), $pops pops a frame"
        if [ "${digest:0:8}" = "$EXPECT_DIGEST" ] && [ "${stream:0:8}" = "$EXPECT_STREAM" ] \
           && [ "$desktop" = "$EXPECT_DESKTOP" ]; then
            fold_verdict=PASS
            ok "folds: $fold_measured"
        else
            bad "folds: $fold_measured — the bar is $EXPECT_DIGEST… / $EXPECT_STREAM… with the desktop executed at $EXPECT_DESKTOP"
            echo "     a corrected instruction EmuTOS itself executes moves the pair: that is the owner's"
            echo "     re-bless, never a session's — quote this row and stop."
        fi
    else
        bad "folds: the boot wrote no run.state (exit $fold_exit) — see $out/fold.log"
    fi
else
    bad "folds: no Debug build to boot"
fi

# ============================================================================================
# 2b. the mono fold — the same boot with the SM124 plugged in (#180's raster, the owner's bless)
# ============================================================================================
step "the mono fold — boot --frames $FOLD_FRAMES --monitor mono: the SM124's own pair"
mono_measured="not run"
mono_verdict=FAIL
mono_state="$out/fold-mono/run.state"
if [ "$build_child_debug" -eq 0 ]; then
    harness_in "$root" Debug boot --frames "$FOLD_FRAMES" --monitor mono --out "$out/fold-mono" >"$out/fold-mono.log" 2>&1
    mono_exit=$?
    if [ -f "$mono_state" ]; then
        mono_digest=$(state_of "$mono_state" digest_sha256)
        mono_stream=$(state_of "$mono_state" stream_sha256)
        mono_desktop=$(state_of "$mono_state" frames_to_desktop)
        mono_pops=$(state_of "$mono_state" pops_per_frame)
        mono_instr=$(state_of "$mono_state" instructions)
        mono_measured="digest ${mono_digest:0:8}… / stream ${mono_stream:0:8}…, desktop executed $mono_desktop, $mono_instr instructions, $mono_pops pops a frame"
        if [ "${mono_digest:0:8}" = "$EXPECT_MONO_DIGEST" ] && [ "${mono_stream:0:8}" = "$EXPECT_MONO_STREAM" ] \
           && [ "$mono_desktop" = "$EXPECT_MONO_DESKTOP" ]; then
            mono_verdict=PASS
            ok "the mono fold: $mono_measured"
        else
            bad "the mono fold: $mono_measured — the bar is $EXPECT_MONO_DIGEST… / $EXPECT_MONO_STREAM… with the desktop executed at $EXPECT_MONO_DESKTOP"
            echo "     the mono machine's path is its own, and a moved pair here is the owner's"
            echo "     re-bless, never a session's — quote this row and stop."
        fi
    else
        bad "the mono fold: the boot wrote no run.state (exit $mono_exit) — see $out/fold-mono.log"
    fi
else
    bad "the mono fold: no Debug build to boot"
fi

# ============================================================================================
# 3. G8 — three interleaved pairs of Release boots, judged on the desktop window, parent against child
# ============================================================================================
step "G8 — three interleaved Release pairs (order alternating), judged on the desktop window"
g8_measured="not run"
g8_verdict=FAIL
if [ "$build_child_release" -eq 0 ] && [ -f "$parent_tree/tools/validation-harness/bin/Release/net11.0/validation-harness" ]; then
    pairs_tsv="$out/g8-pairs.tsv"
    mkdir -p "$out/g8"
    : >"$pairs_tsv"
    g8_runs_ok=1
    for pair in 1 2 3; do
        # interleaved within one pair: both sides sit in one time window, so the host's drift hits both.
        # **The order alternates**, because it does not hit both equally: a drift that rises through the run
        # lands on whoever ran second, and with "parent first" every pair that is the child — measured
        # 2026-12-03, three pairs at load 0.6–1.0 read +0.22 / +0.40 / +0.43 ms on a link whose like-for-like
        # cost is −0.09 (the pairs also grew monotonically), so a one-sided order biases the delta.
        # **No `--keep-frames`**: each run has to reach *its own* desktop, because the line that decides the
        # delta is the desktop window — 150 frames of the same guest phase on both sides — and a fixed 800-frame
        # window compares two different programs whenever the desktop moves (`#149`: the parent's frames
        # 787–800 are still its 4 s of clock timeouts, the child's are its AES start-up; +0.40 ms of *workload*,
        # measured 2026-12-03). `--frames 1 400` is the settle cut's own bound, not a work count.
        if [ $((pair % 2)) -eq 1 ]; then
            harness_in "$parent_tree" Release boot --frames "$G8_FRAMES" --out "$out/g8/p$pair-parent" >"$out/g8/p$pair-parent.log" 2>&1
            harness_in "$root"            Release boot --frames "$G8_FRAMES" --out "$out/g8/p$pair-child"  >"$out/g8/p$pair-child.log" 2>&1
        else
            harness_in "$root"            Release boot --frames "$G8_FRAMES" --out "$out/g8/p$pair-child"  >"$out/g8/p$pair-child.log" 2>&1
            harness_in "$parent_tree" Release boot --frames "$G8_FRAMES" --out "$out/g8/p$pair-parent" >"$out/g8/p$pair-parent.log" 2>&1
        fi
        p_state="$out/g8/p$pair-parent/run.state"
        c_state="$out/g8/p$pair-child/run.state"
        if [ ! -f "$p_state" ] || [ ! -f "$c_state" ]; then
            g8_runs_ok=0
            bad "G8 pair $pair: a boot produced no run.state — see $out/g8/p$pair-*.log"
            continue
        fi
        printf '%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s\n' "$pair" \
            "$(state_of "$p_state" frame_mean_ms)" "$(state_of "$p_state" frame_n)" \
            "$(state_of "$c_state" frame_mean_ms)" "$(state_of "$c_state" frame_n)" \
            "$(state_of "$p_state" frame_mean_on_desktop_ms)" "$(state_of "$c_state" frame_mean_on_desktop_ms)" \
            "$(state_of "$p_state" pops_per_frame)" "$(state_of "$c_state" pops_per_frame)" \
            "$(state_of "$p_state" frames_to_desktop)" "$(state_of "$c_state" frames_to_desktop)" >>"$pairs_tsv"
    done

    if [ "$g8_runs_ok" -eq 1 ]; then
        g8_out=$(python3 - "$pairs_tsv" "$G8_SLACK" "$G8_BUDGET" <<'PY2'
import sys
path, slack, budget = sys.argv[1], float(sys.argv[2]), float(sys.argv[3])
rows = []
for line in open(path):
    fields = line.rstrip("\n").split("\t")
    pair, pm, pn, cm, cn = fields[:5]
    pmed = float(fields[5]) if len(fields) > 5 and fields[5] not in ("", "never") else 0.0
    cmed = float(fields[6]) if len(fields) > 6 and fields[6] not in ("", "never") else 0.0
    ppops = float(fields[7]) if len(fields) > 7 and fields[7] else 0.0
    cpops = float(fields[8]) if len(fields) > 8 and fields[8] else 0.0
    pftd = int(fields[9]) if len(fields) > 9 and fields[9].isdigit() else -1
    cftd = int(fields[10]) if len(fields) > 10 and fields[10].isdigit() else -1
    rows.append((int(pair), float(pm), int(pn), float(cm), int(cn), pmed, cmed, ppops, cpops, pftd, cftd))

problems = []
if not rows:
    problems.append("no pair completed")

# The datum. A delta grades the engine only if both sides are doing the same work, and the work a boot does
# depends on where the guest is — so the line that decides is the **desktop window**: the frames after the
# desktop is up, on each side. Both sides must have one, and of the same length; when one side has none
# (a boot that has not reached the desktop in `--frames`), the delta is reported and the budget decides,
# exactly as it does when `pops_per_frame` says the workload moved.
def window(row):
    _, _, pn, _, cn, _, _, _, _, pftd, cftd = row
    pdx = pn - pftd if pftd > 0 else 0
    cdx = cn - cftd if cftd > 0 else 0
    return pdx, cdx

same_window = True
for row in rows:
    pdx, cdx = window(row)
    # the desktop can be picked up one frame apart between the two seams: the beam raster's tube
    # commits its picture at the field wrap (design §6.3, VSYNC) where the old model committed at
    # the last active group, so the probe's first desktop frame can sit one frame earlier or later
    # on the child than on the parent (the owner's word of 2026-12-18: "ok with the new desktop
    # frame, result of improvement work in other parallel sessions"). The windows must agree to
    # within one frame; the desktop means are each side's own mean over its own window.
    if pdx < 50 or cdx < 50 or abs(pdx - cdx) > 1:
        same_window = False
        problems.append(f"pair {row[0]}: the desktop window differs ({pdx} vs {cdx} frames) — not a like-for-like delta")

childs = sorted(r[3] for r in rows)
median_child = childs[len(childs) // 2] if len(childs) % 2 else 0.5 * (childs[len(childs) // 2 - 1] + childs[len(childs) // 2])
if median_child > budget:
    problems.append(f"median frame {median_child:.2f} ms above the {budget:.1f} ms budget")

# Per pair, in the pairs' own order — a sorted list here reads as a pair's delta and is not one.
if same_window:
    deltas = [r[6] - r[5] for r in rows]
    basis = "on the desktop"
else:
    deltas = [c - p for _, p, _, c, _, _, _, _, _, _, _ in rows]
    basis = "over the whole run"
ordered = sorted(deltas)
median = ordered[len(ordered) // 2] if len(ordered) % 2 else 0.5 * (ordered[len(ordered) // 2 - 1] + ordered[len(ordered) // 2])

# The pops are the machine's own workload count, a second guard on the same question: a landing that changes
# the guest's path moves it (an honest poll instead of an answered one: #140, 34 335 -> 40 487).
ppops = sorted(r[7] for r in rows)[len(rows) // 2]
cpops = sorted(r[8] for r in rows)[len(rows) // 2]
workload_moved = ppops > 0 and abs(cpops - ppops) / ppops > 0.02
if median > slack and same_window and not workload_moved:
    problems.append(f"median delta {median:+.2f} ms {basis} > parent + {slack:.1f} ms")

pdx0, cdx0 = window(rows[0])
print("parent " + " / ".join(f"{r[1]:.2f}" for r in rows)
      + " vs child " + " / ".join(f"{r[3]:.2f}" for r in rows)
      + f" ms over the run, deltas " + " / ".join(f"{d:+.2f}" for d in deltas)
      + f", median {median:+.2f} ms {basis}, frames median {median_child:.2f} ms"
      + " · on the desktop " + " / ".join(f"{r[5]:.2f}" for r in rows)
      + " vs " + " / ".join(f"{r[6]:.2f}" for r in rows)
      + f" ({pdx0} vs {cdx0} frames a side)"
      + f" · pops a frame {ppops:.1f} vs {cpops:.1f}"
      + (" — the workload moved, so the delta is reported and the budget decides" if (not same_window or workload_moved)
         else " — same window and workload, so the delta decides too")
      + ("\tPASS" if not problems else "\tFAIL: " + "; ".join(problems)))
PY2
)
        g8_measured=${g8_out%%$'\t'*}
        g8_result=${g8_out##*$'\t'}
        if [ "$g8_result" = "PASS" ]; then
            g8_verdict=PASS
            ok "G8: $g8_measured"
        else
            bad "G8: $g8_measured — ${g8_result#FAIL: }"
        fi
    else
        g8_measured="a boot produced no run.state"
    fi
else
    if [ "$build_child_release" -ne 0 ] || [ "$build_parent_release" -ne 0 ]; then
        g8_measured="no Release binary — the build failed, so there is no number to trust"
        bad "G8: $g8_measured"
    else
        bad "G8: the parent's Release binary is missing"
    fi
fi

# ============================================================================================
# 4. the interface — #85's freeze test if it exists, and the dissection tool's two variants
# ============================================================================================
step "interface — the public surface's freeze test, and gen.py + a build of both variants"
interface_measured="not run"
interface_verdict=FAIL
if [ "$build_child_debug" -ne 0 ]; then
    bad "interface: no Debug build"
else
    # The freeze first: green means the surface is ADR 0015 §1's, and the row says so. A non-zero exit
    # means either "#85 is mid-conversion" (audit mode reports the divergences and exits 0) or a real
    # divergence list the surface no longer matches — the row tells which, so it can never lie.
    harness_in "$root" Debug cpu-surface >"$out/cpu-surface.log" 2>"$out/cpu-surface.err"
    surface_exit=$?
    if [ "$surface_exit" -eq 0 ]; then
        surface_row="cpu-surface PASS (frozen)"
        surface_ok=1
    elif [ "$SURFACE_MODE" = "audit" ] \
         && harness_in "$root" Debug cpu-surface --audit >"$out/cpu-surface.audit.log" 2>/dev/null; then
        surface_divergences=$(grep -oE '^cpu-surface: [0-9]+ divergence' "$out/cpu-surface.audit.log" | grep -oE '[0-9]+')
        surface_row="cpu-surface audit: ${surface_divergences} divergences (#85 mid-conversion)"
        surface_ok=1
    elif grep -q "unknown command 'cpu-surface'" "$out/cpu-surface.err"; then
        # #85 has not landed: the freeze test does not exist yet, and that is the documented skip
        # §4 of design/cpu-silicon.md names. It is a skip, not a failure — but it is printed.
        surface_row="cpu-surface absent (#85, documented skip)"
        surface_ok=1
    else
        surface_row="cpu-surface FAIL (exit $surface_exit)"
        surface_ok=0
    fi

    # #94's comments pass is a row here because it can only be a row once it reads 0: the checker grades
    # every state line's name, address and charge against the pinned ROM (`microcode-walk.py`'s index), and
    # the pass's commits are code-line-free — so a red row is a comment that drifted, never a machine that
    # moved. It reads the tree the gate grades, not the parent's.
    python3 scripts/comment-states.py --check src/TheST.Machine/Cpu/*.cs >"$out/comment-states.log" 2>&1
    comments_exit=$?
    if [ "$comments_exit" -eq 0 ]; then
        comments_row="comment-states 0 findings"
        comments_ok=1
    else
        comments_count=$(grep -oE '[0-9]+ finding' "$out/comment-states.log" | grep -oE '[0-9]+' | tail -1)
        comments_row="comment-states ${comments_count:-?} findings"
        comments_ok=0
    fi

    gen_ok=0
    build_ok=0
    python3 tools/cpu-dissection/gen.py >"$out/gen.log" 2>&1 && gen_ok=1
    if [ "$gen_ok" -eq 1 ]; then
        dotnet build tools/cpu-dissection/CpuDissection.csproj -c Release >"$out/build-dissection.log" 2>&1 && build_ok=1
    fi

    if [ "$surface_ok" -eq 1 ] && [ "$comments_ok" -eq 1 ] && [ "$gen_ok" -eq 1 ] && [ "$build_ok" -eq 1 ]; then
        interface_verdict=PASS
        interface_measured="$surface_row; $comments_row; gen.py Sync+Folded, Release build ok"
        ok "interface: $interface_measured"
    else
        [ "$gen_ok" -eq 1 ] || bad "interface: gen.py failed — see $out/gen.log"
        [ "$build_ok" -eq 1 ] || bad "interface: the generated variants do not build — see $out/build-dissection.log"
        [ "$surface_ok" -eq 1 ] || bad "interface: $surface_row — see $out/cpu-surface.err"
        [ "$comments_ok" -eq 1 ] || bad "interface: $comments_row — see $out/comment-states.log"
        interface_measured="$surface_row; $comments_row; gen.py $([ "$gen_ok" -eq 1 ] && echo Sync+Folded || echo FAIL), build $([ "$build_ok" -eq 1 ] && echo ok || echo FAIL)"
    fi
fi

# ============================================================================================
# the table — one block, quotable verbatim into a handoff
# ============================================================================================
echo
echo "== the four verdicts"
echo
echo "  child  $child_short  ($tree_state)"
echo "  parent $parent_short"
echo "  runs   $out"
echo
printf '| %-14s | %-96s | %-58s | %-6s |\n' "verdict" "measured" "bar" "status"
printf '|%s|%s|%s|%s|\n' "$(printf -- '-%.0s' {1..16})" "$(printf -- '-%.0s' {1..98})" "$(printf -- '-%.0s' {1..60})" "$(printf -- '-%.0s' {1..8})"
printf '| %-14s | %-96s | %-58s | %-6s |\n' "corpus mame" "$mame_measured" \
    "$(spaced "$EXPECT_MAME_TOTAL") both columns, $EXPECT_MAME_FILES files" "$mame_verdict"
printf '| %-14s | %-96s | %-58s | %-6s |\n' "folds" "$fold_measured" \
    "${EXPECT_DIGEST}… / ${EXPECT_STREAM}…, desktop executed $EXPECT_DESKTOP" "$fold_verdict"
printf '| %-14s | %-96s | %-58s | %-6s |\n' "mono fold" "$mono_measured" \
    "${EXPECT_MONO_DIGEST}… / ${EXPECT_MONO_STREAM}…, desktop executed $EXPECT_MONO_DESKTOP" "$mono_verdict"
printf '| %-14s | %-96s | %-58s | %-6s |\n' "G8" "$g8_measured" \
    "parent + ${G8_SLACK} ms on the desktop window, never above ${G8_BUDGET} ms" "$g8_verdict"
printf '| %-14s | %-96s | %-58s | %-6s |\n' "interface" "$interface_measured" \
    "the freeze test or a documented skip; comment-states 0; gen.py + a build of both variants" "$interface_verdict"
echo

if [ "$fail" -eq 0 ]; then
    echo "PASS — the corpus is closed on both columns; the folds are the blessed pairs (colour and mono);"
    echo "       G8 holds inside the parent's +${G8_SLACK} ms at the same n; the interface (the freeze test or its"
    echo "       documented absence, the comments checker) and both generated variants stand."
    exit 0
fi

echo "FAIL"
printf '%b' "$fail_note"
echo "  see $out"
exit 1
