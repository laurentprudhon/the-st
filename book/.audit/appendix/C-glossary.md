# Audit — `book/appendix/C-glossary.md`

Second read: a delegated reader, 2026-11-30 (#116), against the chapter and section each entry's `*In full:*` line
names. **59 entries; 45 `found`, 12 `overstated`, 2 `wrong source`, 0 `not found`.** Past forty rows the rule is to
keep every non-`found` row and list the clean ones by number: found were 2, 4, 5, 6, 7, 8, 10, 11, 12, 13, 14, 15,
16, 17, 18, 19, 20, 22, 23, 25, 27, 28, 31, 32, 33, 34, 35, 36, 37, 38, 39, 42, 44, 47, 48, 49, 51, 52, 53, 54,
55, 56, 57, 58, 59.

The fourteen rows below are as the reader wrote them; each was opened in its source before it was acted on.

| # | entry | source named | verdict | note |
|---|---|---|---|---|
| 1 | The machine | `1.1` §1, §4 | **overstated → fixed** | §4: *"Two variations do exist among machines that all say 1040STE … Where either matters to a chapter, the chapter says which machine it is describing."* The entry now says what varies (the memory modules, the folded blitter). |
| 3 | TOS | `1.3` §1 | **wrong source → fixed** | §1 is the power switch and the memory test; TOS is not described in it. The entry now cites `1.3` §2 (*"the desktop is a program, `DESKTOP.PRG`, that TOS starts"*) and `1.1` §4 ("TOS 1.62 in ROM"), and claims only what they say. |
| 9 | Declared | `4.4` §5; `4.6` §1 | **wrong source → fixed** | The value list is 4.5 §1's: *"Its five values are `scope`, `code to follow` … `by ruling` … `record open (row)` … and `—`"*. The entry now cites 4.5 §1 and carries all five. |
| 21 | Bus | `2.3` §1 | **overstated → fixed** | §1: the two interfaces are the processor's bus and the DRAM interface; the transceiver is on the *peripheral* segment, and the isolation between the two buses "lives in the display chip". Rewritten. |
| 24 | Bus grant | `2.3` §4 | **overstated → fixed** | §4: *"One part asks on its own: the blitter … because it drives addresses and takes the acknowledge itself"*; only the disk path is the controller's burst. Rewritten. |
| 26 | Oscillator | `3.1` §1 | **overstated → fixed** | §1's title is *"Three sources of time"*: the processor's 8.010613 MHz oscillator, the video master (32.084988 MHz PAL), and `Y200`'s 2.4576 MHz crystal on the MFP. The entry said "two that matter"; now three. |
| 29 | Instant | `4.2` §4 | **overstated → fixed** | §4: *"A date draws its arrival number when it is armed, which is what lets it take the place its queued entry would have had"* — held dates interleave by arrival, they are not drained afterwards. Rewritten. |
| 30 | Subscription | `4.2` §2, §5 | **overstated → fixed** | It is the verb that resumes a chip on a wire it watched, naming the sequence number already seen (`afterSeq`, 4.3 §2); the date belongs to the *dated read*. Rewritten and the second section added. |
| 40 | Group | `2.5` §2 | **overstated → fixed** | §3: *"always four words, sixty-four bits, in every mode … four separate 16-bit runs in low resolution, two 32-bit ones in medium, one 64-bit run in mono"* — so 16, 32 and 64 pixels, not 16, 8, 4. Rewritten, and the citation moved to §3. |
| 41 | Palette | `2.5` §5 | **overstated → fixed** | §5: *"sixteen registers, each twelve bits wide, four per channel"* — the STE's 12-bit palette, not the ST's three-bit components. Rewritten. |
| 43 | Sector | `2.7` §3 | **overstated → fixed** | §3 puts the ID search in the controller: *"the ID search | track, sector and CRC compared; up to four revolutions"*; §1 warns that every short summary gives one part another's job. Rewritten. |
| 45 | Burst | `2.7` §4 | **overstated → fixed** | §4 prints 32 bursts to a sector and 128 µs, 0.78 % of the sector; "eighteen hundred of them in a second" was arithmetic of mine that no source prints. Rewritten. |
| 46 | Addressing mode | `5.1` §5 | **overstated → fixed** | §5: *"the manual's table counts fourteen because it also counts quick immediate and implied"*; absolute short and long are among the twelve. Rewritten. |
| 50 | Exception frame | `5.4` §2 | **overstated → fixed** | §2's table: *"0 words for reset; 7 words for the two faults"* and 3 words for groups 1 and 2 — there is no six-word frame. Rewritten. |

## What this audit changed

1. Twelve entries rewritten to their chapter's strength and two re-pointed; the substantive ones are the group's
   pixel counts, the palette's width, the addressing-mode tally and the exception frame's sizes.
2. The box's count: it said "Sixty words"; the appendix has fifty-nine, and now says so.
3. Two entries gained a second section in their `*In full:*` line where the first did not carry the claim (Bus, Bus
   grant) or the claim was split across sections (Subscription).

## What this audit did not settle

- **`book/appendix/C-glossary.md` is 59 entries, not the ~60 the plan promised** — the plan's estimate, not a target;
  a term the book needs is added by the chapter that needs it (`docs/handoffs/documentation-phase.md` §6.4).
- **The `_Avoid_` lines of non-shared terms are `—`.** That is a statement (the book retires no synonym for `MFP`),
  not an omission; the shared terms carry `GLOSSARY.md`'s lists verbatim and the checker enforces exactly that.
- **Nothing here is cross-checked by a machine against its chapter's wording** — only against the chapter's
  existence and the shared `_Avoid_` lists. The second read is the instrument for meaning, and it has run once.

---

## Sweep — 2026-12-01 (the phase's re-read, #117)

Reader: one reader over the appendices. Scope: the `In one page` box, §1, and every paragraph the checker flagged with a reserved word.
Units read: **69** — found 62, overstated 3, wrong 2, wrong source 2, not found 0.

| # | § | the claim, as the reader wrote it | verdict |
|---|---|---|---|
| 53 | 14 GST Shifter | `U401` shifts words out, holds the palette, "drives `DE`, `BLANK` and the three colour buses" | wrong |
| 58 | 19 FDC | "turns the drive's analogue signal into bytes, finds a sector by its header, and hands the data over as the DMA controller asks" | wrong source |
| 64 | 25 Decoder | exactly one decoder on the board, the GSTMCU; "a decode is not a device: an address that decodes is not proof that anything answers there" | wrong source |
| 66 | 27 Clock domain | three domains: "the video and controller tree, the sound-and-floppy path, and the MFP's own crystal" | wrong |
| 83 | 44 Sample frame | a block of words the controller fetches; "the memory holds a frame base, a running count and a frame top" | overstated |
| 88 | 49 Status register | sixteen bits; "the trace bits"; the mask; "the five arithmetic flags" | overstated |
| 107 | Where this comes from | the book's vocabulary, not the project's; `GLOSSARY.md` owns the retired synonyms; "every entry above names the chapter that uses the word in full" | overstated |

*Each row was re-opened against the source before it was acted on. The chapter carries the fixes it earned; the three rows the sweep examined and left standing are named in `docs/handoffs/documentation-audit.md` §7.*
