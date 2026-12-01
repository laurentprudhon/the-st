# Audit — `book/appendix/A-pin-tables.md`

Second read: a delegated reader, 2026-11-30 (#116), against `design/board-inventory.md` §1.5 and §3. The file was
frozen while it read. **Nineteen prose paragraphs; the 326 pin rows were not read by the reader** — they are
compared to the inventory cell for cell by check 8 (`appendix-render`), which is the stronger instrument for a copy.

| # | § | claim, in one line | source named | verdict | note |
|---|---|---|---|---|---|
| 1 | box | sixteen parts, twelve readable, 326 rows; every row carries `V`, `V*` or `U` | inventory §3, §6 | **overstated → fixed** | The inventory defines **four** tags, and `D` (the 600 dpi scan) was missing from the box and from §1; `V` had been given the owner's-crop confirmation that belongs to `D`. Both rewritten. |
| 2 | §1 | "the three tags", and what each means | inventory §1.5 | **wrong source → fixed** | §1.5: `V` = number and name both read from the drawing, pairing unambiguous; `D` = number read from the 600 dpi scan and corroborated by its pin run; `U` = "no number is asserted". §1 now prints all four. |
| 3 | §1 | four parts have no table: U307, U403, U502/U503, U104 | §3.12–§3.16 | found | — |
| 4 | §2 | "24 pins of the symbol resolved cleanly (V)" | §3.1 | **overstated → fixed** | The table below it tags every paired pin; the "24" was the earliest extraction's row count. The inventory's note is corrected with a date. |
| 5 | §3 | "The table above was a 68000-shaped transcription; every row is `V`" | §3.2 | **overstated → fixed** | The table is below, and its last row is the eight unnamed pins. The inventory's note is corrected with a date; the appendix now keeps the inventory's paragraphs and blockquotes apart instead of joining them. |
| 6 | §4 | U102/U103 halves, the jumper block | §3.3 | found | — |
| 7 | §5 | the densest symbol; the 600 dpi edges "listed separately in §3.4b" | §3.4, §3.4b | **overstated → fixed** | The generator joined the `#### 3.4b` heading into a paragraph, so the appendix had no such list; it is now a lead-in over the rows it introduces. |
| 8 | §6 | both edges resolved; `34 FCLK` is `out`; pin 73 `LOWP`, unused | §3.5 | **overstated → fixed** | Six pins stay `U`, and the table says pin 34 `in` against the section's correction saying `out`. A now prints the correction, and §1 states the rule: a correction outranks a row it disagrees with. The conflict is recorded as `design/board-inventory.md` §6 item 17. |
| 9 | §7 | "Sheet 3 (printed p61). Complete." | §3.6 | **overstated → fixed** | The section's own correction qualifies three direction cells and calls pin 40 inferred. The note now says "every pin numbered", and the correction prints. |
| 10 | §8 | "Sheet 3. Complete." | §3.7 | found | all 28 pins `V`. |
| 11 | §9 | MFP's six gaps close; 47 named + pin 12 = 48 | §3.8 | found | — |
| 12 | §10 | `SEL`/`TEST1` undrawn; port A the STE control port | §3.9 | found | — |
| 13 | §11 | complete and in scope; U201 keyboard, U200 MIDI | §3.10 | found | — |
| 14 | §12 | the 74LS245 pin list "A-side 2,4,6,8,11,13,15,17; B-side 18,17,…,11" | §3.11 | **overstated → fixed** | The list double-counted 11–17 against the table's own ranges; the inventory's note now says A-side 2–9 and B-side 11–18, dated. |
| 15 | §13 | U307's numbers were read but marked `U` | §3.12 | found | — |
| 16 | §14 | U403 rotated, not extracted | §3.13 | found | — |
| 17 | §15 | U508's eight signals; the control interface on unresolved pins | §3.14 | found | — |
| 18 | §16 | U502/U503 not extracted; the DACs' inputs | §3.15 | found | — |
| 19 | §17 | the 555's signals legible, numbers incomplete | §3.16 | found | — |

## What this audit changed

1. The tag vocabulary: four tags, with the inventory's own meanings (`V`, `V*`, `D`, `U`), in the box and in §1.
2. The reading's history: §1 now says a section is the note, its dated corrections and its table in that order, and
   that a correction is the later reading when the two disagree.
3. The generator: the inventory's paragraphs, blockquotes and `####` labels are kept apart; before, every section's
   prose was joined into one paragraph.
4. Four inventory notes corrected with dates, each one a contradiction with the table beneath it (the "24 pins", the
   "table above", two "Complete.", the 74LS245 pin list).
5. Two reading conflicts recorded in the inventory's §6 (items 17–18) rather than decided here.

## What this audit did not settle

- **`U401` pin 34's direction** — the table says `in`, the correction says `out`. A prints both; the crop that settles
  it is `design/board-inventory.md` §6 item 17.
- **`U401` pin 73's name** — `names illegible` against `LOWP, and unused`. §6 item 18.
- **The length.** A is 653 lines: the book's 150–600 line guide is for prose chapters, and this one is 326 table rows
  plus the inventory's notes. Splitting it by part would break the lookup it exists for.

---

## Sweep — 2026-12-01 (the phase's re-read, #117)

Reader: one reader over the appendices. Scope: the `In one page` box, §1, and every paragraph the checker flagged with a reserved word.
Units read: **30** — found 29, overstated 1, wrong 0, wrong source 0, not found 0.

| # | § | the claim, as the reader wrote it | verdict |
|---|---|---|---|
| 1 | box | sixteen parts, twelve with a table, 326 rows, four without; four tags; a numbered-but-unseparated row is printed without a number; a section is note, correction | overstated |

*Each row was re-opened against the source before it was acted on. The chapter carries the fixes it earned; the three rows the sweep examined and left standing are named in `docs/handoffs/documentation-audit.md` §7.*
