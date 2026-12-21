# The I/O window's byte lanes, and the guest's blitter wait

Load this when a register answers the wrong byte, a guest hangs in a `tas` loop, or a new I/O device is added to
`SystemControlUnit.AccessIo`.

## The lane convention

- **A byte read reaches the CPU in the low lane.** `ReadByteCycleAsync` returns `(byte)EndCycle(...).Data`; RAM,
  ROM, the palette/shifter latch and every device model hand a byte back in bits 7–0 regardless of which address
  was read.
- **A chip whose read mux returns the whole word for either strobe** (the blitter: `design/blitter.md` §2 `csRdSel`,
  `Blitter.ReadRegister`) breaks that rule unless the SCU picks the lane at its boundary. In `AccessIo`'s blitter
  branch, for a byte read (`size == 0`) the lane is the address's low bit: even (D15–D8) → `word >> 8`; odd →
  `word & 0xFF`. Without it a byte load at an even address silently answers the odd neighbour — `tas $FF8A3C` reads
  `$FF8A3D`'s SKEW byte.
- **Writes are the mirror.** A byte write arrives at the chip duplicated on both halves (`(writeValue & 0xFF) *
  0x0101`) and the chip takes the lane from the offset's low bit; word-only registers accept only `size == 1`.
- **A word cycle is two byte lanes, not one value.** The 68000 has no address bit 0: byte even asserts `UDS`
  (`D15–D8`), byte odd asserts `LDS` (`D7–D0`), a word asserts both (`D15–D8` = even byte, `D7–D0` = odd byte),
  and a long is two word cycles (high word then low). A word register needs both strobes, but a block of byte
  registers (`$FF8000–$FF823F`, MFP even base, Shifter `$FF8260/61` & `$FF8264/65`, PSG `$FF8800/02`, ACIA
  `$FFFC00/04`) sees **two byte accesses**: the high byte at the even address, the low byte at the odd one; a
  word read composes `(high << 8) | low`, with no-read-net bytes leaving the idle `$FF`. A word at the MFP's
  even base reaches the odd register on the low lane with `$FF` in the high lane; an even **byte** there still
  faults. Hatari `ioMem.c` `IoMem_wget`/`IoMem_bget` (and `IoMem_wput`/`IoMem_lput`) decompose cycles per byte,
  `ioMemTabST`/`ioMemTabSTE` give the per-address widths; Steem `ior.cpp:51/71/629/855/1094` and
  `iow.cpp:63/1832` build the word from `hibyte`/`lobyte`, pick `uds`/`lds`, and duplicate a byte store into
  both halves. Where an oracle is coarser than the die and the owner has not ruled, keep our behavior and name
  the divergence in the row; once ruled, assert the recorded model law below and keep its uncertainty sentence.
- **Two layers, and both are graded.** Layer 1 = the chip's register contract (`HasReadNet`/`HasWriteNet`,
  `ReadRegister`/`WriteRegister`/`HeldAt`, other chips' `Register`/`Page`): state and drawn nets, answers a
  byte, blind to width/lane and to whether the bus routes the address here. Layer 2 = the SCU's bus decode
  (`PerformBusCycle`/`Access`/`AccessIo`/`AccessShifterOrDma`/`LaneByte`): routes the address and applies the
  lane rule. A register can exist in layer 1 and be missing from layer 2 — the video counter pair `$FF8207/09`
  had read nets and answered the running counter at `ReadRegister`, while the bus switch had no cases and the
  guest read the idle `$FF` with every chip-level row green. Add registers in both layers; grade layer 1 with
  `check-scu-registers` and layer 2 through `Machine` (CPU bus → SCU → chip) in `check-io-widths`.
- **Write the seam law down where the next reader looks.** A sweep/fix that finds a boundary rule must land it
  as a code comment at the boundary (SCU bus section, `Surface.cs` header, CPU bus protocol, harness `Step`
  doc) **and** a dated revision in the owning `design/<subsystem>.md`, with oracle `file:line` references and
  the named divergences; the handoff record only points at them. A law that lives only in a record is lost to
  the next session reading the code.
- **A lane rule has two lanes: test both.** A guest-path row that reads only the odd address proves nothing about the
  even one. In `check-blitter`'s guest program add `move.b $FF8A3C,d0` (status byte; expect the line number/control
  value) beside the existing `move.b $FF8A3D,d0` (skew byte) — red first (`$0085`, the skew byte, instead of
  `$0005`), green after the SCU fix.

## Ruled width/lane divergences — the current law

A ruling is model law, not a measurement. Arm a multi-way ruling as a table per decision — choice 1 and
its evidence, choice 2 and its evidence, the consequence of each, and one recommendation — with the
uncertainty beside the evidence, so the owner answers as a compact choice list; then put the chosen
rationale and what remains uncertain in the boundary code comment and the owning design section, not only
in the record; keep remaining disagreements as named rows.

