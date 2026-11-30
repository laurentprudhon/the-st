# Handoff — the book, after Part 1: what is written, what is next, and the traps

**Read in this order**: `docs/handoffs/documentation-phase.md` (the phase brief — the chapter map, the source policy,
the tickets) · this file (the state and the next ticket) · `book/README.md` (what the reader sees).

**State at `d647bf0`**: `book/` exists with its scaffolding, six of 44 chapters are written (1.1–1.5 and 2.2), the gate
is green, and the tracker's map is #104 with children #105–#119.

---

## 1. What exists, precisely

| thing | where | state |
|---|---|---|
| the phase brief | `docs/handoffs/documentation-phase.md` | 44 chapters in six parts + 4 appendices; §0 the plan rule, §5 the source rules, §6.5 the pictures rule |
| the book | `book/` | `README.md` (entry point), `_template.md`, `manifest.json` (generated), `part-1/` 1.1–1.5, `part-2/` 2.2, `figures/`, `tools/` |
| the audits | `book/.audit/part-N/<chapter>.md` | one per written chapter: a verdict per paragraph, and what the second read changed |
| the gate | `scripts/verify-book.sh` | green; six checks, four fixtures |
| the manifest generator | `scripts/generate-book-manifest.py` | parses the brief's §3 tables; asserts 44 / 5+9+5+8+7+10 / 4 |
| pictures | `book/tools/fetch-figure.py`, `make-placeholder.py`, `crop-schematic.py` | a figure cannot enter without a provenance entry |
| pending captures | `book/part-1/figures/REQUESTS.json` | 8 requests, each with a placeholder in place |

**Written, and what each one is:** 1.1 the machine (specification, family, this machine) · 1.2 what you plug in (every
connector, the monitor that decides the display) · 1.3 using it (boot, desktop, disks, three modes, mouse and stick) ·
1.4 media and formats (geometry, FAT12, what it refuses) · 1.5 the emulator from where you sit (provisional) · 2.2 the
chips (the board as two customs and a bus — the exemplar the other 43 copy).

**Tickets:** #105 closed (scaffolding). #106 **open**, waiting on the eight captures — its chapters are written, its
figures are not. #107 unblocked. #108–#119 behind them.

---

## 2. The rules that are not negotiable

1. **The owner validates a detailed plan before a chapter is written** (brief §0). The plan is posted as a comment on
   the ticket — sections in order, the claim per section, the sources, the figures — and answered there. Silence is not
   approval. Every chapter written so far had its plan approved first, and the owner reshaped two of them.
2. **Every numbered section carries a `*Sources: …*` block** — the gate fails without it. Per *section*, not per
   paragraph: that is the owner's ruling.
3. **The book states what is true, not how we found out** (brief §5). No correction narrative, no "the old document says
   X", no superseded part numbers. The latest confirmed value, once. History lives in `research/`.
4. **A claim's label travels**: `measured`, `read`, `inferred`, `ours`, `unknown`. An `unknown` names its register row.
5. **Every chapter is read a second time** against its sources and gets `<chapter>.audit.md` in `book/.audit/` with a
   verdict per paragraph. Anything `overstated` is cut back in place, and the audit says what changed.
6. **Part 6 only, but it colours everything**: a claim about an implementation names the tree — `th-otto/tos1x` by
   `file:line` (pinned `7c6680d`, byte-identical to the shipped ROM) or EmuTOS by `src/…:line`.
7. **Pictures are sourced like claims** (§6.5): a Commons fetch through the script (it writes the provenance), a crop of
   a document with the rectangle recorded, or a request plus a placeholder. Never an unattributed web image.

---

## 3. What is next — #107, Part 2A

Three chapters, because 2.2 is done: **2.1 the machine as components** (renamed 2026-11-28 on the owner's ruling: one
configuration, functional groups — no board variants and no alternative blitter), **2.3 buses and signals**, **2.4 the
memory map**.

**Do not start writing.** The first act is the plan, posted on #107: the sections in order, the claim each makes, the
sources each names, the figures. The chapter map already names the principal sources for each:

| chapter | what it answers | principal sources named in the brief |
|---|---|---|
| 2.1 | the machine in functional groups, each group's job for the reader of Part 1, and how the groups coordinate | `design/subsystems-spec.md` §1; `design/crossings.md` §1–§6; `design/board-inventory.md` §1, §2, §5; `research/bus-arbitration.md` |
| 2.3 | the CPU bus and its control signals, `DTACK`/`BERR`, the grant chain, which chip drives what | `board-inventory.md` §4; `research/bus-arbitration.md`; `design/crossings.md` |
| 2.4 | every window in the map, what decodes it, the aliases and mirrors a program can see | ADRs 0005/0011; `design/system-control-unit.md`; `research/archive/ste-hardware-overview.md` §3; Hatari's dispatch tables as a witness |

Things worth deciding in that plan, because they will be asked:

