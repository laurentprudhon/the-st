# #340 — the oracle sweep: every IO register's width and byte lane — the brief

**Session** 2026-12-14, written at the end of the sitting that ran `the-st-after-m1-the-owners-six-reports.md`.
Host the laptop (12th Gen Intel i7-12700H × 20). State taken on `origin/main` after that sitting's merge (its
record: `docs/handoffs/the-st-after-m1-six-reports-record.md`).

**In it:** **#340** — the sweep the blitter hang of #330 earned. It is a **sweep ticket**: the deliverables are
a transcribed oracle table, the diff against our decode, and rows that fail on the mismatches; a product change
only if a divergence is found and graded red-first. **Named, not in it:** the six report tickets #330–#335 and
their remaining open items (§8), #235, and the corpus.

## 0. The one thing first — copy-paste, one block, env inside it

```bash
cd /opt/data/the-st && git fetch -q origin main && git log --oneline -1
git worktree add -b 340-oracle-lane-sweep /opt/data/the-st-wt/340-oracle-lane-sweep origin/main
cd /opt/data/the-st-wt/340-oracle-lane-sweep
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh                      # fetched, never tracked
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 TMPDIR=/opt/data/cache/scratch-r
mkdir -p "$TMPDIR"
dotnet build tools/validation-harness -c Debug
H=tools/validation-harness/bin/Debug/net11.0/validation-harness.dll

dotnet $H check-scu-registers | tail -1   # scu-registers PASS — the block's nets, and no counted gap left
dotnet $H check-blitter | tail -1         # blitter PASS (its guest path carries the $FF8A3C row)
dotnet $H boot --frames 1400 | grep -E "digest_sha256|stream_sha256|frames_to_desktop|pops_per_frame"
#   read the pair from scripts/cpu-shape-check.sh (EXPECT_DIGEST / EXPECT_STREAM / EXPECT_DESKTOP and the mono
#   trio) and confirm this boot prints it — it moves whenever a machine ticket is blessed; never quote one here
```

The two oracles are vendored in the shared tree, not in a fresh worktree (symlink or read them at the source):

```bash
ls /opt/data/the-st/hatari/src/ioMemTabST.c /opt/data/the-st/hatari/src/ioMemTabSTE.c \
   /opt/data/the-st/hatari/src/ioMemTabFalcon.c /opt/data/the-st/hatari/src/ioMem.c
ls /opt/data/the-st/steemsse-V4.2.0_R10/steem/headers/device_map.h \
   /opt/data/the-st/steemsse-V4.2.0_R10/steem/ior.cpp /opt/data/the-st/steemsse-V4.2.0_R10/steem/iow.cpp
```

## 1. The next ticket — #340

**#340.** The register-width and byte-lane sweep, fed by the two oracle tables. The ticket body carries the
motivation and the full reading list; this file is the order of work and the traps.

