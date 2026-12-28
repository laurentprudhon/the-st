# #686 — after: 1st Word Plus's 8 px line shift read the wrong words — the blitter's `FXSR` extra read stepped by Y

> **Record, 2026-12-28** (host wslc). Search sitting on `7ddb7bff` / `e58547bc` (A1: PR #700, `e4f37d0f`); the fix
> sitting on `origin/main` `f38da28e` (after #687 and #704) in `/opt/data/the-st-wt/686-blit-frame`. Probe: a
> headless driver on the Machine API (`/opt/data/cache/scratch-686b/driver`, EmuTOS 1.4 UK `etos256uk.img`,
> `monitor mono`, the owner's disk `718297d3b38e787b` from the store copy).
>
> **Verdict: A1 answered (the writer is EmuTOS's VDI `vro_cpyfm` → `bit_blt` on the blitter); A2 fixed — one
> condition in `Blitter.cs` (`FXSR`'s extra source read took the line's Y increment, not X); A3 open — the
> app-level gate row needs #698 and the owner's disk is not in the tree.** The fix moves no EmuTOS fold pair
> (colour and mono identical); `check-blitter` 106 → 108 rows (two new, red on the parent, green here).

## 1. the cause (A2)

`src/TheST.Machine/Chips/Blitter.cs`, `FetchSource` — the line that steps the source pointer after a read:

```csharp
// before
bool lastOfLine = extra || _xCount == 1 || (_xCount == 2 && Nfsr);
// after
bool lastOfLine = !extra && (_xCount == 1 || (_xCount == 2 && Nfsr));
```

`extra` is `FXSR`'s repeated first source read of a line. The method's own summary, the RTL (`bltCounters.isX`)
and Hatari (`blitter.c:736`: `src_addr += src_x_incr; /* always increment after doing the FXSR */`) all say that
read takes the **X** increment; the code took the Y (the line step). With the line step on the extra read the
first word of every line was read from four words left of where the frame's own pointer said.

**Why 1st Word Plus trips it.** Typing a character makes the app call `vro_cpyfm` (op 109) to shift the rest of
the text line 8 px right — PTSIN source (32,56)-(612,71), dest (40,56)-(620,71). `bit_blt()` picks
`skew_idx=2` (equal spans, right to left, skew +8) and writes the blitter (driver log, frame 1838):

```
frame:  wd=581 ht=16 plane=1 op_tab=0300 S=(32,56)..(612,71) D=(40,56)..(620,71)
        form=0F8000 nxwd=2 nxln=80  p_addr=0
blitter: op=3 hop=2 skew=C8 (FXSR|NFSR|8) ctrl=80 srcx=-2 srcy=-8 dstx=-2 dsty=-8
        em1=FFF8 em2=FFFF em3=00FF src=0F967C dst=0F967C x=37 y=16
```

**The earlier "blitter ruled out" was wrong** (corrected on #686): the flag-off A/B poked `_blitter_is_enabled`
(`$359A`) before the launch, but the flag reads back **1 at the editor** — the desktop's `Blitmode(G.g_blitter)`
and then the app set it again after the poke. Poked 0 *at the editor* and read back at each key (driver log:
`flag at editor = 0`, `flag before b = 0`), the CPU path `fast_bit_blt` draws the line clean; so the blitter path
was the faulty one. The `bit_blt()` frame itself is right — its blitter registers are exactly the arithmetic in
`vdi_raster.c` (655–732) gives.

## 2. the fix and its rows

- One condition in `src/TheST.Machine/Chips/Blitter.cs` (`FetchSource`) plus a comment; `src/TheST.Machine` hash
  moves from `1cfd9ee2…` to the new value (see §5).
- `tools/validation-harness/CheckBlitter.cs`, `TheSkew`, two new rows after the existing `FXSR` row (which
  could not see it: its X and Y increments are both 2):
  - "`FXSR`'s extra read steps by the X increment, not the line's Y — X 2, Y 6 reads the line's two words"
    — parent: value `$4AAA`, pointer `$000C`; child: `$4567`, `$0008` (wanted).
  - "a reversed `FXSR` line reads down the words: X −2 on the extra read, the line's Y −8 only at the end"
    — parent: `$0012 $AA00`, pointer `$FFF0`; child: `$7812 $BC56`, `$FFF6` (the VDI shift's own direction).
- `check-blitter`: 106 rows on the parent → **108 rows, 0 FAIL** here; the two new rows FAIL on the parent
  (`blitter FAIL — 2 assertion(s)` with the parent's `Blitter.cs`, verified by stashing the one file).

## 3. the witness, before and after

Driver `/opt/data/cache/scratch-686b/driver` (Machine API, Release; the desktop driven by `Controllers.Move`
posts at fixed frames: Disk A (33,44) select + double-click → `WORDPLUS.PRG` (225,237) double-click → OPEN
FILE OK (252,362) → "This file does not exist" OK (271,229) → editor `A:\UNTITLED.DOC`; keys by
`Controllers.Press`/`Release`: `a` make $1E, `b` $30, `c` $2E, Return $1C).

| step | parent `f38da28e` | with the fix |
|---|---|---|
| editor, before typing | nz 5579 | nz 5579 |
| key `a` (cell fill, first shift, one word) | nz 5698 | nz 5574 |
| key `b` (8 px shift over the `a` line) | nz 5835 | nz 5586 |
| key `c` | — | nz 5595 |
| Return (page scroll) | dotted page (seam probe: nz 6775) | nz 5595, page rows 72–343 read `$00` |
| the `a`→`b` 8 px shift compared with the ideal bit shift, rows 56–71 × x 40..620 | **932 bits off** of 9 280 | **0 bits off** |

The screen dumps are `/opt/data/cache/scratch-686b/screen-{A,B,C,R}.bin` (fixed) and the parent's in the same
directory (`screen-A.bin`/`screen-B.bin` before the fix was rebuilt — re-run the driver on the parent if a
number is needed: the 932 is `simblit.py` against the sitting's own dump). The simulated model reproduces the
parent's screen (`236` bits off the observed `screen-B`, the rest being the app's own later cell/​glyph draws)
and with the extra read on X reproduces the ideal shift exactly.

## 4. the pairs (boot folds) — none moved

`boot --frames 1400` (Debug, from the worktree root), parent `f38da28e` and with the fix:

| fold | parent | with the fix |
|---|---|---|
| EmuTOS 1.4 UK colour | digest `82335cea320b75b51e784dd63c552ec551994c399f5ecf8fc91b1f1038d2a56f`, stream `8c4f675eb487d285952e6c6b0df91a85fa98edb1b071d72d961f433396cd3395`, desktop 1121, 17 103 054 instructions, 68 251.5 pops | identical |
| EmuTOS 1.4 UK mono | digest `12c25539dd573d0d4e9f77ccecda7d7df9d4d59f78badb3bb84f1dc1f4cd750e`, stream `7ab87ff80d0705aecb23748249d6d762fd1bcfb7a99b9bd0c8b0313abfc8d16d`, desktop 1191, 17 802 497 instructions, 73 460.0 pops | identical |

The desktop boot never reads an `FXSR` line whose X and Y increments differ, so no re-bless and no owner's word
for the pair. (The mono boot's `G5 is red, G6 is red` line is Debug's own timing report — the gate measures
those in Release; the folds are the digits quoted.)

## 5. the bar

- Seven quick checks on the fixed tree (Debug): `check-view` 96, `check-picture` 23, `check-frame-rgba` 11,
  `check-frame-rect` 17, `check-boot-image` 27, `check-seam` 23, `check-host-loop` 27 — 0 FAIL; `check-blitter`
  108 ok, 0 FAIL.
- `scripts/validate.sh` (the tree as it leaves this branch, stamp `runs/20261228T190245Z`): **3156 ok, 1 FAIL —
  G8** (mean 13.38 ms of 20.03, budget 11.50, 12.22 on the desktop, n 1399, 12th Gen Intel i7-12700H × 20,
  68 251.5 pops a frame): the box's, not the change — host wslc, `loadavg 2.72 3.33 2.89` at exit with a sibling
  session's harness boot running (the #687 record measured 13.5 ms at loadavg 6.44 on its own branch). Everything
  else green: G5/G6 per-chip rates and clocks, G1/G2 digests identical, G9 typed boots, L1 alive, TOS 1.62 and
  PLAY_DISK rows skipped (user-supplied media).
- `src/TheST.Machine` `git ls-tree -r HEAD -- src/TheST.Machine | sha256sum`: parent `f38da28e` =
  `fd0764abd95c9e07bc59ef0f4955a4434c655f564d65eae14f4f40a9187bc3ed2` → fixed =
  `833453cbe3a29bb00c9754f809ca20ef2f819ea05ae4202e76610dd334b774f0` (one line of `Blitter.cs` plus a four-line comment).

## 6. what remains: A3 — what is missing

The witness exists as a seam/driver scenario (§3) and the unit rows pin the chip behaviour (§2). A **gate row**
in `scripts/validate.sh` — "after typing on a fresh document the screen memory right of the cursor reads
`$00`" — cannot be written yet. What is missing:

1. **The harness door (#698, open).** `boot --click X Y` is **one** press pair at **one** position:
   `BootCommand.cs:1019–1056` pins the pointer at the origin, moves to X,Y at `clickFrame + 2`
   (`clickFrame = desktopPaintedFrames + TypeAfterDesktop`), presses at +6, releases at +40, presses again
   at +46 and releases at +52 — a select + double-click (#262), so the double-click itself is there. What is
   missing is a **sequence**: launching 1st Word Plus needs several clicks at different positions, each at its
   own frame and each after the guest has drawn the next state (Disk A → the window → `WORDPLUS.PRG` → ~12 s
   to the item selector → OK → the create-file alert → OK → the editor), and `--type` / `--type-frame` only
   posts characters at one frame boundary. A scripted list (position + frame or a screen-state wait) is the
   door; the driver (`/opt/data/cache/scratch-686b/driver`) is its reference implementation (clicks driven by
   the screen's non-zero count at fixed frames).
2. **The disk is not in the tree.** The witness needs the owner's 1st Word Plus disk 1
   (`718297d3b38e787b.stx`, copyright; the store is not tracked). A gate row has to skip cleanly when the
   store lacks it (the TOS 1.62 row's convention), or the owner runs it against his store.
3. **The row itself and its failure on the parent.** The row's assertion is clear (§3): after `--type abc` at
   the editor, `_v_bas_ad` rows 56–71 right of the text and rows 72–343 all `$00`; it fails on `f38da28e` (the
   dotted line and page) and passes here. It must be written once (1) lands; the driver's stage machine is the
   reference for the click/frame script.
4. **The TOS 1.62 variant** is now unblocked (#687 landed) and would need the same door plus the owner's TOS image
   (`--tos` skips in the gate).

## 7. traps that were real

1. **The blitter flag is re-enabled after a poke** — `_blitter_is_enabled` (`$359A`) reads 1 again by the time
   the editor draws (the desktop's `Blitmode(G.g_blitter)`, then the app): an A/B must be poked *at the drawing*
   and read back beside it (the driver prints the flag at the editor and before each key).
2. **A seam `pointer` post's `dx`/`dy` must be integers** (float fails `DecodePost`'s `GetInt32()`, the server
   answers a bare `Error` with no id and the client hangs).
3. **`debug-mem <addr>:<len>` takes the length in decimal**; `debug-break mem:` fires a few instructions after
   the store; a `debug-break pc:` on `_GSX_ENTRY` did not fire on a keystroke, `mem:20ca` did (the PTSIN copy is
   one call behind).
4. **The desktop/app drive by pointer coordinates is geometry-dependent** (`WORDPLUS.PRG` was (218,196) in the
   sitting's window, (225,237) in another; the OPEN FILE OK button's hit area ends above the dialog border at
   y 369–371 — a click at y 370 misses). Check the screen dump (or its non-zero count) at each step.
5. **The driver's `dotnet build` needs the edit to change the file on disk**: a python edit that replaced
   `static void DumpScreen(string name)` with `` left a broken build that the `-v q` tail hid for one run —
   check `error CS` lines, not just the tail.
6. **`debug-disasm` misprints `move.b #imm,abs.W`** (#699); quote words from `debug-mem`.

## 8. reading list

- `src/TheST.Machine/Chips/Blitter.cs` 834–846 (`FetchSource`), 795–827 (`BeginWord`, `suppressed`/`fxsrDue`),
  723–785 (`PerformAccess`).
- `emutos-src-1.4/vdi/vdi_raster.c` 588–773 (`bit_blt`), 79–90 (`skew_flags`); `vdi/vdi_blit.S`
  (`fast_bit_blt`); `hatari/src/blitter.c` 540–560, 726–740, 860–900 (the reference for the reads' steps).
- `/opt/data/cache/scratch-686b/`: `driver/Program.cs` (the headless desktop driver), `simblit.py` (the model
  simulation), `screen-*.bin`, `run-log.txt` (the VDI call and blitter-register log), `validate.log`.
- #686 comments (A1, A2), #698, #699; `design/blitter.md` §4, `design/os-incompatibilities.md` §2 C3.
