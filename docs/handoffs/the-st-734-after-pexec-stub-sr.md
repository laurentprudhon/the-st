# #734 — after: the `--pexec` stub's SR mask (`#$2300`), and `check-pexec`'s child-SR and Crawcin rows

> **Record, 2026-12-31** (host wslc; session opened 2026-12-30). Branch `734-pexec-stub-sr`, cut at
> `origin/main` `9c74d708` (the brief); code commit `c9d8640c`; harness and its check, the two
> historical docs corrections and this record only — `src/TheST.Machine` and `src/TheST.Emulator`
> untouched (the same EmuTOS on hardware halts the same way when Pexec is called at IPL 7: this is an
> instrument context, not an emulator bug). Probe: the worktree's harness
> (`tools/validation-harness/bin/{Release,Debug}/net11.0/validation-harness`).
>
> **Verdict: #734 met.** The stub's `move.w #$2700,sr` is now `move.w #$2300,sr` (one immediate byte,
> stub offset 8: `27` → `23`), the EmuTOS child starts at SR `0x0300` (IPL 3) instead of `0x0700`
> (IPL 7) and a GEMDOS `Crawcin` in the child returns on a posted key. `check-pexec` grades both:
> **13 ok, PASS** (was 11).

## 1. what landed

**`tools/validation-harness/PexecGuest.cs`** — `Stub()`: `move.w #$2700,sr` → `move.w #$2300,sr`
(`46 FC 27 00` → `46 FC 23 00`); supervisor mode kept, stub length, `clr.l slot.l`, install address and
`run.state` shape unchanged. The file's header listing and the inline comment say the mask is the
desktop's GEMDOS mask, IPL 3 (#734).

**`tools/validation-harness/CheckPexec.cs`** — the fixture PRG's TEXT is 12 → 38 bytes: the marker at
`$F000`; `move.w sr,d1 ; move.w d1,$0000F004` (the SR the child started at); GEMDOS `Crawcin` (fn 7:
`move.w #7,-(sp) ; trap #1 ; addq.l #2,sp`); the second marker `$DEADBEEF` at `$F008` once the key
returns; `bra.s *`. The pexec runs post `--scancode 0x39:700:704` (Space) and peek `F000:4`, `F004:2`,
`F008:4`; the control row also reads `$F004`/`$F008` as zero. Two rows added, **11 → 13 ok**, each
proven red on the unmodified stub before the byte moved:

| row | unmodified stub (red first) | after the one-byte fix |
|---|---|---|
| the child's SR at `$F004`: `SR & 0x2700 == 0x0300` | **FAIL** — `SR 0700`, `& 0x2700 = 0700` (IPL 7) | **ok** — `SR 0300`, `& 0x2700 = 0300` (user mode, IPL 3) |
| `$F008` reads `DEAD BEEF` and `stuck_frames=0` after the Crawcin | **FAIL** — `F008 0000 0000, stuck_frames=217, exit 1` (stuck at `stop #$2700`) | **ok** — `F008 dead beef, stuck_frames=0, exit 0` |

**docs and skill** — `docs/handoffs/the-st-719-after-pexec.md` §1's stub listing reads `46 FC 23 00
move.w #$2300,sr supervisor at the desktop's GEMDOS mask, IPL 3 — #734`; `.hermes/skills/the-st-boot-instruments`
§2's `--pexec` row spells `move.w #$2300,sr`, carries the #734 mechanism, the 13-ok count and the Gods
readings, and no longer claims every pexec boot exits 1.

## 2. the witnesses, before and after

Gods `9309` (`2554a669f99c…`, blob `~/corpus-cache/blobs/2554a669…`, never committed), `--pexec
'1200:A:\ALTAIR.PRG'`, Release harness:

