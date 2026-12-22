# #501 — Floppy read of an index-crossing STX sector starts its data a revolution early when the head is in bytes 0–17 or 6269–6294

> **Brief written 2026-12-22 on `origin/main` `24bbbf44`** (numbers re-taken there; #493 Gods disk 1
> landed `a82ad7e1`, #494 Xenon II disk 2 landed `2472dd7b`). This is the **residue #501** filed beside
> #494. Load `the-st-machine-debugging` first — `Floppy`'s byte clock and the bench rules are there;
> `the-st-handoffs` governs the landing.
>
> **Next ticket**: the round-3 chain's next is **#492**
> (`docs/handoffs/the-st-492-braindamage-after-3d.md` on `main`, analysis-first, machine fix only with
> the owner's bless); **#501 is the small alternative** — one predicate in `Floppy.Search` and one or
> two rows in `check-stx`, no analysis session. The owner sends the next sitting; a session with an
> hour takes #501.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-501; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 501-index-crossing-read /opt/data/the-st-wt/501-index-crossing-read origin/main
cd /opt/data/the-st-wt/501-index-crossing-read
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-probe check-trace-diff check-fdc check-phases check-bus check-reset check-host-reset check-stx; do
  printf '%-18s %s ok\n' "$c" "$($H $c | grep -cE '^ *ok ')"
done
```

Expected readings (re-taken on `24bbbf44`, 2026-12-22):

```
check-probe        42 ok
check-trace-diff   18 ok
check-fdc          83 ok    # 80 + the three #493 rows; #493's brief read 80 on 73dc7ebd
check-phases       14 ok
check-bus          24 ok
check-reset        25 ok
check-host-reset   23 ok
check-stx          67 ok    # the ticket's check; the 6 #494 rows live in IndexCrossing()
```

`check-probe` ~25 s; the others are seconds. A count that is off is a stale harness binary — rebuild
`tools/validation-harness/validation-harness.csproj`, not the model.

## 1. What the tree hands you (measured on `24bbbf44`)

| fact | value |
|---|---|
| #494 landed | `2472dd7b`, merged `fca2a532`: `DiskFormat.FieldBytes` / `WriteFieldCircular`; `StxReader.ReadImageTrack` places a field whose span fits the track at a circular offset; `DiskLayout.Describe` seeds its walk from the track's last ID field; `design/disk-loader.md` §5.4 amended in place |
| the image | `store/635736713dd053fb.stx` — "Xenon II - Megablast (Disk 2 of 2).stx" (`store/spool.json:7`), track 0 side 0, 6 295 bytes: sector 1's IDAM at byte 6 268, data mark wrapped to byte 17, payload 18..529, CRC 530..531 |
| the check and its fixture | `tools/validation-harness/CheckStx.cs`: `IndexCrossing()` at line 693 (called from `Run()` line 73), 6 rows, all green. Fixture: `TrackBytes` 6 250, `SectorBytes` 614, `IndexGapBytes` 60; wrapped data block at offset 17, `ReadTicks` 16 404 × 32; its wrapped IDAM sits at byte 6 223 (`wrappedStart` + 15, `wrappedStart = TrackBytes − 42`); the bench row reads from head 3 125 and asserts byte 0 at `at + 3 143 × Floppy.ByteTicks` (17 + 1 − 3 125 + 6 250) |
| the defect's site | `Floppy.Search` (line 2127): the scan matches an IDAM at circular `offset = (head + step) % length`, finds its mark with `DataMark(offset + 7, DataMarkWindowMfm)` (line 2253, returns a **circular offset** or −1), then `dataStart = NextByteInstant(dam + 1, at)` (line 2194) — `step` and `offset` are dropped before the instant |
| the helper | `NextByteInstant(offset, at)` (line 2373): `ByteInstant(offset, at)` (line 2355 = `index + offset × RevolutionTicks / TrackLength`, deliberately *not* "next at or after now") advanced by whole revolutions until ≥ `at`; `BytePositionAt(at)` (line 2330) is the head byte. `Floppy.ByteTicks` = 1 024, `RevolutionTicks` = 6 400 000 (a 6 250-byte track is exactly 1 024 ticks a byte) |
| callers of `Search` | `ReadSector` line 1200 (single) and 1280 (multiple, `end` anchor), `WriteSector` line 1362 and 1464 — all four take `dataStart` straight from it (`_transferStart = dataStart`; `WriteSector`'s `gateStart = ByteInstant(dataMark + 1 − 16, dataStart)` line 1378, `_requestEnd = dataStart + dataBytes × ByteTicks`). A fix in `Search` covers read and write, single and multiple |
| what is not affected | `Seek` verify (line 1108) calls `NextByteInstant(match, end)` with a `match` found at or after `end`'s own head — its contract holds. `ReadTrack` (line 1536) and `WriteTrack` (line 1613) ask for offset 0 of a whole track. `ReadAddress` scans with `FirstIdField` (line 2222). Leave `NextByteInstant`'s contract alone |
| the ticket's bench (issue #501, real image, track 0 side 0, `$88`, head at a byte) | head 0 → 18.0 bytes, expected 6 313; 1 → 17.0 (6 312); 17 → 1.0 (6 296); 18 → 6 295 ✓; 19 → 6 294 ✓; 100 → 6 213 ✓; 3 125 → 3 188 ✓; 6 240 → 73 ✓; 6 268 → 45 ✓; 6 269 → 44 (6 339); 6 290 → 23 (6 318); 6 294 → 19 (6 314). 44 of 6 295 phases (0.70 %) complete one revolution early, **bytes and status clean in every phase** (the transfer fetches by offset; only the instant is wrong) |

### the scope sentence is wrong — corrected here (measured on the fixture, 2026-12-22)

The ticket says the early start "only shows on an index-crossing field". The predicate that goes
wrong is wider: **`dam` (the data mark) lies behind the head in the revolution `at` is in while the
IDAM was found at or after the head**. A linear field hits it whenever the head sits between the
found sector's IDAM and its data mark — the search finds that IDAM only after a full wrap, but
`NextByteInstant(dam + 1, at)` answers with this pass's byte `dam + 1`, ahead of the IDAM.

Measured on `IndexCrossing()`'s **linear** sector 2 (`Idam` block at 689, data mark 733; a scratch
bench reading sector 2 from a head placed at a byte, `DataByteInstant(0) − at` in bytes):

| head byte | model (`dataStart − at`) | expected | |
|---|---|---|---|
| 660 | 74 | 74 (734 − 660) | ✓ |
| 690 | 44 | 6 294 | early (IDAM 689 at step 6 249, mark at 733, byte 0 at 6 294) |
| 700 | 34 | 6 284 | early |
| 710 | 24 | 6 274 | early |
| 720 | 14 | 6 264 | early |
| 730 | 4 | 6 254 | early |

The arc is head 690..733 on that fixture (44 phases = 0.70 % of 6 250), the same 44 as the real
image's two wrapped arcs (0..17 and 6 269..6 294). Both arcs are one predicate: anchor the instant
to where the IDAM was found in the scan.

## 2. The ticket's asks

1. **`Floppy.Search` anchors the data start to the found ID's revolution.** `step` is the byte
   distance from the head at `at` to the matched IDAM (`offset = (head + step) % length`), and the
   data mark sits `(dam − offset + length) % length` bytes after the IDAM's mark on the circle
   (44 on the fixture, 44 on the real image's sector 1). The instant `dataStart` must be the one at
   that many byte-advances from `at` (equivalently: `NextByteInstant(dam + 1, at)` re-anchored to the
   revolution the IDAM was found in — not only `dam <= offset`, because `step` can exceed one
   revolution under the write-to-read inhibit). Keep `dataMark` returned as the circular offset:
   the callers' `_transferOffset = dataMark + 1`, `DataByteInstant` and `WriteSector`'s
   `gateStart` read it. No change to `NextByteInstant` itself.
   - **Witness**: `check-stx` rows below, red on `24bbbf44` and green after; the existing `#494`
     row (head 3 125 → 3 143 bytes) stays green.
2. **The `check-stx` rows** in `CheckStx.IndexCrossing()` (line 693), beside the existing bench
   block:
   - **wrapped phase**: a fresh `Bench` over the same fixture, `long at = HeadInstant(bench, bench.SpinUp(), 0)`,
     `bench.ReadSector(1, at)`; check `bench.Fdc.DataByteInstant(0) == at + (long)(TrackBytes + 18) * Floppy.ByteTicks`
     — 6 268 bytes, red on the base at `at + 18 × ByteTicks`. Optionally one row on the completion
     instant (`end = dataStart + 16 404 × 32 + 2 × ByteTicks + CompletionDelayTicks`, `Running` at
     `end − 1`, clean status at `end`), the ticket's other suggestion.
   - **linear phase** (the corrected scope): the same bench reading sector 2 from
     `HeadInstant(bench, bench.SpinUp(), 690)`; check
     `DataByteInstant(0) − at == (long)(TrackBytes + 734 − 690) * Floppy.ByteTicks` (6 294 bytes;
     the base reads 44 × ByteTicks).
   - Quote the count after the edit: `check-stx` **67 ok** on `24bbbf44`; 68 ok with one row, 69 ok
     with both.
3. **No design doc carries the `Search` rule.** `design/disk-drive-model.md` and `disk-loader.md`
   §5.4 say nothing about `dataStart`'s instant; put the rule in `Search`'s doc comment (the code
   comment is the authority here), and correct the issue's "only shows on an index-crossing field"
   sentence in the after-record, which carries the linear arc and its numbers.

## 3. The bar to reproduce

One line per witness, figures naming their tree and the command:

- **`check-stx`**: 67 ok on `24bbbf44` → 68/69 ok on the branch; the new rows' FAIL text on
  `24bbbf44` quoted in the record (byte 0 at `+18 × ByteTicks` vs `+6 268 × ByteTicks`).
- **the seven quick readings**: unchanged (42 / 18 / 83 / 14 / 24 / 25 / 23).
- **folds** (`boot --frames 1400` Debug at `EXPECT_DIGEST=90dd15a9` / `EXPECT_STREAM=d9c67e7d` /
  `EXPECT_DESKTOP=1121`, mono `f51dbedf` / `fd8dcfd0` / `891`): **measure, do not inherit** — the
  fix moves a sector read's instant for the 0.70 % of head phases the arc covers, on every field,
  so the boot's own floppy reads can land in one (a moved pair is the owner's bless, never a
  constant cut on the branch). State the measured pair; if unmoved, "no bless is owed".
- **corpus and shape**: `scripts/cpu-shape-check.sh 24bbbf44` PASS (corpus 317 500 / 317 500 both
  columns; folds PASS; G8; interface) and `scripts/validate.sh` PASS — `check-stx` is not one of
  its rows, so the ticket's check is quoted from its own run.
- **no source outside the fix**: `git diff --stat 24bbbf44 <tip> -- src tools tests` names only
  `Floppy.cs` and `CheckStx.cs` (plus the record/brief).

## 4. Traps

1. **`NextByteInstant` is "the first instant ≥ at", not "the byte after the found ID".** Four call
   sites depend on that contract (`Seek` verify 1108, `ReadTrack` 1536, `WriteTrack` 1613,
   `ReadAddress` 1852). Fix `Search`'s anchor (or add a search-specific helper); do not widen the
   helper's meaning — a changed helper silently moves `ReadTrack`/`WriteTrack`/`ReadAddress`.
2. **`step` can exceed one revolution.** Under the write-to-read inhibit (`_readValidFrom`, line
   2149) the scan `continue`s early steps, and a found IDAM can be several revolutions into the
   window. A guard that only compares `dam <= offset` (the circle arithmetic) is wrong there; use
   `step` (or the IDAM's actual instant) as the anchor. The ticket's `$88` bench has
   `_readValidFrom = MinValue`, so it cannot see this case.
3. **`dam` is a circular offset, not an instant, and not a signed distance.** On the wrapped fixture
   IDAM 6 223 → data mark 17: `dam − offset` is negative; the distance is
   `(dam − offset + length) % length` (44). `DataMark(offset + 7, …)` scans `Mod(from + step)`, so
   it also wraps through the index when 43 bytes cross it.
4. **Fixture constants are not the image's.** Fixture `TrackBytes` 6 250, IDAM 6 223, data mark 17
   → arcs head 0..17 and 6 224..6 249, expected at head 0 = 6 268 bytes (6 250 + 18). The real
   6 295-byte image: IDAM 6 268, data mark 17, arcs 0..17 and 6 269..6 294, expected 6 313. Do not
   paste the ticket's 6 313 into the fixture row. On the 6 250 fixture the cadence is exactly
   `Floppy.ByteTicks` (1 024 ticks); on the real 6 295 image a byte is `RevolutionTicks / 6 295`
   (1 016.68 ticks) — the fixture arithmetic `k × Floppy.ByteTicks` is exact only on the fixture.
5. **Keep the existing `#494` row's anchor.** `IndexCrossing()` reads sector 1 from head 3 125 and
   asserts byte 0 at `at + 3 143 × ByteTicks`; a fix that rebases `dataStart` on `offset` instead of
   `at` moves that row unless the revolution arithmetic is exact (3 125 is in the correct phase:
   IDAM 6 223 found in the second revolution, byte 18 at 3 143). The row is the guard that the fix
   is the missing revolution, not a change of the cadence.
6. **The corrected scope changes the blast radius.** Ticket's "only shows on an index-crossing
   field" is false (§1's linear table); the boot's own floppy reads can hit a linear arc, so the
   folds are measured, not forecast. If the pair moves, the record quotes both trees' boots, the
   work counts (`pops_per_frame`, batches, desktop frames) beside the pair, and leaves the PR open
   for the bless — never cut `EXPECT_*` on the branch.
7. **The witness reads the model's own instant, not bytes.** The bytes and the status are clean in
   the wrong phase (the transfer is fetched by offset), so a row that only compares payload bytes
   or `Fdc.Status` passes before and after — assert `DataByteInstant(0)` (or the completion
   instant) itself, and prove it red on `24bbbf44`.

## 5. Reading list

- **#501** (this ticket, with the real-image bench table); **#494** (`2472dd7b`) and
  `docs/handoffs/the-st-494-after-xenon2-disk2.md` for the wrapped-field landing it sits beside.
- `src/TheST.Machine/Chips/Floppy.cs`: `Search` 2127–2202 (the site), `DataMark` 2253–2266,
  `BytePositionAt` 2330, `ByteInstant` 2355, `NextByteInstant` 2373, `ReadSector` 1162–1298,
  `WriteSector` 1300–1340 (the four `Search` callers at 1200, 1280, 1362, 1464).
- `tools/validation-harness/CheckStx.cs`: `IndexCrossing()` 693–760 (the fixture and the six `#494`
  rows), `HeadInstant` 998, `Bench` 1039, `Bench.ReadSector` 1087.
- `design/disk-loader.md` §5.4 (the #494 amendment, lines ~305–316) and §7 (ReadTime/timing);
  `design/disk-drive-model.md` §4 (the byte clock this instant is built on).
- skills `the-st-machine-debugging` (`references/tools.md`, `references/process.md`) and
  `the-st-handoffs` (landing and the record).
