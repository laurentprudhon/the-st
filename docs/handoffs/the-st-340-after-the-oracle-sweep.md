# #340 — the oracle sweep: every IO register's width and byte lane — after

**Session** 2026-12-14/15, branch `340-oracle-lane-sweep` from `origin/main` at `b43f5fd` (`Merge pull request #336 from laurentprudhon/after-m1-six-reports`). Host the laptop (12th Gen Intel i7-12700H × 20). Brief: `docs/handoffs/the-st-340-oracle-lane-sweep.md`.

**In this record:** the transcribed oracle table (`tools/validation-harness/io-widths-oracles.tsv`), the diff against `SystemControlUnit`'s decode, the new `check-io-widths` rows (red-first on `origin/main`, green on the branch), the product fixes the sweep found, the polled-status table, the fold movement quoted for the owner's word, and the residual divergences named rather than smoothed over.

## 1. The transcribed table

`tools/validation-harness/io-widths-oracles.tsv` (463 data rows) is generated from the two vendored oracles in `/opt/data/the-st` (never copied into the tree):

| source | rows | what it is |
|---|---|---|
| `hatari-st` | 140 | `hatari/src/ioMemTabST.c` — every `{address, span/width, read handler, write handler}` entry |
| `hatari-ste` | 193 | `hatari/src/ioMemTabSTE.c` — the STE table the 1040STE model is graded against |
| `steem` | 130 | `steemsse-V4.2.0_R10/steem/headers/device_map.h` — address, byte/word/long, description, access |

Hatari's width histogram (ST + STE): **224 `SIZE_BYTE`, 95 `SIZE_WORD`, 4 `SIZE_LONG`, 10 void spans** (30/26/2/12/14/448-byte runs etc; the span field is kept in the table). The table carries the source line for every row (`ioMemTabSTE.c:195–198` for the four blitter byte fields; `:126` for `$FF8604` `SIZE_WORD`; `:119–123` for `$FF8260/61` and `$FF8264/65`; `:142` for `$FF8900` `SIZE_WORD`; `device_map.h:276` for Steem's `$FF8A3C` byte Line Number register). `check-io-widths` asserts the row counts, the histogram and those canonical rows, so a silent edit to the table is a failure.

