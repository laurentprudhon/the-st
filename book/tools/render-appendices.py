#!/usr/bin/env python3
"""Render the book's mechanical appendices from the repository's own records.

    book/tools/render-appendices.py            # write A, B and D
    book/tools/render-appendices.py --check    # compare, print what is stale, exit 1

A is `design/board-inventory.md` §3 rendered for a reader — one section per part, the inventory's prose and its
pin table verbatim, because the table's caveats belong with the rows they qualify. B is the non-settled rows of
`design/emulator-limitations.md` rendered in the register's own columns: the question, what settles it, what is
already known — and no state column, because the state is the section's. D is the campaign's citation ledger
(`research/ledger.json`) plus the repository paths the book's chapters cite, each with the chapters that name it.

The generator is deterministic: it reads only files in the tree, writes nothing but `book/appendix/`, and prints
what it rendered. C (the glossary) is written prose and is not generated.
"""
from __future__ import annotations

import json
import re
import sys
import textwrap
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
BOOK = ROOT / "book"
OUT = BOOK / "appendix"
REGISTER = ROOT / "design" / "emulator-limitations.md"
INVENTORY = ROOT / "design" / "board-inventory.md"
LEDGER = ROOT / "research" / "ledger.json"

STATE_WORDS = ("unmeasurable", "measured-elsewhere", "derived", "documented", "closed", "settled",
               "open", "read", "ours")
TASK_STATES = ("read", "ours", "derived")

# The register's part order, and the name each id prefix belongs to (§§1-8 of the register).
GROUPS = (
    ("B", "The Blitter — `U101`"),
    ("G", "The System Control Unit — `U400`"),
    ("S", "The Shifter — `U401`"),
    ("D", "The DMA controller — `U300`"),
    ("M", "Machine-level"),
    ("A", "The drive and the medium"),
    ("K", "The IKBD — `HD6301V1`"),
    ("C", "The 68000 — `U100`"),
)

PREFIXES = ("research/", "design/", "docs/", "book/", "scripts/", "tests/", "atari-st-")
EXT = re.compile(r"`([A-Za-z0-9_][A-Za-z0-9_./-]*\.(?:md|py|json|sh|cs))`")


def ledger_ids(cell: str) -> str:
    """A register cell may quote a ledger id as `[48]`; this appendix cites by path, so it says `ledger 48`."""
    return re.sub(r"\[(\d+)\]", r"ledger \1", cell)


def rewrap_box(text: str, width: int = 118) -> str:
    """The `In one page` box is a blockquote: wrap it like the book's other boxes."""
    lines = text.splitlines()
    out, i = [], 0
    while i < len(lines):
        if not lines[i].startswith(">"):
            out.append(lines[i])
            i += 1
            continue
        j = i
        while j < len(lines) and lines[j].startswith(">"):
            j += 1
        body = " ".join(l[1:].strip() for l in lines[i:j])
        out += textwrap.fill(body, width=width - 2, break_long_words=False,
                              break_on_hyphens=False, initial_indent="> ", subsequent_indent="> ").splitlines()
        i = j
    return "\n".join(out).rstrip() + "\n"


def bare(cell: str) -> str:
    return cell.replace("**", "").replace("`", "").strip()


def cells(line: str) -> list[str]:
    return [c.strip() for c in line.strip().strip("|").split("|")]


def wrap(text: str, width: int = 118) -> str:
    words, line, out = text.split(), "", []
    for w in words:
        if line and len(line) + 1 + len(w) > width:
            out.append(line)
            line = w
        else:
            line = w if not line else line + " " + w
    if line:
        out.append(line)
    return "\n".join(out)


# --- A: the pin tables -----------------------------------------------------------------------

def inventory_parts() -> list[dict]:
    lines = INVENTORY.read_text().splitlines()
    try:
        start = next(i for i, l in enumerate(lines) if l.startswith("## 3."))
        end = next(i for i, l in enumerate(lines) if i > start and l.startswith("## 4."))
    except StopIteration:
        raise SystemExit("board-inventory.md: no §3/§4 boundary")
    parts, cur = [], None
    for line in lines[start + 1:end]:
        m = re.match(r"### 3\.(\d+) (.+)$", line)
        if m:
            cur = {"num": m.group(1), "title": m.group(2).strip(), "prose": [], "table": []}
            parts.append(cur)
            continue
        if cur is None:
            continue
        if line.startswith("|"):
            cur["table"].append(line)
        elif line.strip() == "":
            if cur["prose"] or cur["table"]:
                cur["prose"].append("")
        else:
            cur["prose"].append(line)
    for p in parts:
        while p["prose"] and p["prose"][0] == "":
            p["prose"].pop(0)
        while p["prose"] and p["prose"][-1] == "":
            p["prose"].pop()
        p["rows"] = sum(1 for l in p["table"]
                        if cells(l)[0] != "Pin" and not re.fullmatch(r"[-: ]+", cells(l)[0]))
    return parts


