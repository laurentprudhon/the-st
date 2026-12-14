# After the six reports — the sitting that ran the brief `the-st-after-m1-the-owners-six-reports`

Session 2026-12-14. Brief read on branch `after-m1-six-reports` cut from `origin/main` (`507ec9a`) in a fresh
worktree `/opt/data/the-st-wt/after-m1-six-reports` (the branch `after-m1-reports` was checked out elsewhere).

## What landed

Branch `after-m1-six-reports`, commit `e6869d4`:

- **`src/TheST.Machine/Cpu/M68000.cs`** — **TPEND is sampled at the instruction's start** (MC68000 manual
  §5.3.8), not at the boundary after it. `_tpend = T` now sits where the instruction is fetched; the trace
  exception still fires after the instruction completes and before interrupts.
- **`tools/validation-harness/CheckTrace.cs`** (new, `check-trace`, wired into `scripts/validate.sh` after
  `check-reset`): a traced `addq.w #1,$400` pair under a counting handler at `$402` + `RTE` — 0x400 = 2,
  0x402 = 3 on the fixed order; on the old end-sampled boundary 0x400 = 0 and the handler re-entered at the
  same PC (measured 0 / 356+ before the fix, 2 / 3 after).
- **`ui/main.js`** — a machine that leaves `running` (power off, pause) releases capture (`setCapture(false)`,
  and with it the Pointer Lock); `arm()` only arms while `state === 'running'` (report 2, S1).

Folds unmoved (Debug harness, 1400 frames, no disk): `digest_sha256 = 6619156c…`, `stream_sha256 = c1df1cda…`,
`frames_to_desktop = 864`, `pops_per_frame = 38 152.6`. `check-trace`, `check-seam`, `check-loader`,
`check-frame-rect`, `check-reset` pass; `cpu-tests --corpus mame --file ADDX.b`: 2 500 exact-clock tests 100 %;
`scripts/check-layers.sh` passes.

## The six reports → tickets (#330–#335)

| report | ticket | what the sitting found |
|---|---|---|
| 1 — hang on a click, EmuTOS colour | **#330** (bug) | not reproduced (synthetic click leaves the desktop digest unchanged); S1 refuted on the seam side — page/seam/Controllers button bits agree (`0x02` left, `0x01` right) and the release posts `0` on `pointerup`. The real click's Pointer Lock cannot be granted by CDP. Remaining suspects: AES drag-track loop / dropped motion packets; the boot-logo freeze in a single long-lived shell process. |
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

- Tickets #330–#335 filed with their §2 rows, witnesses and suspects; #333 is a question answered in-line.
- Branch `after-m1-six-reports` (commit `e6869d4`, + this record) pushed; PR open against `main`.
- Next sitting: #330 (real-browser witness), #331 S2/S3, #332 (`store.entries` ids from the owner), #334
  (owner's pick for the TOS cache), #335 (a working game image).
- #235 is untouched: it closes on the owner's word, per the brief §4.4.
