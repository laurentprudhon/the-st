# the-st — `#150` closed: the bus is the pads' 24 bits, and the pair carries `#130`'s movement

**Repo**: `/opt/data/the-st-states`. **Pushed**: `dc42f96` on `main` — the mask `ab91242`, the pair
`dc42f96`, on `7690250` (`#145`'s ACIA, `#130`'s video and controllers, the chips campaign's handoffs).
**Tickets closed**: `#150`. **The CPU's neighbourhood now**: `#89` (the 65 536-opcode golden), and nothing
else.

## 1. Where the tree is

| row | state on `dc42f96` | how it was read |
|---|---|---|
| corpus mame | **317 500 / 317 500 state, 317 500 exact-clock**, 127 files | `scripts/cpu-shape-check.sh 7690250` |
| folds | `run.digest` **`4b4900b8…`**, `run.stream` **`721b7cae…`**, desktop **1 123**, 40 486.2 pops, 8 751 322 instructions, 20 921 735 bus cycles | the same run |
| G8 | parent 11.21 / 10.70 / 10.65 vs child 11.25 / 10.62 / 10.75 ms, deltas −0.08 / +0.04 / +0.10, median +0.04, frames median **10.75 ms** | the same run, quiet host |
| interface | `cpu-surface` frozen; `gen.py` Sync+Folded, Release build ok | the same run |

**The pair carries two movements.** `#150`'s is the early one: the boot ROM's five first-frame accesses
to `$FF8001`/`$FF8006` (short absolutes, `$8001` sign-extended to `$FFFF8001`) now record the pads' 24 bits
(`00ff`, was `ffff`), first difference at batch 14. `#130`'s video and controllers were already on `main`
and had moved the boot first at batch 67 720 (instant ~2.4 M ticks) **without their pair ever reaching
the constants** — `7690250` boots `abfac41f… / 527c8500…` while the script still said
`6eb496a1… / 383024f4…`, so `main`'s fold row was red on arrival. The owner's word of 2026-12-02 blessed
the pair that carries both; the history paragraph in `scripts/cpu-shape-check.sh` says so.

## 2. What the CPU has left

**`#89` — the 65 536-opcode golden — is the next thing, and the first thing a CPU session should build.**
`#142` proved what its absence costs: eight illegal `LEA` classes and eight `PEA` ones survived a whole
campaign and were found by hand against `m68000gen.py`. A dump of *opcode → entry point / line handler /
family / traps* to `tests/680x0/decode-golden.txt`, taken from the parent tree and reproduced by the new
decode, turns the next decode change into a `diff`. `#138`'s, `#150`'s and `#142`'s work is on the die
now; nothing else in the core's traces is open.

## 3. Traps this session paid for

1. **A re-bless is a pair measured on the tree that pushes, and the base moves under you.** `#145`'s ACIA
   and then `#130`'s video landed while `#150`'s pair was being blessed; each rebase was clean and each
   changed the pair. The one that mattered: `#130`'s pair never reached the constants, so `main` was red
   and the first re-bless quoted a pair the tip no longer booted. **Boot the parent at `--frames 1 400`
   and diff it against the constants before writing a pair.**
2. **G8's absolute row is the host, and the host is the other sessions' instrument runs.** The same
   binaries read 10.3 ms and 11.5 ms across runs. To price a suspect landing, run a direct A/B — Release,
   `--frames 800 --keep-frames`, two boots each, interleaved — rather than reading two gate rows hours
   apart: `#130` measured 10.47 / 10.63 ms against 10.49 / 10.76 ms for the pre-`#130` tip.
3. **The 24-bit mask is the pads', never the registers.** `PC`, `AU`, `AOB`'s latch and `_faultAddress`
   (the value a group-0 frame saves) stay 32 bits — the corpus's `final.pc` `86F6B54C` is the check, and
   MAME's own `m_aob` is a `u32`: it is the *recorded bus address* that is 24-bit. A fix that masks
   `_faultAddress` would change the frame with no witness.
4. **The reference's `n 2` in a `--trace` column is the instrument's**, not a missing cycle: our column
   lists bus cycles only, and the non-`n` rows match row for row. Do not file it again.

## 4. What the next session should do, in order

1. **`#89`'s golden**, as its first slice: dump today's answer for all 65 536 opcodes from the parent,
   make the child reproduce it byte for byte, and land the table before touching the dispatch.
2. Leave the frames and the bus alone — the 24-bit address, the six-byte frame's order and the entry's
   leading read are the die's now; a trace difference that survives them is a new finding.
3. The map's frontier is not the CPU: the input path (`#144`–`#149`) is what `the-st-after-the-chips-map.md`
   opens with.
