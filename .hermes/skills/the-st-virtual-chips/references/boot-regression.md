# Proving a chip change moved the boot, and naming the instruction that did

The witness tells you *that* something moved (the chain's hash, the pair's digest); this is the recipe that
turns that into *which instruction, in which ROM function, for which reason*. It is the instrument to reach
for whenever a block's boot measurement disagrees with the ticket's expectation — and the only way to write
the record's "the boot took a different path because …" sentence with evidence behind it.

## 1. Two trees, one command: the cheap signal

Build a worktree at the parent commit, then run the same boot in both, from each tree's root (the harness
resolves rom/ and data paths against the working directory):

```
boot --frames 100 --out <scratch>/child
boot --frames 100 --out <scratch>/parent
```

Compare four fields of `run.state` and read them in this order:

| reading | what it means |
|---|---|
| `instructions=` differs | **behaviour changed**; the ratio is the size (a +18 % run is a loop spinning longer, not a crash) |
| `instructions=` equal, `digest_sha256=` differs | the *record stream* moved — usually a byte a chip now answers differently — with behaviour intact. Not a bug; quote it as such. **When `run.stream` differs too it is a record's payload or an answer**: the same records at the same instants with a different value. Expect `bus_cycles`, `pops_per_frame` and `frames_to_desktop` equal beside it, and write "an answer's value moved, every count identical" rather than "behaviour changed, size unknown". |
| `waits=` differs | the loop fingerprint. `f131-330@e02fe4/4000ms/fdc0w0r` reads: frames 131-330, PC `e02fe4`, a 4000 ms stall, no FDC access. A **constant duration repeating on a period** is a retry loop; a slow boot looks nothing like it. |
| `frames_to_desktop=` | `never` at 100 or 800 frames is not proof of a hang — the desktop lands around frame 600 — but `never` at twice that is. |

`probes.log` in the same directory prints a line every 25 frames: PC, `nvbls`, `frclock`, `hz200`, the MFP
registers, the stack. It is how you notice that a run is sitting in one PC band for hundreds of frames.

## 1b. What a moved record stream leaves unmoved, and which goldens to re-bless

A moved pair is four artefacts, not one: the boot's folds, each chip's per-wake chain, and the scripted
goldens. A class of change moves a predictable subset, and reading the subset is what separates "the guest
read different data" from "the guest took a different path". Measured on a change to the **video fetch's
address** (the three base latches, one of them lossy):

| artefact | reading |
|---|---|
| `run.digest` / `run.stream` | moved (`abaa6970…`/`781ad6cc…` → `998610ee…`/`e2b4fd2b…`) |
| `batches` | 21 791 253 both sides — the fold counts drain batches, not records |
| `instructions`, `bus_cycles`, `pops_per_frame`, `frames_to_desktop` | identical: 6 203 508 / 14 730 751 / 39 077.2 / 787 |
| `check-scu-trace` boot chain | moved, **wakes identical** (4 035 901 = 4 035 901), top rung `599cffce…` → `3025619d…`, the ladder first moving at frame 12 |
| `check-mfp-trace` boot chain | unmoved — the MFP's wakes are the timer's, not the fetch's |
| both scripted legs | byte-identical: a trace line carries the answer, not the address |

Three rules fall out of that table:

- **Re-bless exactly the leg that moved, in the same commit as the change, and quote the ladder's first
  divergent frame**; leaving a peer chip's chain alone is what keeps a later real move there visible.
- **Read the counts beside the shas.** "Wakes identical, top rung moved" is a *fetch address* (or a payload)
  — the same records, different words; "instructions moved" is behaviour. A record whose value changed and one
  whose address was read wrongly look identical in the shas and opposite in the counts.
- **A refusal probe that changes address moves nothing at all.** It changes no answer, so both folds and both
  chains stay byte-identical; if one moves, the new address is being *answered* rather than refused (the
  absence-probe pitfall in the parent skill).

