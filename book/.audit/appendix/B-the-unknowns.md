# Audit — `book/appendix/B-the-unknowns.md`

Second read: a delegated reader, 2026-11-30 (#116), against `design/emulator-limitations.md` ("How to read an
entry", §§1–8, §10), `book/part-4/4.7-what-we-do-not-know.md` §1 and `scripts/check-book-sources.py` check 7. The
**50 row tables are compared to the register by checks 7 and 8**; this read covered the seven prose paragraphs.

| # | § | claim, in one line | source named | verdict | note |
|---|---|---|---|---|---|
| 20 | box | 76 questions, 50 unsettled: 32 "nobody has published and **no drawing decides**", 8 die, 10 tasks | register §10 | **overstated → fixed** | §10 calls B9 "a 600 dpi read of the pad sheet (a `read`, not a scope)" and names it among the open rows; so the box's phrase was false for at least one row. Now "no test in this tree settles". |
| 21 | §1 | the rows are "copied, not summarised" | register §§1–8 | **overstated → fixed** | B8's cell began `!busOe`)` — a register cell escapes a pipe inside backticks and the splitter cut it mid-clause. The cell splitter now splits on unescaped pipes only, and the row is whole. |
| 22 | §2 | 32 rows; none closeable here; `open` means no drawing decides | §10 | **overstated → fixed** | same B9/G9 reading-route issue; the paragraph now says a few rows would be closed by a 600 dpi read, and the rows say which. |
| 23 | §3 | `unmeasurable` = a microscope; examples: a pad's existence, a table in a ROM, the test mode | the unmeasurable rows | **not found → fixed** | None of those three is one of the eight: B9 is `open`, C6 is `open`, and the eight are B10, M6, A1–A3, C3–C5. §3 is rewritten to name the actual eight (mask revisions, the drive's mechanics, the medium's chemistry, the 68000's die). |
| 24 | §4 | eight unmeasurable rows | §§1–8 | found | B10, M6, A1, A2, A3, C3, C4, C5. |
| 25 | §5 | ten tasks: 6 readings, 3 tests, 1 derived | §§1–8 | found | — |
| 26 | §6 | check 7 fails on missing, extra, misplaced and settled rows | check 7 | found | — |

## What this audit changed

1. The box and §2: "no drawing decides" replaced by "no test in this tree settles", because B9's own route is a
   drawing.
2. §3: rewritten around the eight real `unmeasurable` rows; its three invented examples are gone.
3. The register-cell splitter: a `\|` inside backticks no longer truncates a row (B8).

## What this audit did not settle

Nothing: B's rows are the register's, and both directions are checked mechanically.

---

## Sweep — 2026-12-01 (the phase's re-read, #117)

Reader: one reader over the appendices. Scope: the `In one page` box, §1, and every paragraph the checker flagged with a reserved word.
Units read: **8** — found 6, overstated 2, wrong 0, wrong source 0, not found 0.

| # | § | the claim, as the reader wrote it | verdict |
|---|---|---|---|
| 33 | §2 | 32 rows; "none of them can be closed by work in this repository: each needs a board, a scope, a modified machine or a program the machine runs" | overstated |
| 34 | §3 | "Why eight of them need a die"; `unmeasurable` = "a microscope on the silicon or a worn part on a bench" | overstated |

*Each row was re-opened against the source before it was acted on. The chapter carries the fixes it earned; the three rows the sweep examined and left standing are named in `docs/handoffs/documentation-audit.md` §7.*
