# #350 — the five width/lane rulings: rationale in code and design — after-record

**Ticket** #350, the five open width/lane decisions from `#340`'s record §2.3. The owner ruled on
2026-12-15, on the recommended options: **`1: C1, 2: C1, 3: C2, 4: C2, 5: C2`**. The instruction was to
**register each decision's rationale in code comments and design documents, and to preserve the
information that we were not sure of these behaviours.** Every ruling is therefore recorded as a
model law with its evidence and its remaining uncertainty, not as a claimed die measurement.

**Base:** `origin/main` at `73042fb` (`Merge PR #352 from 341-video-roles`); #341 landed just before this
work, so `#340`'s old `$FF8205/07/09` role note is already resolved and is no longer printed by
`check-io-widths`. Fold constants in `scripts/cpu-shape-check.sh` were read on this tip before measuring.
**In it:** the five rulings, their code/design/test changes, and the preserved uncertainty.
**Not in it:** #348 (table-driven bus-boundary suite — brief in `the-st-348-bus-boundary-suite.md`, updated
for these rulings), #349 (polled-status suite — brief in `the-st-349-io-poll-suite.md`), #341's role work,
#342–#344, #331–#335, the corpus.

## 1. The five rulings — what was decided, why, and what is still uncertain

| # | Ruling (owner, 2026-12-15) | Rationale / evidence | Uncertainty kept in code and design | Where it now lives |
|---|---|---|---|---|
| **1** | **U300 is word-only.** A byte access to `$FF8604/06` and its `A1` aliases `$FF8608/0A/0C/0E` raises `BERR` at the SCU decode before `Disk.Register`; word cycles are valid. | Hatari marks the pair `SIZE_WORD` (`ioMemTabST.c:74–75`, `ioMemTabSTE.c:126–127`) and its FDC/DMA handlers bus-error `SIZE_BYTE` (`fdc.c:4737–4742`, `4824–4829`, `4986–4991`, `5036–5041`); Steem `ior.cpp:286–288` requires the word mask; `research/dma-controller-implementation.md` §4.6/§5.8 records the byte-access bus error as documented; EmuTOS uses word access (`bios/floppy.c:1597–1608`). | U300's 40-pin symbol has `D0–D15`, `A1`, `R/W`, `FCS`, `CLK` — **no byte strobes and no `BERR` pin**; the chip cannot distinguish byte from word itself. The fault is assumed to be U400's decode, not a measured silicon fact (no decap/scope). Layer 1 still sees a byte/index; the width rule is layer 2. | `SystemControlUnit.AccessShifterOrDma` U300 cases; `design/disk-path.md` §4 “Ruled” note; `design/system-control-unit.md` §19; `check-io-widths` row 9. Disk harness rows converted from `.MoveB`/`.LoadB` to `.MoveW`/`.LoadW` (CheckDisk 56, CheckBus 4, CheckSpool 4). |
| **2** | **One global idle image `$FF`** for every no-read-net hole, including Hatari STE's `VoidRead_00` holes (`$FF820B`, `$FF8262–63`, `$FF8266–7F`). **No code change.** | `#133`'s declared block law (`NoReadImage = 0xFF`, `ReadRegister`). The drawings give these addresses no `R…` net. The oracles do not agree on a value: Hatari's generic `IoMem_VoidRead` is `$FF` (`ioMem.c:876–888`), Steem defaults `d16 = $FFFF` (`ior.cpp:51–60`), while Hatari STE's `IoMem_VoidRead_00` returns `$00` (`ioMem.c:896–908`, `ioMemTabSTE.c:98,121,124`) and Steem's STE unused ranges mix `$00`/`$FE` (`ior.cpp:105–113`). | The real floating value is unrecorded; no read net exists. One rule is simpler than carving holes. The STE `$00` variant remains a named divergence, not a hardware fact. `$FF8262/63` remain modelled Shifter latches (Hatari voids them) and `$FF820A`'s unused bits 2–7 remain stored low (oracles force high) — not ruled. | `SystemControlUnit.Surface.cs` `NoReadImage` doc comment; `design/system-control-unit.md` §19; `check-io-widths` note. |
| **3** | **PSG data-port reads float `$FF`.** `$FF8802` (and data-port aliases) return `$FF` on a byte read, `$FFFF` on a word read; `$FF8800` still returns the selected register. | Hatari `PSG_ff8800_ReadByte` returns selected (`psg.c:510–514`) but `PSG_ff880x_ReadByte` returns `$FF` (`psg.c:531–535`); Steem answers only when `!(ad_byte & BIT_1)` (`ior.cpp:437–467`). EmuTOS's `Giaccess` (`bios/sound.c:101–106`) and `set_psg_porta` (`bios/floppy.c:1411–1412`) read `$FF8800` back, and Hatari agrees there. | The datasheet's read mode names the **data port**, so the oracles' `$FF` at `$FF8802` is accepted as family bus law, not a die measurement; the part has not been probed. `$FF8800`'s read-back is ROM-backed, not a datasheet sentence. Odd PSG aliases and `$FF8900`'s byte-as-SCNTL convenience remain named divergences. | `Sound.Register` data-port read returns `0xFF`; `SystemControlUnit.cs` PSG branch comment; `design/sound-path.md` §3.4; `PsgChecks.TheRegisterFile`; `check-io-widths` row 7. |
| **4** | **`$FF8260/61` store the full latched byte but read back masked to bits 0–1 (`& 0x03`)**; `$FF8264/65` unchanged. | Hatari STE `Video_Res_ReadByte` masks both with `0x03` (`hatari/src/video.c:5310–5327`), only bits 1–0 select `Raster`/`Mode`; a word read composes both masked lanes (`$FF` in 8260 / `$FE` in 8261 reads `$0302`). | Storage is kept full (a `$FF` write latches `$FF`, read-back `$03`); the latch itself may be narrower on silicon — not probed. Value 3 remains declared approximate. **Not ruled**: `$FF820A` unused bits 2–7 and `$FF8262/63` latches — both remain named divergences. | `Video.RegisterShifter` read mask; `SystemControlUnit.cs` Shifter branch comment; `design/video.md` §4; `check-io-widths` row 6. |
| **5** | **Palette storage/read-back is 12 bits.** Every write is masked to `$0FFF`; storage, journal, anchor and read-back are masked; byte writes still duplicate into both halves first (`$07` → `$0707`, byte `$FF` → `$0FFF`). | The 1040STE has 4096 colours (R 11–8, G 7–4, B 3–0); Hatari masks STE writes/reads (`video.c:5402–5426`; ST `$777`), and STe-detection writes `$FFFF` expecting the masked answer; the paint already used 12 bits. | No die-level probe; ST's 9-bit `$777` view is not modelled. The old 16-bit latch only returned what it stored (`$A5A5` now reads `$05A5`). `CheckPalette.StepWord` changed from `step * 0x0101` to distinct 12-bit words so the timing raster keeps its distinct steps. | `Video.RegisterPalette` mask (journal/anchor/read-back); `SystemControlUnit.cs` palette branch comment; `design/video.md` §4; `check-io-widths` row 10. |

