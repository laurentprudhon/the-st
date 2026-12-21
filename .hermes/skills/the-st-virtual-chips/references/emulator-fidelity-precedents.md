# Fidelity questions, and where the three vendored references model the same trick

Load this when a ticket, the owner, or your own design asks *does the model carry X?* — a display effect, a
bus behaviour, a register's side effect — or when the answer has to cover a whole *family* of such behaviours
rather than one.

## Triage: answer from the code, not from the design prose

1. **Find the constant that fixes the behaviour.** A behaviour the model does not carry is usually pinned by
   a `const` (the raster's columns and rows, the display window's offsets, the count of active lines) or by a
   property returning a literal. `rg -n '<domain noun>' src/TheST.Machine/Chips/` and read the two or three
   instants the chip schedules from it: if every edge is computed from a `readonly struct` of constants, no
   software write can move it, and the answer is "structurally not supported", not "unimplemented".
2. **Read the pad surface.** An unimplemented net appears in `SystemControlUnit.Surface.cs`-style pad classes
   as `public bool NAME => false;` carrying its reason (often literally *"recorded as a fidelity gap and not
   modelled"*). That comment is the model's own statement of the gap; quote it rather than inferring.
3. **Follow the ruling.** `design/<subsystem>.md`'s consequence list and the accepted ADR that set it, plus
   the book's per-fact table (`approximated` / `by ruling`). A gap that has a ruling behind it is not a TODO —
   saying so is the difference between "the team forgot" and "the owner decided".
4. **Then the vendored references.** They are in the tree, read-only: `hatari/`, `steemsse-V4.2.0_R10/`,
   `neost/`. Grep the source, never the web: the answer needs the table, the line numbers and the comment
   that admits the approximation.
5. **Split the answer in two halves.** Behaviour/picture versus cost/timing. Many gaps are split this way by
   ruling (a wider display window's CPU contention is a recorded gap that the picture fix neither needs nor
   closes), and the owner prices the ticket on the half you name.
6. **For a window-geometry or beam-timing question, three reads settle more than a page of prose.** (a) Is the
   window's edge computed from a `readonly struct` of constants? Then no write can move it, and a "border
   trick" landing in a register with no consumer is the normal shape of a silent gap. (b) Does a read of the
   counter register (`$FF8207`/`$FF8209`) return the *running* value, advanced per fetched word, or a per-line
   latch? A latch means a beam-sync routine can never lock, so the trick is untestable even where the rest of
   the path looks right. (c) Does the paint pick one of two buffers per chunk (`Raster`)? If so, a genuinely
   mixed screen (a hi-res line inside a colour picture) is forbidden even where the mode register seems to
   allow it.

## Surveying the whole family: "are there other tricks like this we do not carry?"

Do it in this order; the result is a table, never a list of impressions.

1. **Take the taxonomy from the practitioners, not from memory.** The machine's own articles enumerate the
   technique classes with their byte deltas (ST Magazine's *Overscan Techniques* I–II, the write-up the demo
   scene learned from, and Flix/Delta Force's *"Fullscreen"-Programming on the Atari ST*); the references'
   enums are the machine-readable copy of the same list (`BORDERMASK_*` in Hatari, `EOverscanMask`/`TRICK_*`
   in Steem). Cite the enum when a class is in doubt — it is the list its author actually implemented.
2. **Harvest the references' own patch comments for titles.** Every title named beside trick code in a dated
   comment is a title whose behaviour forced a fix: the strongest evidence of use available offline, and
   better than any curated web list. Extract the comment lines, filter for title-ish tokens, and record the
   `file:line` per title, grouped by technique. Expect collisions — two unrelated productions can share a
   name — so keep them apart instead of merging them into one claim, and say in the write-up that the ledger
   is *evidence of use*, not a census.
3. **Check the model per taxonomy entry**: `rg -n '<register or noun>' src/TheST.Machine/Chips/`, then read
   the write path *and* the consumer. A register that is decoded, stored and read back with no consumer is
   the most common silent gap; a `switch` with a `_ =>` fallback silently collapses the interesting values
   (read the fallback: three mode values are not a word count).
4. **Bucket every row into exactly one of five states**, because each has a different home and price:
   **modelled** (cite the check row); **partial** (a fallback swallows the case); **declared payload** (named
   in the walking skeleton's payload list or a design doc's defer list, with no ticket); **recorded open** (an
   `emulator-limitations` row with its probe); **unrecorded** (no artefact names it). Only the last bucket is
   a finding that must be written down — and the second and third are the ones a green build hides.
5. **Close with the divergence check.** A design doc that states a per-mode or per-value number while the
   code holds a single constant *is* a live gap, and the doc is usually the right one. Then grep the test
   tree for the mode or trick's name: zero hits means nothing in the gate will ever catch it. That is how a
   visibly wrong picture survives a full green run.

## The three references in the tree

### Hatari, video-ish timing (`hatari/src/video.c`, `includes/conv_st.h`, `includes/video.h`)

- **Per-machine timing tables**: `VIDEO_TIMING` (`VideoTimings[VIDEO_TIMING_MAX_NB]`) holds *named state-edge
  cycle positions* (`HDE_On_Hi`, `HDE_On_Low_50/60`, `HDE_Off_Low_50/60`, `HBlank_On_Low`, `HSync_On/Off`,
  `VDE_On_Line_50/60/Hi`, `VDE_Off_Line_*`, `VSync_On_Line_*`, `RestartVideoCounter_Line_*`, `Hbl_Int_Pos_*`) —
  one table per STF wakestate plus STE and Mega STE.
- **One record per scanline**: `SHIFTER_LINE { StartCycle, BorderMask, DisplayPixelShift, DisplayStartCycle,
  DisplayEndCycle, DisplayBytes }`, kept for the whole frame in `ShifterFrame.ShifterLines[]`.
- **The trick is a bitfield of what was removed** (`BORDERMASK_*`), each bit carrying its byte delta in the
  comment (`LEFT_OFF` +26, `RIGHT_OFF` +44, `RIGHT_OFF_FULL` +22, `STOP_MIDDLE` −106…).
- **The patch happens in the register write**: `Video_Update_Glue_State()` compares the write's cycle position
  against the table and rewrites the current line's mask and edges, and can change the line's own length, the
  HBL/Timer B position and the video-counter restart line. Vertical effects are a second check at line ends
  (`Video_EndHBL`), on the frequency *at* the cut lines.
- **Buffers are sized to the demo worst case**, hardcoded: `48 + 320 + 48` pixels, `29 + 200 + 47` lines.
- **Accuracy is curated per title**: years of dated notes plus demo-signature checks inside the write handlers.

### Steem SSE, the same territory (`steemsse-V4.2.0_R10/steem/glue.cpp`, `headers/glue.h`, `headers/emulator.h`)

- **GLUE as an event state machine**: `ScanlineTiming[NTIMINGS][NFREQS]`, one row per state
  (`HBLANK_OFF`, `DE_ON`, `DE_OFF`, `HBLANK_ON`, `HSYNC_ON`, `RELOAD_VC`, `VERT_OVSCN_LIMIT`,
  `DE_ON_HSCROLL`, `LINE_START_LIMIT(+2/+26/−12)`, `LINE_STOP_LIMIT(−2)`, `LINE_PLUS_44_R`, `DESTAB_*`/`STAB_*`),
  walked by `GetNextVideoEvent()` — the shape closest to this tree's own scheduler.
- **Only three scanlines of state**: `PreviousScanline`/`CurrentScanline`/`NextScanline`, each
  `TScanline { Tricks, StartCycle, EndCycle, Cycles, Bytes }`.
- **Register writes go into ring buffers of `(cycle, value)`** so the checks can ask `FreqAtCycle(t)`,
  `ShiftModeAtCycle(t)`, `PreviousFreqChange(t)`, `NextShiftModeChange(t)` — the decision is *where the write
  fell*, with one- and two-line lookahead (`CheckSideOverscan`, `CheckVerticalOverscan`).
- **It says where it learned it**: the trick mask is `EOverscanMask`, *"an imitation of Hatari's BorderMask"*,
  and the side check is *"a big extension of … inspired by Hatari"* — with its own comment admitting the
  vertical test is *"an approximation"*.
- **The memory side derives the video counter from the line's cycle position** (`mmu.cpp`, `CheckSideOverscan`
  called from the fetch path) — i.e. no CPU contention either, which is the precedent ADR 0011 quotes when it
  rules the cost claim a gap.

### NeoST (`neost/`) — the recent one, and the only one that writes down being wrong

- **`docs/CASE_STUDIES.md` is a per-title regression log with measured deltas**, not a changelog: a fullscreen
  demo whose border geometry locked the frame at the wrong line and cycle count (an interrupt then landed tens
  of thousands of cycles early), a fullscreen game engine that only locked once *every* frequency write of a
  frame landed at reference-exact positions (the count is in the entry), a pixel diff traced to the
  *reference's* palette priming rather than to the model.
- **`docs/TEST_SOFTWARE.md` names generated fixtures per trick** (`overscan_top`, `scroll_8264`, `trace_odd`,
  a Spectrum-512 atlas), so it answers "which trick got reduced to a test" — a question the other two cannot
  answer at all.
- **`docs/HATARI_DIVERGENCES.md` is the file to read before "fixing" the model toward another emulator**: it
  records the cases where this implementation concluded the older reference was the one that was wrong, with
  the instrument that settled it.
- Its prose is in French and it is the newest of the three, so treat its *conclusions* as a lead and its
  *measurements* as the claim to re-open — never copy a fixture's name into a design without reading why the
  fixture exists.

## What the three agree on — the bar for any port

A table of cycle positions per state edge, a per-line plan of four numbers, and bits naming which trick was
applied. **None of the three simulates the logic that produces `DE`; none charges the CPU; all are curated
per title from forensics.** So a port's real question is *provenance*, not code: take one emulator's table as
a labelled `borrowed` reference with its wakestate caveats, derive what the repo's own silicon study does give
(the GSTMCU study states plainly which constants the drawings do *not* carry), or gate on a real machine /
capture. Ask the owner which; do not present a hand-tuned table as documented fact.

## Recording a deferral in this repo (three writes, no more)

1. **An off-frontier ticket**: title prefixed `DEFER —`, `Part of #<map>`, opening line *"Not on the frontier —
   this is a deferral, not a work item"*, then: the ruling it records (quoted), the gap in the code with
   `file:line`, what the other implementations do, a tentative design with its slices and gates, what must be
   ruled before building, the reversal conditions, and what it costs to leave standing. Copy an existing
   `DEFER —` ticket's shape (`gh issue list --search DEFER`) instead of inventing one, and check whether the
   precedent is a native sub-issue of the map before attaching yours — a deferral cited `Part of #<map>` in
   prose alone is the usual convention.
2. **A dated section in the design document that owns the area** (`design/<subsystem>.md`), so the next reader
   of that code path finds the gap where they look — with the boundary the deferral may not cross (which half
   of the question is *not* in the ticket) and the shape of the wrong behaviour.
3. **A comment on the closed design ticket** that produced that document, pointing at both.

Nothing else: an ADR, a `research/` note or a design sketch beside a deferral with no ruling reads as a
decided design, and the next session builds on consent nobody gave.

- **Give the deferral a family appendix when it is one member of a class.** One table listing every sibling
  trick with its own home — this ticket, a recorded open row, a declared payload, an unrecorded gap — is what
  stops the next session re-surveying the same ground, and it is the natural output of the survey recipe
  above. A second correction to the same appendix belongs inside it, not in a second file.
- **"Wrong look" and "wrong behaviour" are different prices, so state both.** A border-only effect crops the
  picture and the program still runs; an effect that *positions* the picture (a scroll realised by mixing line
  lengths) stops working entirely once the geometry is constant. Saying only the cheap half lets the owner
  defer something that is not cheap.
- **An hour is not a grace period.** Once a claim is on the tracker or in `main` it is published: correcting
  it is a dated correction block, not an edit — the reader cannot tell when you wrote it, and a silently
  edited sentence is exactly the drift the dated block exists to prevent. Sweep the body for sentences the
  session has just falsified (an appendix saying a residue "has no ticket of its own" survives the filing of
  that ticket if nothing checks).

## The IO page's widths and byte lanes — the static sweep to run before trusting a chip

A whole class of defects is not a missing chip rule but a width/lane rule that disagrees with the wiring at
the boundary: the chip answers correctly and the guest reads the wrong byte. The blitter's status register is
the worked case — its read mux drives the whole word for either strobe (`design/blitter.md` §2), the SCU
handed that word to a CPU byte load that keeps the low lane, so `tas $FF8A3C` (EmuTOS's VDI blit wait)
actually read the SKEW byte at `$FF8A3D`; its FXSR bit read as BUSY and the guest spun for ever. Every piece
of that was individually "right". The sweep is cheap and mostly static:

1. **Transcribe the widths from the oracles, not from our code.**
   - Hatari: `hatari/src/ioMemTabST.c` / `ioMemTabSTE.c` — one row per address with `SIZE_BYTE` /
     `SIZE_WORD` / `SIZE_LONG` and the read/write handler; each blitter byte field has its own `SIZE_BYTE`
     handler that returns that byte in the low lane, and `ioMem.c` decomposes a word access into per-byte
     handler calls (coarser than the die, which needs both strobes for a word register — do not "fix"
     ourselves toward that).
   - Steem SSE: `steemsse-V4.2.0_R10/steem/headers/device_map.h` (address, width, bits) and `ior.cpp` /
     `iow.cpp` (the per-word `case 0x..`: build `hibyte`/`lobyte`, then `io_read_b` picks HI on even / LO on
     odd; writes use the strobes `uds`/`lds`).
2. **Diff the table against the SCU decode** (`SystemControlUnit.cs` `Access` / `AccessIo`, `$FF8000–$FFFF00`):
   address, width accepted, live lane, read-back value, and whether a width is silently dropped or faults.
   Record the oracles' disagreements in the table rather than picking one silently.
3. **Rows must drive `Machine` (CPU bus -> SCU -> chip), both lanes, not the chip's `Register(...)`.** The
   bug hid behind two green chip-level rows (a whole-word `status >> 8` assertion and a guest read of the
   *odd* lane `$FF8A3D`). For every byte-pair register: write both bytes, read each back by `move.b` at its
   own address, read the word, and where the tables differ a long. `check-blitter`'s `TheGuestPath` and
   `CheckScuRegisters`' read-net sweep are the shapes; prove a new row red first.
4. **Rank by the polled-status bytes first.** A guest busy-waits on status bits (`tas`/`btst` + `bmi`/`beq`);
   any inverted bit is a hang. Tabulate each device's status byte and wait loop: blitter `$FF8A3C` bit 7;
   FDC status / INTRQ; MFP `IPRA`/`IPRB`/`GPIP`; ACIA status; STE sound DMA busy; SCC. This is where the
   next owner-visible freeze comes from.

The oracles are a case generator, not law: our model is die-shaped, so where they are coarse and the owner
has not ruled (word access split into byte handlers, a handler model without strobes), ours stands and the
divergence is named; where the owner has ruled, the recorded model law in `io-byte-lanes.md` applies. An
unresolved divergence goes to the owner as a table — choice 1 with `file:line` evidence, choice 2 with its
evidence, the consequence of each, and one recommendation — and the ruling's rationale plus remaining
uncertainty belongs in the boundary code comment and a dated design section. The sister tree's
`neost/docs/HATARI_DIVERGENCES.md` records oracle behaviours that were its own bugs.

### Recording residual divergences as data, not prose

When a width/lane sweep leaves a handful of model choices where the silicon evidence is silent, make the
residual set executable instead of a comment block:

- **A classification registry TSV** keyed by address range (class, read outcome, write outcome, divergence
  ids, the model's law) that covers every address the transcribed oracle table expands to, exactly once, plus
  the block-sweep extensions. The check expands the oracle table itself, asserts coverage and uniqueness,
  derives each address's read/write outcome through `Machine`, and asserts the derived faults equal the
  recorded outcomes — so a hand-edited row cannot drift silently.
- **A divergence TSV** with id, exact address set, our law, oracle source, pointer and the printed note. The
  check asserts the ids referenced by the registry equal the recorded ids, and each row's address set equals
  the addresses whose registry rows carry that id; the check prints notes from the data file. A divergence
  is a recorded law with preserved uncertainty, not an open question: it stays asserted until the owner
  rules, and resolved rows are removed with their registry ids.
- **Derive row address sets from the oracle table, not literal lists** — e.g. word-only register rows plus
  the even void bytes they alias — so a ruling that changes a width class flows from the data. Expected
  values in the row assertions should be literal reference constants (not the model's own constants), or a
  mutation of the constant stays green.
- **Rationale families that recur where the die study is silent**: no read net means the floating value is
  unrecorded, so a single global idle image is simpler than carving holes and the oracles disagree with each
  other anyway; an unused read-back bit field may be stored low with no pull-up evidence while an oracle ORs
  it high as a convention; odd byte addresses can mirror the even register because the chip-level seam
  keeps only the register-select bit and ignores the lane bit (a model choice where both oracles void the
  odd byte); addresses no select claims, or an absent device on the board, fault because the decode default
  is a bus error, while an oracle may void them; a scope ruling that emulates some peripherals and not
  others still decodes the whole block as the idle state of an empty port; an alias with no corpus path is
  kept only because removing it changes no golden. Write that rationale at the owning decode sites with the
  `file:line` oracle evidence, the prior ruling, and the remaining uncertainty, and name the divergence id
  from the data file so code and registry cross-reference. Read the design's dated correction blocks and
  the studies before writing — the rationale is usually already there, split across files — and never turn
  an oracle convention or a simple model rule into a claimed silicon fact.
- **Mutating a data fixture goes through the build**: the harness reads its TSV copy under `bin/`, so a
  mutation list without the project build mutates a file the running binary never reads and stays green.
  Build inside the mutation command and rebuild clean afterwards.
- **A survey run before a fix is a model-law witness suite, not a red gate.** When the ask is "find the
  differences, fix nothing yet", put the comparison in a Debug-only `check-<part>-oracles` reading two TSV
  tables (`<part>-oracle-probes.tsv` fixed bus scripts, `<part>-oracle-scenarios.tsv` timed/stateful
  scripts) with `id/area/script/hatari/steem/ours/verdict/refs/note`. `ours` records the model's *current*
  law, not the oracle's expectation, so the check PASSes on a clean tree while printing every `DIFF` (ours
  differs from both or one side) and `SPLIT` (the oracles disagree). Assert row metadata structurally
  (unique id, complete columns, known verdict) and keep the command Debug-only. A verdict names a side
  (`agree`, `oracles-right`, `hatari-right`, `steem-right`, `ours-right`, `open`); a divergence sustained
  by a primary source (memo pulse, study abort, timing) stays `ours-right` and is not a defect ticket, and
  an unobservable value stays `open`. Tickets group row ids by root cause; the fix session updates each
  row's `ours` and verdict in the same commit as the code — never deletes a witness row, never pre-fills
  it with the oracle's value before the fix. **Record `ours` through a temporary fill mode, then remove
  it**: an env-gated `OBS <id> <value>` print lets one run populate every observed cell, but delete the
  knob and run the ordinary check before committing — a leftover fill branch or an unfilled `?` cell
  passes the fill run while the normal comparison never ran. The check must also assert each row's
  verdict matches its observed classification (a `diverges-both` row labelled `agree` is a FAIL), so a
  revised table cannot silently lie. A timed scenario that throws is an observation to classify (its
  error string is what the row records), not a harness bug to swallow; fix only the scenario's own
  spelling or read order, never the model, while the mandate is survey-first. Keep the survey's suite
  command Debug-only and build Release to prove no `#if DEBUG` leak.

### A sibling ruling ticket lands mid-sweep

A ruling ticket on your topic can merge while your branch is open and edit the very check file and brief your
branch carries. Take upstream's check file and brief whole (`git show origin/main:<path> > <path>`),
re-apply your additions, then re-read the brief's dated post-ruling block and update every registry row,
divergence id, expected value and note the ruling changes — a pre-ruling assertion left beside the new law
is a red gate or a false green. Resolve the harness tables as above (keep both checks in `Program.cs` and
both rows in `scripts/validate.sh`), derive affected address sets and classes from the oracle table where
possible, and expect the resolved divergence rows to be deleted with their registry ids while the new law
becomes ordinary assertion rows.

### Comments are compiled too

A comments-only edit to compiled source is still a tree change for the gate; a console heading string is code,
not a comment. Prove the diff is comment-only with `git diff -U0 -- 'src/**/*.cs' | grep -E '^[+-]' | grep -vE '^(\+\+\+|---) ' | grep -vE '^[+-][[:space:]]*//'` (only the `---`/`+++` headers should print), build
Debug and Release, run the check, then the full gate. If G8 reads red on a quiet host after a comment-only
commit, quote parent/child Release A/B pairs at the same load and the identical `pops_per_frame` instead of
blaming the comments or editing the out-of-date gate record.
