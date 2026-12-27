# Blessing a pair that legitimately moved

The `the-st` folds (`run.digest` / `run.stream` / the frame the desktop arrives on) are the machine's identity.
A session may not re-bless them; the owner may. This is the procedure for the case where the move is *correct*
— a change the guest can observe — and for telling that case from the one where you broke something.

## Which changes can move a pair at all

- **A field the guest polls, or an instruction it executes, moves everything**: when it rises and falls, a
  status bit the guest reads, a register value, a fetch address. The guest's poll schedule changes, so its
  instruction count changes, so the digest and the desktop frame change.
- **A change that only redefines what a snapshot *means* cannot move the pair.** If the fold moved with such a
  change in the tree, something else in the same branch moved it — find that, do not re-bless around it.
- **A batch brief that splits analysis-only from machine work owes a bless on the machine slice only.** Asked
  why a bless is owed on work that "only developed tooling", answer with the per-slice proof
  (`git diff --stat <base> <commit> -- src/TheST.Machine` empty for the analysis commit; the machine commit's
  folded record is the mover) and offer to split the PR so the analysis slice lands without one.
- **A channel or slot id is folded into both folds, so renaming a channel moves the digest AND the stream
  whenever the boot writes that channel once.** `record.Channel.Kind`/`Id` is folded per record into both
  `run.digest` and `run.stream`; a slot reassignment therefore moves both constants on both tubes with
  `instructions`, `bus_cycles`, `batches` and the desktop frame identical, and the SCU boot wake chain
  moving in hash only (wake count identical) in the frames where the guest first writes that channel. The
  guest's own OS init writes channels no harness fixture names — EmuTOS's `dmasound_init()` →
  `lmc1992_init()` writes an LMC1992 volume command through `$FF8922` during boot — and its access is a
  struct-member macro (`DMASOUND->microwire_data`), so a literal-address grep over the OS source comes
  back empty and reads as "the boot never writes it". The OS source is vendored in the tree
  (`roms/emutos-1.4/emutos-src-1.4.tar.gz`): extract it into scratch and read `bios/*.c`'s init path
  structurally before forecasting a channel change as fold-free, and measure one boot; when two channels
  collided on one id and were split onto two logs, a couple of tenths off `pops a frame` is the collision
  itself disappearing (the spurious cross-channel wake), the rest of the work counts unmoved.

So the first question is never "may I re-bless?" but "did the guest see it?". Answer it from the diff.

## Quote, ask, then edit

1. **Measure both boots on the branch and on the parent**, from the repo root, nothing else building:
   colour `boot --frames 1400`, mono `boot --monitor mono --frames 1400`, plus any user-supplied OS image the
   ticket touched (`--tos`). One line each: digest / stream / desktop frame / `pops_per_frame`.
2. **Post both numbers to the owner and stop.** A bubble in the record is not a blessing; the session quotes
   and waits, exactly as it would for any other machine change. If the owner is not present in the turn, say
   so in the record and leave the bar as it is — a red fold row with its A/B quoted is an honest state. Ask
   with a question (the clarify form) in the turn the PR opens; **a timed-out question is silence, not
   consent** — leave `EXPECT_*` untouched, write the record with the bless pending, and name the bless as
   the one thing blocking the merge. In the desktop chat the clarify form can time out with no answer
   while the owner is reading and answers in the chat stream afterwards: the ask must therefore also
   stand in the PR body *and* in the turn's final message (the moved constants, the unchanged work
   counts, the one question), and the bless then arrives as the owner's next chat message — the next
   turn applies it (merge, `bless(#…)`, prove, close). A ruling question the owner has already waved
   through in prose ("handle #N here") is delegation to take the ticket's documented alternative when
   the form times out; state the choice and its price in the record so he can overrule it.
3. **On his word, edit the bar** with a dated comment above the block: both pairs, the mechanism in one
   sentence, and which rows hold the new behaviour. The comment is what stops the next session re-deriving the
   old pair or "fixing" the movement.

## Where the bar lives (two places, both must be touched)

- `scripts/cpu-shape-check.sh` — `EXPECT_DIGEST` / `EXPECT_STREAM` / `EXPECT_DESKTOP` and the mono trio
  `EXPECT_MONO_DIGEST` / `EXPECT_MONO_STREAM` / `EXPECT_MONO_DESKTOP`, beside the corpus and interface rows.
  **The script takes the parent commit as its only argument** (`scripts/cpu-shape-check.sh <parent-sha>`); with
  none it prints its usage and exits **2**, which reads like a gate failure in a log tail and is not one.