The two oracles' shapes, as the brief asked, are noted in the table's header:
- **Hatari** decomposes word/long accesses into per-byte handler calls (`ioMem.c:20–32`, `IoMem_wget` calls handler at `idx` and, when it differs, `idx+1`; a bus error only when every byte of the access bus-errors), and expands a `SIZE_WORD`/`SIZE_LONG` row over its span (`IoMem_Init`'s `addr < Address + SpanInBytes`).
- **Steem** builds a word for every device (`ior.cpp:51–120`, `:629`) with `hibyte`/`lobyte`; the byte lane pick is `io_read_b`'s even → HI / odd → LO (`ior.cpp:1094`), writes use `uds`/`lds` (`iow.cpp:1092`). Its `case 0x86` explicitly faults a byte access to `$FF8604/06` (`ior.cpp:285`).

## 2. The diff against our decode, and what changed

### 2.1 Found and fixed (red-first rows in `check-io-widths`)

1. **`$FF8207`/`$FF8209` were read nets in the chip API but not routed by the bus decode.** `HasReadNet` and `ReadRegister` answer the video counter's middle and low bytes (and `check-scu-registers`' chip-level row was green), but `AccessShifterOrDma`'s switch had no case for them, so a guest's `move.b $FF8207` answered the idle image `$FF` while `scu.VideoAddress` ran. The switch now has the pair; the row reads the counter at line 39 through the bus (base `$023400`, 15 and 20 groups: `$023478` / `$0234A0` → middle `$34`, low `$A0`). **This is the trap-1 shape again: the chip contract passed while the bus path was wrong.**
2. **The MFP's even-lane row tested a word read while calling it a byte read** (`check-gpip-port`'s `bench.Read(1 * Step, 0xFFFA00)` used the default word form). A word cycle asserts both strobes, so LDS reaches the MFP (`DS` is tied to the lower strobe) and the select `A1–A5` (no A0) names the odd register beside the even address: the register is in the low byte, the high byte floats `$FF`. Both oracles agree (`hatari ioMem.c` wget decomposition; Steem `ior.cpp:855` checks `lds`). `AccessIo` now faults only a **byte** access at the even address; the word path selects `(index | 1)` and composes `$FF00 | answer` on a read. `check-gpip-port` gained a real `bytes: true` byte row, a word-read row (`$FFFA00` → `$FFFB` at rest) and a word-write row (`move.w #$FFA5,$FFFA02` → AER `$FFFA03` = `$A5`). Design correction added to `design/timers-and-events.md` §6.
3. **A word cycle at the even base of the SCU byte-register block (`$FF8000–$FF823F`) reached only one lane.** The 68000 has no A0: a word cycle puts the even byte on D15–D8 and the odd byte on D7–D0 and asserts both strobes; the oracles decompose it into two byte accesses. `AccessShifterOrDma` now has `LaneByte`: a word access passes the high byte to the even address and the low byte to the odd address (read composes both; a no-read-net byte leaves the `$FF` idle image), and the existing switch kept for byte accesses. Rows: word write `$FF02` at `$FF8200` → byte `$FF8201` = `$02`, word read `$FF02`; word write `$A55A` at `$FF820A` → byte `$FF820A` = `$A5`, word read `$A5FF`.
4. **The Shifter's two byte pairs took the low byte of a word write and lost the low lane.** `$FF8260/$FF8261` (GLUE mode / Shifter-only plane mode) and `$FF8264/$FF8265` (no-prefetch / prefetch scroll) are two `SIZE_BYTE` rows each in Hatari STE; a word cycle now lands the high byte in the even register and the low byte in the odd register, and a word read returns both bytes (`$0101` and `$0507` rows).
5. **The PSG's even ports took the low byte of a word write, and the odd shadow was treated as a word lane.** A word write at `$FF8800`/`$FF8802` now uses the high byte (`PSG_ff8801_WriteByte`'s `SIZE_BYTE` guard in Hatari is the oracle shape: the odd shadow is byte-only), and a word read answers the even port on the high lane with `$FF` in the floating low lane (`$22FF` after selecting R7 and writing it `$22`; `$34` data write lands the selected register from the high byte).
6. **The ACIAs' even registers took the low byte of a word write.** `$FFFC00`/`$FFFC04` (and the keyboard/MIDI data registers at `$FFFC02`/`$FFFC06`) now take the high byte on a word write (`$9600` → ÷64, `$1500` → ÷16; row reads `Divisor` 64/16) and a word read composes status `$02` above and the floating `$FF` below (`$02FF`).

The blitter's four byte fields and word registers (`$FF8A00–$FF8A3F`) are the known-correct example the sweep starts on: all four rows pass on the parent and on the branch; the table's own encoding is proved there (`$02/$05/$0205`, `$23/$85/$2385`, byte write to a word register dropped, `$FF8A3E` zero, no fault).

### 2.2 Harness scripts that shared the same word/byte confusion