### 1c. When it is the boot's *length* that moved

A third class, and the one that reads as a cost when it is not: a phase now takes longer because the reference
says it does (a timer where this tree had a single byte, a delay the model lacked). Measured on the IKBD's
reset window going from one character to `IKBD_RESET_CYCLES` (#238):

| artefact | reading |
|---|---|
| `frames_to_desktop` | 786 → 789 (colour), 776 → 780 (mono) |
| `run.digest` **and** `run.stream` | both moved (`a61f107a…`/`17fb76c0…` → `a92b5f47…`/`53ce4ce5…`); mono `76952d36…`/`01d7c9de…` → `c53961fa…`/`2f53134c…` |
| `pops_per_frame` | 37 646.5 → 37 648.3 (+1.8 — the three frames that are now boot); mono +31.0 |
| `instructions`, `bus_cycles`, `batches` | all moved a little (+32 911 / +42 099 / +97 273) |
| both wake chains | moved in **opposite** directions: `check-scu-trace` 4 042 403 → 4 043 855 wakes, `check-mfp-trace` 130 006 → 125 755 |

Read it as "the run's tail is a different phase of the machine", never as "behaviour changed": the guest's work
per frame is identical, so the deltas are boot frames replacing desktop frames — and a boot the guest *waits*
for (EmuTOS polls RDRF before it hands over) shows up as the desktop's own frame moving.

- **A handoff can reserve the trace boot chains as well as the folds for the owner.** When a timing fix
  legitimately moves the boot (a floppy/FDC timing law moving early-boot polling and INTRQ), validate
  can be red on exactly `check-scu-trace`/`check-mfp-trace` boot-chain rows while the scripted legs stay
  byte-identical; `tests/golden/boot-scu-wakes.txt` and `boot-mfp-wakes.txt` must then not be re-blessed
  without the owner's word even though the default split makes instrument goldens the session's. Capture
  both pairs for the blessing request with `scripts/cpu-shape-check.sh <parent-sha>` (folds + G8 A/B)
  and `validation-harness check-scu-trace --boot-only` / `check-mfp-trace --boot-only` (golden vs run
  sha, wake counts, bisected frame range), leave the goldens and `EXPECT_*` untouched, and name the exact
  `--boot-only --re-bless` commands for the owner's follow-up.
- **The fold goldens are not in `tests/golden/`.** They are `EXPECT_DIGEST` / `EXPECT_STREAM` / `EXPECT_DESKTOP`
  and `EXPECT_MONO_*` in `scripts/cpu-shape-check.sh`. A moved pair is the owner's to bless ("bless the
  folds"), and the blessing is a dated comment block above those constants quoting the new values and the five
  numbers (pops, batches, instructions, bus cycles, desktop frame) against the previous bar — never just new
  constants.
- **After a rebase onto a newer `main`, the bless commit conflicts and its shas describe a tree nobody has.**
  Take upstream's constants and goldens (`git checkout --ours` while rebasing), let your old bless commit drop,
  rebuild, re-measure both boots (colour and mono) against the new parent, and write a fresh dated bless block
  on the rebased tip. Ask the owner for that pair before editing `EXPECT_*`: the behavioural move and every
  count can be identical to what was blessed while the digests change with the base's records/state. **Never
  edit the constants yourself without the owner's word**: if the owner has not answered, land the fixes with
  `EXPECT_*` untouched and an after-record naming both pairs and asking the bless; the owner's later bless
  commit updates the constants and the dated paragraph. Also resolve a rebase conflict in `tests/golden/*`
  by taking upstream's golden files, finishing the rebase and re-blessing on the rebased tree — never
  hand-merge a binary golden or quote the pre-rebase re-bless summary.
- **A rebase over a peer's re-bless leaves a *third* pair on the combined tree.** Take upstream's constants
  and goldens, rebuild, then re-measure everything: the folds, both boot wake chains and the scripted
  goldens all move again on the combination, and the work counts move with them (instructions, bus cycles,
  groups, pops — the desktop frame itself can differ, e.g. 939 against 864 on the pre-merge base). Post the
  combined pairs in one message: folds colour/mono digest+stream prefixes with desktop executed and pops,
  chain wakes before→after with hash prefix and first divergent frame, scripted lines moved. **The owner'
  s word is given per golden family** — "bless the folds" does not cover the wake chains and the other way
  round — so name both in the request. After the word, run each check's own `--re-bless` (no flag ⇒
  scripted *and* boot legs; `--scripted-only` / `--boot-only` split them), quote the summary lines the
  command prints (lines/fields moved, wakes before→after, ladder), re-run the check without `--re-bless`
  to confirm PASS, then commit the goldens with the dated record. **A change that changes how often the
  raster wakes the chips moves the scripted trace goldens too** (a raster's live tests can roughly double
  the SCU scripted line count) — do not assume the scripted legs are byte-identical: run the check and
  read its own lines-moved summary before claiming a subset.
