# `the-st` — `#214` the IKBD's reset input: `IKBD_Reset(false)`, and what a firmware transcription can clear

**Written 2026-12-11 on `origin/main` `0bd14fe`, numbers re-taken there, Debug from the tree root.** This is
the second of the two rows `#101` left without a receiver, and it is **a decision before it is a build**: the
tree has no 6301. `design/input-path.md` §4's ruling (owner, 2026-12-01) models the IKBD as *the firmware
transcribed* — the command table, the buffers, the pacing — and **#143** (open) is the real core: "a 6801 core
and the IKBD ROM image: running 6301 code, not transcribing it". So `IKBD_Reset(false)`'s first sentence, "the
SCI is cleared", names a register the model does not have, and the ticket's first job is to say what the row
means on a transcription.

## 0. The worktree, and the readings that make every number below valid

```bash
git -C /opt/data/the-st worktree add /opt/data/the-st-wt/214-the-ikbds-reset-input -b 214-the-ikbds-reset-input origin/main
cd /opt/data/the-st-wt/214-the-ikbds-reset-input
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
git log --oneline -1                       # 0bd14fe
dotnet build TheST.sln -c Debug && dotnet build TheST.sln -c Release
H=./tools/validation-harness/bin/Debug/net11.0/validation-harness
$H cpu-tests --corpus mame --dir tests/680x0/mame --quiet     # 317 500 / 317 500, exact-clock 317 500 (100.0 %)
$H decode-golden                                              # 65 536 / 65 536 words match
$H check-bus                                                  # bus PASS, 24 ok
$H check-reset                                                # reset PASS, 13 ok
$H check-controllers && $H check-acia && $H check-input-view   # PASS (the rows this ticket must not move)
$H boot --frames 800 --out /tmp/base                          # digest 363fad88…, stream bc6bc2cc…, desktop 786
python3 scripts/comment-states.py --check src/TheST.Machine/Cpu/*.cs   # 0 findings in 14 file(s)
```

## 1. What the tree hands you

