# the-st — next: #186, the four fetch dates — drawn in the Emulator's view, never in the machine

**Repo**: worktree `/opt/data/the-st-wt/186-fetch-dates` off `origin/main`, **2026-12-08**, host
`870297b033e658`.
**Ticket**: [#186](https://github.com/laurentprudhon/the-st/issues/186). **Readings**:
`design/video.md` §2's correction of 2026-12-06 (why fold A stays) and `research/palette-per-scanline.md`
§5.1 (why it cannot be undone). **Blocks**: nothing. **Unblocks**: a reader of the bus being able to see
where the four fetch cycles sat inside a group.

The numbers below were re-taken on `origin/main` = `3fe6bf9` + #185's three commits (merged the same day);
every one was measured in `/opt/data/the-st-wt/185-palette` on this host.

## 0. Before anything — the tree, and the four quick readings

```bash
git worktree add /opt/data/the-st-wt/186-fetch-dates -b 186-fetch-dates origin/main
cd /opt/data/the-st-wt/186-fetch-dates
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
ln -sfn /opt/data/the-st/research/vendor research/vendor
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug && dotnet build TheST.sln -c Release

dotnet tools/validation-harness/bin/Debug/net11.0/validation-harness.dll boot --frames 1400 \
    --out /tmp/b186 --frame-out /tmp/b186/frame.ppm     # digest 6ab0d3ca… / 7e1efb50…
                                                        # instructions 6 207 381, desktop 786,
                                                        # sha256(frame.ppm) ccdf5c1b… (blessed pair)
dotnet tools/validation-harness/bin/Debug/net11.0/validation-harness.dll check-view
                                                        # 76 assertions, PASS — the row family #186 joins
dotnet tools/validation-harness/bin/Debug/net11.0/validation-harness.dll check-palette
                                                        # 13 assertions, PASS — #185's paint rows
```

`scripts/validate.sh` reads PASS on that tree, G8 **6.67 ms** of a 6.68 budget at `loadavg` 2–4 (a host
reading: two sibling sessions were booting; the same tree's alternating pairs put the paint at parity,
median −0.15 ms). Re-read the bar from the run, never from this file.

## 1. What the ticket is, in one paragraph

`SystemControlUnit.DeliverGroup` reads four words and appends **four `MD` records at one stamp**, then the
`LOAD`+`DCYC` group record (`src/TheST.Machine/Chips/SystemControlUnit.cs`). That is fold A, and the owner's
ruling of 2026-12-06 keeps it in the machine: a wire's log cannot be back-dated (the CPU appends its own
`MD` records inside the same 48-tick window, `ValueLog.Append` does not refuse an older instant and
`SearchBack` assumes non-decreasing order), and making the four fetches four real scheduled events would
cost ~12 000 wakes a frame (`research/palette-per-scanline.md` §5.1–5.2). What the owner *did* allow is a
**presentation transform**: the Emulator project's view — the thing a human reads the bus through — may
draw the four records at the four fetch instants the buffer's own arithmetic gives, `group − 48, − 32,
− 16, 0`, **with the fold marked**, so a reader is never told a machine fact that is false.

## 2. What the tree hands you

- **The records.** `Engine.Logs` (`IReadOnlyCollection<ValueLog>`) and `Engine.Log(Channel)` are public;
  each `Record` carries `Instant`, `Seq`, `Driver`, `Mask`, `Value`. `Wires.Md` is the data bus,
  `Wires.Group` the delivery. The four words of a group are **the four `MD` records immediately before the
  group record**, whatever else shares the instant — that rule is #178's and the paint already uses it
  (`Video.PaintGroup`'s `IndexBefore(groupSeq)`), so the view must use the same one and say so.
- **The View family's house shape.** `src/TheST.Emulator/View/` holds four projections
  (`DriveViewProjection`, `ControllersViewProjection`, `FrameSnapshot`, and the drive's own types). Read
  `DriveViewProjection`'s header first: *one teachable rule — the renderer is a pure function of one
  sample*; it holds no state, and the machine types are parameters while the answer is an Emulator type
  (ADR 0016 §2). `FrameSnapshotProjection.Of(video, sound)` is the closest precedent: a snapshot type, a
  refusal before the first frame, and a copy rather than a hand-out of the machine's spans.
- **`check-view`** (`tools/validation-harness/CheckView.cs`, **76 assertions**) is the row family the
  ticket names: *this view needs its own row in that family, not a new harness command*. Its rows are
  Debug-only and it builds its own benches (`FrameBench` launches the SCU, Video and Sound directly and
  drives them with `RunTo`).
- **The group's arithmetic**: `DeAssertOffset = 56`, `GroupTicks = 64`, `CycleTicks = 16`; a group is
  four bus cycles, so the four fetches sit at `group − 48, − 32, − 16, group`. `GroupsPerLine` is 20 and
  a prefetching line delivers 21 (`$FF8265 ≠ 0`); the 21st is delivered at the instant the window closes.

## 3. The asks, in order, each with its witness

1. **A fetch-timeline projection in `src/TheST.Emulator/View/`.** Input: what the machine publishes (the
   `MD` and group records for a span, and the group's own arithmetic). Output: an Emulator type — four
   lanes a group, each with its drawn instant (`group − 48, − 32, − 16, group`), its word, and a flag that
   says *the machine's own stamp is the group's*. The default is **as recorded** (four rows on one
   instant); the toggle is **as fetched**. Witness: `check-view` rows — the four instants, the words in
   fetch order, the flag, and the toggle's two shapes.
2. **The fold is marked, not hidden.** A drawn row that says nothing about the fold is the failure this
   ticket exists to prevent: the row must carry both the drawn instant and the recorded one, and the
   `check-view` row asserts the recorded one is the group's for all four.
3. **Nothing in `TheST.Machine` changes.** Witness: the boot pair `6ab0d3ca…` / `7e1efb50…`, the picture
   `ccdf5c1b…`, `instructions` 6 207 381, `batches` 21 803 865, desktop 786, and `run.digest` identical
   across the change; the harness's own readings untouched (`boot --trace` output is a witness and must
   not acquire an opinion).

## 4. The bar to reproduce

| witness | command | reading on `main` + #185 |
|---|---|---|
| the pair | `boot --frames 1400` (Debug) | `6ab0d3ca…` / `7e1efb50…`, 6 207 381 instructions, 21 803 865 batches, desktop 786 |
| the picture | the same run's `--frame-out` | `ccdf5c1b…` |
| the view family | `check-view` | 76 assertions, PASS — quote the count after your rows |
| the paint | `check-palette` | 13 assertions, PASS |
| the gate | `bash scripts/validate.sh` | PASS; G8's own line, read from `runs/<stamp>/g8/run.state` |

## 5. Traps that are real

1. **`MD` is the data bus.** In the 48 ticks a group spans, the CPU performs ~3 bus cycles and each of
   its *reads* appends an `MD` record. A view that takes "the records at the instant" or "the last four
   before now" draws another driver's data — that is #178's defect, measured at 29.8 % of the desktop's
   window. Take the four by `IndexBefore(groupSeq)`.
2. **The drawn instant is a computed one, and the row must say so.** `group − 48` is arithmetic on the
   fetch buffer, not a record: if the view ever feeds one of those instants back into a query
   (`ValueAt`, `IndexAt`, a lane read) it has invented a machine fact. The projection reads the group's
   record and draws; it never asks the machine a question about a drawn instant.
3. **The 21st group.** With `$FF8265 ≠ 0` the line delivers 21 groups and the last is at the instant the
   window closes (`DeAssertOffset + DisplayTicks`); a view that assumes 20 a line mislabels the next
   line's first group. Handle it or declare it out of the projection's span, in the code's own words.
4. **The view is not the harness.** `boot --trace`, `--probe-every` and `check-scu-trace` report what the
   machine did; a harness that re-spread the stamps would be a witness with an opinion. #186's surface is
   the Emulator's `View/`, and `check-view` is its only new row.
5. **Do not touch `check-video`'s or `check-picture`'s counts, or #185's `check-palette`.** 17 / 10 / 13
   assertions are quoted baselines.

## 6. Reading list

- `docs/handoffs/the-st-185-after-the-palette-per-pixel.md` — the session that landed just before this one,
  and the three shape decisions it took.
- `design/video.md` §2's correction of 2026-12-06 (fold A, and why the log cannot be back-dated), §3's
  correction of 2026-12-08 (#185's paint), §4's register table.
- `research/palette-per-scanline.md` §5.1 and §5.2 — the two retirements that make #186 a presentation
  transform rather than a machine change.
- `docs/adr/0016-*.md` §2 (the Emulator's public surface), `src/TheST.Emulator/View/DriveViewProjection.cs`
  and `FrameSnapshot.cs` (the house shape), `tools/validation-harness/CheckView.cs` (the row family).
- The ticket's own `Done when` (`gh issue view 186`) — it names the four lanes, the three instants, the
  flag and the two unchanged readings.