**Where it came from.** The hang fixed in `b17cd9c` (`#330`, the owner's report 1): EmuTOS's blitter wait is
`tas $FF8A3C / nop / bmi` (`vdi_raster.c:402`). The blitter's read mux answers the whole word for either strobe
(`design/blitter.md` §2; `stBlitter.sv` `csRdSel`) — correct — and the **System Control Unit's byte read**
handed that word to the CPU's byte load, which takes the low lane: a byte read at an even register address
answered its **odd neighbour**, so `tas $FF8A3C` read `$FF8A3D`'s SKEW byte. The AES's Cancel-repaint blit has
SKEW `$C0` (FXSR|NFSR) → bit 7 read as BUSY → N=1 for ever. The new row is `check-blitter`'s `TheGuestPath`:
`move.b $FF8A3C,d0` must answer `$0005` (it answered `$0085` before the fix).

**What both oracles do** (checked 2026-12-14 — the same answer, two shapes):
- Hatari: four `SIZE_BYTE` entries at `$FF8A3A`–`$FF8A3D`, each with its own byte handler
  (`ioMemTabST.c:112-115`); `Blitter_Control_ReadByte` answers `BlitterRegs.ctrl` (`blitter.c:1217`),
  `Blitter_Skew_ReadByte` the skew byte (`blitter.c:1227`); `ioMem.c` decomposes word/long accesses into
  per-byte handler calls.
- Steem SSE: `ior.cpp:629` assembles the word (`hibyte = LineNumber|Smudge|Hog|rBusy`,
  `lobyte = Skew|NFSR|FXSR`); `io_read_b` (`ior.cpp:1094`) picks HI on even / LO on odd; writes use the
  strobes `uds`/`lds` (`iow.cpp:1092`).

## 2. What the tree hands you

- `src/TheST.Machine/Chips/SystemControlUnit.cs` — `Access` / `AccessIo` (`$FF8000–$FFFF00`): the byte
  normalisation to the low lane, the Blitter window's lane pick (the fix, `b17cd9c`), the per-chip branches.
- `src/TheST.Machine/Chips/*.cs` — each chip's `Register(...)`/`Page(...)`: which of them answer a **word**
  when strobed for a byte (the blitter did; RAM/ROM/palette return the byte in the low lane).
- `tools/validation-harness/CheckBlitter.cs` — `TheGuestPath()`: the 68000-program-through-the-bus pattern
  (the new `move.b $FF8A3C` row).
- `tools/validation-harness/CheckScuRegisters.cs` — the read-net sweep for `$FF8000–$FF8265`: the shape for a
  static, transcribed table fed into rows (its header explains why the list is written from the names, never
  from the chip).
- `design/blitter.md`, `design/system-control-unit.md` — the law the rows cite.
- `neost/docs/HATARI_DIVERGENCES.md`, `neost/docs/HATARI_AUTOMATION.md` — the sister tree's worked sweep and
  headless-oracle loop; `neost` is the precedent for method, not a source for our rules.

## 3. The order of work

1. **Transcribe the widths first** into a table in the harness (or a data file under `tools/validation-harness/`):
   `{address, size (byte/word/long), read handler, write handler}` from Hatari's `ioMemTabST.c`+`ioMemTabSTE.c`
   (ST/STE first; Falcon only where it documents a shared register) and Steem's `device_map.h`, then annotate
   with Steem's `ior.cpp`/`iow.cpp` cases (`case 0x..`) where the read/write switch is per-word. Note
   disagreements between the two in the table.
2. **Diff** against our `SystemControlUnit` decode: address, width accepted, live lane, read-back value,
   fault/drop. Start with the known-correct example (the blitter's four byte fields) so the table's own
   encoding is proved before it grades anything.
3. **Write the rows through `Machine` (CPU bus → SCU → chip)** — the chip-level `Register(...)` rows cannot
   see the lane (the old `status >> 8 == C0` row passed while the guest path was broken). For every byte-pair
   register: a program that writes both bytes, reads each back in its own lane (`move.b` even and odd), reads
   the word, and (where the tables differ) a long. `check-blitter`'s `TheGuestPath` and `CheckScuRegisters`' is
   the shape. Assert the **oracle-consistent** answer or bus fault; where our die study says the oracle is
   coarse (word write to a byte register, byte write to a word register dropped), the row asserts ours and the
   divergence is named in its comment.
4. **The polled-status table** (do this before chasing subtle cases): every status byte a guest busy-waits on
   — blitter `$FF8A3C` bit 7; FDC status/`$FF8604` INTRQ; MFP `IPRA`/`IPRB`/`GPIP` (`$FFFA01`…); ACIA status
   (`$FFFC00`/`$FFFC02`); STE sound DMA busy; SCC — the bit, the wait loop it feeds, and what an always-set or
   always-clear bit would freeze. This is where the next owner-visible hang will come from.
5. **Prove each new row red first** (revert the fix line / write the row before changing a chip) and only then
   land a fix; a fix that moves a fold follows the fold-blessing procedure — quote both trees' boots and ask
   the owner before editing `scripts/cpu-shape-check.sh`.

## 4. Does it move a fold?

A sweep that only *adds rows* and documents disagreements moves nothing: no chip changes, no boot changes.
If a divergence is found and fixed, it is guest-visible only if a guest reads it; measure `boot --frames 1400`
colour + mono on the branch and the parent and quote both pairs, then ask. Note the pair after the 2026-12-14
sitting: colour `e61178aa… / 9801f85c…`, desktop 864, 38 154.8 pops; mono `4e1e8334… / 088a7622…`, desktop
929, 41 216.5 pops — but read `scripts/cpu-shape-check.sh`, not this paragraph.

## 5. Traps

1. **The lane bug hid behind two green rows.** `check-blitter`'s chip-level row `tas $FF8A3C` asserted the
   whole word's high byte (`$C0`) and the guest path read only the **odd** lane (`move.b $FF8A3D`). A byte-pair
   test must read **both** lanes through the CPU bus before it can say a register is right.
2. **Compare at the wiring boundary.** The chip's read mux level is not where a byte's lane is decided — the
   SCU hands the CPU a byte normalised to the low lane. Audit the SCU's `Access`/`AccessIo`, not only the chips.
3. **Hatari is coarse on purpose and wrong sometimes.** `ioMem.c` decomposes a word access into byte handler
   calls; the die needs both strobes for a word register (`design/blitter.md` §2). `neost/docs/HATARI_DIVERGENCES.md`
   names Hatari behaviours that are its own bugs ("NE PAS corriger"). The oracle gives a case, the design note
   gives the law.
4. **Steem's `io_read` builds a word for every device** (`hibyte`/`lobyte`) and the lane pick happens at the
   CPU's byte read (`io_read_b`; writes via `uds`/`lds`). Its `device_map.h` row for an address is the cleanest
   width statement to transcribe; its `ior.cpp`/`iow.cpp` switch is where the actual bits live.
5. **`Machine.PeekByte` reads RAM only** (`Ram.MachineBytes[address & 0xFFFFF]`): an IO-window peek answers a
   shadow. Read the register through the bus (a program) or the chip's own contract, never `PeekByte` at
   `$FF8A3C`.
6. **Do not edit `scripts/validate.sh` while a gate is running** (bash reads it incrementally); and run the
   gate with its output teed to a file — the stamp directory is not durable evidence.
7. **The two oracles live in `/opt/data/the-st` only** (vendored, not copied into a worktree): read them there by
   path; never commit copies.

## 6. What "done" reads like

- The transcribed table exists in the tree with its provenance (which oracle file, which lines) and the two
  oracles' disagreements noted.
- At least the new rows are in `check-blitter` (or a new `check-io-widths` registered in `Program.cs` and
  `scripts/validate.sh` if the suite grows a file), and they pass on the tip; every one was red on the parent
  where the parent's answer differs.
- The polled-status table is in the ticket's comment (or the record), one line per device.
- One record: `docs/handoffs/the-st-340-after-the-oracle-sweep.md` (or the sitting's own name), quoting the
  rows, the divergences found, whether any moved a fold and the owner's word if it did.

## 7. Reading list

- **#340** (the sweep ticket), **#330** + its comment (the round trip: `tas $FF8A3C` read the SKEW byte; fix
  `b17cd9c`), `docs/handoffs/the-st-after-m1-six-reports-record.md` (2026-12-14's sitting).
- `design/blitter.md` §2/§3/§5; `design/system-control-unit.md` (the IO decode, the byte normalisation).
- `src/TheST.Machine/Chips/SystemControlUnit.cs` (`Access`, `AccessIo`, the Blitter branch); `Chips/*.cs`.
- `tools/validation-harness/CheckBlitter.cs` (`TheGuestPath`), `CheckScuRegisters.cs` (the sweep shape).
- Hatari: `hatari/src/ioMemTabST.c`, `ioMemTabSTE.c`, `ioMem.c` (header + read/write dispatch), `blitter.c:1199-1230`.
- Steem SSE: `steem/headers/device_map.h`, `steem/ior.cpp:600-660` and `:1094`, `steem/iow.cpp:1080-1170`.
- `neost/docs/HATARI_DIVERGENCES.md`, `neost/docs/HATARI_AUTOMATION.md`.
- Still open on the mail from the 2026-12-14 sitting: #331 S2/S3, #332 (needs the owner's spool ids), #334 (the
  owner's TOS cache pick — his standing instruction is to launch any test shell with
  `--tos-dir /opt/data/cache/tos162-owner`), #335 (a known-good game image).
