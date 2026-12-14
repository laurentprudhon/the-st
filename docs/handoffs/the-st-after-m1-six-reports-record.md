# After the six reports — the sitting that ran the brief `the-st-after-m1-the-owners-six-reports`

Session 2026-12-14. Brief read on branch `after-m1-six-reports` cut from `origin/main` (`507ec9a`) in a fresh
worktree `/opt/data/the-st-wt/after-m1-six-reports` (the branch `after-m1-reports` was checked out elsewhere).

## What landed

Branch `after-m1-six-reports`, commits `e6869d4` (trace) and `b17cd9c` (blitter byte lane):

- **`src/TheST.Machine/Cpu/M68000.cs`** — **TPEND is sampled at the instruction's start** (MC68000 manual
  §5.3.8), not at the boundary after it. `_tpend = T` now sits where the instruction is fetched; the trace
  exception still fires after the instruction completes and before interrupts.
- **`tools/validation-harness/CheckTrace.cs`** (new, `check-trace`, wired into `scripts/validate.sh` after
  `check-reset`): a traced `addq.w #1,$400` pair under a counting handler at `$402` + `RTE` — 0x400 = 2,
  0x402 = 3 on the fixed order; on the old end-sampled boundary 0x400 = 0 and the handler re-entered at the
  same PC (measured 0 / 356+ before the fix, 2 / 3 after).
- **`ui/main.js`** — a machine that leaves `running` (power off, pause) releases capture (`setCapture(false)`,
  and with it the Pointer Lock); `arm()` only arms while `state === 'running'` (report 2, S1).
- **`src/TheST.Machine/Chips/SystemControlUnit.cs`** (`b17cd9c`) — a byte load from the Blitter window takes
  the lane it asked for (even = high half = `$FF8A3C`'s status byte; odd = low half = `$FF8A3D`'s skew byte)
  before the CPU receives it in the low lane. `check-blitter`'s guest-path gains the row (`move.b $FF8A3C`,
  red `$0085` → green `$0005`).

Folds: the trace fix left them unmoved (`6619156c…` / `c1df1cda…` / 864 / 38 152.6); **the blitter byte-lane fix
moved them, legitimately — the guest now waits on BUSY instead of racing past it on every FXSR blit**:
colour `e61178aa…` / `9801f85c…` / 864 / 38 154.8; mono `4e1e8334…` / `088a7622…` / 929 / 41 216.5. The bar
was **blessed by the owner the same evening** (*"i tested your fix and it works like a charm ! bless the folds"*)
in `6e507fa` — `scripts/cpu-shape-check.sh`'s colour/mono constants carry the new pair with the dated comment.
`check-trace`, `check-blitter`,
`check-seam`, `check-loader`, `check-frame-rect`, `check-reset`, `check-disk`, `check-fdc`,
`check-scu-registers` pass; `cpu-tests --corpus mame --file ADDX.b`: 2 500 exact-clock tests 100 %;
`scripts/check-layers.sh` passes.

## The six reports → tickets (#330–#335)

| report | ticket | what the sitting found |
|---|---|---|
| 1 — hang on a click, EmuTOS colour | **#330** (bug) | **reproduced in the owner's browser & root-caused; fixed in `b17cd9c`.** His sequence: desktop → DISK A (empty) → "Drive A: is not responding" alert → **Cancel** → dialog stays painted, screen frozen. In the harness the same path is a `vro_cpyfm` whose `hwblit_raster` wait loop (`tas $FF8A3C` / `bmi`, `vdi_raster.c:402`) never exits. `SystemControlUnit`'s Blitter branch returned the die's whole word to the CPU's byte load, which takes the **low** lane — so `tas $FF8A3C` read `$FF8A3D`'s SKEW byte; the Cancel-repaint blit's SKEW is `$C0` (FXSR|NFSR), its bit 7 read as BUSY → N=1 for ever. Row: `check-blitter`'s guest-path `move.b $FF8A3C` (red `$0085`, green `$0005`). **The folds legitimately moved** — the guest now waits for BUSY instead of racing past it on FXSR blits: colour `6619156c…/c1df1cda…/864/38 152.6` → `e61178aa…/9801f85c…/864/38 154.8`; mono `c671fda0…/715f81fa…/929/41 215.8` → `4e1e8334…/088a7622…/929/41 216.5`; the bar awaits the owner's blessing. S1 refuted on the seam side earlier (button bits agree, release posts 0). |
| 2 — select a disk while off | **#331** (bug) | seam accepts it (`#310`); S1 confirmed by reading and **fixed** (`e6869d4`): capture/lock was never dropped on power-off/pause. S2 (`elsewhere` disabled option) / S3 (`insertedIn` with the machine off) stay open. |
| 3 — same image listed twice | **#332** (bug) | one spool entry on disk; `Commit` content-addressed and `check-spool` already holds "the same bytes uploaded again are the same entry"; a duplicate needs two ids — suspects: `WriteTrack`'s copy-on-write `{stem}-2.stx` / `Refile` after a guest write, or a non-byte-identical re-upload. Needs `store.entries` ids from the owner's spool. |
| 4 — drive B probed before A | **#333** (question) | measured with an observer on `Disk.SelectedDrive`: EmuTOS 256K frame 28 → drive 0 then 1; TOS 1.62 frame 236 → 0 → 1 → 0; then both polled alternately every 8 VBLs. **A is first in both**; the lamp (`motorOn` = selected) shows B because A's select is shorter than one published frame. Answer for the owner. |
| 5 — TOS 1.62 not selectable | **#334** (bug) | the options are disabled without `--tos-dir`; the owner's images exist in three caches; the shell consults no default. **Decision left with the owner** (§3.5): default dir / remembered last `--tos-dir` / a page line. `tos162fr.img` in `attachments` is 262 145 B (extra header byte) — the default must point at the directory whose images verify. |
| 6 — Rick Dangerous boot | **#335** (bug) | **owner confirmed the image is bad**: it does not work in Hatari or Steem either. Before that: the boot block is a CopyLock (Rob Northen) trace-vector decoder. **The trace bug it exposed is fixed** (`e6869d4`): the end-sampled TPEND re-entered the handler at the same PC after its `RTE`, so the first decrypted instruction never executed (ring `010a70..010a9a` repeating, `0x109b6` absent from `cpu.trace`). After the fix: with 0xE0 vectors (EmuTOS 256K, TOS 1.62) the CopyLock vector check fails (it skips vectors ≥ `$FC0000`), writes `bra.s *` (`60fe`) at `0x7c` and sets vectors 0x28, 0x64, 0x68… to `0x7c` → the first interrupt walks into a self-loop at `0x7c`; with a 0xFC0000-base EmuTOS 192K build the check passes, 12 more FDC commands run (43 vs 31) and the run falls back into the TOS desktop without launching. Next: a **working** image from the owner. |

