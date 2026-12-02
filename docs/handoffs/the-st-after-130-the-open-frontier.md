# the-st — after #130: the chips' residue is closed, the pair awaits a word, and the frontier is the input path

> **AFTER #130 (2026-12-02) — #130 is closed and its pair blessed.** The code is `9a66dce`, the book `7bda9e8`, the witnesses `398cfc5` (rebased onto
> `origin/main` `c84ea60`, #146's keyboard; #131 on #32 on #140 behind it). Gate `runs/20261202T063940Z` **PASS**, exit 0, G8 **10.70 ms** at n 799 (load 1.23); the parent-versus-child series is in §2. Rows: `check-video` 17
> assertions, six reverts seen red (§1). The pair was blessed by the owner the same day (§2).
> **The pair moved by exactly one record and was blessed the same day; the front is the input path — §4.**
> Successor: the input path's map, [#144](https://github.com/laurentprudhon/the-st/issues/144) — #146 closed,
> [#147](https://github.com/laurentprudhon/the-st/issues/147) is in flight (its handoff is
> `/opt/data/handoffs/the-st-147-after-146.md`), and [#148](https://github.com/laurentprudhon/the-st/issues/148)'s
> is `/opt/data/handoffs/the-st-148-the-resolver.md` — §4.

**Repo**: `/opt/data/the-st` (clone of `github.com/laurentprudhon/the-st`) — worktree
`/opt/data/the-st-wt/130-book`. **Tip when written**: `9a66dce` (code) + `7bda9e8` (book), rebased onto `c84ea60`, 2026-12-02.

## 1. What landed

Five behaviours and the register bound, one `check-video` of 17 assertions, then the book's cells:

| #130's behaviour | where it lives | the row `check-video` prints |
|---|---|---|
| the bound (`$FF8264`/`$FF8265`) | `Video._shifter` is `0x26` bytes | store 03 and 09, read them back |
| the palette's byte duplication | `SystemControlUnit.AccessShifterOrDma` | `$0707` in D0 and in the latch |
| the palette's rotation | `Video.Rotate` at the pixel | `$0707` → `$0E0E` at the border; `$0777` → `$0EEE` in a fetched pixel |
| the border on 284 rows | `Video.RowStart`/`FillBand` | 39 + 45 + 200 rows of palette colour 0 |
| the 21st group | `SystemControlUnit.GroupsThisLine` | 20/4 000 unscrolled, 21/4 200 with `$FF8265 = 1` |
| the counter's edges | `Video.PixelPhase` | 576 of 640 window columns fetched against 640 |

**Falsifiers, each reverted in the worktree and seen red** (the detail strings are in the ticket's
resolution comment): the bound (11 rows red, `D1 = $00`), the duplication (6 rows, `D0 = $0007`), the
rotation (3 rows, `0 of 640`), the 21st group (2 rows, `20` and `4,000`), the edge skip (2 rows, `640 of
640`), the border bands (2 rows, `0 of 39` upper rows).

The book: 4.5's counter, 21st group, palette, byte write, border and pixel-counter rows print `modelled`;
the scroll row was **split** (the 0–15 px shift stays `by ruling (payload)`, the late start / short end is
its own `modelled` row); 4.6's Timer A, map, edge and even-byte rows print `modelled` and U203's summary
declares nothing; 4.8's walk re-verified; two dated corrections in `design/video.md` (§3, §8) and one in
`research/gst-shifter-implementation.md` §4.7 (the two labels were swapped).

## 2. The pair: one record, and the owner's question

| | digest | stream |
|---|---|---|
| parent (`4a083da`) | `6eb496a1e6d7c4b3f51d1c57a70b2b8b6e124ce78887179f91121424c2532459` | `383024f4a5397589af4aa64ee6c0a87a74567edbee7d57b5d30cb3e6cf5b57a9` |
| this tree | `abfac41f2a67ed26458f2cea1c6c00099a64929f3c0115a006255795d7b3ab48` | `527c85004139a5cd6e1a2497e3db31c3d64e03a07b1affa6fc25c2bb85f4e7cb` |

Counts, identical on both sides (`runs/base130` versus `runs/final130`, `boot --frames 1400`):
`frames_to_desktop=1123`, `instructions=8751322`, `bus_cycles=20921735`, `groups=5084000`,
`chunks=5084000`, `de_records=508400`, `pops_per_frame=40486.2`.

**The movement is one record, and it is the defect's fix**: `run.stream` differs in exactly one word (the
batch between ticks 2 408 448 and 2 438 824) and `run.digest` from batch 69 774 on — the seq renumbering
every later batch inherits. Isolated by mutation: skipping the anchor for indices `>= 0x24` returns the
parent digest **byte for byte**. The record is EmuTOS's `Setrez` writing `STE_HORZ_SCROLL = 0` once
(`roms/emutos-1.4/src/bios/screen.c:586`): a store that used to fall off the 0x24 array, so no anchor and
no record. design/video.md §8 anchors the pixel offset on every write, so the record belongs; the pair moved
because the machine was not recording a write it accepted.