- **U300 `$FF8604/06` and A1 aliases `$FF8608/0A/0C/0E` are word-only.** A byte access raises `BERR` in
  `AccessShifterOrDma` before `Disk.Register`; a word cycle remains valid. Evidence: Hatari `SIZE_WORD` rows
  and FDC/DMA handlers calling `M68000_BusError` on `SIZE_BYTE`; Steem requires the word mask; the study
  records the byte-access bus error as documented; EmuTOS uses words. **Uncertainty kept:** U300's 40-pin
  symbol has `D0–D15`, `A1`, `R/W`, `FCS`, `CLK` and no byte strobes or `BERR` pin — the fault is assumed to
  be U400's decode, not a measurement. **Harness traps:** convert every `.MoveB`/`.LoadB` to `$FF8604/08/0C`
  in a check program to `.MoveW`/`.LoadW` while keeping the low-byte value; a direct bus-bench word write to
  `$FF8604` needs a prior word write `$FF8606 = 0x0002` (select the FDC track register) and a wait past the
  FDC re-access guard (`ReaccessMfmTicks = 512`, FM 1024) before reading back, or the bench sees the stale
  previous value.
- **Idle image stays one global `$FF`.** Every no-read-net hole keeps the block's declared `$FF` image,
  including Hatari STE's `VoidRead_00` video holes (`$FF820B`, `$FF8262–63`, `$FF8266–7F`). The oracles
  disagree (Hatari's general void is `$FF`, Steem defaults `$FFFF`, both have `$00`/`$FE`-ish STE video
  ranges) and the drawings give these addresses no read net; the floating value is unrecorded. `$FF8262/63`
  stay modelled Shifter latches and `$FF820A`'s unused bits still read stored low — named, not ruled.
- **PSG data-port reads float `$FF`; `$FF8800` keeps the selected-register read-back.** `$FF8802` byte read
  answers `$FF`, word read `$FFFF`; `$FF8800` still returns the selected register for the ROM's
  `Giaccess`/port-A shadow and Hatari (`psg.c:510–514`). Both oracles float `$FF8802` (Hatari
  `psg.c:531–535`; Steem answers only when `!(ad_byte & BIT_1)`). **Uncertainty kept:** the datasheet read
  mode names the data port; the die is not probed. Odd aliases and the byte-as-SCNTL convenience stay named.
- **Shifter `$FF8260/61`: store the full latched byte, read back masked to bits 0–1 (`& 0x03`).** Hatari
  STE `Video_Res_ReadByte` masks both; only bits 1–0 select the mode; a word read composes both masked
  lanes; `$FF8264/65` is unchanged. **Uncertainty kept:** the latch may be narrower on silicon (not probed);
  `$FF820A`'s unused read bits and `$FF8262/63` latches remain named divergences.
- **Palette storage/read-back is 12-bit (`& 0x0FFF`) after the SCU's byte duplication.** `$A5A5` reads
  `$05A5`; a byte `$FF` writes `$FFFF` then reads `$0FFF`; journal and anchor carry the masked value.
  Hatari masks STE writes/reads (`video.c:5402–5426`; ST `$777`); the paint already used 12 bits. **Uncertainty
  kept:** no die-level probe; ST's 9-bit view is not modelled. **Fixture trap:** tests that generated 16-bit
  palette words (e.g. `step * 0x0101` in a timing raster) lose the top nibble and repeat steps under the
  mask — regenerate distinct 12-bit words (e.g.
  `((step & 0x0F) << 8) | (((step >> 4) & 0x0F) << 4) | (step & 0x0F)`) rather than patching expectations.
- **A law-only ruling still gets comments and design text.** The idle-image ruling changes no code: record
  its rationale and oracle disagreement at `NoReadImage`/`ReadRegister` in `SystemControlUnit.Surface.cs` and
  in the owning design section's ruling table. Code comments and the design doc are where the next reader
  looks; a closure record alone is not enough.
- **A width ruling also reaches a sibling check that lands while the branch is open.** After merging
  `origin/main`, grep every harness check for the narrowed registers and run each newly landed check the
  ruling touches: an inbound check written under the old law compiles cleanly and fails at runtime (FDC poll
  rows staging `$FF8604` with `bytes: true` now bus-error under word-only U300). Convert its stages and
  expectations to the ruled width (word cycles, low-byte value kept, lane metadata updated), then run the
  check and the fold check on the merged tip; a pre-merge gate stamp covers none of the inbound check.
  Resolve a shared brief conflict to the landed session's final copy, not back to your older prose.