- `scripts/validate.sh` — the same desktop frame hides in prose rows with numeric windows (the mono boot's
  "reached the desktop at frame N" row). Move the **window**, not just the digit, and make the failure message
  name the blessed frame; a row that asserts an exact frame goes red for a legitimate move with a message that
  reads like a defect.

After editing, re-run the shape gate and quote its four verdicts (corpus, folds, mono fold, interface) plus G8.
"folds PASS" against the new bar is the only proof the edit landed.

**Order: fix → bless → re-run → record.** The re-bless is its own commit, inside the same PR as the fix and
before the merge, so the tree that lands is green against its own bar. Write the after-record's gate section
*last* — a record written before the blessing quotes red fold rows and has to be re-taken over figures that
were already true. When the gate runs twice in one session (before and after the blessing), quote both series
with their medians rather than the uglier absolute: the later run is the one measured on a box your own boots
have loaded, and its parent is red for the same reason its child is.

## When the bless arrives in a later turn, on a moved main

The question asked in the PR turn can time out and be answered in a later one, after `origin/main` has moved.
The answer is not applied to the old branch tip: `git fetch`, merge the moved `main` into the ticket branch
(`git merge --no-ff origin/main -F <msgfile>`), and resolve docs conflicts on shared design/skill files as a
**union** of both sides' rows — neither side's count survives, so re-run the check on the merged tree and write
its printed number. Rebuild, then boot both tubes on the merged tree beside a worktree of the *new* parent. Cut
the four `EXPECT_*` with the merged pair's numbers in the `bless(#…)` commit (its comment names the merged tree
and the parent worktree), re-bless the two chains on the merged tree with `--boot-only --re-bless`, and re-run
both trace checks green before the gates. When the merged pair equals the one measured before the merge, say
so — it is the sentence that the inbound landing and the bless do not interact.

## Telling a legitimate move from a regression

| reading | legitimate | a regression |
|---|---|---|
| `pops_per_frame` | moved (the guest does more or less work) | moved with no guest-visible change in the diff |
| G8 delta | inside `parent + G8_SLACK` on the desktop window | over the slack with the parent quiet |
| the trace chains | moved, and a row names the new edge | moved where nothing could observe the change |

G8's *absolute* row is red on a loaded box whatever you did — quote the parent's own series beside the
child's, never a single run's mean, and never measure beside your own Debug boots or a sibling session's.

## Traps

- **The instrument's own boot-chain goldens are the session's to re-bless; the canonical pair is the owner's.**
  Re-bless with `check-scu-trace --boot-only --re-bless` and `check-mfp-trace --boot-only --re-bless`, quoting
  each summary in the commit. `--boot-only` re-cuts only the boot chain: **the scripted leg has its own
  re-bless, and an answer-timing change moves it on both chips** (a trace line carries the answer — the first
  `validate.sh` run after such a change reads `scu-scripted.trace.gz` and `mfp-scripted.trace.gz` red while
  the boot checks pass). Run `check-scu-trace --scripted-only --re-bless` and
  `check-mfp-trace --scripted-only --re-bless` in the same bless commit, quote each summary's line count and
  sha256, and stage the `.txt` sidecar beside the `.trace.gz` — the re-bless rewrites both, four files in
  `git status`. A change to what the machine answers can move **both** chains even when the ticket belongs
  to neither chip's trace (`check-mfp-trace` moves with any change to the boot's record stream, wake count
  identical). Re-run both checks without `--re-bless` afterwards, and leave the four `EXPECT_*` constants
  untouched with the PR open on the owner's silence. **When the handoff reserves the trace chains as well,
  ask for the pair and the two chains as named items in one message**: `bless the folds` answers only the
  four `EXPECT_*` constants, and the gate stays red on the two wake-chain rows until a second explicit word.
- **A folded internal-channel anchor moves the pair and the boot chains with every work count unmoved, and
  only the boot legs.** A record appended to a chip-internal log (no wire, no subscriber, no guest read)
  leaves `instructions`, `bus_cycles`, `pops_per_frame`, `frames_to_desktop` and `batches` identical to the
  digit on both tubes while `run.digest` and `run.stream` move; the boot wake-chain legs move in hash only
  (wake counts identical, bisect landing in the frames where the boot first writes that device), and the
  scripted trace legs stay green when the scripted workload never touches the device. Run both trace checks
  unblessed on the branch (quick: the scripted leg plus a short boot) and read each leg before the ask, so
  the ask names exactly what moved: the four `EXPECT_*` constants and the two `--boot-only --re-bless`
  goldens, never the scripted ones. Quote the two tubes' work counts beside the pair — identical counts
  with a moved pair is what makes the ask decidable (the records, not the guest). Four `boot --frames 1400`
  runs (branch and parent, both tubes) take ~25 min on a loaded box; the pair is deterministic, so sibling
  gates running beside them do not void it — quote the loadavg anyway.
