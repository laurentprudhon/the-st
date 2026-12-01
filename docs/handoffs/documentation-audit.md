# The documentation phase, audited — 48 files, the DoD walked, and what is still thin

Written 2026-12-01 (#117), on the tree at `10ee938` plus this ticket's commits; the gate's output is reproduced in §5
and the sha it was green at is named in the ticket's resolution comment and in the handoff that follows this file.

> **In one page.** The phase wrote 44 chapters and four appendices, each read a second time by a session that did not
> write it: **48 audits, 1 476 units read, 931 `found`, 303 `overstated`, 163 `wrong source`, 75 `not found`, 4 cut**
> (1 475 / 930 at the phase's close, 2026-12-01; #25 added one `found` row to 1.5's audit the same day).
> Every `not found` row cuts or re-sources its paragraph — 20 of them carry no per-row marker and are reconciled in §3
> by the chapter line that satisfies each. The sweep re-read all 44 boxes and first sections and the appendices' prose
> (§4), walked the phase's six DoD items (§5) and the README's seven routes (§6). The gate is green over 48/48 files,
> six fixtures fail as they should, and **74 paragraphs** carry a reserved word on sources that name no study — the
> list the brief asked a second reader to meet first. **71** after the sweep's own fixes, down from 74 at `10ee938`. The phase closes with **one chapter provisional**, 1.5, because
> no chip boots yet (your ruling, §5). What is still thin is written down in §7 rather than hidden.

## 1. What this table is, and the three things it does not claim

The rows below are the second reads the chapters already carry, counted — not a new read of 44 chapters. The sweep's
own reading is narrower and is §4's.

- **It does not claim one shape.** 35 audits record every unit with its verdict; 13 record their `found` rows as a
  numbered prose list. Six audits cannot be counted off their table at all and are reconciled by hand against their own
  header — the census script names each and the reason (`scripts/audit-census.py`, `OVERRIDES`).
- **It does not claim the audits agree with themselves.** Five audits' headers were written before their last rows
  were added, and their tally and their table disagree by four to six units (5.5, 5.6, 5.7 and 4.8's own sixth row).
  The chapter was fixed from the table, the audit's header is dated and left as its session wrote it, and the census
  prints the rows it can see. `5.6` claims 24 non-`found` rows and records 18: **six units it counted are not written
  down anywhere**, and that is a residue of the record, not of the book.
- **It does not claim a shared verdict vocabulary.** The readers used `wrong`, `wrong (cell)`, `wrong (minor)`,
  `found-with-note`, `partial`, `not found in the figure`. The census maps each onto the phase's five (`wrong*` →
  `wrong source`, `partial` → `overstated`) and keeps the reader's word in the audit it came from.

## 2. The census

<!-- census:begin -->

| file | units | found | overstated | wrong source | `not found` | cut | unmarked |
|---|---|---|---|---|---|---|---|
| `appendix/A-pin-tables` | 19 | 11 | 7 | 1 | 0 | 0 | 0 |
| `appendix/B-the-unknowns` | 7 | 3 | 3 | 0 | 1 | 0 | 0 |
| `appendix/C-glossary` | 59 | 45 | 12 | 2 | 0 | 0 | 0 |
| `appendix/D-sources` | 5 | 1 | 3 | 1 | 0 | 0 | 0 |
| `part-1/1.1-the-machine` | 11 | 10 | 1 | 0 | 0 | 0 | 0 |
| `part-1/1.2-what-you-plug-in` | 11 | 9 | 2 | 0 | 0 | 0 | 0 |
| `part-1/1.3-using-it` | 13 | 10 | 3 | 0 | 0 | 0 | 0 |
| `part-1/1.4-media-and-formats` | 10 | 9 | 1 | 0 | 0 | 0 | 0 |
| `part-1/1.5-the-emulator-from-where-you-sit` | 18 | 18 | 0 | 0 | 0 | 0 | 0 |
| `part-2/2.1-the-machine-as-components` | 38 | 22 | 8 | 6 | 2 | 0 | 0 |
| `part-2/2.2-the-chips` | 15 | 12 | 2 | 0 | 0 | 1 | 0 |
| `part-2/2.3-buses-and-signals` | 59 | 39 | 7 | 8 | 3 | 2 | 0 |
| `part-2/2.4-memory-map` | 47 | 28 | 8 | 7 | 3 | 1 | 0 |
| `part-2/2.5-subsystem-video` | 37 | 30 | 7 | 0 | 0 | 0 | 0 |
| `part-2/2.6-subsystem-sound` | 33 | 24 | 9 | 0 | 0 | 0 | 0 |
| `part-2/2.7-subsystem-disk` | 35 | 25 | 6 | 4 | 0 | 0 | 0 |
| `part-2/2.8-subsystem-controllers` | 47 | 36 | 10 | 1 | 0 | 0 | 0 |
| `part-2/2.9-subsystem-interrupts` | 54 | 41 | 8 | 4 | 1 | 0 | 0 |
| `part-3/3.1-clocks` | 29 | 16 | 9 | 2 | 2 | 0 | 0 |
| `part-3/3.2-video-timing` | 35 | 19 | 13 | 2 | 1 | 0 | 0 |
| `part-3/3.3-bus-slots-and-arbitration` | 50 | 35 | 10 | 5 | 0 | 0 | 0 |
| `part-3/3.4-refresh-and-dma` | 32 | 20 | 5 | 2 | 5 | 0 | 0 |
| `part-3/3.5-one-frame-end-to-end` | 33 | 18 | 8 | 4 | 3 | 0 | 0 |
| `part-4/4.1-architecture` | 36 | 30 | 4 | 1 | 1 | 0 |  **31** |
| `part-4/4.2-time-and-ordering` | 38 | 23 | 12 | 2 | 1 | 0 |  **23** |
| `part-4/4.3-how-a-chip-is-modelled` | 39 | 26 | 12 | 0 | 1 | 0 | 0 |
| `part-4/4.4-what-is-not-modelled` | 26 | 10 | 11 | 2 | 3 | 0 | 0 |
| `part-4/4.5-the-customs-modelled` | 24 | 8 | 13 | 2 | 1 | 0 | 0 |
| `part-4/4.6-the-peripherals-modelled` | 35 | 22 | 12 | 0 | 1 | 0 | 0 |
| `part-4/4.7-what-we-do-not-know` | 41 | 25 | 12 | 3 | 1 | 0 | 0 |
| `part-4/4.8-the-code` | 23 | 17 | 3 | 1 | 2 | 0 | 0 |
| `part-5/5.1-the-programming-model` | 27 | 12 | 4 | 5 | 6 | 0 | 0 |
| `part-5/5.2-the-instruction-set` | 32 | 15 | 9 | 3 | 5 | 0 | 0 |
| `part-5/5.3-instruction-scripts` | 29 | 14 | 7 | 3 | 5 | 0 | 0 |
| `part-5/5.4-exceptions-and-interrupts` | 31 | 13 | 7 | 6 | 5 | 0 | 0 |
| `part-5/5.5-bus-cycles-and-signals` | 38 | 19 | 8 | 10 | 1 | 0 |  **18** |
| `part-5/5.6-timing-diagrams` | 33 | 15 | 6 | 8 | 4 | 0 |  **5, 10, 32, 36** |
| `part-5/5.7-cycle-counting` | 34 | 22 | 3 | 9 | 0 | 0 | 0 |
| `part-6/6.1-tos-as-a-product` | 29 | 24 | 1 | 1 | 3 | 0 | 0 |
| `part-6/6.10-where-tos-meets-the-hardware` | 19 | 4 | 6 | 9 | 0 | 0 | 0 |
| `part-6/6.2-the-trap-interface` | 37 | 23 | 8 | 5 | 1 | 0 | 0 |
| `part-6/6.3-the-boot-in-code` | 21 | 14 | 4 | 3 | 0 | 0 | 0 |
| `part-6/6.4-bios` | 31 | 20 | 5 | 6 | 0 | 0 | 0 |
| `part-6/6.5-xbios` | 42 | 18 | 10 | 2 | 12 | 0 |  **1, 3, 4, 5, 10, 11, 12, 14, 15, 16, 36, 37** |
| `part-6/6.6-gemdos` | 38 | 33 | 0 | 5 | 0 | 0 | 0 |
| `part-6/6.7-vdi` | 25 | 19 | 0 | 6 | 0 | 0 | 0 |
| `part-6/6.8-aes-and-the-desktop` | 22 | 6 | 2 | 13 | 1 | 0 |  **12** |
| `part-6/6.9-interrupts-and-timers` | 29 | 18 | 2 | 9 | 0 | 0 | 0 |
| **48 files** | **1476** | **931** | **303** | **163** | **75** | **4** | **20** |

`unmarked` counts `not found` rows that carry no `→ fixed`/action marker of their own; each is reconciled by number in §3, and the phase's rule is that the resolved count is zero.

Six audits the table alone cannot count, reconciled against their own header: `appendix/B-the-unknowns` 7 — seven prose paragraphs, numbered 20–26 across the appendices; `appendix/D-sources` 5 — five prose paragraphs, numbered 27–31 across the appendices; `part-4/4.8-the-code` 23 — header: 23 rows, 17 `found` — the `found` rows are not listed; `part-5/5.5-bus-cycles-and-signals` 38 — table lists 21 non-`found` rows; the header's '34' predates the last four; `part-5/5.6-timing-diagrams` 33 — table lists 18 non-`found` rows; the header claims 24 and does not record six; `part-5/5.7-cycle-counting` 34 — table lists 12 non-`found` rows; the header says 14.
Gaps in the numbering (a unit the audit counted but did not record): `appendix/B-the-unknowns` 1, 2, 3, 4, 5, 6…; `appendix/D-sources` 1, 2, 3, 4, 5, 6…; `part-4/4.8-the-code` 2, 3, 6, 8, 9, 12….

<!-- census:end -->

Notes on the numbers, for the rows that need one:

- **The `not found` column is 75 rows, and none is unresolved.** 55 say so in the row (`not found → fixed`, `→ cut`,
  `→ relabelled`); 20 rely on their audit's changed-section or on an action column, and each is reconciled in §3.
- **`cut` is 4** — a paragraph the reader found unsupported and the writer removed, in 2.2 (one) and 2.3 (three? see
  the audit: 2.3 carries two `cut` rows and one `not found → cut`). It is not a defect: it is the verdict working.
- **The appendices' units are prose only.** A's 326 pin rows, B's 50 register rows, D's 112 ledger and 73 path rows are
  compared to their records by checks 7 and 8, byte for byte; the readers read the boxes and the written sections.

## 3. The twenty rows that carry no per-row marker

Each was re-opened against the chapter. The column on the right is the line that satisfies it — or, where the chapter
no longer carries the claim, the fact that it is gone.

| file | row | the claim, as the reader wrote it | satisfied by |
|---|---|---|---|
| 4.1 | 31 | "§6 of this chapter's own subject is not a wiring diagram" — no §6 resolves | `book/part-4/4.1-architecture.md:245`, the sentence is now "that table, not a picture in this chapter" |
| 4.2 | 23 | why a request is four records and not one | the claim is gone: `4.2:117–119` prints "two records and one subscription", "one masked control record" |
| 5.5 | 18 | "3.3 for what a write costs the slot schedule" | the sentence is gone; no "3.3 for what a write" remains in the chapter |
| 5.6 | 5 | four figures, none displayed | four `![…](figures/…)` references now embed them |
| 5.6 | 10 | "3.1 for the 125 ns clock" | "125 ns" is gone; the phase unit is 31.25 ns and 3.1 §5 is cited |
| 5.6 | 32 | "while **both** strobes are asserted" | an `LDS` lane is drawn beside `UDS` in the acknowledge figure |
| 5.6 | 36 | `IPL2–IPL0` held 0→8 | the fence holds them 0→4, the request sampled in the cycle that ends it |
| 6.5 | 1 | the title's "sixty-six slots, forty-two that answer" | title and box: 65 slots, 41 that answer |
| 6.5 | 3 | "66 slots; length is two labels subtracted, ÷ 4" | box: 65, from the image's own first word |
| 6.5 | 4 | "42 answer, 24 unimplemented, holes 1, 40, 43–64" | box: 41 / 24 / holes 1, 40 and the run 42–63 |
| 6.5 | 5 | screen calls write base and mode "through the system's shadow bytes" | `6.5:6–9` — the three base bytes *are* the registers; only the mode has a shadow |
| 6.5 | 10 | "Sixty-six slots, numbered 0 to 65" | §1: 65 slots, 0–64 |
| 6.5 | 11 | "24 unimplemented; holes at 1, 40 and 43–64" | §1: holes at 1, 40, 42–63 |
| 6.5 | 12 | the bands table's last three rows | the bands and caption are re-cut on 65 slots |
| 6.5 | 14 | "slot 65 a late addition above the gap" | §1: `_blitmode` is slot 64 |
| 6.5 | 15 | slot 42 decided by the map's `_dmaread` | §1: image vector 42 is `bios_unimpl`; the map carries a routine the table never calls |
| 6.5 | 16 | Physbase "reads three shadow bytes" | §2: `_physbase` reads the register bytes themselves |
| 6.5 | 36 | Gettime waits on "the machine's only battery-backed clock" | `6.5:193` — no clock chip, no battery; the clock is the keyboard processor's counter |
| 6.5 | 37 | "Slot 65, Blitmode" | §9: slot 64 |
| 6.8 | 12 | "the number of colours … from the global array" | `6.8:60–66` — the array carries the planes; colours are derived |

## 4. The re-read — what the sweep read, and what it changed

Nine readers, the chapters frozen while they ran: one per part, one over the appendices, and a second reader of the
whole of 2.2 — whose first read was by the session that wrote it. **557 units read: 456 `found`, 42 `overstated`,
49 `wrong`, 6 `wrong source`, 4 `not found`.** Every non-`found` row was re-opened against the source before it was
acted on, and each chapter's own audit now carries a dated `## Sweep — 2026-12-01` section listing what its reader
found. The ten that changed what a reader would believe:

| the find | where | what the chapter says now |
|---|---|---|
| the catalogue's box described the machine the rest of Part 2 had stopped describing: "two Atari customs", the Shifter driving `DE`/`BLANK`, a DMA controller that "can take the bus", 1 MB in "two populated" sockets | 2.2's box, §2 and §3 tables | three Atari-designed parts and an optional fourth; `U401` receives `DE`/`BLANK`; `U300` has no address lines and is not a master; both banks are filled in a 1040 |
| three parts called stubs, and the disk "built and not yet wired in" | 4.4, 4.5, 4.6 boxes | `Stubs.cs` declares Sound and Controllers; `Chips/Disk.cs` is added to the machine, the SCU's sound fetch serves the requester (#135), and Timer A expires (#137) |
| the reset path as "a branch over the header, one hop to `_main`" | 6.1's box | the reset PC is the longword at `$04`; the `bra.s` at `$00` is the stack pointer's top half and never runs — and 6.1 §1 already said so |
| the drives and the printer "arrive" on the PSG's ports, and the keyboard's packets flowing *into* the machine | 2.1's box and its edge table | the ports are outputs; the link's driver is the keyboard, and the edge runs `inputs → acias` |
| "the emulator ships without a system" | 1.5 §1 | it ships EmuTOS 1.4 — eighteen language images, chosen from the host's own language — and takes a TOS 1.62 image when the hash matches |
| "the machine refuses … protected disks" | 1.4's box | the machine runs them; the image is what loses the protection. Its HD row no longer blames the controller for a limit the drive has |
| the scheduler's *plan* printed as the build: eight assertions, five chips declaring a deadline, 4 096-record logs | 4.2 §7–§8, 4.3 §1/§4/§6 | four assertions exist (1, 2, 6, 7), one file declares `nextDeadline`, every ring is 256; the excerpted `WaitFor` is the file's four-input shape |
| `RTE`'s 34 and 70 clocks attributed to `RTS` | 5.4 §5 | the corpus gives `RTS` 16 on 1 263 records and 66 on the 1 237 that faulted; `RTE` is 20 / 34 / 70 |
| the MFP's vector base in the low nibble, and the S bit "clearing the in-service bit itself" | 6.9 §4 | the base is the high nibble; S is *software* end-of-interrupt, and `timercint` writes `MFP_ISRB` at the end of every pass |
| "Hatari's sources are ids 29–33 and 42–45" | D §4 | Hatari's are 29, 30, 33, 34, 42, 43 and 45; the block also holds Atari's manual, the MiSTer reconstruction, a measurement and the WD1772's spec |

The reserved-word list the ninth check prints — 74 paragraphs at `10ee938`, 71 after this sweep's fixes — is what the
readers were told to meet first, and the paragraphs inside their scope are in the rows above. Three of the 74 were the
sweep's own: a re-pointed source or a rewritten sentence took them off the list.

## 5. The phase's DoD, walked

| brief §10 item | state | evidence |
|---|---|---|
| 1. 44 chapters + 4 appendices, each with its box, provenance lines, `Where this comes from`, and an audit with zero `not found` | **met** | the gate's structure and provenance checks per file; §2's census; §3's reconciliation |
| 2. both scripts green; the manifest lists every chapter with its audit state | **met as corrected** | `48/48 files pass (238 external citations listed, not resolved)` and six fixtures green; the brief's "audit state" line is corrected (§5.2 item 5, §10.2) — the census is this file, per your ruling |
| 3. the README is a real entry point: the reading paths, the map in one page, the index | **met, after the sweep** | seven routes (§6), the map added this ticket, the parts table and chapter index generated from the brief |
| 4. the archive move, its headers, `research/README.md`'s index | **met** | five old path shapes, no live pointer outside `research/README.md` §2 (the move's record) and `docs/handoffs/book-part-6a.md:26–27` (a handoff narrating the move) |
| 5. `GLOSSARY.md` and Appendix C, corrected to two documents | **met** | the checker's glossary check is wired and green; the two files serve different readers and neither is a stub |
| 6. the audit file exists, with the checker's output, the counts and the residue | **met** | this file |

