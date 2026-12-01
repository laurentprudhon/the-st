#!/usr/bin/env python3
"""The book's gate: seven checks over a chapter file.

    scripts/check-book-sources.py book/part-2/2.2-the-chips.md
    scripts/check-book-sources.py --all
    scripts/check-book-sources.py --root scripts/tests/fixtures --no-manifest FIXTURE...

Checks
  1 structure   the template's shape, in order
  2 provenance  every numbered section carries a `*Sources: …*` line  (owner's rule: per section)
  3 paths       every repository path a chapter cites exists
  4 citations   every [n] resolves to the chapter's own numbered source list, and no entry is uncited
  5 manifest    the file is in book/manifest.json, with the id and the status it claims
  6 model-table every `part|claim | state | code | register row | declared` table: the four states,
                the file the `code` cell names, the row ids the register actually carries
  7 register-copy Part 4.7's `row` tables against `design/emulator-limitations.md`: every non-settled
                row printed once, in the table its state names, and no settled row printed
  8 appendix-render A, B and D equal what `book/tools/render-appendices.py` renders from the tree
  9 reserved-word  **a warning, never a failure**: a paragraph using `measured`, `exactly`, `always`,
                `never` or "the hardware does" in a section whose `*Sources:*` names no ledger id and no
                `research/` path — the paragraphs the brief §5.2.4 wants a second reader to meet first

Citations are numbered **per chapter**, in `## Where this comes from`: a reader can follow any
chapter without another file open. Paths in the `tos1x` tree and in EmuTOS are external and are
listed, not resolved — the chapter names their pinned commit instead.
"""
from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent

# Not ours to resolve: the trees the book cites but does not carry.
EXTERNAL = ("bios/", "bdos/", "vdi/", "aes/", "common/", "desk/", "system/", "glue/",
            "listings/", "src/", "include/", "lib/", "tools/", "toslib/")
# Ours: a citation of one of these must point at a file.
INTERNAL = ("research/", "design/", "docs/", "book/", "scripts/", "tests/", "atari-st-",
            "roms/", "steemsse", "hatari", "emutos", "vendor/", "figures/")

SOURCES_LINE = re.compile(r"^\*Sources: .+\*$")
NUMBERED = re.compile(r"^## (\d+)\. ")
CITE = re.compile(r"\[(\d+)\]")
PATHISH = re.compile(r"`([A-Za-z0-9_][A-Za-z0-9_./-]*\.[A-Za-z0-9]+(?::\d+(?:-\d+)?)?)`")
IMAGE = re.compile(r"\]\(([^)\s]+\.(?:png|svg|jpe?g))\)")


class Chapter:
    def __init__(self, path: Path):
        self.path = path
        self.lines = path.read_text().splitlines()

    def sections(self):
        """[(line_no, heading, body_lines)] for every `## n. <title>`."""
        out, cur = [], None
        for i, line in enumerate(self.lines, 1):
            if NUMBERED.match(line):
                if cur:
                    out.append(cur)
                cur = [i, line, []]
            elif line.startswith("## "):
                if cur:
                    out.append(cur)
                    cur = None
            elif cur is not None:
                cur[2].append((i, line))
        if cur:
            out.append(cur)
        return out

    def source_list(self):
        """{n: text} from `## Where this comes from`, or None if the heading is missing."""
        try:
            start = next(i for i, l in enumerate(self.lines)
                         if l.strip() == "## Where this comes from")
        except StopIteration:
            return None
        items, cur = {}, None
        for line in self.lines[start + 1:]:
            m = re.match(r"^(\d+)\.\s+(.*)$", line)
            if m:
                cur = int(m.group(1))
                items[cur] = m.group(2)
            elif cur and line.strip():
                items[cur] += " " + line.strip()
        return items


def check_structure(ch: Chapter) -> list[str]:
    out = []
    if not ch.lines or not ch.lines[0].startswith("# "):
        out.append("structure: the file does not open with a `# ` title")
    if "> **In one page.**" not in "\n".join(ch.lines):
        out.append("structure: no `> **In one page.**` box")
    if not ch.sections():
        out.append("structure: no `## n.` numbered section")
    heads = [i for i, l in enumerate(ch.lines) if l.startswith("## ")]
    if not heads:
        out.append("structure: no `## ` heading at all")
    elif not ch.lines[heads[-1]].strip() == "## Where this comes from":
        out.append("structure: the last `## ` heading must be `## Where this comes from`")
    return out


