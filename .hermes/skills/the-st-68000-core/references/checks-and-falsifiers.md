# A new bench: the rows, the mutations, and the traps in the instrument itself

Use when a ticket asks for a new `check-*` row set in `tools/validation-harness/` — the table rows, the
rule rows, the hook rows, and the run that proves the check can fail.

## The order

1. **Write the rows from the design, never from the chip.** Transcribe the ADR table / datasheet
   arithmetic into the check as its own copy, one named row per sentence of the source. A row that asks
   the implementation what it would do cannot fail: the check and the code then share one misreading, and
   the pair reviews itself.
2. **Print every row with its expectation and its observation** in one line (`ok  <name> — <got>
   (the print's <wanted>)`). A red row must say both sides without a debugger; the row's *name* is what
   the ticket's answer later quotes, so name it after the source's own label.
3. **Cover the mechanism, not only the table.** A table of `(input) → (output)` rows is blind to the
   machinery between the two: a two-stage synchroniser passes every row when the row presents an input
   and then steps the clock twice. Add one row per mechanism that measures the *transient* (the input is
   not yet valid after one edge; the hold consumes one rising edge; the counter is the storage). The
   mutation test below is what finds these gaps — expect to add two or three rows after it.
4. **Count the rows and group them** in the answer (`17 transitions + 2 hold + 2 delay + 2 synchroniser
   + 6 hook`), because a bare total hides a group nobody wrote.

## Mutation testing — the only proof a row can fail

One mutation per rule, each a single-line edit that still compiles:

```
cp <file> <file>.bak
python3 - <<'EOF'      # one exact anchor, assert it occurs once, replace
…
EOF
dotnet build TheST.sln -c Debug && tools/validation-harness/bin/Debug/net11.0/validation-harness check-<name>
mv <file>.bak <file>
touch <file>            # see the trap below
```

- **`touch` after every restore.** `dotnet build` is mtime-based; a file restored from a `.bak` written
  *before* the mutated build is older than the `.dll`, so the next build is a no-op and the harness runs
  the **mutated** binary. The symptom is a mutation log that contradicts the code in front of you (a fresh
  check failing against a source you can read as correct). Positive control before each mutation: the
  check must be green on the unmutated tree, and `grep` the mutation anchor to see it landed.
- **A mutation that stays green is a finding about the check**, not a pass. Collapse the test and add the
  row that measures the mechanism (step 3) — then re-run that mutation and require it red.
- **Record the mapping, mutation → rows that went red**, in the commit message and the ticket's answer:
  it is the only evidence the rows are attached to the code, and it is what a later reader uses to decide
  whether a new rule needs a new mutation.
- **The campaign's grep counts `'   FAIL'` — three spaces.** A check that prints the chip checks' house
  indent (`   ok    ` / `   FAIL  `) is counted; one that prints two (`  FAIL`) runs red and is reported as
  `0 FAIL line(s)`, a green-looking campaign over a failing check. Copy the indent from an existing
  `check-<part>` rather than inventing one.

## Reaching internal state without widening the surface

The freeze test (`cpu-surface` / ADR 0015) reflects **public** members only, and the class-level rule is
that internal state stays internal. When a bench must drive state that is deliberately not on the surface
(a signal level, a phase, a state-machine node), open the assembly for the harness instead of adding a
member:

```xml
<ItemGroup>
  <InternalsVisibleTo Include="validation-harness" />   <!-- the harness's *assembly* name, not its namespace -->
</ItemGroup>
```

Then give the unit a seam the bench can drive (`Br`/`Bgack` inputs, `Sample`/`Decide` edges, a
`Place(state)` that exists for the check and says so in its doc comment) and keep the machine's own path
on a guarded, cheap entry. Do **not** route the seam through a new public nested type: the freeze skips
nested types in its "extras" pass, so a public seam there passes the test while breaking the rule the
test exists for — a green row that lies.

**A plain `public` method is an "extra" too, and that is the slip that costs a session.** Three `public`
cell entries added to `M68000` for a conformance bench read as `extras 3 public member(s) the ADR does not
name: AbcdCell, NbcdCell, SbcdCell` and red the gate's row — while every check the bench ran was green.
`internal` plus the assembly already opened to the harness is the whole fix, and the bench's call sites do
not change; run `cpu-surface` yourself after adding a seam, before the gate does.

## A/B a wall-clock row, and read the series honestly

- **Create the output directory in *each* tree before the loop.** A series that redirects into
  `runs/ab/$side$i.log` from inside a per-tree `cd` writes nothing when that tree has no `runs/ab/`; the
  loop then prints its label line with no numbers, and the blank reads as a result. `mkdir -p` per tree,
  and make a missing `run.state` an error rather than an empty cell.
- **Quote the load sampled at each run's launch and say whether the series was interleaved or sequential.**
  A parent series taken later at a *higher* load still supports "the host, not the diff" when the parent is
  the slower side; calling two sequential blocks "alternating" is a false description of the instrument,
  and it is the one claim a reader cannot check without your logs.

## The canonical measurements belong to a command

Before taking any baseline, read the constants in `scripts/cpu-shape-check.sh`: `FOLD_FRAMES`,
`EXPECT_DIGEST`/`EXPECT_STREAM`, `EXPECT_DESKTOP`, and its G8 budget/slack. A boot pair is a property of
`(frames, command)`, so a 800-frame pair is not comparable with the blessed 1 400-frame one — the shas
differ and a "the pair moved" verdict taken across the two is worthless. Quote the frame count beside the
pair, always.