| boot | before (the-st-software `docs/emulation/ticket-45-gods-9309.md` / `ANALYSIS.md`) | after (this branch, `c9d8640c`) |
|---|---|---|
| EmuTOS 1.4 UK, 3000 frames, Space at 2000 | cracktro drawn, Space ignored (picture `b3e5fce8…` identical with and without the key); 1590/2548 stuck frames; pc `$00E13CC2`, SR `0x2700` | the trainer took the Space: **TRAINER LIVE (Y/N)** on the tube at frame 3000 (picture `e16bf3de…`); **stuck_frames=0**; pc `e13ca2`, `cpu_state=stopped` (in `bconin2`'s `stop #$2300` at IPL 3, waiting for the next answer); exit 1 |
| TOS 1.62 UK, same command | child SR `0300`, keys taken | picture `e16bf3de…`, **byte-identical to the EmuTOS run**; pc `e03672` (running); stuck_frames=0; exit 0 |
| EmuTOS 1.4 UK, 31000 frames, the #45 key + stick schedule | never past the cracktro | **Gods dungeon playfield at frame 30000** (`emutos_fixed_30000.ppm` `08685ac1…`); stuck_frames=0; pc `01801c`, running |
| TOS 1.62 UK, the same schedule | `tos_pexec_30000.ppm` `28669b79…`, pc `018014` | `28669b79…`, **identical to #45's TOS reading**; pc `018014`; stuck_frames=0 |

The two playfield pictures differ in **558 of 776 192 pixels**, all inside a 24 × 36 box at
(198, 308) — the wall torch's flame animation frame; playfield, HUD, ladder and player are the same.

## 3. the bar

- `scripts/validate.sh` on `c9d8640c`, stamp `runs/20261230T234933Z`: **PASS** — G8 7.42 ms a frame of
  20.03 (budget 11.50, 6.67 on the desktop, n 1399, Intel Core Ultra 9 285K × 24, 68 251.5 pops a
  frame, 2.36 a bus cycle); G5 7 rates match the catalogue; G6 `_frclock` advanced 279 over 279 frames;
  G1/G2/G3/G4/G7/G9 green; `pexec: 13 assertions`; PLAY_DISK, WORDPLUS_DISK, TOS 1.62 and `--tos-dir`
  rows skipped (user-supplied media); 3208 `ok` lines, 0 FAIL.
- `check-pexec` (Release): before the change **11 ok, PASS**; with the new rows on the unmodified stub
  **11 ok, 2 FAIL**; after the one-byte fix **13 ok, PASS** (`grep -c '^  ok  '` = 13).
- The three boots: pexec run 1 and 2 reach the desktop (`frames_to_desktop=380`), `$F000` `5a5a c0de`,
  `$F004` `0300`, `$F008` `dead beef`, `slot_after=00000000`, **exit 0** (was exit 1: a child at IPL 3
  no longer masks the desktop's VBL interrupts); control run exit 0, `pexec=none`, `$F000/$F004/$F008`
  all zero.
- Docs-only proof: `git ls-tree -r <tree> -- src tools tests '*.sln' | sha256sum` identical before and
  after the docs commit, and on the landed tip; `src/TheST.Machine` unchanged against `9c74d708`.

## 4. traps that were real

1. **The brief's `$F002` cell overlapped the existing marker.** `move.l #$5A5AC0DE,$0000F000` occupies
   `$F000–$F003`, so the brief's `move.w d1,$0000F002` would have overwritten the marker four existing
   rows grade. The SR is stored at `$F004` and the post-key marker at `$F008`; the reading the brief
   describes (`SR & 0x0700 == 0x0300`) is graded from `$F004` as `SR & 0x2700 == 0x0300`.
2. **The new rows were red first.** With the stub untouched, `check-pexec` printed `SR 0700` and
   `F008 0000 0000, stuck_frames=217, exit 1`; the byte `27` → `23` turned both green — which is what
   says the rows grade the stub and not themselves.
3. **The pexec boot's exit code moved with the mask.** At `$2700` the child masks level-6 interrupts,
   the desktop stops ticking and the boot exits 1 (G6/L1 red); at `$2300` the fixture's pexec boots
   exit 0. `run.state`, the peeks and `stuck_frames` are the grade, not the exit code.
4. **`design/os-incompatibilities.md` §3A's `46FC 2700`** (Batman's stage-2 loader) was left alone.

## 5. findings beside the ticket

- Fixed in `c9d8640c` (same commit): `.hermes/skills/the-st-boot-instruments` §2's `--pexec` row said
  "the desktop-clause rows (G6) read red at the end and the boot exits 1" — true for a child that masks
  the desktop's interrupts or sits stopped, not for a child at the desktop's own mask; the row now says
  both and carries the 13-ok count.
- Checked, nothing to change: `git grep -n '2700,sr'` over `docs/ design/ book/ .hermes/` finds the
  #734 brief and `design/os-incompatibilities.md` §3A only (both intentionally untouched).
- Nothing filed: the #735 brief landed on `main` (`08c0e29f`, docs only) while this session's gate ran;
  it is another workstream's ticket and is untouched by this branch.

## 6. what the next sitting takes

**Next sitting: `#735`** — `docs/handoffs/the-st-735-stx-track-image-size.md`, the newest brief on
`main` (filed 2026-12-30 23:48, docs-only, while #734 ran): `StxReader.ReadImageTrack` refuses a valid
Pasti `.stx` whose stored `TrackImageSize` is below `MfmSize`. Nothing in #734 touches it.
**#690** (`docs/handoffs/the-st-690-emutos-names-residue.md`, worktree `690-emutos-names-residue`
exists — six sittings in) is the other open brief. Nothing of #734 is left open.