- **A fold can move twice in one session.** Blessing an intermediate state and then landing another
  guest-visible change means quoting again; batch the guest-visible changes, or expect a second ask.
- **The blessed pair is a fingerprint of the guest, not of the fix.** Once re-blessed, the old pair must not
  reappear in a record as "the bar": the record quotes the pair the tree now reads, and the comment in the
  script carries the history.
- **A snapshot-level change and a pin-level change in one branch** (a state's meaning plus a bus-visible
  field) read as one movement. Say in the record which of the two moved the fold; the next session will
  otherwise attribute the move to the cheaper half and re-open the expensive one.
- **Commit before running the shape gate.** An uncommitted working tree makes the script print `child
  <sha> (working tree dirty — the numbers are not a commit's)`; the verdict then belongs to no commit, and
  the record has to quote it as such. Finish the edit, commit, then run `cpu-shape-check.sh <parent-sha>`.
- **The shape gate's G8 can fail on the absolute median while the child is faster than the parent.** With
  both trees over the bar (`parent 7.53/7.61/7.54 vs child 7.46/7.39/7.38 ms` over the run, desktop windows
  `6.76/6.86/6.87 vs 6.74/6.75/6.66`, same `pops_per_frame`) the row still reds on the over-run median
  (`7.39 ms` above `7.00`). That is the box's ambient rate, not the branch: quote both series and the
  identical pops in the record, leave the bar to the owner, and merge on his word rather than tuning.
  **The script's G8 number is the median of its three child pairs' `frame_mean_ms`, judged at the end of a
  ~25-minute run:** a sibling gate that starts during the corpus or the folds reds it at the finish even on a
  box quiet at the start, so check `pgrep -f 'cpu-shape-check|validate\.sh'` before starting and again when
  the verdict prints; when the box can be freed, wait until `pgrep` is empty and re-run the whole script — a
  boot re-run alone cannot reproduce a median verdict. A passing median can sit one hundredth of a millisecond
  under the budget (11.49 against 11.50): quote the digits.
- **Merging onto a moved `main` is a new measurement, not a replay of the branch's bless — unless the
  machine did not move.** A branch's blessed pair describes the lineage it was cut from; the inbound tip
  may itself carry unblessed movement from a sibling landing (its `EXPECT_*` can be stale — boot the
  inbound tip in a detached worktree, never trust its constants). **First prove what the inbound range
  touched**: `git ls-tree -r <base> -- src/TheST.Machine | sha256sum` against the inbound tip's — the
  same hash (the machine is the guest-visible half; an analysis, harness-row or docs landing leaves it
  equal) means the parent's boot pair, desktop frames and `pops_per_frame` measured at the base still
  describe the inbound tip, so rebase the branch onto the new tip *before* the shape gate and quote the
  base's boot as the parent's. A different hash is a new measurement: boot the merge commit against the
  inbound tip on the same host, quote both pairs and work counts, then re-bless the folds and both trace
  chains in a separate commit after the merge; the merged pair may match neither old value.
- **Golden files that collide in a merge are placeholders until the merge exists.** Two branches that both
  re-blessed `tests/golden/boot-*-wakes.txt` conflict by construction; pick either side to finish the merge
  commit, rebuild, then regenerate the merged tree's chains with `--re-bless` (and the `EXPECT_*` block in
  `cpu-shape-check.sh`) in its own follow-up commit, quoting the parent-vs-merged measurements. Resolving the
  conflict as if it were content chooses a golden for a tree that never existed.
- **A bus-timing fix moves the desktop frame as well, through the guest's own floppy probe.** EmuTOS's
  `flopcmd` waits out a 1.5 s (MOTORON) or 3 s (MOTOROFF) `_timeout_gpip` per empty-drive attempt, chosen
  by the FDC's MOTORON bit that `flopvbl` latches only every 8th VBL; a change to the guest's schedule
  inside the frame flips one attempt's sample and moves `frames_to_desktop` by 150–200 frames (measured
  939 → 1124 colour, 929 → 894 mono), and the last probe timeout ends ~180 frames after `deskstart`. So
  all six `EXPECT_*` constants move together, the desktop frames included — quote each tube's desktop
  frame beside its pair, and run any boot-driven check past the settle rather than past `deskstart`.
