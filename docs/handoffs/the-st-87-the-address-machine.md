# `the-st` — `#87` the address machine: `AU`, `AT` and `IRC`/`IR`/`IRD`, and the frame rules derived

**Numbers** taken 2026-12-09 on **`origin/main` = `19f255f`** (#93's docs landing; #94's four commits are the
branch `94-the-clocking`, merged after it). Re-taken in this session's worktree, Debug: `decode-golden`
65 536/65 536, `--corpus mame` 317 500/317 500 state and exact-clock, `boot --frames 800`
`ab733cbd…`/`4b87d979…` desktop 786, folds (`--frames 1400`) `5d3389ce…`/`05ff0dc3…` desktop 786 and mono
`e0b21e33…`/`dc2c47a1…` desktop 776, `cpu-surface` 0 divergences, `comment-states.py --check` 0 findings in
13 files. **Re-take every number below on the tree you branch from; `main` moves often.**

**Read first**: #87's body, then `design/cpu-silicon.md` §3 (the state table — `_au`, `_at`, `_irc`/`_ir`/`_ird`
are rows), and `M68000.ControlStores.cs`'s `AuEqualsConsumed`/`RefetchAt`/`CopyAuToPc` with their comments.

**Branch**: `87-the-address-machine`, in its own worktree off `main`:

```bash
git worktree add -b 87-the-address-machine /opt/data/the-st-wt/87-the-address-machine origin/main
cd /opt/data/the-st-wt/87-the-address-machine
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
cp -a /opt/data/the-st/roms/. roms/
git status --short                        # empty
```

**Do not work in `/opt/data/the-st`** — it is shared with another session. **Never `git add -A`**:
`research/vendor` is tracked as an absolute symlink (`f40d9f1a`) by mistake — stage the files you mean, by
name.

## 0. Preconditions — green before you touch it

```bash
cd /opt/data/the-st-wt/87-the-address-machine
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug                 # Build succeeded
dotnet build TheST.sln -c Release               # the shape check runs the Release apphost and never builds it
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H decode-golden                                # 65,536 / 65,536
$H cpu-tests --corpus mame                      # 317,500 / 317,500, exact-clock 100.0 %, 127 files
$H boot --frames 800                            # ab733cbd… / 4b87d979…, desktop 786
$H cpu-surface                                  # 0 divergences
python3 scripts/comment-states.py --check src/TheST.Machine/Cpu/*.cs   # 0 findings in 13 files
```

## 1. What the tree hands you

`#87`'s body was written before `#86` landed. Two of its four bullets are in the tree, and the ticket is
three fields and one derivation, not six:

| the body's bullet | the tree today |
|---|---|
| `PC` is a view of `AU` at the boundary | **done in effect**: `PC` is a property over `_au`, and the fetch states write `CopyAuToPc(FetchPosition)`. What survives is `_pc` — the stream's own counter, which `AuEqualsConsumed()` reads (`_au = _pc - 2`) |
| the primitives carry the silicon's names | **done**: `AuEqualsAt`, `AtEqualsAu`, `AuPlusTwo`, `AuMinusOne`, `LatchAob`, `RefetchAt`, `CopyAuToPc`, `AuEqualsConsumed`, `ConstToFtu`/`AuEqualsFtu` |
| the frame rules are derived | **half**: the capture side reads `_au`/`_at`; `M68000.Exception.cs:341` still chooses between `_pc` and `_opcodeAddress`/`_au` |
| retire `_fetchPointer`, `_irAddress`, `_fetchStateAddress`, `_streamStart`, `_opcodeAddress` | **three gone** (`_fetchPointer`, `_irAddress`, `_fetchStateAddress`); `_pc` and `_opcodeAddress` remain, and `_streamStart` remains only for the Debug instrument (`LastFrameRefetched`) |

## 2. The asks, in order, with the witness for each

1. **`_pc` → the pipeline's contents.** The states that read `_pc` (`AuEqualsConsumed`, `RefetchAt`) should
   read the two registers the pipeline already holds. **Witness**: `--corpus mame` 317 500 both columns and
   `--clocks`' frame columns; the fold pair unmoved.
2. **`_opcodeAddress` → `AT` as the script declares it.** The frame's "instruction's own address" branch is
   a statement about which state last wrote `AT`/`AU`. **Witness**: the corpus's `ssp`-frame records, and
   rows 60/63/69/70 read again on the new tree.
3. **`_streamStart` → a reading of the pipeline**, or an instrument that names the register it compares.
   **Witness**: the column is Debug-only — a grep and one `boot --frames 800 --clocks`.
4. **The grep that closes it**: `grep -rn '\b_pc\b\|_opcodeAddress\|_streamStart' src/TheST.Machine/Cpu/`
   empty, with the corpus still closed on both columns.

Take them one at a time, corpus after each — the body's own trap: a sub-step that moves a class of records
is a rule that was measured, not derived.

## 3. The bar

`--corpus mame` **317 500 / 317 500 state and exact-clock** · `decode-golden` 65 536/65 536 ·
`boot --frames 800` `ab733cbd…`/`4b87d979…`, desktop 786 · folds (`--frames 1400`)
`5d3389ce…`/`05ff0dc3…` (786) and `e0b21e33…`/`dc2c47a1…` (776) · `cpu-surface` PASS · G8 median
`parent + 0.3 ms` on the desktop window, from three interleaved Release pairs at the same `frame_n` ·
`comment-states.py --check` 0.

## 4. Traps

1. **A frame rule is a predicate on *when* `AU` moved, not on a value** — rows 60, 63, 69 and 70 are where
   the measured rule and the simplest derivation disagree, and each is a witness, not a bug.
2. **`_pc` is a word ahead in the scripts that prefetch before computing their operand** — the 604-record
   class documented at `M68000.ControlStores.cs:519` (13 files). That is the pipeline's depth, not an offset.
3. **The comments-only guard counts a blank line.** A commit that reformats comments must not add a bare
   blank line or edit a statement's trailing text.
4. **The pair is the owner's.** A moved `run.stream` at the same desktop frame and pop count is an ordering
   change: report both trees' boots; never re-bless your own movement.
5. **G8's absolute row is the host's** (#176): quote the delta's median and the parent's own absolute, and
   poll `pgrep -f 'bin/.*net11.0/validation-harness'` until no foreign harness is running.
6. **A campaign-wide G8 is not measurable any more.** The desktop frame moved from 602 to 786 inside the
   campaign (#140), so a pre-campaign parent and this tree do not share a desktop window — the shape check
   says "not a comparison" and that is the instrument, not a regression (#94's record §6).

## 5. Reading list

- #87's body; `design/cpu-silicon.md` §3, §5; `references/silicon-shape.md` §7.
- `M68000.ControlStores.cs`'s `AuEqualsConsumed`/`RefetchAt`/`CopyAuToPc` and the 604-record comment.
- `M68000.Exception.cs`'s frame-selection block (`_pc`/`_opcodeAddress`/`_au`).
- `FINDINGS.md` rows 60, 63, 69, 70 (the frame rules), 80 (the clock-only class) and 53 (the 24-bit counter).
- `references/comments-pass.md` §1c/§6, `references/landing-hygiene.md`, `design/cpu-silicon.md` §6–§7.
