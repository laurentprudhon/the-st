# `#201` — closed on the branch: the file is dissolved, the bar is green but for G8's absolute

**This ticket is done and landed**: 14 commits off `510c47b`, `main` merged in at `8f0a36b`, the
gate **PASS** on the merge `c7df7f5` with a clean tree. The record beside this file is the
authority on how it got there; this file is what the tree hands you now.

**What the tree hands you when the branch lands** — do not re-derive any of it:

| | on the branch |
|---|---|
| `M68000.Instructions.cs` | deleted (1,682 lines, 38 members) |
| the entry | `M68000.cs`'s `ExecuteAsync`/`DispatchInstruction`, reading `Decode.EntryOf` |
| the answer | `Decode.Entry`/`EntryOf` in `M68000.Decode.cs` — the `A0` test, the three word-form tests, the line |
| the line entries and the nine bodies | `M68000.Scripts.cs`, with their states (each family's own comment says what moved) |
| the address machine | `M68000.Scripts.cs`, 14 members; `EaAddressAsync` has 17 script callers, it is not a duplicate |
| `Line4BodyAsync` | `EXT.W`, `MOVEM` load, `MiscAsync` and `TAS`'s arm — the NEGX/CLR/NEG/NOT arms were unreachable and are deleted |
| `BitLength` | deleted (no caller); `SizeBytes` moved with the machine; `AddValue`/`SubtractValue` sit with their caller |
| `comment-states.py --check` | 0 findings in **13** files |
| the witnesses | `--clocks` and `--reads` **zero differing rows** against `510c47b`; the folds unmoved |

**The residue this ticket does not carry, and where it went.** The bodies still read their operands
through `EaAddressAsync`, whose 2-clock idle issues the program fetch *before* the operand's read,
where `ReadSmallEaAsync` takes the read first as the die's `pdcw1`/`pdcw2` do. Converting them is a
**placement correction**: it holds every CPU witness and moves the boot pair (`cca3518a… /
d5717c53…` against `5d3389ce… / 05ff0dc3…`, desktop 786, the same pops). It is reverted here
(`233acc0`) and filed as its own ticket with both pairs, the `LEA (d8,A2,Xn)` trace and the two
commits. It is one commit and one question: bless the moved pair or leave the placement.

**§7's frontier.** `#191` (the reading on every member) is unblocked once this lands — its nine
dispatch members now live in `M68000.cs`/`Decode.cs`. Then `#88`, the pins and the bus, with a green
bar. The reading list, the traps and the four slices are the record's §4 and §6.