- **A timing correction that makes the guest faster moves G8 by the workload, and the budget is the
  owner's.** Restoring the CPU's speed makes the guest execute more bus cycles a field: `pops a frame`
  rose 38 572 → 66 450 and the desktop-window G8 6.5 → 10.0 ms against the 7.5 ms budget, so the row reds
  on a real workload change and not a host reading. Quote both trees' `pops a frame` beside the ms, name
  the guest's work as the cause, and put the budget ruling (a re-cut, or a separate cost ticket) in the
  same message as the fold bless; do not retune the budget in the bless commit.
- **Take the quiet G8 series *before* opening the shape gate on a branch that moved the workload, and reuse
  it when the gate's own G8 is a host reading.** The gate's G8 runs long and last, so a sibling session
  building or booting beside it lifts both sides — the tell is the *parent* reading above the quiet figure it
  met before (its absolute over the budget), so quote both series, identify the sibling from
  `git worktree list` and `ps`, and when the owner's standing word is to reuse the previous quiet measure,
  do so: three interleaved Release pairs at `--frames 1400` with the parent from a worktree at the parent
  commit, taken before the gate, is the series the re-cut quotes. **A sibling session can keep the box busy through every re-run:** once a second red stamp's *parent* absolute again sits above its quiet figure, stop re-running the gate — the quiet series from a pre-bless stamp on the same machine (the bless commit moves constants and scripts only, never `src/TheST.Machine`) is the series to quote beside each red stamp's own parent/child pairs, with the sibling named from `ps -eo pcpu,args`.
- **The re-cut is its own commit, after the bless.** The bar is the quiet child median plus the same margin
  the prior ruling carried, and it lands in every place that holds the number: `G8_BUDGET` (and `G8_SLACK`) in
  `scripts/cpu-shape-check.sh`, the harness's `BudgetMs` (`frame_budget_ms` in the boot's state), and the G8
  row in `design/validation.md`. **The owner may rule a delta on the existing bar ("add +0.5 to the
  budget") instead of a fresh figure:** apply `old + delta` in all three places and write in the dated
  comment what the resulting number is against the median (a delta ruling need not equal median + the
  prior margin — state the relationship rather than repeating the old margin's sentence). Grep the old decimal across `scripts/`, `tools/validation-harness/` and
  `design/` before calling it cut — the gate and the shape script are two readers of one number, and a bar
  moved in one place reads as a row that cannot be satisfied. The dated comment quotes the parent and child
  series (whole run and desktop window), both trees' `pops a frame`, and the owner's word; the delta row is
  waived by the differing pops, which is why the pops belong in the same table.
- **When the workload moves, the wake-chain counts move with it — an identical wake count is not an
  invariant.** A timing fix that makes the guest execute more accesses wakes the chips more often: both
  chains' ladder counts grow (measured 4 572 731 → 7 179 095 wakes on the SCU chain, 126 529 → 211 784 on the
  MFP's) and the ladder first moves at frame 1. A re-bless quotes old → new *counts* beside the hashes and
  says which legs moved (an answer-timing change moves the scripted goldens too, a fetch-address change
  leaves them; a wake count can also move either way — one faster guest woke the SCU *less* and the MFP
  *more*); writing an earlier bless's "wake count identical" onto a workload-moved tree is how the next
  session reads a legitimate movement as a regression.
- **A timing fix recalibrates every check whose fixture was calibrated on the old instruction clocks.** A
  harness row that runs a probe program and asserts a count, a delay or a picture is a measurement *of the old
  speed*: after a change to the guest's clocks the rows move before the gate does (`check-palette`'s
  `BusDelay`, `check-assets`' `Delay(_)`), so re-measure each from its own printed delta and name it in the
  commit. **When the row's assertion is a phase accident, make the fixture speed-invariant rather than tuning
  the number:** a busy loop whose counter word lands in the *observed* data (a word inside the displayed
  bitmap) turns pixels once a timing fix shortens the loop — move the counter out of the observed region and
  reconcile the sibling design doc that quotes the old rule; never re-tune a pixel count to the new speed.
- **Stop the owner's test shell before the G8 pair** (it is a consumer: do not measure the box with a live
  `TheST.Host` ticking beside it); if a shell is killed mid-run, restart it after the landing with the fresh
  token and hand the owner the new URL. **A sibling session's long-lived serve process does the same for
  hours** (`TheST.Host.dll --port 8080 --store …`): its command line names the shared store rather than a
  worktree, so name the session from `ls -l /proc/<pid>/cwd` (its worktree) and quote it in the record;
  never kill another session's shell — quote the parent-alone boot series and read the delta sub-row,
  which is unaffected by an ambient load both sides share.
