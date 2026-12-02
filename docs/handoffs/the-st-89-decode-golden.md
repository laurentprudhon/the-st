# the-st — next: `#89`, the decode's own shape and its 65 536-opcode golden

**Repo**: `/opt/data/the-st-states`, tip `3bf9720` (`dc42f96` + the `#150` handoff). The four-row bar is
green on `dc42f96`: corpus 317 500 / 317 500 both columns, folds `4b4900b8… / 721b7cae…` (desktop 1 123,
40 486.2 pops), G8 median +0.04 ms at 10.75 ms, `cpu-surface` frozen.
**Next ticket**: **`#89`** — *the decode: A1/A2/A3 as named C#, the IRD PLA bank, and a 65 536-opcode
golden*. Open, `wayfinder:task`, nothing blocks it (`#86`, `#94`, `#142` and `#150` are all done).
**This handoff is for the first slice only**: the golden. Land it before a single line of the dispatch moves.

## 1. What the ticket is

The core answers "what is this word" twice, and only one of the answers is the die's.

- `M68000.Decode.cs` (438 lines) is the **reading**: `Line` (top nibble), `TryDecode` (a hand-written
  `switch` on the line), the `Decoded` record and 78 per-family predicates named with the manual's words.
  Its own header says the predicates are *transcribed from the executor*, so a disagreement is a bug in
  this file by construction.
- `M68000.Instructions.cs` is the **executor**: `ExecuteAsync` runs three `IsScripted*` branches *before*
  its `switch (op >> 12)` (`Line0Async`, `MoveAsync`, …, `LineA` → exception 10, default → exception 11),
  and within a handler further ledger tests hand the word to a script; `M68000.Scripts.cs` carries the
  `IsScripted*` ledger (fifty-odd predicates) that says which paths are the microcode's.
- The die has three levels in front of the nanocode: **A1** (149 terms per `research/m68000-silicon-implementation.md`
  §7 — 129 keyed on opcode bits, 20 on the EA field alone, with inhibit order that decides rows like
  `$4180` NEGX.l vs CHK), **A2/A3** (after an immediate, after an EA), and the **IRD PLA bank** (§9, ~130 of
  the ~200 control lines: which register file, which size, which vector, which exception), with `IOC`
  (invalid opcode) and `PRIV` (privileged) as two named signals. None of that exists as a structure today:
  it is the decode's `if`s plus the scripts' ledger.

`#89` makes the decode the die's and retires the ledger into it. The reason it needs a safety net first:
FINDINGS row 90 — **288 of LEA's 512 words and 36 of PEA's 64** were read as executed families when the
part's table carries seven terms each (`LEA D0,A0`, `PEA (A0)+`, mode 7's data registers); that survived a
whole campaign because **no instrument can see an illegal-and-executed record** — the ticket's own words are
"#89's 65 536-opcode golden is the one that would". A total table of all 65 536 words turns the next decode
change into a `diff`, which is what `research/m68000-silicon-implementation.md` §7 does for rm68000 against
its dumped PLA.

## 2. First slice — the golden (`tests/680x0/decode-golden.txt`)

It does not exist: no file, no harness command, nothing in the tree enumerates 65 536 words. Build it as an
instrument first, with the decode and the executor untouched.

**The command** — a harness command (`decode-golden [--write] [--file PATH]`, or a mode of `cpu-tests`):
one line per word, `0x0000`–`0xFFFF`:

```
opcode  family  handler  trap
```

- **family** — `Decode.TryDecode`'s `Decoded.Family` (today's answer; the A1 entry point after the
  refactor). Every word must answer: measured on the tip, **0 of 65 536 fail** (A and F answer `Illegal`;
  the part raises 10 and 11). The distribution is the table's first fact — Move 10 752, Illegal 9 925,
  Moveq 4 096, Bcc 3 584, Or 2 944, And 2 752, Sub/Add 2 688 each, … If a word stops answering after the
  refactor, that is the finding.
