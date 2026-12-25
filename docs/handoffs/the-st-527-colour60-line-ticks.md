# #527 — Sound on the 60 Hz field: `Colour60`'s line is 2 032 ticks; the block turnover wake moves the digests

> **Brief written 2026-12-25 on `origin/main` `11b19fab`**, from a throwaway worktree whose §0 block
> was run end to end and whose four readings are quoted below. The fix's own trial (§2 A1 and the
> table in §3) was measured on `c38b550b`, the tree that worktree was cut from:
> `git diff --stat c38b550b 11b19fab -- src/TheST.Machine` is empty (#541 landed analysis-cli, the
> harness and docs only), so the trial's numbers are this tree's. Ticket **#527**, filed 2026-12-23
> by the #450/#451 after-record; open, unassigned until this file's commit.
>
> **One sitting: one line of `src/TheST.Machine`, two harness rows, and a bless ask** — the fix
> moves both tubes' digest, with the streams, desktops, pops a frame, instructions and bus cycles
> unmoved (measured, §3 A3).
>
> **The tree carries** #541 (analysis-cli braindamage instruments), #533 (`keys` raw IKBD
> injection), #538 (the STE video timings), #492's ask C: none touches this ticket's files. **This
> file programs #527 only**; #528 and #531 keep their own tickets (§5 names them for the schedule).

## Next ticket

**#527** — the one of the three residue tickets with no ruling in its path: the constant contradicts
the SCU's own line (`Raster.cs:553`) and its own doc comment (`Raster.cs:109`), so the reading is
settled and the fidelity bar decides it. On the owner's word the bless closes it the same session.

Of the other two (the owner schedules them): **#528** needs his ruling before its line can be
written — which of the two 0x44 channels moves, and he prices the fold movement; **#531** is a study
whose deliverable is an answer — what `Cpu.PC` is at a frame boundary is `AU`
(`M68000.cs:301`: the address adder, a scratch inside an exception entry), so its session writes the
answer and the design decision, not code. Three sittings, this file the first.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-527; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 527-colour60-line-ticks /opt/data/the-st-wt/527-colour60-line-ticks origin/main
cd /opt/data/the-st-wt/527-colour60-line-ticks
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo      # the solution includes validation-harness
dotnet build TheST.sln -c Release -v q -nologo    # validate.sh runs the Release apphost and never builds it
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-assets check-sound check-sound-record check-volume; do
  printf '%-18s %s ok\n' "$c" "$($H $c | grep -cE '^  ok ')"