- **A moved boot breaks every check that samples the boot over a fixed frame window.** Grep the harness for
  boot-observation checks with a hard `frames:` argument and widen the window after a pair move: an event near
  the end of the boot (a disk-less probe's motor-off) can cross the old edge by a few dozen frames and turn a
  green row red with no model defect. Record the event's new frame in the row's comment.
- **G8's 1 400-frame mean includes the boot.** A boot that shifts N frames moves the absolute reading with
  zero per-frame cost, because the settle cut starts 150 frames after the desktop appears, so the measured
  desktop window lands in a different part of the desktop's own startup burst. Before calling a frame-time
  delta a cost, re-take **both** trees at 2 400 frames: one such change read +0.5 ms at 1 400 and **+0.03 ms**
  at 2 400, with pops within 1.8 of 37 646 and the child sometimes *faster* than its parent.
- **Operational on a shared host:** sample `cut -d' ' -f1-3 /proc/loadavg` and `ps -eo pid,etime,pcpu,args --sort=-pcpu` before starting a gate: another session's `TheST.Host.dll` preview servers or validation loop pins cores and makes G8 read 7.05–7.2 ms while the desktop is 6.4–6.6 (the gate's mean includes boot frames); a marginal red at high load is host — prove it with the parent Release boot under the same load (parent 7.38 / child 7.33), and `taskset` does not rescue a host-wide slowdown. Wait until loadavg falls (≈0.5) and re-run; quote every attempt. **A `cpu-shape-check` G8 row that fails only on `391 vs 390 frames a side` with the child median under 7.00 and at or below the parent is likewise a measurement-window artifact** after pops/frame moved a little — not a cost regression; quote the budget/deltas and the window caveat, don't chase a single frame's difference.

## 2. Bisect by frames when the divergence is late

`check-mfp-trace --boot-only` / `check-scu-trace --boot-only` fold per-wake state into a chain and print a
ladder (`frames`, `frames/2`, …) with a bisect that halves to the first divergent rung. It costs a full run
per rung, so use it to *locate* a late divergence, and the trace below to *name* it.

## 3. Name the instruction: `boot --trace` and a diff

```
boot --frames 40 --trace --out <scratch>/child
boot --frames 40 --trace --out <scratch>/parent
diff parent/cpu.trace child/cpu.trace | head -20
```

`cpu.trace` carries one line per instruction — instant, PC, opcode, SR, D0, D1, A0, A1, A6, A7. Read the
first differing hunk by shape:

- **same PC, same opcode, a different register** → a value changed; the branch may not have. That is a read a
  chip now answers differently, and it is *not yet* a behaviour change. Read *which* register and *what the two
  values are*: a select byte standing in for a latch's content (`$0E` against `$87`) is a model artefact being
  replaced, and with `instructions` unchanged the guest stored the byte and moved on — a shadow copy, a probe,
  a version check. That is the one case where a shas-only movement and a register movement are the same event.