| the ticket's clause | the tree today |
|---|---|
| the part: a 6301 behind U201, reached over the keyboard connector — no board row, no pin in the inventory | **transcribed firmware, not a part**: `Controllers` (`Chips/Controllers.cs`) holds the RAM the firmware uses, named by the ROM's own addresses |
| `IKBD_Reset(false)` (`hatari src/ikbd.c:500`): **the SCI cleared**, the boot ROM entered, **the clock RAM kept** | there is no SCI (no bit cells, no framing — §4's ruling, K3 open), and no ROM: the "boot" is the parser's start state. The *clock* exists: six BCD cells, `SecondTicks = 32 000 000` per second |
| the buffers: seven command cells of eight, twenty-one output cells | `CommandBuffer = 7` (`$CD`–`$D4`), `RingCells = 21` (`$D9`–`$ED`), with `_ringWrite`/`_ringRead` cursors |
| the greeting | `VersionByte = 0xF1`, answered at `$F0DC`; its own comment: "`$F1` on every release after the first" — the cold answer is the one this model does not record |
| the modes | `_stickMode` (`Off`/`Monitoring`/`FireMonitoring`), mouse relative/absolute and its origin (`$0F`/`$10`), `_column`/`_pattern` (the scan's cursors), `_mouseEnabledInWindow` |
| the pacing | a command byte reaches the firmware at its *transmission* date (`CharacterTicks` on the line), through `Channels.KeyboardCommand` — and `Controllers`' coroutine has its own live wake: `WaitFor(NextWake(), Channels.KeyboardCommand, _commandSeq, …)` |
| the census row | `design/emulator-limitations.md` §5.1, last row: `documented` in part, **#214** |

## 2. The question, as three ordered parts

**Q1 — what does "the SCI cleared" mean where there is no SCI?** The transcription's only analogue is the
*pacing* state: the character in flight, its landing cursor. Either the reset drops it (the SCI's flags would
have gone) or it rides through (the wire is not the chip). Answer it in the code comment and in §5.1's row;
whichever way, a row must assert it.

**Q2 — what does "the boot ROM entered" mean?** The parser's start state: the command buffer empty
(`_ringWrite`/`_ringRead` and the buffer's cursor at 0), the output ring empty, `VersionByte` at `$F1`, the
stick at `Off`, the mouse at relative, the scan's cursors at their start. **The clock's six cells are kept** —
that is what `false` means, and `IKBD_Reset(true)` (the cold variant) is *not* this instruction.

**Q3 — does any guest see it?** EmuTOS handshakes `$80 $01` → `$F1` at cold boot (`ikbd.c:1032-1053`); a guest
that executes `RESET` and then re-initialises the keyboard would read the greeting again in the reference. If the
transcription answers the same way, the pair must not move; if it moves, that is the ticket's finding.

## 3. The two landing orders, and who picks

**(a) the entry point on the transcription** — `Controllers.ResetKeyboard()` in `#101`'s shape (a `ResetRegisters`
for the instruction, the existing construction staying the power-on path), the fifth wire on the wait it already
has, and three rows in `check-reset`: a command byte written before the edge is gone; the six clock cells written
before it survive; a byte written inside the hold survives. Witnesses: `check-controllers`, `check-acia`,
`check-input-view` unmoved and the boot pair unmoved — plus a new row that reads the greeting after the edge.
Cost: one method, one wire, three rows, and one sentence in §5.1.

**(b) the row recorded as not-modelled until #143** — no code; §5.1's last row says "the transcription has no
SCI, no ROM and no cold/warm distinction; #143 is the part", the ticket closes, and the brief becomes a closing
state. Cost: one docs commit.

**The brief's recommendation is (a)**, because (b)'s premise — that the IKBD is outside the model — is already
false: the firmware *is* modelled, its buffers and its clock are real state, and a `RESET` that leaves a
half-typed command in the buffer is a difference from the reference that costs nothing to remove. **But (a)
invents a boot state the transcription never had** (Q2's list is a reconstruction, not a reading), and that is a
decision about the IKBD model, so the owner picks. Take (b) if he says the firmware transcription is frozen
until #143; take (a) otherwise, and say in §5.1 that the boot state is the transcription's own reading and not
the ROM's.

## 4. The bar to reproduce

- the cheap rows of §0, on the ticket's own tree;
- `scripts/cpu-shape-check.sh 0bd14fe` — corpus 317 500 both columns; folds **`719611a3…` / `17fb76c0…`**
  (colour, 786) and **`d24dd09b…` / `01d7c9de…`** (mono, 776) — #205's re-cut (`b1f8530`), not `#101`'s; G8
  inside `parent + 0.3 ms` and under 7.00 ms median; interface PASS;
- `boot --frames 800` on the parent: `363fad88…` / `bc6bc2cc…`, desktop 786;
- for (a) only: `check-reset` from 13 `ok` to 16, and one row that reads `VersionByte` after the edge.

## 5. Traps

1. **The version byte is `$F1` "on every release after the first"** (`Controllers.cs:101`) — the cold answer
   (`$F0`) is not in the tree. Do not invent it: a reset's byte is `$F1`, and the row says so.
2. **`IKBD_Reset(true)` is not the instruction.** The cold variant clears the clock RAM; `false` keeps it. A
   model that clears the six cells passes every row that never writes the clock.
3. **A transcription has no SCI, so "SCI cleared" is a decision, not a port.** Write the sentence down (Q1) or
   the next session will re-litigate it from the same silence.
4. **The pacing is the one place a state change can be observable**: a byte in flight at the edge either lands
   or does not, and `check-controllers` paces the wire character by character — decide, then assert.
5. **One live wake per chip** (`#101`): a second coroutine beside `Run()` never fires.
6. **A boot-state reset can move the guest path.** If EmuTOS's post-`RESET` handshake reads a different byte,
   the pair moves and that is the finding — not a bless. `#101`'s U400 wire (+1.32 ms a frame) is the other
   precedent: measure a subscription's price with the gate, even when the chip looks quiet.

## 6. Reading list

`#214` (this ticket), `#143` (the 6801 core and the ROM image — the boundary), `#144` (the input path as built)
and `#101` (the edge rule and the vocabulary); `design/input-path.md` §4 (the ruling, the command table, the two
buffers) and §5.4 (the clock) and §6.5 (who owns repeats); `research/ikbd-implementation.md` §4.1;
`src/TheST.Machine/Chips/Controllers.cs` (the state constants at the top, `NextWake`, the command sink at
`Controllers.cs:731`) and `ControllersView.cs`; `hatari src/ikbd.c:500` (`IKBD_Reset`) and `:1032-1053` (the
handshake); `tools/validation-harness/CheckControllers.cs` and `CheckReset.cs`.
