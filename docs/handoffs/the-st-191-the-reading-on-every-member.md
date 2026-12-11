# `the-st` — `#191` closed: the reading on every member, comments only

**Closing state, taken 2026-12-11 on `origin/main` `36e243a` (`#88`'s merge) from
`/opt/data/the-st-wt/191-the-reading`, branch `191-the-reading-on-every-member` at `0fa1bab`, Debug.**

The ticket is done: `src/TheST.Machine/Cpu/` has **467 methods, 467 of them opening with a quotation from
`atari-st-hardware/cpu/02-mc68000-tutorial.md` (with its §) or from
`research/m68000-silicon-implementation.md`, and a second sentence saying what the code does.** The
commits, the census, the witnesses and the gate are in `the-st-191-after-the-reading.md`; nothing below
repeats them.

## 1. What the tree hands you

| thing | where it is now |
|---|---|
| the rule, applied | every method in the fourteen files. `#201` dissolved `M68000.Instructions.cs` — its nine dispatch members were moved without doc blocks and written here — and `#88` added `M68000.Bus.cs`, whose eleven members are quoted in `0fa1bab` |
| the census | the record's §2 has the table. The parser is members at the class body's depth, attribute lines stepped over, assignment / `await` / base-constructor lines skipped; a call statement inside a body is not a member, and a nested type's members are not the outer class's — both shapes cost a wrong total before the instrument learned them (record §5) |
| the property decision | a group takes the page's sentence once, above its first member: the 45 pin levels (4 readings), `D1`–`D7`/`A1`–`A6` (2), the frame's three candidate columns (1). 86 of 147 properties carry their own |
| the quotation check | every quoted line normalised to words and searched in the two pages: 529 quotations, 526 verbatim; the three it cannot see are §8.4's hand-over line, printed inside a diagram across three rows. Run it after any prose edit — it found five splices no reader would |
| the guard | the comments-only `git diff` filter, empty on all sixteen commits; against `36e243a` the branch is +1 273 / −120 lines and every one is `//`; `comment-states.py --check` 0 in 14 files |

## 2. What is **not** this ticket's

- **`#88` (the pins and the bus)** — landed, `36e243a`; its record is
  `the-st-88-after-the-pins-and-the-bus.md`, and its brief's §2 lists the residue it did not take.
- **`B1`** (the AU as the MUL/DIV counter, with the constants ROM) and **`B2`** (`AUH`/`AUL`) — the
  campaign's route in `design/cpu-bottom-up.md`, next in that order.
- **`#101`** (the peripherals' `/RESET`, the map's M block): taken when the route names it, not by
  proximity.
- **`#93`'s gap** — `HALT`+`BERR` rerun mode and the double fault.
- **`#94`'s state-line inventory** (`scripts/comments-inventory.py`): a different rule, and its red is the
  handler families' ports, not prose.

## 3. Next

**`#101`, the peripherals' reset input** — its brief landed on `main` while this pass merged
(`the-st-101-the-reset-input.md`) and its first act is a measurement, not a mechanism: subscribe one
candidate at a time and say which the reference machine's reset actually costs.

Then `B1`: the `FTU` (`C2`) already holds the instruction's field and `ConstToFtu` is written and
waiting, so "the AU is the counter" is expressible — and it is the reading's central claim (§6.2), so the
corpus has to be proved not to move.

Read G8 with `ps` first either way: this box reads 6.4–6.7 ms when quiet and 8–10 ms while a sibling
worktree builds, and three gate runs of this pass were red on that alone.