- **a different PC** → the branch changed; that is the behaviour, and the PC pair names the routine.

40 frames is ~414 000 lines and diffs in about a second. Only the first hunk matters; the rest is the timing
shift the first change introduced.

## 4. Decode the site from the ROM's own source

The image and its source are both in the tree: `roms/<tos>/<image>.img` and the matching `…-src.tar.gz`.
Extract the tarball to scratch (never into the tree) and read the function the PC falls in. Two examples of
what the shape tells you, both worth recognising:

- `move.b (xxx).w,d0` then `btst #n,d0` then `seq`/`beq` is a **poll of one input line**, and the source names
  which: `timeout_gpip` ("returns 1 if the timeout elapsed before gpip went low"), `shifter_get_monitor_type`
  ("if `*gpip & 0x80` → colour"). `flopcmd` picks `MOTORON_TIMEOUT` (1.5 s) or `MOTOROFF_TIMEOUT` (3 s) from
  EmuTOS's VBL-sampled `motor_on` bit, so a few milliseconds of boot-phase shift can flip that branch and move
  the desktop by ~75 frames — the classic "a timing fix moved the desktop by a timeout constant" shape; check
  the `timeout_gpip` PC band in `probes.log` before suspecting a broken boot.
- a loop of `move.l (hz_200).l,d0` + `cmp` + `bgt` back to the poll is the *bounded* wait — it cannot hang, it
  can only spend its whole timeout, which is why "the desktop is late" and "the desktop never arrives" are
  different diagnoses with different falsifiers.

Two rules keep the naming honest, and both cost one command:

- **Read the `.sym` of the image the boot ran.** Every language build lays the same routine at a different
  address — a table that put `_sndstatus` at `$E0582C` belonged to another build, while the image whose
  `run.report` says `image=…` had it at `$E056A8` and the PC fell inside the floppy module instead. Take the
  image name from the report, read *that* `.sym`, and treat the nearest symbol below the PC as meaningful only
  inside it. A wrong routine in the record is worse than none: it reads as measured.
- **To settle what a read must answer, grep the ROM's source for the register's address, not for a function
  name.** `#define PSG ((volatile struct psg *) 0xffff8800)` and then every `PSG->control` / `PSG->data` use
  is the specification: a select-then-read-back of the control address (`PSG->control = reg; tmp =
  PSG->control;`) says the *address* answers the selected register, whatever a pin table suggests about which
  mode drives the bus. The source outranks the oracle and a plausible reading of the datasheet, and it is where
  the shadow copies, probes and version checks that would otherwise surprise a model are written down.

## 5. Decide, then record

A change whose software consumer cannot be satisfied is **not landable**, however right the datasheet makes
it. Record the measurement, keep the ticket open, and file the consumer's own ticket with slices and the boot
for a falsifier. Two sentences that make the record honest:

- quote both trees' numbers side by side (frames, digest, the `waits=` pattern);
- say which half of the change landed and which did not, in the same paragraph, so the next reader cannot
  read a green check as "done".

## 6. The other direction: a boot that never fails, whatever the media

The recipes above turn "something moved" into "which instruction". The opposite symptom looks like success and
is the more expensive one: **every image produces the same run** — same `instructions`, same `digest_sha256`,
same `frames_to_desktop`, down to the byte — *including* an image whose data would loop for ever if it were
ever used. That cannot mean the block works. It means the guest never gets far enough to use the data, so the
defect is in the **decision path** (a status the guest polls, an error a function returns), and no amount of
looking at the transfer will find it.

Four readings, in this order:

1. **The return value of the call.** The trace prints `d0` per instruction: find the `jsr` to the suspect
   function, then read `d0` at the instruction it returns to. "the sector read returned −2" is a named defect;
   every counter in `run.state` is only a hint about where it is *not*.