def _has_sources(body: list[tuple[int, str]]) -> bool:
    """A `*Sources:` block, single-line or wrapped: it must open and close with its italics."""
    for idx, (_, line) in enumerate(body):
        if line.strip().startswith("*Sources:"):
            if line.strip().endswith("*") and len(line.strip()) > len("*Sources: *"):
                return True
            for _, nxt in body[idx + 1: idx + 7]:
                if nxt.strip().endswith("*"):
                    return True
    return False


RESERVED = re.compile(r"\b(measured|exactly|always|never)\b|the hardware does", re.I)
SOURCES_BLOCK = re.compile(r"\*Sources:(.*?)\*", re.S)


def check_reserved(ch: Chapter) -> list[str]:
    """Check 9, a warning: a strong word standing on sources that name no study and no ledger id.

    The brief asks for it as a warning (`docs/handoffs/documentation-phase.md` §5.2.4) because it flags
    the paragraphs a second reader should meet first, not a defect: the sentence may be right and the
    section's sources may simply be the book's own arithmetic. It never enters the exit code.
    """
    out = []
    for line_no, heading, body in ch.sections():
        text = "\n".join(t for _, t in body)
        block = SOURCES_BLOCK.search(text)
        if not block:
            continue                                    # check 2 reports the missing provenance
        if "research/" in block.group(1) or re.search(r"\[\d+\]", block.group(1)):
            continue
        block_lines: list[tuple[int, str]] = []
        for at, text_line in body + [(10**9, "")]:
            if text_line.strip():
                block_lines.append((at, text_line))
                continue
            if block_lines:
                first = block_lines[0][0]
                piece = " ".join(t.strip() for _, t in block_lines)
                if (not piece.startswith(("#", "|", ">", "```", "*", "-", "![", "1.", "2.", "3."))
                        and RESERVED.search(piece)):
                    out.append(f"line {first}: {heading.strip().lstrip('# ')} — {piece[:60]}…")
            block_lines = []
    return out


def check_provenance(ch: Chapter) -> list[str]:
    out = []
    for line_no, heading, body in ch.sections():
        if not _has_sources(body):
            out.append(f"{line_no}: provenance: section `{heading.strip('# ')}` has no `*Sources: …*` line")
    return out


def check_paths(ch: Chapter) -> tuple[list[str], int]:
    out, external = [], 0
    for i, line in enumerate(ch.lines, 1):
        for raw in IMAGE.findall(line):
            if not (ch.path.parent / raw).exists() and not (ROOT / raw).exists():
                out.append(f"{i}: paths: figure `{raw}` does not exist")
        for raw in PATHISH.findall(line):
            target = re.sub(r":\d+(?:-\d+)?$", "", raw)
            if target.startswith(EXTERNAL):
                external += 1
                continue
            if not target.startswith(INTERNAL):
                continue
            if "#" in target:
                target = target.split("#", 1)[0]
            if not ((ROOT / target).exists() or (ch.path.parent / target).exists()):
                out.append(f"{i}: paths: `{raw}` does not exist")
    return out, external


# --- the model tables (Part 4) -------------------------------------------------------------
# A table that carries `state` and one of `register row` / `declared` is a model table: its rows
# say how much of the machine the model has (see book/part-4/4.4 §1). The vocabulary is closed and
# the two reference columns are pointers, so all three are checked rather than trusted.
MODEL_STATES = ("modelled", "approximated", "stubbed", "not modelled")
DECLARED = ("\u2014", "scope", "code to follow", "by ruling", "record open")
CHIPS = ROOT / "src" / "TheST.Machine" / "Chips"
REGISTER = ROOT / "design" / "emulator-limitations.md"
ROW_ID = re.compile(r"\b([A-Z]\d+)\b")


def _cells(line: str) -> list[str]:
    return [c.strip() for c in line.strip().strip("|").split("|")]