- `PsgChecks.Bench` and `BlockChecks.Bench.Register` staged PSG stores as **word** steps at the even `$FF8800`/`$FF8802` addresses (the default `Byte: false`); they were relying on the old low-byte use of word values. They now stage `Byte: true` (the 68000's `move.b` at an even port), and `check-sound` is green again.
- `ChipTrace.BuildScript` wrote/read the sync selector `$FF820A` and the Shifter's `$FF8260/62/64` with word steps while its comments describe byte stores. It now uses `WriteByteTo`/`ReadByteFrom` there. The MFP scripted golden is **unchanged** (the script's intended behaviour is restored); the SCU scripted golden moved one line (the job's byte read of `$FF820A` now answers `$0002`, not the duplicated word `$0202`) and was re-blessed through the instrument (see §5).

### 2.3 Residual disagreements — named, not changed

`check-io-widths` prints these as counted `note`s (§9 in the check output), so the next reader encounters them as decisions:
- `$FF8205/07/09` roles: our die study draws `RVIDBHL` at `$FF8205` and the counter pair at `$FF8207/09`; both oracles put the STE screen-base low byte at `$FF820D` and a writable video pointer at `$FF8205/07/09`. The block's read-net law stands; the sweep fixed the missing bus routing of `8207/09`.
- `$FF820A` read-back: the model returns the stored byte; Hatari/Steem OR bits 2–7 to 1 (unused bits read high). Interlace is deliberately not modelled (`design/video.md`, 2026-11-21).
- `$FF820B`, `$FF8262–63`, `$FF8266–7F`: the block leaves the idle image `$FF` at no-read-net addresses; Hatari STE's `IoMem_VoidRead_00` answers `$00`. #133's idle-image law stands.
- `$FF8260/61` read-back: the model returns the latched byte; Hatari STE masks to bits 0–1. `$FF8262/63` are modelled Shifter latches where the oracle voids them.
- `$FF8604/06` and their A1 aliases `08/0A/0C/0E`: our decode accepts a byte access through the CPU's normalized low lane; both oracles bus-error byte accesses to the word-only U300 registers. The die study leaves U300 without data strobes (D0–D15, A1 only) and the existing disk rows deliberately use byte stores; not changed in this ticket — a good candidate for a follow-up ruling.
- `$FF8801/03` and `$FFFC01/03/05/07`: the model mirrors the PSG port / ACIA one byte above (`design/input-path.md` §2, `check-acia`'s alias); both oracles treat the odd byte as void. Recorded.
- `$FF8802` read: the model returns the selected PSG register (`design/sound-path.md` §3); Hatari/Steem return `$FF` at the data port; `$FF8900`'s byte-as-SCNTL convenience is the same family.
- `$FF9000`, `$FF9204–$FF9210` gaps, `$FFFA30–3F` mirror, `$FFFC21–3F` RTC: the model answers the port block's whole window with idle, mirrors the MFP block at `$FFFA30`, and faults the absent RTC; Hatari STE voids `$FF9000`/RTC and lists only the port addresses, Steem's `joy.c` returns Illegal for gaps. Model choices in design; none is in the corpus's boot path.
- Palette read-back: the model stores the full 16-bit word (`$FF8240` readback `$A5A5`); Hatari masks STE writes to 12 bits (`$FFF`); the paint uses 12 bits. Recorded for the next palette ticket.

> **Ruled 2026-12-15 by #350:** the owner answered the five width/lane questions (U300 byte access,
> STE `VoidRead_00` holes, PSG `$FF8802`, `$FF8260` mask, palette read-back) as `1: C1, 2: C1, 3: C2,
> 4: C2, 5: C2`. The rationale and remaining uncertainty are in `docs/handoffs/the-st-350-after-width-rulings.md`
> and `design/system-control-unit.md` §19; `check-io-widths` now prints 4 residual notes (after #341
> removed the role note and #350 settled the other four).

## 3. Red-first — the new rows on the parent

The check and table were copied into a throwaway worktree at `origin/main` (`b43f5fd`) and run against the parent source. Parent (`io-widths-parent.log`): **12 FAIL assertions**, branch: **24 ok, 0 FAIL, 9 named notes**. The parent's FAIL lines, quoted:

```text
FAIL  a byte read at $FFFA00 faults — DC0 is not decoded and DS is tied to LDS — answered $0000, 4 fault(s)
FAIL  a word read at $FFFA00 answers GPIP on the low lane with the floating high lane — both oracles agree — word answered $0000 (wanted $FFFB: hatari ioMem.c wget decomposes, Steem ior.cpp:855 checks lds)
FAIL  a word write at $FFFA02 lands its low byte in AER ($FFFA03) — the 68000's word asserts both strobes — AER byte=$0000, word=$0000 after `move.w #$FFA5,$FFFA02` (wanted $A5 / $FFA5)
FAIL  the guest reads the running video counter's middle and low bytes — not the idle image $FF — $FF8207=$00FF (wanted $34), $FF8209=$00FF (wanted $A0); scu.VideoAddress=$0234A8 (design: base + (line−39)×160 + groups×8)
FAIL  a word write at $FF8200 lands its low byte in $FF8201 (VIDBH) — the odd register sees LDS — byte $FF8201=$0000 (wanted $02), word $FF8200=$00FF (wanted $FF02)
FAIL  a word write at $FF820A takes the high byte for SYNCSEL — the 8-bit register on D15–D8 — byte $FF820A=$005A (wanted $A5), word=$5A5A (wanted $A5FF; Hatari STE's $FF820B VoidRead_00 would make the low byte $00 — named divergence)
FAIL  a word write at $FF8260 lands the GLUE mode above and the Shifter-only mode below — 8260=$0001 (wanted 01), 8261=$0000 (wanted 01), word=$0001 (wanted 0101)
FAIL  a word write at $FF8264 lands the no-prefetch scroll above and the prefetch scroll below — 8264=$0007 (wanted 05), 8265=$0000 (wanted 07), word=$0007 (wanted 0507)
FAIL  a word write at $FF8800 selects with its high byte — R7 ($22), not R0 ($11); word read hosts it — byte $FF8800=$0011 (wanted $22), word=$0011 (wanted $22FF)
FAIL  a word write at $FF8802 writes the selected register with its high byte ($34, not $00) — selected register read back $0000 (wanted $34)
FAIL  a word write at $FFFC00/$FFFC04 programs each ACIA from its high byte ($96 → ÷64, $15 → ÷16) — keyboard divisor 1, MIDI divisor 1 (the low byte $00 would have left both at ÷1)
FAIL  word reads answer the status byte above and the floating low lane $FF — $FFFC00=$0002, $FFFC04=$0002 (wanted $02FF: status $02, low lane $FF)
```

(The first parent line fails on the count too because the parent faults all four accesses in that script; the branch has one fault, exactly the byte read. The parent's `check-gpip-port` even-lane row also had to be corrected: it had asserted the word read faulted while its message said byte.)

## 4. Polled-status table — where the next hang would come from

One line per device, in the order the sweep's §3.4 asked, with what an inverted/always-set bit would freeze:

| device | polled byte/lane | the bit(s) and the wait loop | if stuck |
|---|---|---|---|
| **Blitter** | `$FF8A3C` (even byte, high lane) | bit 7 `BUSY` (+6 `HOG`, 5 `SMUDGE`, 3–0 line); EmuTOS's `tas $FF8A3C` / `jbmi` (`vdi_raster.c:402`) is the cancel-repaint loop; the AES starts no-HOG and polls; completion also reaches MFP `GPIP3` (bit 3, level, edge via AER bit 3) | `BUSY` stuck 1 freezes the wait loop for ever (the #330 report); stuck 0 makes the guest race/start overlapping blits — a picture defect, not a hang |
| **FDC / DMA** (`$FF8604` window, `$FF8606` status) | `$FF8604` byte window (FDC status, model low lane) and `$FF8606` DMA status; `GPIP5` (MFP bit 5) is `FDINT`/ACSI `_IRQ` active low | WD1772 status: 0 `BUSY`; 1 `Index` (type I) / `DRQ` (type II/III); 2 `Track0` / `LostData`; 3 `CRC`; 4 `SeekError` / `RecordNotFound`; 5 `RecordType`/Spin-up; 6 `WP`; 7 `MotorOn` (`Floppy.cs`'s `FdcStatus`); DMA status: 0 error=0, 1 count-not-zero, 2 `DRQ`; TOS/EmuTOS poll status and wait on `GPIP5` with timer timeouts | `BUSY` stuck 1 stalls every command until timeout; `DRQ`/count-not-zero stuck 0 makes a sector transfer end immediately/error; `GPIP5` never asserting makes the disk probe time out (4-second retry at boot) rather than freeze; `INTRQ` stuck asserted interrupts for ever if unmasked |
| **MFP** | `GPIP` `$FFFA01` (odd); `IPRA` `$FFFA0B` (high byte), `IPRB` `$FFFA0D` (low byte), `IERA`/`IERB` `$FFFA07/09`, `IMRA`/`IMRB` `$FFFA13/15` | `GPIP5` FDC/ACSI (active low), `GPIP7` `XSINT`/mono detect, `GPIP4` keyboard/MIDI IRQ; the pending bits in `IPRA`/`IPRB` (channel mapping: `GPIP0–3` → 0–3, `GPIP4–7` → 6, 7, 14, 15; the timers and USART own the rest); writes `IPRA/IPRB` are `old & written` (clear), `IERA/IERB`/`IMRA/IMRB` enable/mask; EmuTOS `timeout_gpip` spins on `GPIP5` and polls `IPRA/IPRB` for timers | pending bit stuck 1 = level-6 IRQ storm (never acknowledged/cleared); stuck 0 = the guest waits out its timeout (or for ever in a bare `btst`/`beq` loop); `GPIP5` stuck high/low breaks the floppy probe's timeout; `GPIP7` stuck edge repeats the mono/DMA-sound branch |
| **Keyboard ACIA** | `$FFFC00` status (even byte, high lane) | bit 0 `RDRF`, 1 `TDRE`, 2 `DCD` (tied low), 3 `CTS` (tied low), 4 `FE`, 5 `OVRN`, 6 `PE`, 7 `IRQ` (level → `GPIP4`, MFP source 6); EmuTOS sends by waiting `TDRE`, receives by waiting `RDRF`; master reset `$03` leaves `$02` | `TDRE` stuck 0 hangs any transmit loop (no key report, no command ack); `RDRF` stuck 1 feeds phantom bytes / never drains; `IRQ` stuck 1 is a level interrupt storm on channel 6 |
| **MIDI ACIA** | `$FFFC04` (same eight bits, same wait loops; ÷16) | same as keyboard; `IRQ` shares GPIP4 through the wired-OR | same; a stuck `RDRF` on the idle MIDI link is a phantom-byte loop |
| **STE sound DMA** | `$FF8901` `SCNTL` bit 0 play / bit 1 repeat (odd byte); `$FF8909/0B/0D` read-only counter; `GPIP7` `XSINT`/mono detect (bit 7), `Timer A` at frame end | play is edge/level gated by `SCNTL`; EmuTOS's `dmaplay` polls `GPIP7` XOR monitor detect (and uses Timer A) for frame end; `top == base` with no repeat stops at once (`dmaSnd.c:471`'s note); `SINT` → `TAI` 128 ticks later | `SCNTL` enable stuck 1 = the channel never stops / `top` never reached; stuck 0 = silence; `GPIP7` never toggling = frame-end wait times out; counter pair stuck constant breaks a beam/frame wait loop |
| **Video counter (beam poll, not a status byte)** | `$FF8207`/`$FF8209` (read-only pair, now routed through the bus) | guest beam-sync loops read the running counter and wait for a byte to change / pass a value; the model advances 2 bytes per fetched word inside the window | a constant `$FF` (the parent bug) makes a `cmp.b / bne` beam wait spin for ever; the fix routes the counter to the bus and the row reads `$023478`/`$0234A0` |
| **SCC** | `$FF8C81/83/85/87` (MegaSTE/TT) | not on this 1040STE; the model does not decode the page (access faults) | out of scope on this board; no guest in the corpus polls it |
| **Drive state / port** | `$FF9200`/`$FF9202` (word), `$FF9211/13/15/17` (byte), `$FF9220/22`; `$FF8606` mode bit 3 `HDCS` | no busy-wait in the corpus on this machine (pads answer the neutral `$24`, pen zero; `detect_dip_switches` probes `$FF9201`, which the model's port decode must keep answering) | a port byte that answers a fault where a probe expects idle would stop EmuTOS's `detect_dip_switches`; the model's whole-window idle answer is the recorded choice |

## 5. Fold movement — quoted and blessed

The sweep's fixes are guest-visible in exactly one place: **two word reads of `$FF8006`** in EmuTOS's early boot. On the parent the catch-all answered a byte-normalized `$00FF` (high lane zero); the lane-composed word now answers `$FFFF` (both bytes are no-read-net holes, idle image `$FF`, which is Hatari STE's `IoMem_VoidRead` pair). Comparing the two 1 400-frame run directories, **only the two lines around those reads differ** in `run.digest` (1-based lines 48 and 116) and `run.stream` (lines 47 and 53); every count is identical: `instructions` 7 959 723 colour / 8 378 085 mono, `frames_to_desktop` 864 / 929, `pops_per_frame` 38 154.8 / 41 216.5.

| tube | tree | digest_sha256 | stream_sha256 | frames_to_desktop | pops_per_frame |
|---|---|---|---|---|---|
| colour | parent `b43f5fd` | `e61178aa51aa31341edceb8ab2d97d7533b57fef527e3effecedac2d9307f4d2` | `9801f85ce097109a69581cd34b83f238817befe81f06a3e2602125454a81cfca` | 864 | 38 154.8 |
| colour | branch `340` | `6ab59f69dbd15f374b832318cc058d0c6a5dcd9531727fd20fab25ef96630269` | `ba2b2d98a9336a5ed6e321f36587fdc322e03c2782c7f4d49792a8cb3cb49560` | 864 | 38 154.8 |
| mono | parent `b43f5fd` | `4e1e83346cc8be58c16df6fb691269a7d260b5736c36571f25cc717859aca840` | `088a76226b09eb8d517fe8cb250c1c4409eab75905a54a08e9b92477e42acf1a` | 929 | 41 216.5 |
| mono | branch `340` | `a7714bb58d7f75cbb833b5766f22de67ff553379b3fb1c9244cd39b272e6e047` | `1fd9b6fd7c967d6387e24e70e42909da634907ce7b96fa7d8998e409e8b8b0c5` | 929 | 41 216.5 |

**Owner's word — 2026-12-15:** *"then bless the folds"*. The fold is the lane fix's own consequence (two `$FF8006` word reads), quoted above and blessed; `scripts/cpu-shape-check.sh` was re-cut to this pair in commit `e49c855` (`bless(#340): the folds for the SCU lane sweep, on the owner word`) with the dated comment carrying both pairs and the mechanism. The desktop frames did not move (864 / 929), so `scripts/validate.sh`'s prose windows needed no edit. The shape gate run after the blessing is §9.

The witness was re-blessed through the instrument for the two intended movements (`check-scu-trace --re-bless`):

```text
scu-scripted.trace.gz: lines 15,116 → 15,116 (1 moved); fields fold, records;
  first divergent instant 81944; sha256 d096f423b2827c5a60afe38224e50f34be837b6129aabb018a0a08086702ef71
boot-scu-wakes.txt: wakes 4,043,840 → 4,043,840;
  top rung (100 frames) e0e0d511c19a7107390b50ca8a4fa304b40aff75badf211c929e6d6e45a97744 →
  221ab3b10f574adc60a16b9aa7b5350cbf1fbbcce45c3f4d797f66a28bd373df;
  ladder agreed to 0 frame(s) and first moved at 1
```

`check-mfp-trace` is unchanged (the MFP scripted golden passes after `ChipTrace`'s byte-step correction). `check-scu-registers`, `check-blitter`, `check-gpip-port`, `check-gpip-channels`, `check-acia`, `check-controllers`, `check-video`, `check-palette`, `check-picture`, `check-bus`, `check-sound`, `check-sound-boundary`, `check-ste-identity`, `check-disk`, `check-fdc`, `check-drive`, `check-cadence`, `check-write`, `check-reset`, `check-mfp-corners`, `check-timer-a`, `check-counters`, `check-phases`, `check-address-path`, `check-ipl`, `check-boot-image`, `check-host-reset`, `check-arbitration`, `check-loader`, `check-trace` all pass on the branch.

## 6. The ticket's state and what remains

- `check-io-widths` is registered in `Program.cs` (Debug only) and in `scripts/validate.sh` (after `scu-registers`), with its usage line. It passes 24 assertions + 9 named notes; the new rows are red on `origin/main` (§3).
- Product changes: `src/TheST.Machine/Chips/SystemControlUnit.cs` (the MFP word lane, the video counter pair, the `$FF8000–$FF823F` word lanes, the Shifter pair, the PSG pair, the ACIA pair); `design/timers-and-events.md` §6's correction. Harness repairs in the same commit: `CheckMfpPort`, `MfpBench`, `PsgChecks`, `BlockChecks`, `ChipTrace` (script byte steps), plus the oracle table and `IoWidthChecks.cs`.
- Still open on the mail of the 2026-12-14 sitting: #331 S2/S3, #332 (owner's spool ids), #334 (owner's TOS cache pick; `--tos-dir /opt/data/cache/tos162-owner`), #335 (known-good game image).
- Follow-up candidate from the residual disagreements: a ruling on byte accesses to U300's word-only `$FF8604/06` (oracles fault, our decode accepts through the normalized byte path and the disk rows use byte stores) and on the STE `VoidRead_00` holes (`$FF820B/8262/63/8266+`). The video base/counter role disagreement has its own open ticket **#341**; the other residuals are listed in §2.3.
- **Fold blessing landed 2026-12-15** on the owner's word (*"then bless the folds"*); `scripts/cpu-shape-check.sh` holds `6ab59f69/ba2b2d98/864` colour and `a7714bb5/1fd9b6fd/929` mono (commit `e49c855`). The parent pair `e61178aa/9801f85c/864` and `4e1e8334/088a7622/929` is recorded in the script's dated comment as history. The shape gate verdicts are §9.
- Trap added to the skill in the same sitting: `the-st-virtual-chips` (`references/check-rows.md`) — a `WorkloadDriver.Step` defaults to a word cycle, so an even-address byte register needs `Byte: true`; odd addresses auto-select byte. `PsgChecks`/`BlockChecks`/`ChipTrace` had been leaning on the old low-byte word use and redded as soon as the word lanes were fixed.

## 7. Gate

`scripts/validate.sh` completed **exit 0** (`PASS`) on the branch, stamp `runs/20261215T002714Z`, log tee'd to `/opt/data/cache/scratch-r/gate.log`. The executable code is commit `e1bdbb7` (only this record and comment/design prose followed the gate's build step):

- `io-widths: PASS — 24 assertions, 9 named divergence(s), the table and the bus rows agree with the oracles`.
- `boot: reached the desktop at 864`; G3 silent, G5 7 rates, G6 `_frclock` 391/391, both face rows; L1 mono `desktop at 929`, 9,146,907 instructions, VBL 2275/2283.
- G9 UK and FR typed rows, G1/G2 synthetic and boot-trace determinism, ADR 0008 §6 — all green; `scu-trace` golden `d096f423…` and `mfp-trace` golden `2276323a…` PASS.
- G8: `6.50 ms a frame` (budget 7.00, 5.95 on the desktop), n 1254, i7-12700H × 20, **38154.8 pops a frame** (2.48 a bus cycle).
- TOS 1.62 rows skipped: `TOS162_DIR` unset (owner-supplied images; not part of this sweep).
- Final verdict quoted: `PASS — G1 and G2 green on the synthetic trace and on EmuTOS's own boot; … the witness (#132) green on both chips; … Not proven here: M1 (the owner's eyes).`

## 8. The law written into the code and the design documents

Commit `e6ac7d3` puts the #340 lessons where the next reader meets them — comments in the executable code and revision notes in the design, each citing the oracles:

- `src/TheST.Machine/Chips/SystemControlUnit.cs`, bus-section comment before `PerformBusCycle`: the 68000 cycle mapping (no A0; `UDS` even `D15–D8`, `LDS` odd `D7–D0`; word = both strobes; long = two word cycles), the low-lane normalization convention of the CPU model and the three places the SCU must undo it, the **two-layer bookkeeping** warning (chip register contract vs bus decode, with `$FF8207/$FF8209` as the hidden-case example), and the oracle index: Hatari `ioMem.c:20–32`, `IoMem_bget` `:442`, `IoMem_wget` `:495`, `IoMem_wput` `:680`, `IoMem_lput` `:743`; `ioMemTabST.c`/`ioMemTabSTE.c` width rows; Steem `ior.cpp:51`, `:71`, `:629`, `:855`, `:1094`, `iow.cpp:63`, `:1832`. `LaneByte` and the per-block branches carry their own oracle notes (existing in the fix commit).
- `src/TheST.Machine/Chips/SystemControlUnit.Surface.cs` header: this file is layer 1 only; every `R…`/`W…` net must also be routed in layer 2 (`AccessIo`/`AccessShifterOrDma`); a register present only here answers the bus idle image while `check-scu-registers` stays green.
- `src/TheST.Machine/Cpu/M68000.Pins.cs` header: pointer from the bus control word to the SCU boundary law and §18.
- `tools/validation-harness/BusDriver.cs` header: `Step.Byte` defaults to false (a word cycle); even-address byte registers need `Byte: true`; odd addresses auto-select byte; the three benches repaired in #340.
- `design/system-control-unit.md` **§18** (new): the mapping table (byte-even / byte-odd / word / long), the low-lane normalization is not a wire, the four oracle groups, the two-layer table with the `$FF8207/$FF8209` lesson and the correction to §15's "idle image" sentence, and the before/now/proof table for the six layer-2 changes.
- `design/timers-and-events.md` §6: oracle lines added to the 2026-12-14 correction and the wrong-width test trap (`check-gpip-port`'s word read called a byte read).
- `design/video.md` §4: correction adding the built word-lane pairs (`$FF8260/61`, `$FF8264/65`), the `$FF8207/$FF8209` bus route, `$FF820A` word read composition, and the remaining `Video_Sync_ReadByte` read-back divergence.
- `design/input-path.md` §2: the ACIA word-cycle correction (high byte for even register, odd alias not strobed, word read `$02FF`) with the oracle lines and the odd-mirror named divergence.
- `design/sound-path.md` §3.4: the PSG word-cycle correction (high byte for even port, odd shadow byte-only, word read high lane + `$FF`) with `PSG_ff8801_WriteByte`'s `SIZE_BYTE` guard.
- `design/disk-path.md` §4.6: the named residual divergence on U300's word-only `$FF8604/06` and the layer pointers (not silently changed).

## 9. Shape gate after the blessing

`scripts/cpu-shape-check.sh b43f5fd` ran from the clean tree at commit `e49c855` (stamp `runs/20261215T214657Z/shape`, log `/opt/data/cache/scratch-r/shape.log`). Four verdicts **PASS**:

- **corpus mame:** `317 500 / 317 500 state, 317 500 exact-clock, 127 files`.
- **folds:** `digest 6ab59f69… / stream ba2b2d98…, desktop executed 864 (857, sampled 869), 38154.8 pops a frame`.
- **mono fold:** `digest a7714bb5… / stream 1fd9b6fd…, desktop executed 929, 8378085 instructions, 41216.5 pops a frame`.
- **interface:** `cpu-surface PASS (frozen); comment-states 0 findings; gen.py Sync+Folded, Release build ok`.

**G8 FAIL — the ambient box, not the branch.** The three interleaved Release pairs read parent `7.86 / 8.02 / 7.68` vs child `7.83 / 7.80 / 7.48 ms` over the run; desktop-window medians `7.12 / 7.22 / 6.84` vs `7.23 / 6.65 / 7.23` (390 vs 390 frames a side), **median delta +0.11 ms** (inside the `+0.3 ms` slack) with **38154.8 pops a frame on both sides** — the child is faster over the run and the same guest work. The absolute child median `7.80 ms` is above the `7.00 ms` budget only because the host was loaded: the parent reads `7.86 ms` median too, and a sibling session was running a Debug boot for `scratch-341` throughout (`/proc/loadavg` 2.02 at the read-back). Per the fold-blessing trap, the bar is the owner's to decide; the sweep leaves `G8_BUDGET=7.00` untouched. The earlier `scripts/validate.sh` gate on the same machine code (commit `e1bdbb7`, quiet box) read **6.50 ms a frame** (5.95 desktop), 38154.8 pops — §7 — and the executable code has not changed since (only comments/design in `e6ac7d3` and the bar constants in `e49c855`).