## Measuring by substitution — retiring a field or a counter

When the ticket's shape is "this field must go and its value must be derived", the instrument is a probe at
the field's **read** sites, tabulating it against every candidate expression over the whole corpus, with
**per-site** counters and a per-site cap on the printed buckets (a global cap is filled by the first two
busy sites and every other site silently prints nothing). A candidate that holds only on the sites whose
shapes happen not to read before they compute is a property of the encodings, not of the machine, and it
fails as a class of records once a read moves. Read the run's failure count too, not just the probe's
output: an expression split to make room for a probe call drops its operand and reds a handful of records
while the probe prints exactly what you asked for. The full procedure — the partition that decides
*expression* versus *per-state declaration*, closing the read-path set by grep, and reporting the
instrument columns the change redefines — is `references/field-retirement.md`.

## Naming a thing the design does not name

When the source labels a value in a notation that does not survive text extraction (overbars, subscripts),
write the legend into the check's own file and the implementation's comment in the same commit, and encode
each row's label in its name (`bottom, R̄A — stay`). The legend is what makes two rows that differ only by
a bar reviewable; without it the pair reads as a duplicate and silently becomes one.

## When a constant that a bar or a fold grid is derived from changes

A geometry constant (a frame's tick count, a line's length, a sample rate) is never a one-line edit: bars,
grids, goldens and prose are all keyed on it, and each one fails *quietly* if you miss it.

- **Derive the bar, do not spell it.** A budget written as `6.66` beside a comment quoting the frame it is
a third of goes stale the moment the frame moves. Write the division, then search the old literal across
`scripts/`, `tools/`, `design/`, `docs/` and `book/` — every hit is a sentence that now lies.
- **A unit slip in a derived bar survives review and dies in a run.** Ticks are a fraction of a second:
`ticks / 1_000_000` is **µs**, not ms, so a third of a frame becomes `0.21 ms` and every frame fails. Print
the bar in the gate's own line and read it once before believing a red budget row — a bar that moved and a
machine that regressed look identical in the verdict.
- **A fold grid that divided the old constant may not divide the new one.** A trace that steps a fixed grid
and records a rung at `at == (done + 1) * Constant` captures **no rung at all** once the constant stops
being a multiple of the step; the check then indexes an empty ladder (an exception, not a verdict) or folds
nothing. Step to `min(next step, next boundary)` so every boundary is a stop of its own, and make an empty
ladder a named `Fail` rather than an index expression.
- **Expect these to move together:** the boot pair (`digest` *and* `stream` — if only one moves, suspect an
empty batch rather than the geometry), `frames_to_desktop` (a frame of a different length reaches the same
wall-clock desktop one frame earlier or later), the instruction and bus-cycle counts, and both witness
goldens. Re-bless each with the reporter's summary quoted in the commit, then re-run the gate — the boot leg
is what catches a golden blessed against the wrong tree.

## When the referee is another emulator's hardware-tested core

A conformance bench can grade the model against a core its author corrected on real silicon (T2) instead of
against another emulator's corpus (T3). The build, its pins, the driver's one-line protocol and the three
things that decide what is comparable at all — `pc` is a convention, memory pairs are one byte each, and an
exception case needs the entry normalization — are `references/cpu-referees.md`.

## When an instruction a fixture counts gets cheaper

A timing change that alters a loop instruction's clock count moves every fixture whose delay counts its
iterations, and the fixture's **fixed cost** moves with it — scale and re-measure, never nudge one number.

- **Scale the count by old/new ticks, then re-measure the fixed cost.** A `dbra` delay loop goes from
  12 clocks (48 ticks) an iteration to 10 (40) when every bus access is four clocks: `16 895 → 20 274`
  iterations (`check-palette`'s `BusDelay`), `13 700 → 16 440` (`check-assets`' `Delay`). The fixed cost
  of the program around the loop **also changed** (504 → 488 ticks — one access stopped paying the
  phase-0 two clocks), which is why the count alone landed the store 4 pixels early; the fixture's own
  `nop` (4 clocks = 16 ticks = one pixel in `check-palette`'s geometry) is the fine adjustment —
  `BusNops 0 → 1` put it back at pixel 58 of row 20.
- **A fixture pair moves together.** `check-palette`'s bus row and `check-assets`' PSG-program delays are
  both `dbra` loops keyed to the same instruction: re-run both, and read each one's printed landing place
  (`at row R, pixel P`; the per-frame write ranges) rather than only its PASS line.
- **A fixture that "times out" into a blank frame is the symptom.** When the faster loop lands the store
  in vertical blanking, the picture shows one colour and the row reads `no transition: the store never
  reached the frame under test` — that is the count, not the paint.

## A scratch replay probe copied from another session

A replay/instrument probe kept outside the tree (`stprobe`-style, `ProjectReference` to `TheST.Emulator`)
needs three fixes before it builds and runs:

- **Repoint its `ProjectReference`** to this worktree's `src/TheST.Emulator/TheST.Emulator.csproj` (the
  copied csproj still names the previous session's worktree, which may be gone).
- **Delete any sibling `*-Program.cs`** in the copied directory: a second top-level-statements file is
  `CS8802: Only one compilation unit can have top-level statements`, and the build fails on the wrong file.
- **Pass `--rom <image>` or run from the worktree root.** The probe's default
  `roms/emutos-1.4/etos256uk.img` is relative to the cwd, not the csproj — `DirectoryNotFoundException`
  in `File.ReadAllBytes(rom)` at around line 80 of `Program.cs` is that default path, not a missing ROM.