- **2.2 is the exemplar and 2.1 overlaps it.** 2.1 is about *generations and populations* (which board, with what
  fitted, and what that changes), 2.2 about *the parts*. The plan should say which claims belong to which, or 2.1 will
  re-tell 2.2 with a different table.
- **2.4 is the chapter most likely to need a figure** — the map is a picture of address space, and the `MAD`/`RAS`
  multiplexing is an order a table hides. If a diagram is drawn, it goes through `book/tools/` with its evidence
  declared (measured, derived, or a datasheet's figure with a page).
- **2.3 is where the timing material starts.** Part 3 owns timing in the large; 2.3 owns the *signals*. The plan should
  draw that line explicitly, because the owner will check it.

---

## 4. The open items, in the order they will bite

1. **The eight captures** (`book/part-1/figures/REQUESTS.json`). The owner has an instrumented Hatari and a vision model
   in `the-st-software` project on another machine; the requests are written for it — id, file, size, and a spec
   detailed enough to produce the image without asking. When a file lands, delete the placeholder wording from the
   chapter and re-run the gate.
2. **1.5's keyboard mapping has no ADR.** It is the chapter's weakest claim (marked `ours`, and the chapter is marked
   provisional). The mapping should become an ADR — host device to ST device, the keys with no equivalent, the non-goals
   — and then 1.5 §2 cites it and the provisional box loses a reason to exist.
3. **1.4 has no geometry diagram** on purpose: the table carries the numbers and a drawing that repeats a table is what
   §6.3 forbids. If one is drawn it must add the *order* (track, sector, gap, index), which is
   `research/floppy-media-and-images.md` §4.2.
4. **2.2 §1 still carries a source-provenance caveat** (the 2017 redraw). That is a caveat about a document, not a
   research disagreement, so §5 does not reach it — but a future reader may want it trimmed.

---

## 5. Commands

```sh
scripts/verify-book.sh                                    # the gate: manifest, six checks, four fixtures
scripts/verify-book.sh book/part-2/2.3-buses-and-signals.md   # one chapter, while writing
python3 scripts/generate-book-manifest.py                 # after adding a chapter file (status -> written)
python3 scripts/generate-book-manifest.py --check         # the gate runs this first

book/tools/fetch-figure.py part-2/figures/2.4-map.png "File:..." --note "what it shows"
book/tools/make-placeholder.py part-1                     # regenerate placeholders from REQUESTS.json
book/tools/crop-schematic.py --list                       # the recorded crops; edit CROPS to add one
```

The gate's checks, in the order they fire: **structure** (the template's shape), **provenance** (a `*Sources:*` block per
section), **paths** (cited repo paths and figure links resolve), **citations** (a chapter cites by path *or* by number,
and never half-uses the second), **manifest** (the file is listed, with the status it claims), **figures** (every entry
has a file and every image an entry — except placeholders, whose record is the request).

---

## 6. Traps, paid for already

- **Commons titles lie about the subject.** Two files titled "Atari 1040 STE" are 1040**ST**s — the badge is legible at
  full size. Read the picture before captioning it, and caption what it actually is.
- **Commons rate-limits hard** (HTTP 429). The fetcher backs off; run a batch with pauses, and expect a couple of
  minutes for eight figures.
- **Titles with typographic apostrophes** (`d’écran`) fail as `File:` lookups. Search for the file and use the exact
  title the API returns, including the extension — `.jpg` and `.png` are different files.
- **`write_file` refuses to overwrite a file this session has not read.** For a scratch artefact, move the old one aside
  rather than fighting it.
- **The manifest's `status` is generated.** Write a chapter, then run the generator, or the gate fails with
  "marked planned but the file exists". That failure is the check working.
- **The shared tree `/opt/data/the-st` has other writers.** Fetch, rebase, push; never force. If a merge refuses because
  a file was modified there by hand, `git checkout --` that file first — it is usually a copy of something already
  committed from the worktree.
- **`pymupdf` is not in the default `python3`.** `/usr/local/bin/python3` has it; the scripts fall back from `pymupdf` to
  `fitz` and say so in their docstrings.
- **A figure is a claim with pixels.** Deleting one without deleting its `MANIFEST.json` entry leaves a licence record
  for an image the book no longer has — the gate now catches both directions, because that happened.

---

## 7. The next session's first three moves

1. Read the brief's §3 rows for 2.1, 2.3 and 2.4, then `design/board-inventory.md` §1, §4 and §6 — the primary sources,
   and the ones that decide what is claimable.
2. Draft #107's plan (three chapters, sections and claims and sources and figures) and post it as a comment. **Stop
   there.** Nothing is written until the owner answers.
3. While waiting: nothing in `book/` that belongs to another ticket. The audit of 2.2 and the Part 1 chapters are done;
   the captures are the owner's; 1.5's ADR needs his decision. Waiting is correct.