done
$H check-assets | grep -A1 'block cut is the Sound'   # the subject row's detail line
```

Expected readings on `11b19fab` (2026-12-25, host `7aecd6e9d21c`): `check-assets` **109** ok,
`check-sound` **126**, `check-sound-record` **33**, `check-volume` **64** — 0 FAIL each, and the
`check-assets` detail line reads `2 block(s) at tick 0/4171 entries, tick 534416/4171 entries;
Ticks.Frame is 641024; BlockOf(534 415)=0, BlockOf(534 416)=1, BlockOf(641 024)=1` — 4 171 is the
defect's reading, green today (§4 trap 3).

## 1. What the tree hands you (taken on `11b19fab`, 2026-12-25)

| fact | value |
|---|---|
| the wrong constant | `src/TheST.Machine/Chips/SystemControlUnit.Raster.cs:110-111`: `Colour60 = new(60 * 4 + LineTicks, 263, 34, …)` → `RasterNow.LineTicks` reads `60*4 + 2048` = **2 288** on the 60 Hz raster (`LineTicks` there is `SystemControlUnit.LineTicks` = `Ticks.Line`, the 50 Hz 2 048) |
| what the SCU wraps | `Raster.cs:553`: `_lineTicks = (Freq50At(instant) ? Line50Clocks : Line60Clocks) * CycleClockTicks` → 508 × 4 = **2 032**; `Line60Clocks = 508` (`:66`), `CycleClockTicks = 4` (`:174`); the emergent 60 Hz field is 263 × 2 032 = **534 416** ticks (`CheckBeam.cs:34` `SixtyFrame`, `SteDmaChecks.cs:370` `ResetFieldTicks`) |
| the doc comment already says it | `Raster.cs:109`: "The 60 Hz colour raster: 263 lines of 2 032 ticks, 200 active from line 34, window cycles 52..372" — the description contradicts the expression under it |
| the readers | `RasterNow` (`Raster.cs:160-172`) returns `HiRes71` on `_mde & 2`, else `Freq50At(Clock) ? Colour50 : Colour60`. `.LineTicks` has one reader: `Sound.RasterTicks` (`Sound.cs:1189`). `.Lines` has three, all in `VideoOracleChecks.cs:481,549,564` (labels only) |
| Sound's side | `RasterTicks` (`:1189`) → `RasterEntries` (`:1192`, **no call site**) and `BlockEnd = _blockStart + RasterTicks` (`:1198`) — the wait date a silent chip still owes (`:1415`, and `:1408` when sounding). The block's capacity is `BlockEntries = Ticks.Frame / StepTicks = 5 008` (`:176`, read at `:856`), not the raster's |
| the subject row today | `tools/validation-harness/SteDmaChecks.cs:364` `BlockCutIsTheChipsOwn()` (reset 60 Hz fixture, `new SteDmaProgram(fiftyHertz: false)`, cut at `(2 * ResetFieldTicks) + 5_000`): **ok**, and its detail line reads the two blocks at `tick 0/4171 entries, tick 534416/4171 entries` — 4 171 × 128 = 533 888 ticks against the field's 534 416 (4 175.125 entries) |
| nothing else reads the nominal | `git grep -n Colour60 -- src tools tests design` → the declaration and `Raster.cs:169` only; no check asserts 2 288; no design doc quotes it (sound-path §151/§585 and video §441/§525 state the rule as `RasterNow.LineTicks × Lines`, which the fix makes true at 60 Hz) |

## 2. The asks, in order

### A1 — the line: `Line60Clocks * CycleClockTicks` (2 032)

`Raster.cs:111`: `new(60 * 4 + LineTicks, 263, 34, …)` → `new(Line60Clocks * CycleClockTicks, 263, 34, …)`.
One expression; `Colour50` (`:106-107`) and `HiRes71` (`:114-115`) are already their own constants and
stay. **Trial measured** (only this line changed, on `c38b550b`): `check-assets` 109 ok 0 FAIL with
the detail line at `tick 0/4175 entries, tick 534416/4175 entries`; `check-sound` 126,
`check-sound-record` 33, `check-volume` 64 — unchanged, 0 FAIL.

### A2 — the witness rows: `check-assets` 109 → 111

Both in `SteDmaChecks.BlockCutIsTheChipsOwn()`, beside the existing row at `:388` (which stays:
it asserts `FirstTick`, the emergent stamp 0 / 534 416, and is green over the defect):

1. **the 60 Hz nominal is the field the SCU wraps**: `program.Machine.SystemControlUnit.RasterNow.LineTicks == 2_032 && …Lines == 263` (534 416 ticks) — reads 2 288 today.
2. **the reset 60 Hz block is the field's whole 4 175 entries**: `capture.Blocks[0].Count == 4_175 && capture.Blocks[1].Count == 4_175` — reads 4 171 today.

Red proof, quoted in the commit: with both rows in and A1's line reverted → `check-assets` 109 ok
2 FAIL; A1 restored → **111 ok 0 FAIL**. One `fix(#527): …` commit carrying `Raster.cs` and
`SteDmaChecks.cs`.

### A3 — the bless: both digests move, the streams do not (measured)

`boot --frames 1400` in Debug, fix on vs the blessed constants (`scripts/cpu-shape-check.sh:515-521`):

| | blessed (`#538`) | A1 on | moved |
|---|---|---|---|
| colour digest / stream | `6c132185…` / **`d059c301…`** | `fde44afc…` / **`d059c301…`** | **digest only** |
| colour desktop, pops a frame, instructions, bus cycles | 1 121, 68 251.7, 17 103 054, 40 487 532 | identical | no |
| colour `batches` | 58 633 304 | 58 633 305 | **+1** |
| mono digest / stream | `3e21ad1b…` / **`7bceed69…`** | `be3e0e58…` / **`7bceed69…`** | **digest only** |
| mono desktop, pops a frame, instructions, bus cycles | 1 191, 73 460.1, 17 802 497, 42 175 417 | identical | no |
| mono `batches` | 65 017 118 | 65 016 066 | **−1 052** |

The first moved batch instant is 38 912 (colour): 543 312 against 543 328 — the reset 60 Hz block's
turnover wake, dated at the field's wrap instead of 67 328 ticks past it. The streams, desktops,
pops, instruction and bus-cycle counts are identical because the moved date appends no record.

So the PR body carries the ask in the same turn the PR opens, and names the two unchanged streams,
desktops and work counts beside the two digests; on the owner's word, merge, then a **`bless(#527)`**
commit on `main` re-cutting `EXPECT_DIGEST` (`6c132185` → `fde44afc`) and `EXPECT_MONO_DIGEST`
(`3e21ad1b` → `be3e0e58`) — and only those (`EXPECT_STREAM`, `EXPECT_MONO_STREAM`,
`EXPECT_DESKTOP`, `EXPECT_MONO_DESKTOP` do not move) — with the cause in the script's own comment
block, proved by a fresh `boot --frames 1400` on each tube. The PR never touches `EXPECT_*`; read
silence as no and leave the PR open with the bless as the one thing blocking it.

## 3. The bar to reproduce

- **readings on the branch** (before any edit): `check-assets` 109, `check-sound` 126,
  `check-sound-record` 33, `check-volume` 64 — all 0 FAIL; detail line `…/4171 entries`.
- **after A1 + A2**: `check-assets` **111** ok 0 FAIL, detail line `tick 0/4175 entries, tick
  534416/4175 entries`; the other three unchanged; red proof as A2 (109 ok 2 FAIL with A1 reverted).
- **folds**: the trial's pair, re-taken on the branch because the branch is what the gate grades —
  colour digest `fde44afc…` / stream `d059c301…`, desktop 1 121, 68 251.7 pops; mono digest
  `be3e0e58…` / stream `7bceed69…`, desktop 1 191, 73 460.1 pops; batches +1 / −1 052. The shape
  check's folds rows FAIL until the bless: that is the ask, not a regression.
- **gate**: `validate.sh` and `scripts/cpu-shape-check.sh <parent>` run alone on a quiet box
  (`ps -eo pid,etime,pcpu,args | grep -E 'validation-harness|validate\.sh|cpu-shape'` empty, Release
  built, `TMPDIR` set); corpus column 317 500 / 317 500 expected (the fix touches no instruction);
  G8 is the host's reading — quote both series and `pops_per_frame` when it reds; the two wake-chain
  goldens (`check-scu-trace`, `check-mfp-trace`) are quoted as the gate prints them — the moved
  wake is Sound's own log wait, and if a chain moved it is re-blessed by the same commit with
  `--re-bless` and named there.

## 4. Traps

1. **The ticket's "No fold moves today (the boot is 50 Hz)" is a forecast the trial refutes.** After
   `/RESET` the machine is the 60 Hz one (`design/video.md:732-733`); the sound block's turnover
   wake is scheduled on it at reset, so the fix moves both tubes' digest (colour batches +1, mono
   −1 052) with streams, desktops, pops, instructions and bus cycles identical (§3 A3). Do not
   hunt a regression and do not merge on silence.
