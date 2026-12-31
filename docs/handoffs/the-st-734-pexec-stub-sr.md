# `the-st` — `#734` the `--pexec` stub's SR mask: the closing state

**Re-taken 2026-12-31, on `main` at `9c74d708` cut plus this branch** (`734-pexec-stub-sr`: code
`c9d8640c`, gate stamp `runs/20261230T234933Z` on it, docs commit after it; the after-record is
`the-st-734-after-pexec-stub-sr.md`). `#734` is **met** — the stub runs `move.w #$2300,sr`, the EmuTOS
child starts at SR `0x0300` (IPL 3) and its `Crawcin` returns on a posted key; `check-pexec` is **13 ok,
PASS** (was 11). What follows is what the tree now holds and the residue that belongs to other tickets —
there is no work left in this file.

**Next sitting: `#735`** — `docs/handoffs/the-st-735-stx-track-image-size.md`, the newest brief on
`main` (filed 2026-12-30 23:48, docs only): `StxReader.ReadImageTrack` refuses a valid Pasti `.stx`
whose stored `TrackImageSize` is below `MfmSize`. The other open brief is **#690**
(`docs/handoffs/the-st-690-emutos-names-residue.md`, worktree `690-emutos-names-residue` exists — six
sittings in). Neither is touched by #734.

## 1. What the tree hands you

| mechanism | the tree today |
|---|---|
| the stub's mask | `tools/validation-harness/PexecGuest.cs` `Stub()`: `46 FC 23 00` — `move.w #$2300,sr` (supervisor, the desktop's GEMDOS mask, IPL 3). `clr.l slot.l` first, `Pexec(0, name, cmd, NULL)` through `trap #1`, `lea 16(sp),sp`, `rts`; installed at `(SSP - 0x400) & ~1` in the first free `_vblqueue` slot; stub length (51 bytes for `A:\ALTAIR.PRG`, 50 for `A:\PEXEC.PRG`) and `run.state` unchanged |
| why it moved | EmuTOS's GEMDOS entry keeps the caller's IPL and `proc_go()` starts the child at `sp->sr = get_sr() & 0x0700` (`bdos/proc.c:549`): at `#$2700` the child runs at IPL 7 and `Crawcin` → `bconin2()` waits in `stop #$2700` for ever (`pc $00E13CC2`, `stuck_frames` climbs); at `#$2300` the child runs at `0x0300` and `stop #$2300` wakes on the level-6 MFP IRQ. TOS 1.62 UK's GEMDOS entry runs at `0x2300` already; EmuTOS's own AES calls Pexec there too |
| the check | `tools/validation-harness/CheckPexec.cs` `check-pexec`, **13 ok**: fixture PRG TEXT 38 bytes — marker `$5A5AC0DE` at `$F000`, `move.w sr,d1 ; move.w d1,$F004` (the child's starting SR), GEMDOS `Crawcin` (fn 7), `$DEADBEEF` at `$F008` after the key, `bra.s *`; pexec runs post `--scancode 0x39:700:704` (Space) and peek `F000:4`, `F004:2`, `F008:4`. New rows: `SR & 0x2700 == 0x0300` (`0300` green, `0700` red) and `$F008` `dead beef` with `stuck_frames=0` |
| the exit code | a pexec boot exits 0 when the child runs at the desktop's mask (`check-pexec`'s three boots now) and 1 when the child masks the desktop's interrupts or sits stopped (Gods at 3000 frames, EmuTOS, `cpu stopped` in the next prompt) — grade by `frames_to_desktop`, the peeks and `stuck_frames` |
| the witnesses | Gods `9309` `--pexec '1200:A:\ALTAIR.PRG'`: EmuTOS 1.4 UK and TOS 1.62 UK both show **TRAINER LIVE (Y/N)** at frame 3000 with the Space at 2000 (picture `e16bf3de…`, byte-identical), and both reach the dungeon playfield at frame 30000 (`08685ac1…` EmuTOS vs `28669b79…` TOS — 558 of 776 192 pixels differ, all the torch flame in a 24 × 36 box at (198, 308)) |
| the docs | `docs/handoffs/the-st-719-after-pexec.md` §1 listing and `.hermes/skills/the-st-boot-instruments` §2 `--pexec` row both spell `move.w #$2300,sr` and carry #734 |

## 2. the residue, and whose ticket each piece is

- **none for the stub or `check-pexec`.** The harness fix is one byte, the check grades it, the gate
  passed (`runs/20261230T234933Z`, G8 7.42 ms of 20.03, `pexec: 13 assertions`).
- **`design/os-incompatibilities.md` §3A's `46FC 2700`** is Batman's stage-2 loader, not this stub —
  left alone on purpose.
- **The catalogue ticket `the-st-software` #45 (Gods `9309`)** — answered by this landing: the image is
  not incompatible with EmuTOS, the `--pexec` instrument was.