- **The reciprocal collision: a ruling lands while your own suite is open and edits your check file and brief.**
  A peer ruling ticket can add its own rows to the same `check-io-widths` file and rewrite the brief, so the
  conflict is semantic, not just textual. Take upstream's edited file as the base and re-apply only your
  structural changes (partial split, section calls, removed note method) on top; then move the suite to the new
  law: retired divergence ids leave `io-widths-divergences.tsv`, their registry rows change class/outcome/law,
  the pinned divergence count and `IoWidthChecks.Registry.cs` messages follow, and block rows that expected the
  old law (byte acceptance, full 16-bit palette read-back, unmasked mode byte) are rewritten to the ruling.
  **Never keep deriving a set from a divergence id the ruling retired**: derive the address set from the
  oracle rows (e.g. the word-only U300 set = even `SIZE_WORD` rows plus even `IoMem_VoidRead` aliases) so the
  block row still has a data source after the divergence row is gone.
- **The table-driven boundary suite's laws live in TSV data, not in C# address lists.**
  `io-widths-registry.tsv` (columns `from to class read write divergence law`) classifies every byte address
  the transcribed oracle rows expand to exactly once, plus explicit block-sweep extensions; the check pins the
  oracle expansion count, row count and missing/duplicate counts, classifies each address through `Machine`
  (answer vs bus fault; accept/ignore/fault stores), enumerates the layer-1 `HasReadNet`/`HasWriteNet` nets
  from `SystemControlUnit`, and probes each writable net one fresh machine each (a live counter register moves
  between a write and a later read on a shared script). `io-widths-divergences.tsv` (`id addresses law oracle
  pointer note`) holds the residual disagreements; the check prints the notes and asserts derived id set ==
  recorded ids and each row's address set == the addresses whose registry rows name its id. When a ruling
  resolves one, update both data files and the pinned counts in the same commit; the mutation campaign must
  drop/replace anchors that name the retired row (e.g. a removed `D9` token matches zero times and proves
  nothing) and re-run before the gate.
- **Never issue a file edit and its `git add` / `git rebase --continue` in one parallel tool call**: the calls
  run concurrently, so the stage can capture unresolved conflict markers and land them in a commit. Resolve in
  one call, `grep '<<<<<<<'` in the next, then stage and continue.

## `tas $FF8A3C` is the guest's blitter wait

EmuTOS's VDI `hwblit_raster` (`vdi_raster.c`) runs every hardware blit in no-HOG mode and polls:

```
lea $FFFF8A3C,a0
0: tas (a0)
   nop
   bmi.s 0b
```

- TAS's N/Z flags come from the byte **as read**, before bit 7 is set (`TestAndSetAsync` in `M68000.Scripts.cs`:
  `Alu(AluRow.R15, …, operand, …)` on the read byte, then the `|$80` write). If the status byte reads non-negative
  the loop exits; the TAS's own write then sets BUSY again with a count of 0, which the blitter clears at once
  (`ControlWrite`: `_yCount == 0` → `_control &= 0x20`). So a healthy wait exits on the first read after the
  transfer completes.
- **A guest frozen in a three-instruction `tas (a0) / nop / bmi.s` loop** — `pc` pinned in `vdi_raster.o`, the last
  VDI call in `--vdi-log` a `vro_cpyfm` (opcode `0x6d`), the screen painted in wrong colours — means the byte read
  is not the live status byte. Read the blitter registers at the end of the run (`Busy`, `_control`, X/Y counts,
  `skew`): `Busy` can read false while the CPU's N flag is 1, which is the signature of a lane mismatch (the SKEW
  byte carries FXSR `$80`; any FXSR blit — e.g. the AES's repaint after dismissing an alert, SKEW `$C0` — reads as
  BUSY for ever).
- **Kill the innocent suspects first**: a genuine long wait can be a blit with `Y COUNT = 0` (both this model and
  Hatari treat 0 as 65 536 lines) or a HOG transfer behind a `STOP`; read the counts before blaming the bus.
- **A fix to a polled status byte is guest-visible** and moves the fold pair — the guest now actually waits for
  BUSY instead of racing past every FXSR blit. Quote both boots (colour and mono) and wait for the owner's word
  before editing the bar (`the-st-handoffs` `references/fold-blessing.md`).

## Catching the hang in the harness

- `boot --frames 1300 --click 36 30 --probe-every 25 --ring --vdi-log <file>`: the ring's last 40 instructions name
  the loop, `--vdi-log`'s last line names the VDI call, and the nearest address in `etos256uk.sym` names the module
  (`vdi_raster.o`). The harness `--click` opens an alert only with a quick double click — see `the-st-host-layer`.
- `--screen-out` is captured at the **end** of the run, not at the settle: render the 32 000 bytes at `$F8000` as
  320×200 ST low-res (4 planes, 20 groups of 4 words per line, 160 bytes a line; EmuTOS desktop palette 0 = white,
  2 = green, 15 = black) to see the screen at the stop.
- A temporary env-driven second click in `BootCommand` (walk the pointer to the button, press, release) is fine to
  diagnose; revert the file before committing (the committed witness is the gate row).