2. **`RasterEntries` (`Sound.cs:1192`) is not what sizes the block.** `AdvanceTo` reads
   `BlockEntries = Ticks.Frame / StepTicks = 5 008` (`Sound.cs:176,856`); `RasterEntries` has no
   call site. The 4 175 comes out of the wake date (`BlockEnd`, `:1198` / `:1408-1415`); leave
   `RasterEntries` where it is.
3. **The subject row passes both ways.** `BlockCutIsTheChipsOwn`'s row (`SteDmaChecks.cs:388`)
   asserts `FirstTick`; A2's two rows are the witness — a session that lands A1 alone has a green
   check and no witness.
4. **`check-assets` is the check, section 9 is the file.** Count with the check's own `^  ok `
   lines (two spaces), never by arithmetic on rows (`grep -c` exits 1 on zero); `BlockCut` detail
   lines sit *under* their `ok` line, so `grep -A1`.
5. **Env exports belong in the same command string as the run** (§0 is one block for that reason),
   and the gate's own traps — a red G8 with pops and folds unmoved is the host's — are in
   `the-st-handoffs`, "Landing: the gate, the blessing, the merge".

## 5. Reading list

- #527's body: the whole measurement (2 288, 601 744, 534 416, 67 328, 4 171 = 533 888, 4 175).
- `docs/handoffs/the-st-450-451-after-sound-records.md:159` (#527 filed), `:164` (#528).
- `src/TheST.Machine/Chips/SystemControlUnit.Raster.cs:66,106-115,160-174,553`;
  `src/TheST.Machine/Chips/Sound.cs:176,856,1189-1198,1405-1420`;
  `tools/validation-harness/SteDmaChecks.cs:364-394`.
- `design/video.md:732-733` (after `/RESET`, the 60 Hz raster); `design/sound-path.md:151,585` (the
  block commits on `RasterNow.LineTicks × Lines`).
- `the-st-handoffs`: "Landing: the gate, the blessing, the merge", and `references/landing-the-branch.md`.
- Residue, for the owner's schedule: **#528** — `Channels.cs:61` `BlitterCommand` and `Sound.cs:124`
  `MicrowireLog` are both `Internal 0x44`; `Engine.LogInternal` keys by `channel.Id` (`Engine.cs:159-162`)
  and the id is folded in `Engine.Debug.cs:179,184` (digest and stream); the next free slot above
  0x54 is 0x55. **#531** — `probe --frames-csv` reads `_machine.Cpu.PC` at `ReplayProbe.cs:413`
  after `Engine.Run(frame * Ticks.Frame)`, an instant that is not an instruction boundary, while
  `Cpu.PC` is `_au`, the address adder (`M68000.cs:296-301`), which an exception entry uses as its
  own scratch (`M68000.Exception.cs:378`, the frame at `_ssp − 6`).