**The one provisional chapter.** `book/part-1/1.5-the-emulator-from-where-you-sit.md` closes the phase provisional, by
your ruling of 2026-12-01. Its keyboard, pointer and pad rules are `found` against ADR 0017 and its disk section
against ADR 0010; what stands is that **no chip boots yet** — the chapter describes the contract the emulator is being
built to — and two paragraphs that are the project's own reading rather than the machine's: that the paddles and the
pen have no host device, and that nothing is smoothed on the way from the host pointer to the machine's. Both remain
marked `ours` in the chapter's audit, and the box says so in its own words.

## 6. The seven reading paths, walked

Walked as a reader who wrote none of the chapters, from the README alone.

| the route | what a reader meets | verdict |
|---|---|---|
| use the machine — Part 1, then stop | 1.1–1.4 are the manual; 1.5 is the emulator and says it is provisional | found |
| know the board — 1.1, then all of Part 2 | 1.1 states the capabilities; 2.1 maps parts to jobs; 2.2–2.9 the groups | found |
| one frame — Part 3, after Part 2 | 3.1–3.4 build the cycle, the slot and the fetch; 3.5 walks a frame end to end | found |
| implement an emulator — Part 4, after Part 3 | 4.1–4.3 the model and its time; 4.4–4.6 the parts; 4.7 the register; 4.8 the code | found |
| program the 68000 — Part 5, then 3.3 | the route said "alone. It needs nothing before it", and 5.5 cites 3.3 for the bus — the route now says so | **overstated → fixed** |
| program TOS — Part 6, then 6.10's bridge | 6.1–6.3 the system, the traps, the boot; 6.4–6.9 the API by function; 6.10 the bridge | found |
| a lookup — A, D, C, B | all four exist and each answers its own question; D now names the 44 chapters and the one tree it does not index | found |

