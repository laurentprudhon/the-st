# the-st — next: #178, the desktop's picture — the witness #165 needs, and why it is not the desktop yet

> **EXECUTED — #178 is CLOSED (2026-12-06).** The four questions are answered and the paint is fixed;
> the record is `docs/handoffs/the-st-178-after-the-witness.md` and the closure comment on the ticket.
> Commits: `df9bf5a` (`check-picture`, 128 000 pixels), `f6a6caa` (the paint takes its own group's four
> words — `MD` is the data bus; picture `68e13082…` → `ccdf5c1b…`, pair **unchanged**), `35b856e`
> (`boot --screen-out`), `e4459b7` (`boot --click`), plus the after-record. Gate `runs/20261206T222154Z`
> **PASS**, G8 6.00 ms of 6.66, `check-picture` 10 `ok`.
> **The brief's own §2 Q1 layout is wrong** ("40 bytes a plane"): the ST line is group-interleaved,
> `base + line*160 + (x/16)*8 + plane*2` — that was the 23.6 % hand-decode disagreement, not the paint.
> **#165 is still held**, now on a *guest* defect: the AES's `v_gtext`/`vro_cpyfm` draw nothing into the
> screen (new ticket), so `--click 30 6` reaches the menu bar with the button down and the AES draws
> nothing. The flip by itself no longer moves the picture at all (`ccdf5c1b…` with and without it).