def render_A() -> str:
    parts = inventory_parts()
    rows = sum(p["rows"] for p in parts)
    with_table = sum(1 for p in parts if p["table"])
    without = [p for p in parts if not p["table"]]
    out = ["# A — Pin tables", "",
           "Which pin is which, on every part this machine has? It is a lookup: one table per part, as the board's",
           "drawings were read, with the grade of every reading beside it.", "",
           "> **In one page.** The machine has sixteen parts on its pin list and twelve of them could be read pin by",
           f"> pin — {rows} rows in all. Four could not, and their sections say why: two symbols are drawn on rotated",
           "> blocks that were never extracted, one part's two halves could not be told apart, and the 555's numbers",
           "> are incomplete. Every row carries the tag the reading earned — `V` read off the symbol and confirmed,",
           "> `V*` a standard part's pinout confirmed against the sheet, `U` unverified — so a pin number here is",
           "> never surer than its tag says. The reading itself, the sheets and the residue are",
           "> `design/board-inventory.md` §3 and §6; this appendix is that table, nothing added.", ""]
    out += ["## 1. What a pin table here is, and what its tags mean", "",
            wrap("A row is a **device pin**, not a net: `Uxxx.PIN` is the designator on the board and the number on "
                 "the part, and the signal, its direction and its active level are properties of the device — the "
                 "net it lands on is a different question, and §4 of the inventory answers that one. The format is "
                 "the inventory's own, and so are the three tags: `V` is a pin read off the symbol and confirmed "
                 "(by count, by the datasheet's pinout, or by the owner's eyes on a crop); `V*` is a standard part "
                 "whose pinout the extracted rows confirm against the sheet; `U` is unverified — the number is "
                 "there, or the signal is, but one of the two was not read cleanly. A pin whose number could not be "
                 "separated from its neighbour's is listed without a number and tagged `U`, and an unnumbered row "
                 "is a gap rather than a claim."), "",
            wrap(f"A row is never the whole story of a part: the sections carry the inventory's own note (which "
                 f"sheet, what resolved, what did not), because a table read without its caveat is a table that "
                 f"claims more than the reading does. Four parts have no table at all — {', '.join(p['title'].split(' — ')[0] for p in without)} — "
                 f"and their sections keep the sentence that says why."), "",
            "*Sources: `design/board-inventory.md` §1.5 (what \"verified\" means, and the tag); §3's own format "
            "line; §6 (the reading's open questions).*", ""]
    for i, p in enumerate(parts, start=2):
        out.append(f"## {i}. {p['title']}")
        out.append("")
        if p["prose"]:
            out.append(wrap(" ".join(x.strip() for x in p["prose"] if x.strip())))
            out.append("")
        else:
            out.append("No table: the part's pins were not extracted, and the inventory's section says why.")
            out.append("")
        for line in p["table"]:
            out.append(line)
        out.append("")
        out.append(f"*Sources: `design/board-inventory.md` §3.{p['num']} — the reading, its tag and its caveat.*")
        out.append("")
    out += ["## Where this comes from", "",
            "1. `design/board-inventory.md` §3.1–§3.16 — the pin list this appendix renders, unchanged.",
            "2. `design/board-inventory.md` §1.5 — what a tag means and how a pin was read.",
            "3. `design/board-inventory.md` §2.1–§2.3 — the designators, house numbers and packages the headings use.",
            "4. `design/board-inventory.md` §6 — the readings still owed, and the crop each one needs.", ""]
    return rewrap_box("\n".join(out).rstrip() + "\n")


# --- B: the unknowns -------------------------------------------------------------------------

def register_rows() -> list[dict]:
    lines = REGISTER.read_text().splitlines()
    section, rows = "", []
    for line in lines:
        head = re.match(r"^## (\d+)\.", line)
        if head:
            section = head.group(1)
            continue
        if section in ("1", "2", "3", "4", "5", "6", "7", "8") and line.lstrip().startswith("|"):
            c = cells(line)
            if len(c) < 3:
                continue
            rid = bare(c[0])
            if not re.fullmatch(r"[A-Z]\d+", rid):
                continue
            state = next((w for w in STATE_WORDS if w in bare(c[2]).lower()), "")
            rows.append({"id": rid, "section": section, "state": state,
                         "question": ledger_ids(c[1]), "known": ledger_ids(c[-1])})
    return rows