## 7. What is still thin

- **Three reader rows stand in the book unchanged, deliberately.** `4.1 §6`'s "every instant … belongs to exactly
  one of these eight" is the partition's own definition, which `design/subsystems-spec.md` §1 — already on that
  section's sources line — carries; the reader looked in ADR 0003 and did not find it there. `5.3 §6`'s "a clock
  count measured on a corpus" is the label the corpus earns: it is a hardware capture, not a transcription.
  `6.5 §1`'s band table labels slot `0B` a disk call (`Dbmsg` sends the floppy handler a buffer message) and keeps
  `Protobt`/`Flopver` under "housekeeping" — a summary whose re-cut would renumber the bands and change nothing a
  reader acts on.
- **6.10's bridge rows carry two claims the reader questioned and the sweep left**: the printer attributed to BIOS 8
  in §4's row for 2.6, and "three of the rows" in §5. Both are summary rows over tables that are right; correcting
  them is a re-cut of the bridge, and the reader's own words are in §4's table above.
- **Five audits still cannot be counted off their tables** (5.5, 5.6, 5.7, 4.8, and 2.2's second read), and 5.6's
  header counts six units it never wrote down (§1). The census prints what is there.
- **The register's open rows are the register's.** 32 `open`, 8 `unmeasurable` and 11 tasks — 51 of 77 — are Appendix
  B's and 4.7's, and the two `U401` pin readings are the owner's.
- **Part 4 states the model at one sha.** The code moves between chapters' revisions; the boxes corrected here will
  need the same treatment the day a chip lands, and 4.8's file census (now 40) is the one that goes stale first.

## 8. What this audit did not settle, and where it is recorded

- **Six units of 5.6's second read are unrecorded.** Its header counts 24 non-`found` rows and its table carries 18.
  The chapter was fixed from the table; what the missing six said is nowhere, and the audit is a dated record.
- **The register's open rows are not this ticket's.** 32 `open`, 8 `unmeasurable` and 10 tasks stand in Appendix B and
  4.7, unchanged; the two `U401` pin readings (`in` vs `out`, and pin 73's unused vs illegible) are the owner's.
- **The model is not audited by the book.** Part 4 states what the model does at one sha; the code's own drift is the
  build tickets' and #130's.
- **`GLOSSARY.md` and Appendix C are checked for shape, not for agreement of wording.** That is the ruling: they are
  two documents for two readers, and the shared thing is the `_Avoid_` line.