**Repo**: worktree `/opt/data/the-st-wt/165-decode` carries the work; `origin/main` is `a9eadfa` at
writing, **2026-12-06**, host `870297b033e658`. Every number below was taken on `906da9b` (the tip
`#165`'s brief names) unless it says otherwise, at load 1.1–3.3; re-take on the tip you name — `main`
has moved twice since (`c433f65` #161's picture work, `429ce29`, `a9eadfa`).
**Tickets**: **#178** (this brief — the picture is not the desktop, and it moves when TOS believes in a
blitter), **#177** (`VideoBase` lost `A16`, fix on the branch), **#165** (**held**: the decode flip is
built and tested, its witness is void until #178 closes).
**Session type**: a study first, then a fix. The first two sittings produce *answers*, not commits.

---

## 0. The paste-ready kickoff prompt

```
Work the-st's desktop witness: ticket https://github.com/laurentprudhon/the-st/issues/178. #165 built
the decode flip and must not land until this closes; #177 fixed the video base that made every picture
64 K off the screen. The study is the ticket: the picture is not the desktop, and it moves when EmuTOS
believes in a blitter, with zero blitter register writes.

cd /opt/data/the-st && export GH_TOKEN=$(git remote get-url origin | sed -n 's#.*x-access-token:\([^@]*\)@.*#\1#p')
gh issue edit 178 --add-assignee @me
git fetch origin main && git worktree add /opt/data/the-st-wt/178-picture -b 178-picture origin/main
cd /opt/data/the-st-wt/178-picture
ln -s /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -s /opt/data/the-st/tests/680x0/full tests/680x0/full
ln -s /opt/data/the-st/research/vendor research/vendor
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug

# THE FIRST CHECK, before any picture is believed:
#   #177 is LANDED (merge 2ff1942, bless a9f065d): `main` carries the base fix and the picture
#   instrument, and its pair is 998610ee… / e2b4fd2b… with EXPECT_* caught up. Still assert, in the
#   run you compare:
#       machine.SystemControlUnit.VideoBase == machine.PeekLong(<addr of _v_bas_ad>)
#   On 906da9b + the fix it is $0F8000 == $0F8000; without the fix it is $0E8000 vs $0F8000.

Read first: this brief's §1–§5, design/video.md §4 and §6 (the paint, the group, the window), ADR
0011 (the MD/group records), ADR 0018 §1 (the frame snapshot), design/blitter.md §8, the four runs of
runs/165/* in the 165-decode worktree, and EmuTOS 1.4's source (extract
roms/emutos-1.4/emutos-src-1.4.tar.gz; the files are named in §6).

Deliver, in this order — each phase ends in a witness, and a phase that finds a bug gets its own
commit and its own pair:
 1. "the paint is the screen": a harness row that writes a known 4-plane pattern at a known base and
    asserts every window column of Video.Frame equals the RAM bit it comes from (alignment, plane
    order, the two-word duplication). This settles the 24 % mismatch §2 Q1 leaves open.
 2. the AES's drawing: what the screen RAM holds at the desktop (glyphs? icon bitmaps?) and what the
    painted picture shows — the two answers separate a guest bug from a paint bug.
 3. the flip's effect: two boots, --trace, diff the traces, name the first divergent instruction and
    its .sym symbol — the guest code that behaves differently when has_blitter = 1.
 4. a blit in a boot, so BUSY/BINT can be witnessed: the desktop's own redraw if an input can cause
    one, else a guest VDI vro_cpyfm the harness starts after the desktop (§3 phase 4).
Then re-take #165: pair, picture, blitter counters, and only then ask the owner to bless.

Record: resolution comment on #178 with the four answers, the row counts, and the pair; a comment on
#165 naming what it inherits; the after-record file. Do not bless #165's pair from a dirty tree.
```

## 1. What the tree hands you — measured, not inherited

**The engine is graded and the flip is built.** On branch `165-decode` (pushed):

| sha | what |
|---|---|
| `5bcf931` | `boot --frame-out PATH`: the last completed picture as P6 PPM + `sha256`, stamp, size; the report gains the blitter's counters and the picture line |
| `c617450` | `VideoBase`: three latches are A23–A16, A15–A8, A7–A0, only `A0` dropped |
| `b123977` | the decode flip: `$FF8A00–$FF8A3F` → `Blitter.Register`, `RegisterAccesses`, `check-blitter` 98 → **103** rows, the absence probe on `$FF9600` |
| `a6fb14f` | `docs/handoffs/the-st-165-after-the-decode-flip.md` |

`check-blitter` **103 `ok` rows**, `check-bus` 17, `check-arbitration` 29, `check-view` 74,
`check-scu-registers`, `check-scu-trace --scripted-only` — all PASS on that branch. **103 is the
number to hold**: a red `check-blitter` from your tree means you broke the flip, not that the tree was
red when you arrived.

**The four-way measurement** (boot `--frames 1400`, Debug, this host, `frames_to_desktop` **787** in
all four):

| tree | pair (`digest`/`stream`) | picture `sha256` | `instructions` | `batches` | blits |
|---|---|---|---|---|---|
| `906da9b` (#164's tip) | `abaa6970…`/`781ad6cc…` | `48a46f47…` | 6 203 508 | 21 791 253 | 0 |
| + the `A16` fix | `998610ee…`/`e2b4fd2b…` | `68e13082…` | 6 203 508 | 21 791 253 | 0 |
| + the flip, no fix | `762d0912…`/`495a70ff…` | `537b3287…` | 6 203 511 | — | 0 |
| + both | `b6b708ae…`/`3824273a…` | `c1eb2782…` | 6 203 511 | 21 791 114 | 0 |

**The guest's own state at the desktop, with the flip**: `_has_blitter` = 1, `_blitter_is_enabled` =
1, and the block's door is touched **once** in 937 frames — the detection's read of `$FF8A3C`.
`Blitter.Transfers` = 0, `Accesses` = 0, `BUSY` never rises. The picture is **deterministic**: two runs
of one build give the same `sha256`.

**What is already known and written down**: `design/video.md` §4 — the window's first and last reload
leave sixteen pixels of each edge at palette colour 0 ("starts sixteen pixels late and ends sixteen
short"; `check-video` counts 576 of the window's 640 columns). So the model has a *documented* edge
infidelity; #178 is about the 320 × 200 inside it.

## 2. The bug, as the four questions it actually is

The ticket's title is one sentence, and it hides four questions. Answer them in this order; each one
can invalidate the ones after it.

**Q1 — is the painted picture the screen, pixel for pixel?** Unproven. `boot --frame-out` hands out
`Video.Frame`; a hand decode of the screen RAM (`runs/165/post6/ram.bin`, 1 MiB, 4 planes interleaved
per line, 40 bytes a plane) disagreed with it on **23.6 %** of the window's pixels, and no shift of
0/1/2/4/8/16 pixels improved it (23.6–23.7 % at every shift). Either the hand decode is wrong or
`Video.PaintGroup` takes the wrong four `MD` words (`_mdLog.IndexAtOrBefore(instant) - 3` — the
records for a group are written at the group's own instant, so the *at-or-before* search and the
append order decide whether a group paints its own words or the previous one's). Until this is
answered, every "the desktop is identical" claim is a claim about an instrument nobody has checked.

**Q2 — does the AES draw glyphs and icon bitmaps at all?** On the fixed base the picture holds: a
white border, a nine-line white band at the top of the window with **scattered grey marks where the
menu-bar words should be**, a red/green 50 % dither over the rest, framed boxes where icons should be,
and a mouse arrow. `_drvbits` = `0x03` (two drives), so EmuTOS *should* have drawn two drive icons and
a Trash. Two answers are possible and they are different bugs: the AES never wrote the glyphs and
bitmaps to RAM (a guest/VDI path), or it wrote them and the paint does not show them (Q1 again).

**Q3 — why does the picture move when `has_blitter` = 1 and nothing blits?** 35 % of the window's
pixels differ pre/post flip — the background pattern's colours and phase (`$F66` where the other run
has `$F00`), not an edge, a column or the last word of a line — with **zero** blitter register writes
in either run. EmuTOS's only `has_blitter` sites are `bios/bios.c:292`, `bios/machine.c:318` and
`aes/geminit.c:428`, and none of them draws. So the difference is the guest's own drawing changing
under a flag, and the mechanism is unexplained.

**Q4 — how does a boot make the AES blit?** It does not, today: the desktop enables the blitter
*after* it has drawn itself and its icons (`desk/deskmain.c:2063`, with `app_blddesk`/`cnx_get`
before it), and the idle event loop makes no raster op. So `BUSY`/`BINT` non-zero — #165's own done
criterion — cannot happen without an action that redraws.

## 3. The plan, phase by phase, each with its instrument and its witness

**Phase 1 — the paint, proven or disproven (Q1).** Add a `check-video` row (or `check-picture`, its own
bench if the rows crowd): a `Bench` writes a known 4-plane pattern to RAM at a base with a low byte
that exercises the group grid (e.g. `$000F0000`, and one at `$000F8020` — a base whose `A16` is set, so
#177's bug would be caught too), writes `$FF8201/03/05`, runs two raster frames, and compares
`Video.Frame` to the RAM bits column by column, plane by plane. **Witness**: every window column
equal, and the row red on the unfixed tree. Then re-run the same comparison on the boot's own
`ram.bin`/`desktop.ppm` pair and say which of the two was wrong.

**Phase 2 — what the screen holds versus what is painted (Q2).** With Phase 1's decoder proven, decode
the boot's screen into an image (a harness subcommand is worth it: `boot --screen-out PATH`, written
from `_v_bas_ad` at the run's end, 32 000 bytes plus the palette). Compare: if RAM holds glyphs and
the picture does not, it is the paint (Phase 1's fix, wider than the group window); if RAM holds the
dither and no glyphs, the AES never drew them and the next instrument is a `--trace` around the
desktop's text output (`vdi/vdi_text.c`, `v_gtext`) with the font's address from the `.sym`.

**Phase 3 — the flip's effect, named (Q3).** Two boots on the same base — one with `b123977`, one
without (revert it in a scratch commit) — each with `--trace`. Diff `cpu.trace`; the first divergent
line names an instant, a pc and an opcode; resolve the pc through the `.sym` (`NearestSymbol` is
already in `BootCommand`). From there: is the guest reading a register whose *answer* changed (a
`move.w $FF8Axx`), or branching on a TOS variable the detection set (`has_blitter`, `_drvbits`)? The
answer is a sentence, and the fix follows from it — if the guest's drawing genuinely depends on the
blitter being present, that is a **guest-path** difference #165 must *document and accept*, not fix;
if it traces back to the model answering a read wrongly, that is the bug.

**Phase 4 — a blit in a boot (Q4).** Cheapest first, and say in the record which one you took:
- a guest VDI blit the harness starts after the desktop: a small 68000 program in RAM, run through the
  machine's own CPU (`Bench`-style but on the boot machine, or an injected trap), calling `trap #2`
  `vro_cpyfm` (VDI) on a 32 × 32 rectangle. Witness: `Blitter.Transfers` ≥ 1, `BUSY` raised and
  dropped, `INT` seen by the MFP's `GPIP3`, and the destination block equal to the CPU fill of the same
  rectangle — a real pixel witness of the blit arithmetic, and the one #165's falsifier can bite on.
- the desktop's own redraw: the machine's Controllers take IKBD bytes (`machine.Controllers`); a
  button-down + motion sequence (a window drag on the desktop, or an icon drag) makes the AES call
  `vro_cpyfm` through its own path. Witness: the same counters, plus the desktop's own pixels before and
  after. This is the one that makes #165's "the AES uses the blitter" literal; take it if the input
  path exists, file the gap if it does not.

**Then #165.** Re-take the four-way table on the rebased branch; #165 lands only when all three hold:
the picture is the screen (Phase 1's row green on the boot's own bytes), a boot blits (Phase 4's
counters non-zero), and the desk's own painting is unchanged by the flip or the change is *named and
accepted* in the record. Bless the pair only from a clean tree, and only after `main` has the fixes
under it.

## 4. The bar to reproduce

| witness | this session's reading, on `906da9b` + the branch | what a red one means |
|---|---|---|
| `check-blitter` | 103 `ok` rows PASS | you broke the flip |
| `check-bus` / `check-arbitration` | 17 / 29 PASS | you touched the handshake |
| `check-view` | 74 PASS | you touched the snapshot |
| `check-scu-trace --scripted-only` | PASS, golden byte-identical (`ab2de8f1…`, 15 112 lines) | your probe reaches an *answered* address and adds an `MD` record |
| boot `--frames 1400` | desktop **787**, `frames_to_desktop` stable; pair per the table; picture deterministic | the pair moved without a name for it |
| not measured | `scripts/validate.sh` (13 min, G8), `cpu-tests --corpus mame` (317 500) | pay for both before any landing |

## 5. Traps that were real in the last session

1. **A picture that is not the screen.** `VideoBase` losing `A16` cost every frame the model ever
   rendered; the gate never saw it because no row read a pixel. Assert `VideoBase == _v_bas_ad` in the
   run you compare, before you compare.
2. **`Video.Frame` is committed late.** It is copied at the last active line's last group of a raster
   frame (641 024 ticks), so a run that ends mid-frame hands out the *previous* raster. Read
   `FrameFirstTick` and check it against your run's end before quoting a `sha256`.
3. **The picture is 320 × 200 in 640 columns.** `Video` writes each logical pixel twice
   (`_colour[column + pixel*2]` and `+1`); a comparison that treats the 840 columns as pixels finds
   spurious differences everywhere.
4. **Channels are nibbles.** The picture is 0RGB, one 0–15 nibble a channel (`Video.Rotate`'s word):
   scale by 17, never by 255/7.
5. **A byte write carries its byte on both halves of the bus.** The harness's `Register` calls are
   pre-laned; the CPU's bus is not. A decode that hands `writeValue` straight through drops every even
   byte write (`status` lands nothing at `$FF8A3C` while `skew` lands at `$FF8A3D`).
6. **A trace line carries the answer, not the address.** Moving an absence probe between two refusing
   addresses leaves `check-scu-trace`'s golden byte-identical; a probe that is *answered* instead adds
   an `MD` record and moves every later `seq`.
7. **`$FF8C00` is not empty** — it is inside the Shifter/DMA window and answers. The I/O page's first
   refusing stretch above the ports is `$FF9600`.
8. **`main` moves under you.** It did twice during #165 (an `A16`-independent `#161` picture change and
   a docs stamp). Fetch, rebase, and re-take every number you quote; a pair names a commit, not a repo.

## 6. Reading list

- **#178** (this brief's ticket), **#177** (the base), **#165** (the held flip, its closing comment has
  the four-way table), **#161** (the frame snapshot and the mono/colour row).
- `design/video.md` §4 (the latches, the group, the window's sixteen pixels), §6 (the line's address
  step and the counter); `design/blitter.md` §2 (the strobes), §8 (the flip and its witness);
  `design/validation.md` §2–§4 (what a row may measure); ADR 0011 (the four `MD` words and `group`);
  ADR 0018 §1 (the snapshot's two grids).
- `src/TheST.Machine/Chips/Video.cs`: `PaintGroup`, `CommitPicture`, `Rotate`, `FillBorder`;
  `SystemControlUnit.cs`: `DeliverGroup`, `ReadVideoMemory`, `BeginVideoLine`;
  `SystemControlUnit.Counters.cs`: `VideoBase`, `LineWidthBytes`.
- EmuTOS 1.4 source (`roms/emutos-1.4/emutos-src-1.4.tar.gz`): `bios/machine.c:303` (`detect_blitter`),
  `bios/vectors.S:1382` (`check_read_byte`), `desk/deskmain.c:2040-2075` (the draw order and
  `Blitmode`), `desk/deskapp.c:95-135` (the INF defaults, `INF_E2_BLITTER`, the `#Q` pattern),
  `vdi/vdi_raster.c:363-410` (`hwblit_raster`), `:735-775` and `:1440-1460` (`blitter_is_enabled`
  gates), `vdi/vdi_line.c:189-260` (the vertical-line blit and the `tas` loop), `include/blitter.h`
  (the register map, `BUSY`/`HOG`/`FXSR`).
- `runs/165/pre`, `pre-base`, `post1`, `post6` in `/opt/data/the-st-wt/165-decode` (their `run.state`,
  `run.report`, `desktop.ppm`; `post6` also carries `ram.bin`).