def _bare(cell: str) -> str:
    return cell.replace("`", "").replace("*", "").strip()


def register_ids() -> set[str]:
    if not REGISTER.exists():
        return set()
    return {m.group(1) for m in (re.match(r"^\|\s*(?:\*\*)?([A-Z]\d+)(?:\*\*)?\s*\|", line)
                                 for line in REGISTER.read_text().splitlines()) if m}


def check_model_table(ch: Chapter) -> list[str]:
    """State, code and register row, on every row of every model table a chapter carries.

    The state's vocabulary is the four words Part 4.4 §1 defines; a `code` cell names a file in
    `src/TheST.Machine/Chips/` by bare name or a repository path; a `register row` cell names ids
    that `design/emulator-limitations.md` actually carries. A `—` in either pointer column is
    allowed: it says the gap is the code's, not the record's.
    """
    out: list[str] = []
    ids = register_ids()
    lines = ch.lines
    i = 0
    while i < len(lines) - 1:
        if not lines[i].lstrip().startswith("|") or not lines[i + 1].lstrip().startswith("|"):
            i += 1
            continue
        header = [_bare(c).lower() for c in _cells(lines[i])]
        if "state" not in header or not ({"register row", "declared"} & set(header)):
            i += 1
            continue
        col = {name: header.index(name) for name in ("state", "code", "register row", "declared")
               if name in header}
        j = i + 2
        while j < len(lines) and lines[j].lstrip().startswith("|"):
            cells = _cells(lines[j])
            where = f"{j + 1}: model-table"
            if len(cells) != len(header):
                out.append(f"{where}: {len(cells)} cells against {len(header)} columns")
                j += 1
                continue
            state = _bare(cells[col["state"]]).lower()
            if not state.startswith(MODEL_STATES):
                out.append(f"{where}: `{_bare(cells[col['state']])}` is not one of "
                           f"modelled / approximated / stubbed / not modelled")
            if "declared" in col:
                said = _bare(cells[col["declared"]]).lower()
                if not said.startswith(DECLARED):
                    out.append(f"{where}: declared `{_bare(cells[col['declared']])}` is not one of "
                               f"— / scope / code to follow / by ruling / record open")
            if "code" in col and _bare(cells[col["code"]]) != "\u2014":
                token = re.search(r"`([^`]+)`", cells[col["code"]])
                if not token:
                    out.append(f"{where}: the code cell names no file")
                else:
                    name = token.group(1)
                    target = ROOT / name if "/" in name else CHIPS / name
                    if not target.exists():
                        out.append(f"{where}: code `{name}` does not exist")
            if "register row" in col and _bare(cells[col["register row"]]) != "\u2014":
                for row in ROW_ID.findall(cells[col["register row"]]):
                    if row not in ids:
                        out.append(f"{where}: register row `{row}` is not in "
                                   f"design/emulator-limitations.md")
            j += 1
        i = j
    return out


# --- the register's copy (Part 4.7) ---------------------------------------------------------
# 4.7 restates `design/emulator-limitations.md`, and the register is the source: the chapter's three
# tables must carry exactly the register's non-settled rows, each in the table its state names. The
# check is header-triggered (a table whose first column is `row`, in a chapter that cites the
# register), so Appendix B is covered by writing its tables the same way.
STATE_WORDS = ("unmeasurable", "measured-elsewhere", "derived", "documented", "closed", "settled",
               "open", "read", "ours")
TASK_STATES = ("read", "ours", "derived")
COPY_SECTIONS = (("open", re.compile(r"^## 2\.")),
                 ("unmeasurable", re.compile(r"^## 4\.")),
                 ("task", re.compile(r"^## 5\.")))


def _row_state(cell: str) -> str:
    """The first state word a register cell carries, once its markup is stripped."""
    bare = _bare(cell).lower()
    found = [(bare.find(w), w) for w in STATE_WORDS if w in bare]
    return min(found)[1] if found else ""