## 2. The preserved uncertainty — the short list

These sentences are copied into code comments and design §19 so later sessions do not mistake a ruling
for a measurement:

- **U300 (1):** the 40-pin symbol has no byte strobes and no `BERR` pin; the byte-access fault is
  documented by the study/oracles, and **assumed** to be U400's decode. No decap or scope reading.
- **Idle image (2):** no read net exists; the real floating value is unrecorded; Hatari's STE `$00` is a
  deliberate special case, Steem's unused STE ranges differ again; one global `$FF` law chosen.
- **PSG (3):** the datasheet's read mode names the data port; both oracles float `$FF8802` while the ROM
  needs `$FF8800` read-back; the die has not been probed.
- **`$FF8260/61` (4):** storage full vs read-back masked is our model; latch width on silicon is
  unprobed; `$FF820A` and `$FF8262/63` are deliberately left as named notes.
- **Palette (5):** no die-level probe; ST's 9-bit mode not modelled.

The four remaining `check-io-widths` notes (down from nine after #340/#341) are: `$FF820A` read-back,
the `$FF820B`/`$FF8262–63`/`$FF8266–7F` idle/void family, odd PSG/ACIA aliases plus `$FF8900`, and the
`$FF9000`/`$FF9204–10`/`$FFFA30–3F`/`$FFFC21–3F` gaps/RTC.

## 3. Files and test changes

- **Product code:** `src/TheST.Machine/Chips/SystemControlUnit.cs` (decision 1 width fault; decision 3
  PSG comment; decision 4 Shifter read-back comment; decisions 4/5 SCU branch comments; decision summary
  in the bus-section header); `SystemControlUnit.Surface.cs` (decision 2 rationale at `NoReadImage`);
  `Sound.cs` (decision 3 data-port read returns `0xFF`); `Video.cs` (decision 5 palette mask + doc
  comment; decision 4 `RegisterShifter` read mask + comment).
- **Tests:** `IoWidthChecks.cs` — new sections 9 (U300 byte faults / word answers) and 10 (palette 12-bit),
  section 6 mode-pair mask row, section 7 PSG data-port reads, and the residual note list reduced to 4.
  `PsgChecks.cs` — the register-file data read now expects `$FF`, address read still `$C3`.
  `CheckDisk.cs`, `CheckBus.cs`, `CheckSpool.cs` — all `$FF8604/08/0C` device-window accesses converted to
  word cycles (`MoveB`→`MoveW`, `LoadB`→`LoadW`); the machine still gets the same low-byte values and the
  same commands. `CheckPalette.cs` — `StepWord` produces distinct 12-bit values, so the Spectrum-512
  timing raster keeps its timing discrimination under the 12-bit latch. `CheckVideo`/`CheckPicture`
  already used 12-bit palette words (`$0707`/`$0111` pattern) and stay green.
- **Merge with #349 (while this branch was open):** `origin/main` gained #349 (`check-io-polls`,
  `IoPollChecks.cs`, `io-polled-status.tsv`) and its final brief. The only conflict was
  `docs/handoffs/the-st-349-io-poll-suite.md`; resolved to main's final EXECUTED version (the #349 brief
  was not ours to change). #349's FDC poll rows used byte accesses at `$FF8604`; under #350 decision 1
  they are converted to word cycles (6 accesses in `IoPollChecks.cs`) and the `fdc-status` row's lane
  metadata says `word (status byte in low lane; oracle SIZE_WORD; #350 word-only)`. `check-io-polls`
  passes after the merge: **15 table rows, 8 devices, 67 assertions**.