2. **A counter proves the transfer happened, never that the caller accepted it.** Non-zero `bursts`, a zero
   `dropouts`, bytes in the right place in RAM — all of it is consistent with a function that returns an error
   after doing the work.
3. **Read the register the guest reads, not the chip's own result.** If the guest branches on a status word,
   log the value the *port* answered at the guest's read. The convenient value is the wrong one: a chip's
   result nibble read clean while its computed status carried the bit the ROM maps to an error code.
4. **Map the guest's error code to its source line before theorising.** The TOS tree carries the error enum
   (`src/include/gemerror.h`); one grep for the value lands on the function that produces it, and the branch it
   came from names the input that is wrong.

## 7. Use the trace as an index, not only as a diff

`cpu.trace` is one record per instruction, so it also answers "did this function run, when, and with what".

- **Grep the PC column for a function's range and `uniq` it** — the executed path appears in order
  (`awk '$2 ~ /^e02a[89a][0-9a-f]$/' cpu.trace`). Frame = `instant / 640 000` (`Ticks.Frame`), so every hit
  dates itself, and the instant of a `jsr` and of its return bracket the whole call.
- **A `.sym` gives function *starts*; a static function has no symbol and is usually inlined.** Its body then
  sits *outside* the entry's address range: a `bra.w` from the entry to an address *below* it is a hot/cold
  split, not a jump into the neighbouring function. Follow the trace, not the symbol.
- **With no symbol, decode the words by hand**: the image starts at `$E00000`, so the offset of an address is
  `addr − 0xE00000`; print 16-bit big-endian words. Four that pay for themselves: `1039 aaaa aaaa` =
  `move.b (xxx).l,d0`; `0800 00nn` = `btst #n,d0`; `44c0` = `move.w d0,ccr`, so the `beq` that follows tests
  **bit 2** of the byte just loaded — a flag test compiled as `move.b` + `btst` + `beq` + (store) +
  `move.w d0,ccr` + `beq` is *two* tests of one byte, and the bit numbers come from the words, never from the
  order the source wrote them; `4eb9 …` = `jsr (xxx).l`, and the trace's next PC is where the callee starts.

## 8. A temporary probe is fine; a committed `printf` is not

When nothing reads the value that decides the branch, add `Console.Error.WriteLine` where the chip computes
it, rebuild Release (~1 s), read stderr, and `git checkout -- <file>` **before** committing. It changes no
machine behaviour, so every count and digest measured beside it stays valid — and the check rows that will
outlive it stay honest. Then give the same witness its permanent form as a **check row**: one at the chip
(serve every byte, read the status at completion) and one at the machine (read the status after the DMA
transfer), both proved red on the parent commit by reverting the fix's expression, never by writing the
diagnostic into the tree.

## Pitfalls

- **Do not *diff* a full-length run.** Every instruction is a line, so 800 frames is ~500 MB and minutes of
  reading — but an **index pass** over that same file is cheap and legal (Release writes it in ~12 s, and a
  grep answers in seconds), so the ban is on a long diff, not on the file. Diff 40–100 frames once the
divergent frame is known; grep the whole run when the question is "did this function run at all".
- **A trace that ends early is an idle CPU, not a crash.** A `STOP` under a masked SR (`2300`, `2304`) writes
  no further lines until the next interrupt; both trees ending at the same instruction is the expected shape.
- **Compare like for like**: same `--frames`, same `--image`, same working directory. A boot with an image
  probes differently from one without, and a `run.state` from a different command is a different measurement.
- **A failed Release build leaves the previous binary**, so a trace taken after one is the previous tree's —
  read the build log's `Error(s)` before believing any line of it.
- **A fresh worktree that skips `scripts/fetch-m68000-microcode.sh`** fails `cpu-shape-check`'s interface row
  with `comment-states: run scripts/fetch-m68000-microcode.sh first`, and the row prints `? findings` rather
  than a number. That is a missing vendor tree (fetched, never tracked), not a finding: fetch it, then re-stamp
  instead of quoting the red.
