# #283 — B7 at `SKEW ≠ 0`: follow Hatari's model until proven wrong

> **EXECUTED — #283 is CLOSED** (2026-12-28). Merge `c17387c67ae50fa46b26a6a96570e06fd07d6b25`
> (PR #717); the merged tree is identical to `d362422d`. Code `8abbf5e7` on the merged tree
> `48dbb1ad` (`origin/main` `82c6cc5d`); docs `964d3353`, `dbb273d6`, `d362422d` and the landing
> record. The after-record is `docs/handoffs/the-st-283-after-blitter-nfsr-hatari.md`; the gate
> stamp `runs/20261228T213032Z` (PASS — 3 182 `ok`, 0 `FAIL`, G8 11.32 ms of the 11.50 budget);
> `check-blitter` 106 → 114 (six NFSR-corner rows + main's two `FXSR` rows from #686); both folds
> unmoved (colour `82335cea…`/`8c4f675e…` desktop 1121; mono `12c25539…`/`7ab87ff8…` desktop
> 1191). Q1 and Q2 are Hatari's model by the owner's ruling of 2026-12-28; Q3 (`X COUNT > 1` with
> `NFSR`) stays split; trap 1 corrected in the record. `FXSR`'s extra-read fix had already landed
> on main as `c8ec30c0` (#686).

> **Brief, 2026-12-28** (host wslc). Numbers taken on `the-st` `main` at `bb719785`; re-grep the
> lines on the day. Machine-side ticket (`src/TheST.Machine/Chips/Blitter.cs`): a dotnet build,
> `check-blitter`, the boot pair and the record. Ticket body: #283.

## Next ticket

**#283**, re-oriented by the owner's ruling of 2026-12-28 (verbatim):

> *"we follow the Hatari model until proven wrong when the silicon implementation research + deep
> internet search return no answer on implementation design"*

So the ticket is no longer "wait for a guest that draws the corner": where the record (the Cwik
RTL, Zietz's capture, the mailing list, the Paranoid's note) and a deep search produce **no
answer**, the model **adopts Hatari's semantics** — and stops there until something proves it
wrong (a guest's own drawing, or a hardware capture with `SKEW ≠ 0`). Where the guest has already
proven Hatari wrong, the guest wins.

## §0 — the one thing first

```sh
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 283-blitter-nfsr-hatari /opt/data/the-st-wt/283-blitter-nfsr-hatari origin/main
cd /opt/data/the-st-wt/283-blitter-nfsr-hatari
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame          # git-ignored
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
dotnet build TheST.sln -c Debug -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-blitter | grep -c '   ok '     # 106 ok, 0 FAIL
bash scripts/verify-book.sh >/dev/null 2>&1; echo "book gate: $?"   # the book is not this ticket's; just note it
```

## 1. What the tree hands you

**The corner's record** (`design/emulator-limitations.md` **B7**, line ~57: state
`measured-elsewhere`, `coverage` **open**; `design/blitter.md` §8's second divergence; the ticket
body's three questions):

- **Settled by hardware** (Zietz's `blitemu.c` + `test_out.txt`, `hatari/tests/blitter/`): the four
  `sign × FXSR × NFSR` combinations at **`X COUNT 1`, `SKEW 0`**; forward + `NFSR` writes nothing,
  reversed + `NFSR` writes the odd words of stale buffer. That is not to be measured again.
- **The mechanism's shape** (Cwik's RTL): `skipNextSrc = XC2 & (bltState == ST_WDEST) & Nfsr`,
  `nfsrCycle = bltActive & writeCycle & Nfsr & XC1`, source increment picks `Y` when
  `XC1 | (XC2 & Nfsr)`; the shifter is one 32-bit window fed 16 bits a read, `SKEW` taps it.
- **What the guests show**: `#262` fixed the AES desktop's icon redraw — `NFSR` set, `SKEW 4`,
  **three destination words from two source words** (`X COUNT 3`) — with a shift plus a fill from
  the bus latch, and `check-blitter`'s third suppressed-read row grades it (`$4000 $3444 $1337
  $2000 $1222 $0111`). That shape is **outside** Hatari's gate (see below): Hatari would draw the
  4-pixel band `#262` removed, so in *that* shape Hatari is already proven wrong.
- **The three open questions** (the ticket's): **Q1** what fills the half the suppressed read
  would have filled at `SKEW ≠ 0`; **Q2** Hatari's second shift (after the write), unmodelled here
  and invisible with today's guests; **Q3** `X COUNT > 1` with `NFSR` (no published coverage).
- **The research found no answer**: no hardware capture at `SKEW ≠ 0` exists in the record
  (`blitemu.c` never sets a skew bit; Zietz's 2017 EmuTOS-devel note says only "random pixels");
  the Paranoid's note is prose, not a measurement. (The session should run the deep search once
  more and record what it searched — the ruling is explicit about it.)
- **Hatari's model, verbatim from the vendored `hatari/src/blitter.c`** (master today):
  - `Blitter_SourceShift()` (~530): `buffer <<= 16` (or `>>= 16` when the increment is negative);
    `Blitter_SourceFetch(nfsr_on)` (~540): `nfsr_on` **does not read the bus** — it fills from
    `BlitterState.bus_word` (the last bus word), else `Blitter_ReadWord(src_addr)`.
  - the suppressed read is scheduled by counts: at the start of a line `BlitterState.nfsr = 0`
    (~838); when `x_count == 2 && Vars.nfsr` it sets `BlitterState.nfsr = 1` (~865), and the normal
    read is skipped when that flag is set (~744).
  - "**Special 'weird' case for x_count=1 and NFSR=1**": `SourceShift(); SourceFetch(true)` **both
    before the LOP** (~762–766) **and after the write** (~782–786) — the double shift.
  - the gate on the double shift is `Vars.nfsr && BlitterRegs.x_count == 1` — a longer line gets
    nothing.
- **What must not move**: the gate's boot pair (`frames_to_desktop` 1 121 etc. — re-take) and the
  record stream: no boot transfer is `NFSR`, so a re-ruling of this corner is a data-path change
  with no fold to bless — check that by comparing the folds before and after.

## 2. The asks, in the order to take them

1. **One deep search, recorded.** Run the deep internet search again for a hardware observation
   of `NFSR` with `SKEW ≠ 0` (Atari-Forum, demoscene docs, Hatari/Steem SSE/Arne/EmuTOS commits,
   Zietz, Cwik's RTL, MAME's `blitter`), and write in the record what was searched and what came
   back. No result → the ruling applies; a result → it decides.
2. **Adopt Hatari's semantics where the record is silent** — Q1 and Q2 (the `SKEW ≠ 0`, `X COUNT 1`
   case): the last word's normal read skipped (`x_count == 2` sets the flag), then
   `SourceShift(); SourceFetch(true)` before the LOP and again after the write, the fetch filling
   from the last bus word without reading the bus. Keep the `X COUNT > 1` behaviour `#262` proved
   (the AES redraw, `SKEW 4`, `X COUNT 3`): the guest wins where it has spoken.
   *Witness:* `check-blitter`'s suppressed-read rows updated to the new expectation (the six words
   in the row's comment move if the shift changes); the AES-draw row stays as it is; a note in
   `Blitter.PerformAccess`'s comment that the `SKEW ≠ 0`, `X COUNT 1` path is Hatari's model by the
   owner's ruling, not hardware.
3. **Prove nothing else moved.** The boot pair and both folds byte-identical (there is no `NFSR`
   transfer in the boot); `check-blitter` 106; `scripts/validate.sh` as before (G8 is the box's).
4. **Move the row, in one commit.** `design/emulator-limitations.md` **B7**'s claim and state say
   what the model now does and who it follows (Hatari by the ruling — the register's own
   vocabulary for a reading that is not hardware; the row's `coverage` stays what it is or says
   what closed it); `design/blitter.md` §8's second divergence restated; the ticket comment
   closing the three questions: Q1/Q2 answered by Hatari's model by ruling, Q3 stays split (the
   guest's shape kept, Hatari's gate not extended).
   *Witness:* `check-blitter`, the boot folds, the record.

## 3. The bar to reproduce

- `check-blitter` 106 ok, 0 FAIL (with the rows changed as the new model demands), the AES-draw
  row unchanged; boot pair and `run.digest` / `run.stream` byte-identical to `origin/main`'s
  (no boot `NFSR` transfer).
- `scripts/validate.sh`: the tree's standing (G8 quoted with the host and `loadavg`).
- The record `docs/handoffs/the-st-283-after-blitter-nfsr-hatari.md`: the deep search, Hatari's
  five code points quoted with lines, the model's diff in `Blitter.PerformAccess`, the rows
  changed, the folds' hashes before and after.

## 4. Traps

1. **Hatari's gate is `x_count == 1` — do not copy it onto longer lines.** The AES guest proved
   the shift is needed at `X COUNT 3` (`#262`); Hatari would draw the band back there. The ruling
   extends to the silences in the record, not over the guest's evidence.
2. **Hatari's `SourceFetch(true)` does not read the bus** — it fills from `BlitterState.bus_word`
   (the last bus word), whereas `#262`'s model fills from *its* bus latch; align the words you
   fill with before you claim "Hatari's model".
3. **The double shift is invisible with today's guests** (measured on `#262`'s case) — so the
   witness is the code reading and the updated `check-blitter` rows, not a picture; say so, do not
   claim a measurement of the chip.
4. **No fold to bless is a claim, not a hope**: run the boot's two folds and the record stream
   before and after; if any moves, that is a re-bless question and stops the change.
5. **The register's vocabulary is the register's**: do not invent a `state` word for "follows
   Hatari"; read `design/emulator-limitations.md`'s state column (`measured-elsewhere`,
   `measured`, `inferred`, `ours`, `open`) and pick the one the row's rule allows — a ruling by
   another emulator is not a measurement.
6. The `book/` chapters that describe B7? `scripts/verify-book.sh` is red on `main` for reasons
   outside this ticket (check before you blame your change); do not sweep it in.

## 5. Reading list

- **#283** body (Q1/Q2/Q3, the four candidate semantics, the settle protocol); **#262** and
  `docs/handoffs/the-st-262-after-the-double-view.md` (the measurement and the three candidates).
- `design/emulator-limitations.md` **B7** (~57) and the 2026-12-12 note under it;
  `design/blitter.md` §8 (the second divergence, the absent/stub contract) and §4.6; the vendored
  `hatari/src/blitter.c` (`Blitter_SourceShift` ~530, `Blitter_SourceFetch` ~540, the `nfsr` flag
  schedule ~744/~838/~865, the "special 'weird' case" ~762–766 and ~782–786);
  `hatari/tests/blitter/blitemu.c` + `test_out.txt`.
- `tools/validation-harness/CheckBlitter.cs` (the third suppressed-read row);
  `src/TheST.Machine/Chips/Blitter.cs` (`PerformAccess`).