- **Design:** `design/system-control-unit.md` §18.2 updated and **§19 added** (the table above plus the
  evidence/uncertainty per ruling and the four remaining notes); `design/disk-path.md` §4 note;
  `design/sound-path.md` §3.4; `design/video.md` §4 (table rows + #350 correction block).
- **Briefs:** `docs/handoffs/the-st-348-bus-boundary-suite.md` updated for the post-#350 state so the
  next bus-boundary suite encodes the rulings, not the old open questions; the `#349` brief stays
  main's final executed copy (merged conflict resolved to main).

## 4. Verification

Direct checks run on the branch before the full gate (Debug build):

| check | result |
|---|---|
| `check-io-widths` | **PASS — 30 `ok`, 0 FAIL, 4 named divergence(s)**, table and bus rows agree; rows 9/10 and the mask/PSG rows pass |
| `check-sound` | PASS |
| `check-video` | PASS |
| `check-palette` | PASS (after `StepWord` now writes distinct 12-bit words) |
| `check-picture` | PASS (12-bit palette words unaffected) |
| `check-disk` | PASS (all disk window rows now word cycles) |
| `check-bus` | PASS |
| `check-spool` | PASS |
| `check-scu-registers` | PASS |
| `check-controllers` | PASS |
| `check-io-polls` (after merging `origin/main`'s #349) | PASS — 15 table rows, 8 devices, 67 assertions |

The full gate stamp was taken before merging `origin/main`'s #349; after that merge, `check-io-polls`
(updated for the #350 word-only U300 rule) and `check-io-widths` were re-run and pass; the merge
changed no other product or harness path used by the gate.
**Full gate:** `scripts/validate.sh` at `runs/20261215T233232Z` — **all rows PASS except G8** (the
frame-budget host reading): `io-widths` PASS (30 ok, 0 FAIL, 4 notes), `sound`, `video`, `picture`,
`palette`, `disk`, `bus`, `spool`, `scu-registers`, `scu-trace`, `mfp-trace`, `gpip-*`, `acia`,
`controllers`, `drive-sound`, `resampler`, boot, L1, G9, G1, G2, G3, G5, G6, G7 all green. **G8:**
`9.79 ms a frame of 20.03 (budget 7.00, 7.24 on the desktop)` — n 1254, 38 154.8 pops a frame; a
standalone Release repeat immediately after gave `7.99 ms` (desktop `7.11 ms`, n same, desktop 864). The
same ambient host-budget failure was recorded in `#340`'s post-blessing shape gate (§9 of
`the-st-340-after-the-oracle-sweep.md`: 7.80 ms); the functional readings (desktop 864, pops 38 154.8
and instructions 7 959 723) are unchanged, so this is not a machine-behaviour move. `scripts/validate.sh`
therefore ended with its summary `FAIL — see the rows above`, with G8 the only failing row.
**Fold check:** both pairs match the blessed bar exactly, so **no fold bless is needed**:
- colour (gate `boot/run.state`, 1 400 frames): `6ab59f69dbd15f374b832318cc058d0c6a5dcd9531727fd20fab25ef96630269` /
  `ba2b2d98a9336a5ed6e321f36587fdc322e03c2782c7f4d49792a8cb3cb49560`, desktop 864, 38 154.8 pops,
  7 959 723 instructions;
- mono (standalone Debug `boot --frames 1400 --monitor mono`): `a7714bb58d7f75cbb833b5766f22de67ff553379b3fb1c9244cd39b272e6e047` /
  `1fd9b6fd7c967d6387e24e70e42909da634907ce7b96fa7d8998e409e8b8b0c5`, desktop 929, 41 216.5 pops,
  8 378 085 instructions.
None of the five rulings is on the boot path's guest-visible reads, measured as the pairs above.

## 5. Next

- **#348** (table-driven bus-boundary suite): start from the updated brief; its divergence registry now
  has the four remaining notes and its FDC/DMA rows assert the #350 word-only fault, PSG `$FF8802` float,
  `$FF8260/61` mask and palette 12-bit mask as decided laws.
- **#349** (polled-status suite): independent; brief updated for the same rulings.
- Both fold pairs must match the bar on the tip (`scripts/cpu-shape-check.sh` constants); no fold blessing
  is expected because none of the five decisions is on the boot path's guest-visible reads (measured
  below).