**The question (asked on the issue, unanswered at the time of writing)**: *bless the new pair* — or rule
that the two fine-scroll registers should not anchor, which is a design §8 edit and a second commit.

G8 was red once in this session (`11.09 ms` at load 1.27, gate `runs/20261202T061811Z`) and is the host:
parent 10.62 / 10.77 / 10.40 ms against child 10.80 / 10.64 / 10.60 at load 0.34–0.80, alternating in one
sitting. The border's 70 560 words a frame are a `Span.Fill`, not a scalar loop, for exactly this reason.

## 3. What #130 leaves open, with where it is written

- **The pixel counter's anchor payload** is the display row (line 39 is row 0), not the counter's phase. A
  record's payload is a member of the stream and moving it moves the pair a second time — the owner's call,
  left as found (`docs/handoffs/the-st-130-the-video-gaps.md` §4 named it; `Video.PaintGroup`'s comment says
  so in the code).
- **The `PRELOAD` instant.** The 21st group is delivered as the window closes, not a group before `DE`
  opens: `DeAssertOffset` is 56 ticks and a group is 64, so it cannot be issued a whole group early inside
  the line. Recorded as a model choice in `design/video.md` §3 and in `SystemControlUnit.GroupInstant`.
- **Hatari's line-end splice.** Hatari fills the last 16 pixels of a no-prefetch line from the end-of-line
  fetch (the next line's words); the model writes palette 0 there, which is the book's row. The shift
  between the edges is payload and is not modelled, so the divergence is the shift's, not a defect —
  it is in `check-video`'s header.
- **`S10`** (`$FF8265` written 8 → 0 mid-line, whether the off-by-one is the Shifter's or U400's) is
  untouched; the register row stays `open` and its experiment is the study's §7 experiment 4.
- **The 336-pixel opening and the overshoot** stay `by ruling (payload)`.

## 4. The next ticket

The chips campaign's residue is closed (map [#131](https://github.com/laurentprudhon/the-st/issues/131) is
closed; #130 was its last book claim). The open frontier:

1. **[#146](https://github.com/laurentprudhon/the-st/issues/146)** — the keyboard on the wire. **Closed**
   (`a7a2525`): the chip, the matrix and the two buffers are in, built in the bench.
2. **[#147](https://github.com/laurentprudhon/the-st/issues/147)** — the pointer and the joystick: the
   quadrature decode, the records, the reset window's latches, the port block. **In flight** in a parallel
   session; its handoff is `/opt/data/handoffs/the-st-147-after-146.md`.
3. **[#148](https://github.com/laurentprudhon/the-st/issues/148)** — the resolver: character → a position in
   the image's own table (ADR 0017's ruling as code). **Free, parallel-safe**, and written up:
   `/opt/data/handoffs/the-st-148-the-resolver.md`.
4. **[#149](https://github.com/laurentprudhon/the-st/issues/149)** — typed at the desktop: the map's
   acceptance row, and the one that proves the whole ladder.
5. The disk's two: **#125** (the wiring) and **#127** (the validation: a boot disk, reads, writes and the
   digital classes).

Nothing in this session changes any of their premises: `Video` gained `Prefetch`, `PrefetchGroups`,
`PixelPhase` and `PixelOffset` as named members, and `SystemControlUnit` reads `PrefetchGroups` when it
schedules — a new public surface on two chips, and the pattern a later chip's host view can copy.

## 5. Traps this session paid for

- **A fresh worktree has no corpus and no vendored microcode.** `scripts/verify-book.sh` reads
  `research/vendor/m68000/m68000.lst` and `m68000gen.py`; without them two chapters fail with a `paths:`
  error that reads like a book defect. Copy them from `/opt/data/the-st` and `sha256sum -c SHA256SUMS`.
- **A `record`'s payload and a record's *presence* move the pair differently.** The palette anchor's word
  (`$0007` → `$0707`) was *not* what moved this boot — no byte palette write happens in it. The added
  shifter anchor was. Measure by isolating, never by reasoning from the diff: `run.stream` differing in one
  word says "one record added"; differing in a run of words says "a payload moved".
- **A mirror mutation with `if (false)` does not compile here** (`CS0162`, warnings are errors). Mutate a
  predicate instead (`group == 0 && PixelPhase > 15`).
- **`boot` resolves `roms/…` from the current directory.** A series run from a scratch directory produces
  no `run.state` and no error on stdout, which reads like the harness refusing the run.
- **An edit made while the gate is running is not the tree the gate tested.** The session's first full gate
  ran on a tree whose comments then changed; the quoted stamp is the second run's.

## 6. Environment

`export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH
DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1` (no ICU on this host).
`bash scripts/validate.sh` (code, ~6 min, G8 in Release), `bash scripts/verify-book.sh` (book),
`bash scripts/verify-research.sh research/<study>.md` (a study), `check-video` alone is seconds.
