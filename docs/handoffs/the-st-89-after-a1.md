# the-st — `#89` after A1: the golden exists, the decode is a hierarchy, A2/A3 and the IRD bank are next

**Repo**: branch `89-decode-golden` at `66372ef` (based on `b5a7632`; the golden itself `168e72a`), pushed.
**Next ticket**: still **`#89`** — *the decode: A1/A2/A3 as named C#, the IRD PLA bank, and a 65 536-opcode golden*.
Two slices are in: **the golden** and **A1**. What is left is A2/A3, the IRD bank, and retiring
`IsScripted*` — in that order, per the ticket's §3.

## 1. What is in

- `tests/680x0/decode-golden.txt` — 65 536 lines, `opcode family handler trap`, tab-separated, and
  `validation-harness decode-golden [--write] [--file PATH]` (Debug only) which regenerates or diffs it.
  `scripts/validate.sh` runs the diff as a row. The row also asserts `FamilyOf == A1` on every word.
- `M68000.Claim` (`[Conditional("DEBUG")]`) → internal `Instruments.LastDispatch`, read through
  `<InternalsVisibleTo Include="validation-harness" />`: the **handler** column is the path the dispatch
  actually took (`alu-word`, `line:4`, `script:lea`), never re-derived from `TryDecode`.
- `Decode.A1(opcode)` — one `Enter…` per term group, the `$4` block in the PLA's inhibit order, LEA/PEA
  (the 20 EA-keyed terms) kept out of the line's `case`.
- `Decode.FamilyOf(opcode)` — the aggregate, composed from the 78 predicates.

Both slices moved **nothing**: golden byte-identical, corpus 317 500/317 500 both columns, folds
`4b4900b8… / 721b7cae…` (desktop 1 123, 40 486.2 pops), `cpu-surface` 0 divergences. G8 A/B on the A1
restructure: median **−0.23 ms** (parent 12.30/13.12/11.49 vs child 12.07/11.90/11.53 at n 799) — the
nested `switch` is free.

## 2. The bar for every further step

`decode-golden` **byte-identical** (65 536 / 65 536, 0 differing lines) for any change that does not
move the dispatch. A family that changes is a FINDINGS line, not a "fix". The **handler** column moves
only when the dispatch itself moves (A2/A3 and the IRD bank do move it) — that is a re-bless the owner
words, with the diff in hand, not something a session grants itself.

## 3. Next, in order

1. **A2/A3** — the entry points after an immediate and after an effective address, off **one shared
   AND plane** that also raises `IOC` (invalid opcode) and `PRIV` (privileged). Today the scripts call
   each other's blocks directly; the ticket's shape is two further entry points on that plane.
2. **The IRD bank** — one named switch per decision the nanocode does not carry: which register file
   (`RX`/`RY` data or address, `AT`, `USP`, a `MOVEM` list entry), which size, which vector, which
   exception. Retire `IsScripted*` into the decode **one family at a time**, the golden diff at each
   step; a handler column that changes is the finding to show, not to hide.
3. `Instruments.Instruction`/`Family` keep composing **on read** from `IRD` and the decode
   (`M68000.Emulator.cs:32`); a string in the Release loop is a G8 cost with no owner.

## 4. Traps

1. **The MOVE group's `Decoded` is not the others'**: `Mode`/`Register` are the *destination* and the
   source is in `SourceMode`/`SourceRegister`; every other group fills `Mode`/`Register` from the EA
   field and goes through `Make`. "Normalising" MOVE to `Make` changes 10 752 rows of the golden.
2. **`$4`'s inhibit order decides words**: MOVE from CCR (68010) before LEA, LEA before the CHK/illegal
   terms, CHK before NEGX's `case 0x0`. `0x4180` is CHK because of it (FINDINGS row 71). `0x4840` is
   SWAP, not PEA — PEA's check sits after MOVEM for that reason.
3. **The EA-keyed terms are not line terms**: LEA's seven terms (`0x41D0`/`E8`/`F0`, `0x41F8`–`0x41FB`)
   and PEA's (`0x4850`/`68`/`70`, `0x4878`–`0x487B`). `0x41C0` is **not** a LEA — it decodes `Illegal`
   and the LEA *script* still claims it (288 of 512, FINDINGS row 90).
4. **`FamilyOf` must stay composed from the predicates**, never a table; the assertion in
   `decode-golden`'s `Build()` is what keeps it honest, and it costs ~0.2 s over the 65 536.
5. **The surface freeze cannot see `FamilyOf`** (it checks Decode's 78 family names, not Decode's
   extras). If `FamilyOf` ever grows a public signature change, the golden's assertion is still the
   witness; `cpu-surface` will not be.
6. **A harness command that reads a `#if DEBUG` member must be `#if DEBUG` itself** — `validate.sh`
   builds Release, and a command file is compiled there even when `Program.cs` never calls it. The
   `Claim` call sites stay compilable in both because the method is `[Conditional]`.
7. **G8's absolute row is host-bound on this box right now** (11.7–12.5 ms for both trees, a parent
   worktree included). Quote the A/B median at equal `frame_n`, and say the host was busy when the
   budget row redded; never re-bless or tune for it.

## 5. Reading list

`#89` and its two comments (the slices' numbers); `docs/handoffs/the-st-89-decode-golden.md` (the first
slice's brief, still accurate about *why* the golden exists); ADR 0015 §1, §1.1, §10;
`research/m68000-silicon-implementation.md` §7 (A1/A2/A3, the 149 terms) and §9 (the IRD bank);
`design/cpu-silicon-todo.md`'s §7/§9 rows (five claims each); `design/cpu-silicon.md` §4 and §6; the
skill `the-st-68000-core` §2, §7 and `references/decode-golden.md`.