## Cross-check of the CPU rule

Verified against the two emulators vendored in the tree (comment on #335):

- **Hatari / UAE**: `hatari/src/cpu/newcpu.c:2573` `MakeFromSR_x` — `oldt1 = regs.t1` saved before the SR write,
  `activate_trace()` only if `oldt1` ("If this SR modification set Tx bit, no trace until next instruction");
  RTE special-cased in `gencpu.c:1514-1518` (`if (oldt1) opcode |= 0x10000`) — the RTE's trace is decided by
  T *before* the RTE.
- **Steem SSE**: `steemsse-V4.2.0_R10/steem/cpu.cpp:1760` — `if (PSWT) Cpu.tpend = true;` at the instruction's
  start, then after the emu function `if (Cpu.tpend)` take the trace exception; `PSWT` comes from SR via
  `update_flags_from_sr()` (line 168).

Both match the fixed sampling; the old end-sampled boundary contradicted both.

## Traps met this sitting

- The brief's literal worktree path/branch was occupied (`315-canvas-base` held `after-m1-reports`); a new
  worktree on `after-m1-six-reports` was cut from the same `origin/main` commit.
- TOS 1.62 / CopyLock needed the TOS source: `th-otto/tos1x` @ `7c6680d` (the commit
  `roms/tos-1.62-anchors.json` cites) — its `bios/startup.S` `vecs_init` shows default exception vectors are
  `any_vec` with the exception number in the top byte (`0x2000000 × n`), levels 4/2 = `int_vbl`/`int_hbl`,
  trap 13/14 = `_biostrap`/`_xbiostrap`, all living in `0x00e0xxxx` for the 256K build. `listings/tos102de.s`
  and `listings/tos104uk.s` confirm the FC base for TOS 1.02/1.04 (`vector 0xB4 = 0x00FC07F8` /
  `0x00FC07CA`).
- `lockPointer()` can only be granted from a trusted gesture; the harness' CDP cannot test the click hang or
  the lock-held select.
- A `check-trace` draft with `move.w #$8700,sr` lost S (0x8700 sets T but leaves user mode); the supervisor
  value is `0xA700`.

## State left behind

- Tickets #330–#335 filed with their §2 rows, witnesses and suspects; #333 is a question answered in-line;
  #330 is fixed in `b17cd9c` with its row and got the fold blessing (`6e507fa`).
- **#340 filed** (the oracle width/byte-lane sweep fed by the vendored Hatari and Steem SSE tables), with its
  brief `docs/handoffs/the-st-340-oracle-lane-sweep.md` on the same branch.
- Branch `after-m1-six-reports` pushed; PR #336 merged to `main`.
- Still open from the sitting: #331 S2/S3, #332 (`store.entries` ids from the owner), #334 (owner's pick for the
  TOS cache), #335 (a working game image), and #340 (the sweep).
- #235 is untouched: it closes on the owner's word, per the brief §4.4.

## Gate on the merged tree (2026-12-14, `origin/main` `3e8b7f0` merged in)

- `scripts/validate.sh` stamp `20261214T230530Z`: every row green except **G8** — `7.75 ms` of the `7.00` budget
  (`6.99` on the desktop, `38 154.8` pops a frame), with the 8080 test shell (a consumer) still running.
- `scripts/cpu-shape-check.sh 3e8b7f0` stamp `20261214T233632Z`, shell stopped: **corpus** 317 500/317 500,
  **folds** `e61178aa…`/`9801f85c…` @ 864, **mono fold** `4e1e8334…`/`088a7622…` @ 929, **interface** — all
  PASS. **G8** still red and not ours: parent 7.53/7.61/7.54 vs child 7.46/7.39/7.38 ms over the run
  (deltas −0.02/−0.11/−0.21), on the desktop parent 6.76/6.86/6.87 vs child 6.74/6.75/6.66 — the child
  *faster* — pops 38 152.6 vs 38 154.8; the row fails on the over-run frame median 7.39 ms above 7.00 on a
  box both trees read ~7.4 ms on. The bar is the owner's; recorded here rather than massaged.
- Folded in from `origin/main`: #319/#321's page (fit + drive readout) — no conflict with the capture-release
  lines of `ui/main.js`; pair re-measured on the merged tree and unchanged.