def register_states() -> dict[str, str]:
    """{id: state} over the register's sections, with §10's closing list deciding what is `open`."""
    if not REGISTER.exists():
        return {}
    states: dict[str, str] = {}
    section = ""
    for line in REGISTER.read_text().splitlines():
        head = re.match(r"^## (\d+)\.", line)
        if head:
            section = head.group(1)
            continue
        if section == "10" and line.lstrip().startswith("|"):
            first = _bare(_cells(line)[0])
            span = re.fullmatch(r"([A-Z])(\d+)\u2013([A-Z])(\d+)", first)
            if span:
                for n in range(int(span.group(2)), int(span.group(4)) + 1):
                    states[f"{span.group(1)}{n}"] = "open"
            elif re.fullmatch(r"[A-Z]\d+", first):
                states[first] = "open"
            continue
        if section in ("1", "2", "3", "4", "5", "6", "7", "8") and line.lstrip().startswith("|"):
            cells = _cells(line)
            if len(cells) >= 3 and re.fullmatch(r"[A-Z]\d+", _bare(cells[0])):
                states.setdefault(_bare(cells[0]), _row_state(cells[2]))
    return states


def _section_tables(body: list[tuple[int, str]]) -> set[str]:
    """Every row id a section's tables print."""
    ids: set[str] = set()
    for _, line in body:
        if not line.lstrip().startswith("|"):
            continue
        first = _bare(_cells(line)[0])
        if re.fullmatch(r"[A-Z]\d+", first):
            ids.add(first)
    return ids


def check_register_copy(ch: Chapter) -> list[str]:
    """4.7's tables against the register: nothing missing, nothing extra, nothing in the wrong table.

    The register is the source (`design/emulator-limitations.md`), and this chapter is its copy for a
    reader. A row that a later session settles moves in the register first; this check then reports
    the chapter's copy as stale until the table it sits in changes, which is the whole point of
    checking rather than trusting the prose.
    """
    text = "\n".join(ch.lines)
    if "design/emulator-limitations.md" not in text:
        return []
    expected = register_states()
    if not expected:
        return ["register-copy: design/emulator-limitations.md is missing"]
    # A register copy is a chapter with a `row` table that holds the register's own ids. A timing
    # figure's `row` column (3.3's) holds drawing row numbers and must not be mistaken for one.
    copy = False
    for i, line in enumerate(ch.lines):
        if not line.lstrip().startswith("|") or _bare(_cells(line)[0]).lower() != "row":
            continue
        for nxt in ch.lines[i + 2:i + 12]:
            if not nxt.lstrip().startswith("|"):
                break
            if _bare(_cells(nxt)[0]) in expected:
                copy = True
    if not copy:
        return []
    open_rows = {i for i, s in expected.items() if s == "open"}
    unmeasurable = {i for i, s in expected.items() if s == "unmeasurable"}
    tasks = {i for i, s in expected.items() if s in TASK_STATES}

    out: list[str] = []
    printed: set[str] = set()
    for want, pattern in COPY_SECTIONS:
        bodies = [b for _, head, b in ch.sections() if pattern.match(head)]
        if not bodies:
            out.append(f"register-copy: no section matching {pattern.pattern} — the copy is incomplete")
            continue
        got = _section_tables(bodies[0])
        printed |= got
        target = {"open": open_rows, "unmeasurable": unmeasurable, "task": tasks}[want]
        for missing in sorted(target - got, key=lambda r: (r[0], int(r[1:]))):
            out.append(f"register-copy: row `{missing}` is {want} in the register and not in this section")
        for extra in sorted(got - target, key=lambda r: (r[0], int(r[1:]))):
            out.append(f"register-copy: row `{extra}` is not {want} in the register")
    for stray in sorted(printed - open_rows - unmeasurable - tasks,
                        key=lambda r: (r[0], int(r[1:]))):
        out.append(f"register-copy: row `{stray}` is settled in the register and must not be printed as a question")
    return out


# --- the appendices that are generated -------------------------------------------------------
# A, B and D are rendered from the repository's own records by book/tools/render-appendices.py.
# The check is the file against a fresh render, so a hand edit or a moved source cannot pass
# silently — and C, which is written prose, is not in this table.
APPENDIX_RENDER = {"A-pin-tables.md": "A", "B-the-unknowns.md": "B", "D-sources.md": "D"}