- **handler** — **the path that actually claims the word**, read from the dispatch, never re-derived: the
  three `IsScripted*` early returns at the top of `ExecuteAsync` (`alu-word`, `immediate-word`,
  `quick-word`), else the `switch (op >> 12)` case (`line:0` … `line:e`, `line:a` → exception 10,
  `line:f` → exception 11), else the script a handler delegates to (`script:lea`, `script:pea`,
  `script:movem`, …). The chain runs before the instruction's first access, so a one-instruction run per
  word reaches it with the `cpu-tests` `SingleStep` seam and a minimal state; a `#if DEBUG` record of the
  branch taken (internal, so the surface freeze is untouched), read immediately after the dispatch, is the
  mechanism. `Instruments.EntryStep` is a stub (#93's) and cannot serve.
- **trap** — the *word's* static answer, never the SR's state: `IOC` = vector 4 (`Family.Illegal`),
  `PRIV` = vector 8 (`MoveToSr`, `Stop`, `Reset`, `Rte` — "requires supervisor"), `10`/`11` for the
  A/F lines, `-` otherwise. Say in the command's comment that privilege is a requirement of the encoding
  and that the machine's own check is `TryDecode` + the handler.

**The file** is generated from the **parent commit** (a `git worktree` at the tip, as the gate does), and
committed with the command that reproduces it. The same commit must show `65 536 / 65 536` on both trees —
the parent's table and the child's — before anything else moves. A disagreement between the table and
either tree is a FINDINGS line, not a "fix".

**Where the check runs**: a row in `scripts/validate.sh` (the ticket's own bar already requires
`scripts/validate.sh PASS`). Do **not** add a fifth row to `scripts/cpu-shape-check.sh`: the four rows are
the campaign's bar and a new one is the owner's word.

**Acceptance of the slice**: 65 536 lines, byte-identical parent and child; corpus both columns; `validate.sh`
PASS; folds **unmoved** (this slice changes no answer, so a moved pair is a bug, not a re-bless); G8 unchanged.

## 3. Then, in order

1. **A1** as one named hierarchy of term groups (`EnterMoveByte`, `EnterAluLongToMemory`, `EnterEaOnlyLong`…),
   the 20 EA-keyed terms kept as their own group, the PLA's inhibit order preserved where it decides
   (`0x4180`, FINDINGS row 71). The 78 public predicates stay; any aggregate is composed from them, never
   a second table (the ticket names it `FamilyOf`; it does not exist yet).
2. **A2/A3** as the two further entry points off one shared "and" plane, with `IOC` and `PRIV` as the two
   named signals they are.
3. **The IRD bank** as named switches — which register file (`RX`/`RY` data or address, `AT`, `USP`, a
   `MOVEM` list entry), which size, which vector, which exception — retiring `IsScripted*` into the decode
   one family at a time, the golden diff as the witness at every step.
4. `Instruments.Instruction`/`Family` keep composing **on read** from `IRD` and the decode (`M68000.Emulator.cs:32`);
   a string in the Release loop is a G8 cost with no owner.

## 4. Traps

1. **The ticket's Verification block is stale** — it quotes fold `4eac06dc… / 1693218a…`, desktop 602 and a
   10 ms budget. The bar is `scripts/cpu-shape-check.sh`'s: pair `4b4900b8… / 721b7cae…`, desktop 1 123,
   `G8_BUDGET=11.0`. Quote the script, not the ticket.
2. **The surface freeze** (`tools/validation-harness/SurfaceCommand.cs:72`) pins `Decode`'s family list,
   `Instruments`' members and `SingleStep`'s seam. A new public member must be added to that list **in the
   same commit** and named per ADR 0015 §1 (the manual's own word), or the interface row reds.
3. **The `--file` trap**: the corpus's file matching uses `Contains`; the golden's keys must be the
   harness's own names, never a hand-rolled mapping.
4. **The 20 EA-keyed terms** are why the decode keys on the whole word and not on the line — keep them a
   group, and keep them out of the line's `case`.
5. **The golden's columns are not equal**: family and trap come from the decode, so the **handler** column
   is the one that must come from the dispatch (the `#if DEBUG` branch record), and the first slice's job
   is to prove the three columns agree with today's machine. If all three are computed from `TryDecode`,
   the table proves only that one function is deterministic.

## 5. Reading list

`#89` and `#85`'s body (the 78 family names); `docs/adr/0015-the-core-is-the-silicon.md` §1, §1.1, §10;
`research/m68000-silicon-implementation.md` §7 (the A1 table and the 149-term count) and §9 (the IRD bank);
`design/cpu-silicon-todo.md`'s §7/§9 rows (five claims each, two aligned, three differences);
`design/cpu-silicon.md` §4 (the file map) and §6 (the bar); the skill `the-st-68000-core` §2 and §7.