def open_ids() -> list[str]:
    """§10's closing list is the open set, spans expanded — the register's own rule."""
    lines = REGISTER.read_text().splitlines()
    try:
        start = next(i for i, l in enumerate(lines) if l.startswith("## 10."))
    except StopIteration:
        raise SystemExit("register: no §10")
    out, section = [], ""
    for line in lines[start:]:
        if line.startswith("## ") and not line.startswith("## 10."):
            break
        if not line.lstrip().startswith("|"):
            continue
        first = bare(cells(line)[0])
        span = re.fullmatch(r"([A-Z])(\d+)\u2013([A-Z])(\d+)", first)
        if span:
            out += [f"{span.group(1)}{n}" for n in range(int(span.group(2)), int(span.group(4)) + 1)]
        elif re.fullmatch(r"[A-Z]\d+", first):
            out.append(first)
    return out


def render_B() -> str:
    rows = register_rows()
    opened = open_ids()
    by_id = {r["id"]: r for r in rows}
    missing = [i for i in opened if i not in by_id]
    if missing:
        raise SystemExit(f"register: open rows with no row in §§1-8: {missing}")
    open_rows = [by_id[i] for i in opened]
    unmeasurable = [r for r in rows if r["state"] == "unmeasurable"]
    tasks = [r for r in rows if r["state"] in TASK_STATES]
    settled = [r for r in rows if r["state"] not in TASK_STATES and r["state"] != "unmeasurable"
               and r["id"] not in opened]
    n_open, n_un, n_task = len(open_rows), len(unmeasurable), len(tasks)
    read = [r["id"] for r in tasks if r["state"] == "read"]
    ours = [r["id"] for r in tasks if r["state"] == "ours"]
    derived = [r["id"] for r in tasks if r["state"] == "derived"]
    out = ["# B — The unknowns", "",
           "Which questions about this machine can nobody in this repository answer — and what would settle each?",
           "",
           "> **In one page.** The register holds "
           f"**{len(rows)}** questions and **{n_open + n_un + n_task}** of them are not settled: **{n_open}** that "
           f"nobody has published and no drawing decides, **{n_un}** that would need a decapped die, and **{n_task}** "
           f"that are tasks with a route already known ({len(read)} readings, {len(ours)} tests in this tree, "
           f"{len(derived)} value the record's arithmetic already gives). Each row here is the register's own: the "
           "question, what settles it, and what is already known — no model commentary, because that is 4.7's job, "
           "and no state word in a column, because the state is the section's. The evidence, the adjudication and "
           "the dated corrections stay in `design/emulator-limitations.md`, which every section's source line "
           "names.", ""]
    out += ["## 1. What this appendix is, and how it differs from 4.7", "",
            wrap(f"This is the register's non-settled rows, in the register's part order, in the register's own "
                 f"columns — the question, what settles it, what the record already gives. It exists so that a "
                 f"reader can look up \"is this known?\" without opening Part 4, and so that the answer is the same "
                 f"one the register gives: the rows are copied, not summarised, and a check compares this appendix "
                 f"to the register in both directions. Part 4.7 is the same questions read the other way: what an "
                 f"open row costs the model, and how a row lands. A row that is settled in the register leaves this "
                 f"appendix in the same commit — it is not printed here as a question. A row that quotes a ledger "
                 f"id says `ledger 48`: this appendix cites by path, and Appendix D's §2 is the table those ids "
                 f"point at."), "",
            "*Sources: `design/emulator-limitations.md` §\"How to read an entry\" (the states and what each "
            "obliges); `book/part-4/4.7-what-we-do-not-know.md` §1 (the split between the two vocabularies); "
            "`scripts/check-book-sources.py` check 7.*", ""]
    out += ["## 2. The open rows", "",
            wrap(f"**{n_open}** rows. None of them can be closed by work in this repository: each needs a board, a "
                 f"scope, a modified machine or a program the machine runs. The state words in this section are the "
                 f"register's: `open` means nobody has published it and no drawing decides it, and a row whose "
                 f"route is a reading rather than a scope says so in its own text."), ""]
    for letter, title in GROUPS:
        group = [r for r in open_rows if r["id"].startswith(letter)]
        if not group:
            continue
        ids = ", ".join(r["id"] for r in group)
        out += [f"### {title} ({ids})", "",
                "| row | question | what settles it, and what is already known |", "|---|---|---|"]
        for r in group:
            out.append(f"| {r['id']} | {r['question']} | {r['known']} |")
        out.append("")
    out += ["*Sources: `design/emulator-limitations.md` §§1–8 for each row's text; §10 for the list that decides "
            "which rows are `open`.*", ""]
    out += ["## 3. Why eight of them need a die", "",
            wrap("A row is `unmeasurable` when the only instrument that would answer it is a microscope on the "
                 "silicon: the mask revision a shipped part carries, a pad's existence under a symbol that omits "
                 "it, a table inside a ROM inside a package. No STE custom has been decapped, and the 68000's test "
                 "mode — whose stimulus a tester drives — is the one case where the route is a tester rather than a "
                 "decap. These rows are recorded, not chased: an answer would edit a value, not a decision, and the "
                 "book's job is to say which questions are of that kind."), "",
            "*Sources: `design/emulator-limitations.md` §\"How to read an entry\" (`unmeasurable`), and the "
            "`unmeasurable` rows of §§1–8.*", ""]
    out += ["## 4. The unmeasurable rows", "",
            f"**{n_un}** rows.", "",
            "| row | question | what settles it, and what is already known |", "|---|---|---|"]
    for r in unmeasurable:
        out.append(f"| {r['id']} | {r['question']} | {r['known']} |")
    out += ["", "*Sources: `design/emulator-limitations.md` §§1–8.*", ""]
    out += ["## 5. The rows that are tasks, not unknowns", "",
            f"**{n_task}** rows: {len(read)} readings from a drawing (a 600 dpi crop and the owner's eyes), "
            f"{len(ours)} tests in this tree, {len(derived)} value the record's arithmetic already gives. A task is "
            "not a doubt: the route is known, and the row says what the route is.", "",
            "| row | question | what settles it, and what is already known |", "|---|---|---|"]
    for r in tasks:
        out.append(f"| {r['id']} | {r['question']} | {r['known']} |")
    out += ["", "*Sources: `design/emulator-limitations.md` §§1–8 (the `read`, `ours` and `derived` rows).*", ""]
    out += ["## 6. How a row leaves this appendix", "",
            wrap("A row is settled in the register first — a measurement, a publisher, a crop, a test — and the "
                 "appendix follows: the row moves out of this file and stays in the register with its new state and "
                 "the evidence beside it. The check that compares this appendix to the register fails on a missing "
                 "row, an extra row, a row in the wrong section, and a settled row printed as a question, so the "
                 "copy cannot drift between the two files. What a settled row leaves behind is a value the part's "
                 "chapter prints, and a line in `design/emulator-limitations.md` saying what closed it."), "",
            "*Sources: `scripts/check-book-sources.py` check 7 (the two-directional comparison); "
            "`design/emulator-limitations.md` §10's closing paragraph.*", ""]
    out += ["## Where this comes from", "",
            "1. `design/emulator-limitations.md` — the register: every row's text, state and evidence.",
            "2. `design/emulator-limitations.md` §10 — the closing list that decides the `open` set.",
            "3. `book/part-4/4.7-what-we-do-not-know.md` — the same questions, read as the model's cost.",
            "",
            f"*{len(rows)} rows in the register; {n_open + n_un + n_task} printed here; {len(settled)} settled rows "
            f"stayed in the register.*", ""]
    return rewrap_box("\n".join(out).rstrip() + "\n")


