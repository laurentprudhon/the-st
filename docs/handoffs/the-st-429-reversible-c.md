# #429 — the reversible C: the language, the decompiler, the compiler and the round-trip gate

**Executed and closed 2026-12-20 on the owner's host (WSL)** — S4 of #425. Code commit `1f242176` (off
`origin/main` `e3e80ce4`); the merge is the `Merge #429: The reversible C: …` commit on `main`. The
record is **`docs/handoffs/the-st-429-after-reversible-c.md`** — its bar table, the S3 gaps the sweep
found and the traps are the authority; this file is only the closing state.

## What the ticket answered

- The reversible C exists: `TheST.Emulator.Analysis.ReverseC` (`Model`, `Parser`, `LoweringTable` — 78
  rows, one per `M68000.Family`, `Lowerer`, `Decompiler`, `Compiler`, `Project`, `RoundTrip`), CLI
  `decompile <prg> [--base]` and `compile --verify <project>`, witness `check-reversec` (**40 `ok`**,
  `scripts/validate.sh` row after the disasm row).
- The four questions the owner settled 2026-12-20: full sweep of all 65 536 first words (45 815 decoded
  identical / 45 815, 19 721 `Illegal` refused); no sugars from the decompiler (one statement per
  instruction, tier 1 where its lowering is the exact bytes else tier 2; tier-3 sugars in the compiler
  only); data as byte arrays with initializers (retype to a packed struct recompiles to the same
  bytes); the §5.2 operator list.
- The sweep found and `1f242176` fixed six S3 reader/encoder defects (Adda/Suba/Cmpa/Cmpm missing;
  MOVEM direction bit `0x0400` and reversed pre-decrement list; Addq/Subq to `An` size; Addx/Subx long
  field; PC-relative base word). `check-disasm` stays 50, `check-volume` 60.
- No runtime code of the machine moved: `git ls-tree -r HEAD -- src/TheST.Machine | sha256sum` equals
  the base's; the full `validate.sh` / `cpu-shape-check.sh` were **not** run — the owner's ruling of
  2026-12-20.

## What the mechanism now answers for the next tickets

- The notation and its gate are the vocabulary for **#443 (S8)**: a tier-3 call sugar is one row plus one
  fixed lowering template in `Lowerer`, judged by `RoundTrip`; the census prints tier 3.
- **#442 (S7)** feeds #443: the OS call catalogue's names, signatures and argument locations become the
  sugar registry.
- The listing's encoder is already a reversible assembly dialect: **#441** (the assembly project) is
  filed as a candidate and **deferred** by the owner — not a slice until scheduled.
- The next slice is **S5 #430** — its brief is `docs/handoffs/the-st-430-assets-and-inputs.md`; **S6
  #431** follows S5; **#442 (S7)** is unblocked and parallel.