def _renderer():
    import importlib.util
    path = ROOT / "book" / "tools" / "render-appendices.py"
    spec = importlib.util.spec_from_file_location("render_appendices", path)
    assert spec is not None and spec.loader is not None, path
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


GLOSSARY = ROOT / "GLOSSARY.md"


def check_appendix_glossary(ch: Chapter) -> list[str]:
    """C is written prose, not a copy: its entries are checked for shape, and its retired synonyms are the project's.

    GLOSSARY.md is a different document (the design sessions' vocabulary), so the only mechanical link is the
    `_Avoid_` list of a term the two share — the book must not un-retire a synonym.
    """
    if "_Avoid_:" not in "\n".join(ch.lines):
        return []  # the glossary's own shape: an entry carries a retired-synonym line
    out = []
    entries, order, cur = {}, [], None
    for line in ch.lines:
        m = re.match(r"^### (.+)$", line)
        if m:
            cur = m.group(1).strip()
            if cur in entries:
                out.append(f"glossary: `{cur}` is defined twice")
            entries.setdefault(cur, {"avoid": None})
            order.append(cur)
            continue
        m = re.match(r"^_Avoid_:\s*(.*)$", line.strip())
        if m and cur:
            entries[cur]["avoid"] = m.group(1)
    if not order:
        out.append("glossary: no `### ` entries")
    for term in order:
        if entries[term]["avoid"] is None:
            out.append(f"glossary: `{term}` has no `_Avoid_:` line")

    def norm(text: str) -> set[str]:
        return {w.strip().rstrip(".").lower() for w in text.split(",") if w.strip() and w.strip() != "—"}

    project: dict[str, str] = {}
    if GLOSSARY.exists():
        term = None
        for line in GLOSSARY.read_text().splitlines():
            m = re.match(r"^### (.+)$", line)
            if m:
                term = m.group(1).strip()
                continue
            m = re.match(r"^_Avoid_:\s*(.*)$", line.strip())
            if m and term:
                project[term] = m.group(1)
    for term in order:
        if term in project and entries[term]["avoid"] is not None:
            if norm(entries[term]["avoid"]) != norm(project[term]):
                out.append(f"glossary: `{term}` must keep GLOSSARY.md's `_Avoid_` list ({project[term]})")
    return out


def check_appendix_render(ch: Chapter) -> list[str]:
    """A generated appendix must equal what the generator renders from the tree."""
    name = ch.path.name
    kind = APPENDIX_RENDER.get(name)
    if kind is None:
        return []
    try:
        mod = _renderer()
        want = {"A": mod.render_A, "B": mod.render_B, "D": mod.render_D}[kind]()
    except Exception as exc:  # a missing source is the chapter's problem, not the run's
        return [f"appendix-render: could not render `{name}` ({type(exc).__name__}: {exc})"]
    have = "\n".join(ch.lines) + "\n"
    if have == want:
        return []
    a, b = have.splitlines(), want.splitlines()
    first = next((k for k in range(min(len(a), len(b))) if a[k] != b[k]), min(len(a), len(b)))
    return [f"appendix-render: `{name}` differs from the generator at line {first + 1}; "
            f"run book/tools/render-appendices.py"]


def check_citations(ch: Chapter) -> list[str]:
    """A chapter cites either by number or by path.

    Numbered: every [n] resolves to an entry, and every entry is cited — no decoration.
    By path: the numbered list is a bibliography, and the only requirements are that it exists and
    that its paths resolve (check_paths does that). Both forms are allowed by the brief; a chapter
    must not half-use the first.
    """
    out = []
    items = ch.source_list()
    if items is None:
        return out
    body_end = next((i for i, l in enumerate(ch.lines)
                     if l.strip() == "## Where this comes from"), len(ch.lines))
    cited = set()
    for n in CITE.findall("\n".join(ch.lines[:body_end])):
        cited.add(int(n))
    if not cited:
        if not items:
            out.append("citations: `Where this comes from` lists nothing")
        return out
    for n in sorted(cited):
        if n not in items:
            out.append(f"citations: [{n}] is not in `Where this comes from`")
    for n in sorted(items):
        if n not in cited:
            out.append(f"citations: entry [{n}] is never cited in the text")
    return out