# --- D: the sources --------------------------------------------------------------------------

def book_chapters() -> list[Path]:
    return sorted(p for p in BOOK.glob("part-*/*.md") if p.name[0].isdigit())


def render_D() -> str:
    ledger = json.loads(LEDGER.read_text())
    sources = sorted(ledger["sources"], key=lambda s: s["id"])
    cited: dict[str, set[str]] = {}
    for ch in book_chapters():
        cid = ch.name.split("-")[0]
        for path in EXT.findall(ch.read_text()):
            if path.startswith("book/") or not path.startswith(PREFIXES):
                continue
            cited.setdefault(path, set()).add(cid)
    def first_heading(path: Path) -> str:
        try:
            for line in path.read_text(errors="ignore").splitlines():
                if line.startswith("# "):
                    return line[2:].strip()
        except OSError:
            pass
        return "—"
    out = ["# D — Sources", "",
           "Where did any claim in this book come from — and what does a citation's number mean?",
           "",
           f"> **In one page.** Two kinds of source stand behind the book. The first is outside the repository: "
           f"**{len(sources)}** of them, one number each, stable for the whole campaign — a study's number 47 is this "
           f"appendix's row 47, and the number never changes when a chapter is added. The second is the repository's "
           f"own: **{len(cited)}** files under `research/`, `design/`, `docs/`, `scripts/`, `tests/` and "
           f"`atari-st-hardware/`, each listed with the chapters that name it, so a reader can go from a chapter to "
           f"the file its claim was made from. What is not listed is deliberate: the vendors' manuals, the vendored "
           f"emulators and the two external TOS trees are documents a chapter opens at a sheet or a line, not "
           f"sources with a number.", ""]
    out += ["## 1. How to read a citation", "",
            wrap("The book cites in one of two ways, and never both in one section. By path: a `*Sources:*` line "
                 "names a repository file and its section, and §3 below is the index of those paths. By number: "
                 "`[n]` is row `n` of §2, an external work — a vendor manual, a recovered design archive, a forum "
                 "measurement, a paper. The numbering is the campaign's and is shared with the studies in "
                 "`research/`, which is why an id quoted in a study resolves here: one URL, one id, for every "
                 "document the project has read. The ledger itself is `research/ledger.json` — the snapshot this "
                 "appendix renders, kept in the repository so that the book's citations do not depend on a file "
                 "outside it."), "",
            "*Sources: `docs/handoffs/silicon-research-per-chip.md` §1 (the ledger's one-id-per-URL rule); "
            "`research/README.md` §3 (the studies and the chapters they feed); `research/ledger.json`.*", ""]
    out += ["## 2. The ledger", "",
            f"**{len(sources)}** ids, in number order. A study's `[n]` is the row with id `n`.", "",
            "| id | source | url |", "|---|---|---|"]
    for s in sources:
        out.append(f"| {s['id']} | {s['title']} | {s['url']} |")
    out += ["", "*Sources: `research/ledger.json` (version " + str(ledger.get("version", 1)) + ") — rendered, not "
            "retyped; the studies quote the same ids in their `## Sources` blocks.*", ""]
    out += ["## 3. The repository's own sources", "",
            f"**{len(cited)}** files, each with the chapters that name it. A study's own title is in "
            "`research/README.md`; this table answers the other direction, from a chapter to what it read.", "",
            "| path | what it is | the chapters that cite it |", "|---|---|---|"]
    for path in sorted(cited):
        what = first_heading(ROOT / path) if path.endswith(".md") else "—"
        out.append(f"| `{path}` | {what} | {', '.join(sorted(cited[path]))} |")
    out += ["", "*Sources: the `*Sources:*` lines of the 34 chapters, and the chapters' `Where this comes from` "
            "lists; the chapter ids are the files' own numbers.*", ""]
    out += ["## 4. What is not listed, and why", "",
            wrap("The vendored trees (`hatari/`, `neost/`, `steemsse-V4.2.0_R10/`) are checked in as documentation "
                 "archives, and a chapter cites them at a file and a line — they are witnesses, not works with an "
                 "id. The vendors' manuals and the service manuals stay in `atari-st-hardware/docs/downloads/` and "
                 "are cited at a sheet, because a reprint of a manual is not a source. The two TOS trees "
                 "(`th-otto/tos1x` at its pinned commit, and EmuTOS) are external and cited by `file:line` and "
                 "`src/…:line`; the gate lists them and does not resolve them. Each of these has its own rule "
                 "stated in the chapter that first needs it, and none of them is a URL the campaign's ledger "
                 "tracks."), "",
            "*Sources: `book/README.md` §\"How this book is sourced\"; `docs/adr/0010-tos-image-provisioning.md` "
            "(the pinned TOS); `docs/handoffs/documentation-phase.md` §5 (the provenance rule).*", ""]
    out += ["## Where this comes from", "",
            f"1. `research/ledger.json` — the campaign's ledger, {len(sources)} entries; the working copy is shared "
            "across the project's devices and this file is its snapshot.",
            "2. The `*Sources:*` line of every chapter — the path citations §3 indexes.",
            "3. `docs/handoffs/silicon-research-per-chip.md` §1 — the ledger's id rule.",
            "4. `book/README.md` — the sourcing rules a chapter obeys.", ""]
    return rewrap_box("\n".join(out).rstrip() + "\n")


RENDERERS = {"A-pin-tables.md": render_A, "B-the-unknowns.md": render_B, "D-sources.md": render_D}


def main() -> int:
    check = "--check" in sys.argv
    stale = []
    for name, fn in RENDERERS.items():
        body = fn()
        target = OUT / name
        if check:
            have = target.read_text() if target.exists() else ""
            if have != body:
                stale.append(str(target.relative_to(ROOT)))
        else:
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_text(body)
            print(f"wrote {target.relative_to(ROOT)} ({len(body.splitlines())} lines)")
    if check:
        if stale:
            print("stale: " + ", ".join(stale) + " — run book/tools/render-appendices.py")
            return 1
        print("appendices current: " + ", ".join(RENDERERS))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