def check_manifest(ch: Chapter, root: Path) -> list[str]:
    manifest_path = root / "manifest.json"
    if not manifest_path.exists():
        return []
    manifest = json.loads(manifest_path.read_text())
    rel = ch.path.relative_to(root).as_posix()
    entries = {c["file"]: c for p in manifest["parts"] for c in p["chapters"]}
    entries.update({a["file"]: a for a in manifest["appendices"]})
    if rel not in entries:
        return [f"manifest: `{rel}` is not in book/manifest.json"]
    e = entries[rel]
    if e["status"] != "written":
        return [f"manifest: `{rel}` is marked `{e['status']}` but the file exists"]
    return []


def check_figure_manifests(root: Path) -> list[str]:
    """A figure's provenance entry and its file must agree, in both directions.

    The manifest is what makes a picture traceable; an entry with no file, or an image with no entry, is
    the drift this check exists to catch — a deleted photograph leaves a licence record that claims the
    book still carries it.

    Every `*/figures/` directory is checked, **not only those that happen to carry a manifest**: a part
    that gains an image and no `MANIFEST.json` was the one case that used to pass in silence.
    """
    out = []
    for figs in sorted(p for p in root.glob("*/figures") if p.is_dir()):
        manifest_path = figs / "MANIFEST.json"
        # a placeholder stands in for a capture that is only a request, and requests are their own record
        reqs = figs / "REQUESTS.json"
        pending = {Path(r["file"]).name for r in json.loads(reqs.read_text())} if reqs.exists() else set()
        listed = set()
        entries = json.loads(manifest_path.read_text()) if manifest_path.exists() else []
        for e in entries:
            listed.add(e["file"])
            if not (figs / e["file"]).exists():
                out.append(f"figures: `{e['file']}` is in {manifest_path.relative_to(root)} but the file is missing")
        for image in sorted(figs.iterdir()):
            if image.suffix.lower() not in (".jpg", ".jpeg", ".png", ".svg"):
                continue
            if image.name not in listed and image.name not in pending:
                where = (manifest_path.relative_to(root) if manifest_path.exists()
                         else f"{figs.relative_to(root)}/MANIFEST.json, which does not exist")
                out.append(f"figures: `{image.name}` has no provenance entry in {where}")
    return out


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("paths", nargs="*")
    ap.add_argument("--root", default=str(ROOT / "book"))
    ap.add_argument("--all", action="store_true")
    ap.add_argument("--no-manifest", action="store_true")
    a = ap.parse_args()

    root = Path(a.root).resolve()
    if a.all:
        files = sorted(p for p in root.rglob("*.md")
                       if p.name not in ("README.md", "_template.md")
                       and ".audit" not in p.parts)
    else:
        files = [Path(p).resolve() for p in a.paths]
    if not files:
        print("no files to check")
        return 2

    failed, external, warned = 0, 0, 0
    for f in files:
        ch = Chapter(f)
        problems = check_structure(ch) + check_provenance(ch)
        p, ext = check_paths(ch)
        external += ext
        problems += (p + check_citations(ch) + check_model_table(ch) + check_register_copy(ch)
                     + check_appendix_render(ch) + check_appendix_glossary(ch))
        if not a.no_manifest:
            problems += check_manifest(ch, root)
        name = f.relative_to(ROOT) if ROOT in f.parents else f
        if problems:
            failed += 1
            print(f"FAIL {name}")
            for prob in problems:
                print(f"  {prob}")
        else:
            print(f"ok   {name}")
            for warning in check_reserved(ch):
                print(f"  warn {warning}")
                warned += 1

    if not a.no_manifest:
        for problem in check_figure_manifests(root):
            failed += 1
            print(f"FAIL {problem}")

    note = f" ({external} external citations listed, not resolved)" if external else ""
    print(f"\n{len(files) - failed}/{len(files)} files pass{note}")
    if warned:
        print(f"{warned} warnings — reserved words on sources that name no study: read those paragraphs first "
              f"(brief §5.2.4; a warning never fails the gate)")
    return 1 if failed else 0


if __name__ == "__main__":
    raise SystemExit(main())