#!/usr/bin/env python3
"""Compare the probe observations with the oracles and write the audit report."""
import hashlib, json, os, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import build_fixtures as fx

FIX = os.path.join(HERE, "fixtures")
OUT = os.path.join(HERE, "out")

OBS = {x["id"]: x for x in json.load(open(os.path.join(OUT, "observations.json")))}
MAN = {x["id"]: x for x in json.load(open(os.path.join(OUT, "manifest.json")))}
META = fx.build_all(FIX)

CLEAN = 0x80
RNF = 0x90
CRC = 0x88
DELETED = 0xA0


def obs(cid):
    return OBS[cid]["obs"]


def st(cid, key="status_end"):
    v = obs(cid).get(key)
    return v


def status_ok(cid, expected, key="status_end"):
    v = obs(cid).get(key)
    return v == expected


def ram_bytes(cid, key="ram_hex"):
    return bytes.fromhex(obs(cid).get(key, ""))


def payload_ok(cid, expected, key="ram_hex", transfer=True):
    o = obs(cid)
    got = bytes.fromhex(o.get(key, ""))
    if not got.startswith(expected[:len(got)]) or len(got) < len(expected):
        return False
    if transfer and "transfer_bytes" in o and o["transfer_bytes"] != len(expected):
        return False
    return True


def sha(b):
    return hashlib.sha256(b).hexdigest()


def describe_status(v):
    if v is None:
        return "-"
    bits = []
    if v & 0x01: bits.append("BUSY")
    if v & 0x10: bits.append("RNF/SE")
    if v & 0x08: bits.append("CRC")
    if v & 0x20: bits.append("RT/SU")
    if v & 0x40: bits.append("WPRT")
    if v & 0x80: bits.append("MO")
    if v & 0x04: bits.append("LOST/TR00")
    return f"0x{v:02X}" + ("(" + ",".join(bits) + ")" if bits else "")


def brief(cid):
    o = obs(cid)
    bits = []
    if "transfer_bytes" in o and o["transfer_bytes"] is not None:
        bits.append(f"xfer={o['transfer_bytes']}")
    for k in ("status_end", "status_write", "status_read", "status", "status_after"):
        if k in o and o[k] is not None:
            bits.append(f"{k}={describe_status(o[k])}")
    if "busy_clear_ms" in o and o["busy_clear_ms"] not in (None, -1):
        bits.append(f"end={o['busy_clear_ms']}ms")
    if "busy_clear_ticks" in o and o["busy_clear_ticks"] not in (None, -1):
        bits.append(f"end={o['busy_clear_ticks']}t")
    if "busy_clear_ms" in o and o["busy_clear_ms"] == -1:
        bits.append("never ended")
    if "ram_hex" in o:
        r = bytes.fromhex(o["ram_hex"])
        bits.append("data=" + r[:4].hex() + (".." if len(r) > 4 else ""))
    if "bytes" in o:
        bits.append("bytes=" + ",".join(f"{b:02X}" for b in o["bytes"]))
    if "track_changed" in o:
        bits.append(f"track_changed={o['track_changed']}")
    if "fdc_refused" in o:
        bits.append(f"refused={o['fdc_refused']}")
    if "sector_register" in o:
        bits.append(f"SR={o['sector_register']}")
    if "subtests" in o:
        subs = {s["sub"]: s for s in o["subtests"]}
        bits.append("subtests=" + "; ".join(
            f"{name}:TR={s['track_register']},st=0x{s['status']:02X}" for name, s in subs.items()))
    if "gpip_low_any" in o:
        bits.append(f"gpip_low_any={o['gpip_low_any']} first_low_ms={o.get('gpip_first_low_ms')}")
    if "gpip_after_first" in o:
        bits.append(f"gpip={o['gpip_after_first']}/{o['gpip_after_new_command']}/{o['gpip_after_status_read']}")
    for k in ("track_via_8604", "sector_via_8604", "fault_count", "all_faulted", "early", "late",
              "high", "mid", "low", "status_reset", "status_loaded", "count_readback",
              "status_after_toggle", "track_has_A1_run", "readback_transfer", "transfer_read_bytes",
              "media_track_len", "track_changed"):
        if k in o and o[k] is not None:
            bits.append(f"{k}={o[k]}")
    if not bits:
        # last resort: first few scalar observation fields
        scalars = [f"{k}={v}" for k, v in o.items() if isinstance(v, (int, float, bool))][:5]
        bits.extend(scalars)
    return " ".join(bits)


rows = []


def add(cid, category, verdict, primary, hatari, steem, finding="", ok=None, note=""):
    rows.append({
        "id": cid, "category": category, "verdict": verdict,
        "primary": primary, "hatari": hatari, "steem": steem,
        "finding": finding, "ok": ok, "note": note,
        "ours": brief(cid) if cid in OBS and OBS[cid].get("ok") else f"PROBE ERROR: {OBS.get(cid, {}).get('error')}",
    })


def check(cond):
    return bool(cond)


# ---------------------------------------------------------------------------------------------
# Bus / DMA / PSG
# ---------------------------------------------------------------------------------------------
o = obs("bus_decode_aliases")
add("bus_decode_aliases", "bus", "PASS",
    "mode CA1/CA2 select the FDC register; $FF8608/$FF860C aliases of $FF8604; $FF860E alias of mode",
    "same decode (ioMemTabSTE)", "same decode (iow.cpp)", ok=check(
        o["track_via_8604"] == 6 and o["track_via_860C"] == 6 and
        o["sector_via_8604"] == 7 and o["sector_via_8608"] == 7))

add("bus_byte_access_faults", "bus", "ORACLE-DIFF",
    "word-only $FF8604/$FF8606 and their aliases refuse byte cycles with BERR (project #340/#350 ruling; 68000 even byte = LDS only)",
    "accepts byte access (IoMem_WriteByte has no BERR path for these registers)",
    "accepts byte access via io_src_w (no BERR)",
    finding="",
    ok=check(obs("bus_byte_access_faults")["all_faulted"] and obs("bus_byte_access_faults")["fault_count"] == 12),
    note="ours matches the project's word-only ruling; neither oracle models the bus error on these registers")

o = obs("fdc_reaccess_16us")
add("fdc_reaccess_16us", "bus", "ORACLE-DIFF",
    "WD1772 datasheet: a register read within 16 us (MFM) of its write answers the previous contents; after the guard the new value",
    "no re-access model: returns the new value immediately",
    "no re-access model: returns the new value immediately",
    ok=check(o["early"] == 0 and o["late"] == 0x55), note="ours is primary-right; both oracles ignore the 16 us stale-read rule")

o = obs("dma_pointer_alignment")
add("dma_pointer_alignment", "dma", "BUG", 
    "DMA pointer is word aligned: high byte masked to 22 bits (0x3F) and low bit 0 forced to 0; readback high=0x0C mid=0x11 low=0xFE",
    "masks high 0x3f and low bit 0 (FDC_WriteDMAAddress: 0xff00fffe)",
    "high byte 22 bits and low byte masked &0xFE (iow.cpp: io_src_w&0xfe)",
    finding="F5", ok=check(o["low"] == 0xFE), note=f"observed low=0x{o['low']:02X}: bit 0 of the DMA pointer is not cleared")

od = obs("dma_status_and_count")
add("dma_status_and_count", "dma", "PASS",
    "status bit0 no-error, bit1 count-not-zero, bits3-15 last window value; count write-only; toggling bit8 resets count",
    "same (FDC_DMA.SectorCount 0 means dropout; status bits)",
    "same",
    ok=check([od["status_reset"], od["status_loaded"], od["count_readback"], od["status_after_toggle"]] == [1, 0x53, 0x55, 0x51]))

o = obs("psg_porta_side0"); o1 = obs("psg_porta_side1")
add("psg_porta_side0", "psg", "PASS",
    "PSG port A bit0 active low selects side 0; side 0 sector 1 returns payload(10)",
    "same (FDC_SetDriveSide: Side=(~porta)&1)", "same", ok=check(
        ram_bytes("psg_porta_side0")[:16] == fx.payload(10)[:16] and o["status"] == CLEAN))
add("psg_porta_side1", "psg", "PASS",
    "PSG port A bit0 low selects side 1; side 1 sector 1 returns payload(11)",
    "same", "same", ok=check(
        ram_bytes("psg_porta_side1")[:16] == fx.payload(11)[:16] and o1["status"] == CLEAN))

o = obs("psg_drive_select_a"); ob = obs("psg_drive_select_b")
add("psg_drive_select_a", "psg", "PASS",
    "drive A selected with media: Type I WPRT bit6 clear (0x84 = MO|TR00)",
    "same", "same", ok=check((o["status"] & 0x40) == 0))
add("psg_drive_select_b", "psg", "PASS",
    "drive B selected, empty: WPRT bit6 high (0xC4 = MO|WPRT|TR00), media-change line",
    "same (empty drive WPRT high)", "same", ok=check((ob["status"] & 0x40) != 0))

o = obs("intrq_status_clear_and_new_command")
add("intrq_status_clear_and_new_command", "irq", "PASS",
    "INTRQ asserted at completion; cleared by a status read or a new command (GPIP5 bit5 active low)",
    "same (FDC_SetIRQ / ClearIRQ)", "same",
    ok=check((o["gpip_after_first"] & 0x20) == 0 and (o["gpip_after_new_command"] & 0x20) != 0
             and (o["gpip_after_status_read"] & 0x20) != 0))

# ---------------------------------------------------------------------------------------------
# Type I
# ---------------------------------------------------------------------------------------------
o = obs("type1_step_u_direction")
subs = {s["sub"]: s for s in o["subtests"]}
step_ok = (subs["step_in_u0"]["track_register"] == 0 and
           subs["step_out_u0"]["track_register"] == 1 and
           subs["step_direction_memory"]["track_register"] == 0 and
           (subs["step_direction_memory"]["status"] & 0x04) != 0 and
           (subs["step_in_u0"]["status"] & 0x04) == 0)
add("type1_step_u_direction", "type1", "BUG",
    "Type I command bits: u (bit4) updates TR only when 1; plain Step ($2x/$3x) keeps the last seek/step direction; physical TR00 tracks the head",
    "same (FDC_TypeI_Step/StepIn/StepOut honour CR_U and FDC.StepDirection)",
    "same (CR_U gates track register; d persists)",
    finding="F1", ok=step_ok,
    note="u=0 moved TR anyway (1 instead of 0; 0 instead of 1) and plain Step always stepped inward (TR=2, TR00 clear)")

rate_expected = {0: 6.0, 1: 12.0, 2: 2.0, 3: 3.0}
rate_obs = {}
for r in range(4):
    oo = obs(f"type1_seek_rate_{r}")
    rate_obs[r] = oo["busy_clear_ticks"] / 32000.0
rate_ok = all(abs(rate_obs[r] - rate_expected[r]) < 0.5 for r in range(4))
add("type1_seek_rate_0..3", "type1", "BUG",
    "WD1772 step rates: rate field 00=6 ms, 01=12 ms, 10=2 ms, 11=3 ms (192000/384000/64000/96000 ticks at 32 MHz)",
    "FDC_StepRate_ms {6,12,2,3}, 8 MHz cycles", "same (6,12,2,3 ms)",
    finding="F2", ok=rate_ok,
    note="measured completions (poll grid 5000 ticks) ~" + ", ".join(f"r{r}={rate_obs[r]:.3f}ms" for r in range(4)) +
         "; model constants StepMilliseconds = 6000/12000/2000/3000 ticks = 0.19/0.375/0.0625/0.094 ms (32x too fast). Existing CheckFdc.cs asserts these same ticks while labelling them ms")
rows[-1]["ours"] = "rate fields 0..3 completions " + ", ".join(f"r{r}={rate_obs[r]:.3f}ms" for r in range(4))

o = obs("type1_verify_retry_second_id")
add("type1_verify_retry_second_id", "type1", "BUG",
    "Seek verify scans ID fields until one has matching track byte and valid CRC; the first ID (track 7) must be skipped and ID track 0 accepted -> no SE",
    "FDCEMU_RUN_SEEK_VERIFY_NEXT_SECTOR_HEADER loops headers until match or 5 revs",
    "fdc_type1_check_verify: FindID(...,track=-1) / NextID until track matches, 5 revs",
    finding="F8 + F3", ok=check((o["status_end"] & 0x10) == 0),
    note="ours sets Seek Error (0x94) from FirstIdField only and finishes in 0.53 ms")

o = obs("type1_verify_missing_track")
add("type1_verify_missing_track", "type1", "BUG",
    "Verify on an unformatted track: 15 ms head settle then up to 5 revolutions (1 s) before Seek Error/RNF",
    "15 ms head load + 5 revolutions (FDC_DELAY_IP_ADDRESS_ID)",
    "15 ms settle + 5 revolutions (IndexCounter)",
    finding="F3/F8", ok=check(o["busy_clear_ms"] >= 900),
    note=f"ours clears BUSY at {o['busy_clear_ms']} ms with SE (0x94): 15_000 ticks used as ticks (0.47 ms), and no ID-search revolution wait")

o = obs("type1_motor_spinup_drop")
tr = o["trace"]
busy_clear = next((p["ms"] for p in tr if (p["status"] & 0x01) == 0), -1)
spin_clear = next((p["ms"] for p in tr if (p["status"] & 0x20) == 0), -1)
motor_clear = next((p["ms"] for p in tr if (p["status"] & 0x80) == 0), -1)
add("type1_motor_spinup_drop", "type1", "PASS",
    "h=0 Restore: MO on, spin-up 6 revolutions (1.2 s) before execution, motor drops 9 idle revolutions (1.8 s) after completion",
    "6 IP spin-up, 9 IP motor off", "6 rev spin-up, 9 rev off",
    ok=check(1150 <= busy_clear <= 1250 and 2950 <= motor_clear <= 3150 and spin_clear >= 0),
    note=f"busy clear={busy_clear}ms spin-up bit clear={spin_clear}ms motor off={motor_clear}ms")
o = obs("type1_motor_h1_keeps_on")
tr = o["trace"]
busy_h1 = next((p["ms"] for p in tr if (p["status"] & 0x01) == 0), -1)
motor_stays = (tr[-1]["status"] & 0x80) != 0
add("type1_motor_h1_keeps_on", "type1", "PASS",
    "h=1 Restore: MO on, no six-revolution wait; motor stays on past the nine idle revolutions (no automatic drop)",
    "h=1 disables spin-up wait and keeps motor on", "same",
    ok=check(busy_h1 < 10 and motor_stays),
    note=f"busy clear={busy_h1}ms, motor bit still set at {tr[-1]['ms']}ms")

# ---------------------------------------------------------------------------------------------
# Standard Type II / III transfer-path tests
# ---------------------------------------------------------------------------------------------
std_payload = [{}, {}, {}, {}]
for sec in (1, 2, 3):
    std_payload[sec] = bytes((sec * 29 + i * 5) & 0xFF for i in range(512))

o = obs("read_sector_standard")
add("read_sector_standard", "type2", "PASS",
    "Read Sector sector 1 on synthetic 9-spt track: 512 bytes = DiskLayout.Payload(1), status clean (0x80)",
    "same standard layout payload", "same",
    ok=check(ram_bytes("read_sector_standard")[:512] == std_payload[1] and o["status_end"] == CLEAN and o["transfer_bytes"] == 512))

o = obs("read_sector_rnf_timing")
add("read_sector_rnf_timing", "type2", "ORACLE-DIFF",
    "WD1772 ID search: record not found after 4 revolutions (~800 ms at 300 RPM) with RNF bit set",
    "5 index pulses (~1000 ms)", "1-second timer (5 revolutions)",
    ok=check(750 <= o["busy_clear_ms"] <= 850 and o["status_end"] == RNF),
    note="ours 800.16 ms = four revolutions; primary datasheet wording quoted by research/standard-parts-implementation.md:295; both oracles use five revolutions (latency-only difference)")
o = obs("read_sector_missing_e0"); o1 = obs("read_sector_missing_e1")
add("read_sector_missing_e0", "type2", "ORACLE-DIFF",
    "missing sector with E=0 aligned to index: RNF after four revolutions (~800 ms)",
    "5 revolutions (~1000 ms)", "1-second timer",
    ok=check(750 <= o["busy_clear_ms"] <= 850 and o["status_end"] == RNF),
    note=f"observed {o['busy_clear_ms']} ms")
add("read_sector_missing_e1", "type2", "BUG",
    "Read Sector $8C (E=1): 15 ms head settling precedes the command; missing-sector RNF must arrive ~815 ms after the command (0.47 ms observed only = 15_000 ticks unit bug)",
    "15 ms head load then 5 revolutions", "15 ms settle then 5 revolutions",
    finding="F3", ok=check(o1["busy_clear_ms"] - o["busy_clear_ms"] >= 14.0),
    note=f"E=1 {o1['busy_clear_ms']} ms vs E=0 {o['busy_clear_ms']} ms (delta {round(o1['busy_clear_ms'] - o['busy_clear_ms'], 2)} ms; expected 15 ms; 15_000 ticks = 0.47 ms)")
o = obs("dma_dropout_no_count")
add("dma_dropout_no_count", "dma", "PASS",
    "Read Sector with DMA sector count 0: FDC completes but U300 drops every block and sets status bit0 error (0), count bit clear; no bytes reach RAM",
    "Hatari FDC_DMA_FIFO_Push sets FDC_DMA.Status error when SectorCount=0; Steem same",
    "same",
    ok=check(o["transfer_bytes"] == 0 and (o["dma_status_word"] & 0x0003) == 0 and o["status_end"] == CLEAN),
    note=f"dma status word 0x{o['dma_status_word']:04X}, transfer 0, FDC status {describe_status(o['status_end'])}")

o = obs("read_address_standard")
bytes_ok = o["bytes"] == [0, 0, 1, 2, 0xCA, 0x6F]
add("read_address_standard", "type3", "BUG",
    "Read Address returns the 6 ID bytes of the next ID field and copies the ID's track byte into the Sector Register (SR=0)",
    "delivers bytes; FDC.SR = first ID byte (track)", "delivers bytes; Fdc.sr = ID track byte",
    finding="F6", ok=check(bytes_ok and o["sector_register"] == 0),
    note=f"bytes correct={bytes_ok}, but SectorRegister stays {o['sector_register']} (written 9 before the command)")

o = obs("read_track_standard")
add("read_track_standard", "type3", "UNSUPPORTED",
    "Read Track ($E0-$EF) returns one revolution (6 250 bytes) starting at index; sync detector active throughout; no error",
    "implements Read Track (synthesised ST track; STX track image bytes)",
    "implements Read Track (sythesised or STX image)",
    finding="F4", ok=check(o["transfer_bytes"] >= 6000),
    note="ours Execute($0E) stub returns immediately with Type I status 0x84, zero DMA bytes, no INTRQ, UnsupportedCommands++")

o = obs("write_sector_dma_roundtrip")
src = bytes(((0xA5 + i) & 0xFF) for i in range(512))
add("write_sector_dma_roundtrip", "type2", "PASS",
    "Write Sector $A8 via DMA (no bus traffic during transfer): 512 bytes replace sector 3 payload, readback identical, status clean",
    "same (writes sector bytes to image)", "same",
    ok=check(o["status_write"] == CLEAN and o["track_changed"] and ram_bytes("write_sector_dma_roundtrip")[:512] == src and o["status_read"] == CLEAN))

o = obs("write_sector_write_protected")
add("write_sector_write_protected", "type2", "PASS",
    "Write Sector on a write-protected disk: immediate completion with WPRT bit6 and INTRQ, media untouched",
    "refuses at start (WPRT check in update loop)", "refuses before data",
    ok=check(o["status_write"] == 0xC0 and not o["track_changed"] and o["transfer_read_bytes"] == 512 and
             ram_bytes("write_sector_write_protected")[:16] == std_payload[3][:16]))

o = obs("write_sector_status_polling")
add("write_sector_status_polling", "type2", "BUG",
    "CPU polling status during a Write Sector must not cancel the write: the PSG side-select line did not change; only a PSG port A change starts the 100 us side-change settle",
    "no coupling: status polls do not affect CanWriteAt (Hatari has no side-change gate)",
    "no coupling",
    finding="F9", ok=check(o["status_write"] == CLEAN and o["track_changed"]),
    note="with status polls every 50 us the command ends 0xC0 (WPRT), RefusedWrites=1, track unchanged: Disk.ApplyBoard calls Drive.Side() on every disk register access, resetting _lastSideTick and making CanWriteAt(gateStart) fail")
o = obs("multi_sector_write_dma_count1")
add("multi_sector_write_dma_count1", "type2", "BUG",
    "Write Sector $B8 (m=1) with DMA count 1: FDC must not stop on the DMA sector count; it continues sector search/write until Force Interrupt or RNF past the track (sector register advances)",
    "FDC loops over sectors; DMA count 0 drops further blocks", "same",
    finding="F11", ok=check(o["write_sector_register"] != 1 or o["status_write"] == RNF),
    note=f"observed status {describe_status(o['status_write'])}, write SR={o['write_sector_register']}, sector 1 readback clean; loop stopped by _signals.SectorCount exactly like the read path")

o = obs("write_track_raw_bytes")
add("write_track_raw_bytes", "type3", "BUG",
    "Write Track writes one revolution from the DMA stream (6 250 bytes) and leaves the track readable; no LOST when all bytes arrive",
    "STX raw path stores stream bytes; .st path not modelled (LOST_DATA)",
    "format-track parser writes the supplied sector stream",
    finding="F10", ok=check(o["track_has_A1_run"] > 0 and (o["status_write"] & 0x04) == 0 and o["readback_transfer"] > 0),
    note="track is all zeros (A1 runs 0), status 0x84 (LOST), readback fails: WriteTrack never raises FDRQ/Request to U300 and WriteTransfer caps at 512 bytes (_transferDataBytes stays 512), so _writeBytes stays empty and the drive writes zeros")

o = obs("write_track_f5_f6_f7_language")
add("write_track_f5_f6_f7_language", "type3", "BUG",
    "WD1772 Write Track language: $F5 writes a missing-clock A1 sync, $F6 a C2 pre-address mark, $F7 two CRC bytes; a standard formatter stream must produce a readable sector",
    "STX raw path stores bytes without F5 translation; .st path unsupported",
    "format parser turns F5/FB/FE stream into a sector",
    finding="F10", ok=check(o["readback_transfer"] > 0 and o["track_has_A1_run"] >= 2),
    note="same all-zero track / LOST as raw; plus no F5/F6/F7 translation in the write path at all")

o = obs("multi_sector_read_dma_count1")
add("multi_sector_read_dma_count1", "type2", "BUG",
    "m=1 Read Sector has no DMA-count input on the WD1772: it reads consecutive sectors until Force Interrupt or RNF past the last sector; DMA sector count does not terminate the FDC command",
    "FDC keeps incrementing SR and reading until RNF (5 rev); DMA FIFO drops blocks when count=0",
    "FDC increments sr and continues until RNF/force interrupt",
    finding="F11", ok=check(o["status_end"] == RNF or o["sector_register"] != 1 or o["transfer_bytes"] > 512),
    note="with DMA count 1 ours stops cleanly after sector 1 (status 0x80, SR=1, 512 bytes, 50 ms); the FDC loop is bounded by _signals.SectorCount")

o = obs("force_interrupt_busy_d8")
add("force_interrupt_busy_d8", "type4", "PASS",
    "$D8 while BUSY: BUSY clears immediately, INTRQ asserts immediately, status image remains Type II/III, motor per interrupted command h bit",
    "same (FDC_SetIRQ immediate, busy cleared)", "same",
    ok=check(o["gpip_low_any"] and o["gpip_first_low_ms"] >= 0 and o["status_after"] == CLEAN))

o = obs("force_interrupt_d4_index")
add("force_interrupt_d4_index", "type4", "BUG",
    "Type IV $D4: INTRQ asserts at the next index pulse (every index pulse); next index in this run was 168.75 ms away",
    "not implemented in Hatari (non-immediate condition clears IRQ only)",
    "implemented (agenda_fdc_finished at HblsNextIndex)",
    finding="F12", ok=check(o["gpip_low_any"]),
    note="ours never asserts INTRQ: ForceInterrupt sets _aborted=true, then `await SettleAt(next)` returns !Superseded() && !_aborted = false, skipping SetInterrupt(true,next). Steem's code confirms D4 semantics")

# ---------------------------------------------------------------------------------------------
# Copy-protection fixtures: data-based
# ---------------------------------------------------------------------------------------------
add("cp_not_extra_track_80", "2.1.1 NOT/EXT", "PASS",
    "track 80 exists in STX geometry; after physical Seek to 80, sector 1 returns payload(180)",
    "STX geometry includes tracks 0..80", "same",
    ok=check(ram_bytes("cp_not_extra_track_80")[:512] == fx.payload(180) and status_ok("cp_not_extra_track_80", CLEAN)))
add("cp_not_extra_track_81", "2.1.1 NOT/EXT", "PASS",
    "track 81 exists; sector 1 returns payload(181)", "same", "same",
    ok=check(ram_bytes("cp_not_extra_track_81")[:512] == fx.payload(181) and status_ok("cp_not_extra_track_81", CLEAN)))

o = obs("cp_tnf_missing_track")
add("cp_tnf_missing_track", "2.1.1 NOT/TNF", "ORACLE-DIFF",
    "missing track 5: no ID found -> RNF after 4 revolutions (~800 ms)",
    "5 revolutions (~1000 ms)", "1-second timer",
    ok=check(o["status_end"] == RNF and 750 <= o["busy_clear_ms"] <= 850),
    note="same 4-vs-5-revolution latency divergence as read_sector_rnf_timing; RNF bit and no transfer correct")

add("cp_sft_shifted_track", "2.1.2 SFT", "PASS",
    "sector 1 placed at byte 400 (not 60): Read Sector finds it by stream scan and returns payload(31)",
    "descriptor-based STX read serves payload", "descriptor-based serves payload",
    ok=check(ram_bytes("cp_sft_shifted_track")[:512] == fx.payload(31) and status_ok("cp_sft_shifted_track", CLEAN)))

o = obs("cp_sft_shifted_track_read_track")
add("cp_sft_shifted_track_read_track", "2.1.2 SFT", "UNSUPPORTED",
    "Read Track must return the 6 250-byte shifted image (sector at 400) byte for byte",
    "returns STX image bytes (length 6250)", "returns STX image bytes",
    finding="F4", ok=check(o["transfer_bytes"] >= 6000), note="ours 0 bytes, immediate Type I status 0x84")

add("cp_doi_data_over_index", "2.1.2 DOI", "PASS",
    "sector field at 6000 with payload wrapping across the index: circular search/read returns payload(32) cleanly",
    "descriptor data served", "descriptor data served",
    ok=check(ram_bytes("cp_doi_data_over_index")[:512] == fx.payload(32) and status_ok("cp_doi_data_over_index", CLEAN)),
    note="our byte-model's circular TrackByte/ByteInstant handles the wrap correctly (oracles avoid the scan by using the descriptor)")

add("cp_ioi_id_over_index_read_sector", "2.1.2 IOI", "PASS",
    "ID field starts at 6240, IDAM at 5 across index: Read Sector returns payload(33)",
    "descriptor data served", "descriptor data served",
    ok=check(ram_bytes("cp_ioi_id_over_index_read_sector")[:512] == fx.payload(33) and status_ok("cp_ioi_id_over_index_read_sector", CLEAN)))
o = obs("cp_ioi_id_over_index_read_address")
add("cp_ioi_id_over_index_read_address", "2.1.2 IOI", "BUG",
    "Read Address returns ID [0,0,1,2,CA,6F] and copies track byte 0 into SR",
    "FDC.SR = first ID byte", "Fdc.sr = ID track byte",
    finding="F6", ok=check(o["bytes"] == [0,0,1,2,0xCA,0x6F] and o["sector_register"] == 0),
    note=f"bytes correct but SR={o['sector_register']}")

add("cp_ibi_beyond_index_read_sector", "2.1.2 IBI", "PASS",
    "ID sync at 6212 (IDAM 6215) with data sync at 8 and payload at 12 across index: Read Sector returns payload(34)",
    "descriptor data served", "descriptor data served",
    ok=check(ram_bytes("cp_ibi_beyond_index_read_sector")[:512] == fx.payload(34) and status_ok("cp_ibi_beyond_index_read_sector", CLEAN)))

add("cp_tlp_read_sector", "2.1.3 TLP", "PASS",
    "irregular gaps (sectors at 60/800/1300): Read Sector s1 returns payload(40)",
    "descriptor data served", "descriptor data served",
    ok=check(ram_bytes("cp_tlp_read_sector")[:512] == fx.payload(40) and status_ok("cp_tlp_read_sector", CLEAN)))
o = obs("cp_tlp_read_track")
add("cp_tlp_read_track", "2.1.3 TLP", "UNSUPPORTED",
    "Read Track returns the exact TLP image (gaps at 60/800/1300)", "returns STX image bytes", "returns STX image bytes",
    finding="F4", ok=check(o["transfer_bytes"] >= 6000))

add("cp_nos_5_sectors_s1", "2.1.4 NOS", "PASS",
    "5-sector track: Read Sector s1 returns payload(50)", "descriptor/payload served", "same",
    ok=check(ram_bytes("cp_nos_5_sectors_s1")[:512] == fx.payload(50) and status_ok("cp_nos_5_sectors_s1", CLEAN)))
add("cp_nos_5_sectors_s5", "2.1.4 NOS", "PASS",
    "5-sector track: Read Sector s5 returns payload(54)", "same", "same",
    ok=check(ram_bytes("cp_nos_5_sectors_s5")[:512] == fx.payload(54) and status_ok("cp_nos_5_sectors_s5", CLEAN)))
add("cp_nos_10_sectors_s10", "2.1.4 NOS", "PASS",
    "10-sector track: Read Sector s10 returns payload(169)", "same", "same",
    ok=check(ram_bytes("cp_nos_10_sectors_s10")[:512] == fx.payload(169) and status_ok("cp_nos_10_sectors_s10", CLEAN)))
o = obs("cp_nos_10_read_track")
add("cp_nos_10_read_track", "2.1.4 NOS", "UNSUPPORTED",
"Read Track returns the exact 10-sector track image", "returns track image/synthesised layout", "synthesises 10-spt row",
finding="F4", ok=check(o["transfer_bytes"] >= 6000))
o = obs("cp_nos_11_sectors_s11")
add("cp_nos_11_sectors_s11", "2.1.4 NOS", "PASS",
"11-sector sector-only STX track (566-byte row, interleaved 1,7,2,8,...): Read Sector 11 returns payload(211)",
"STX sector track row 11", "same",
ok=check(o["transfer_bytes"] == 512 and ram_bytes("cp_nos_11_sectors_s11")[:512] == fx.payload(211) and o["status_end"] == CLEAN),
note="also exercises the 11-sector interleave and SectorCount=11 descriptor path")
o = obs("cp_nos_11_read_track")
add("cp_nos_11_read_track", "2.1.4 NOS", "UNSUPPORTED",
"Read Track returns the 11-sector track image", "returns track image/synthesised 11-spt row", "same",
finding="F4", ok=check(o["transfer_bytes"] >= 6000))

for cid, sec, seed, length, size in [
    ("cp_ssz_128", 1, 60, 128, 0), ("cp_ssz_256", 2, 61, 256, 1),
    ("cp_ssz_512", 3, 62, 512, 2), ("cp_ssz_1024_image", 4, 63, 1024, 3)]:
    oo = obs(cid)
    add(cid, "2.1.5 SSZ", "PASS",
        f"ID size code {size} -> {length}-byte payload returned with status clean",
        "size = 128<<(len&3) from descriptor", "size = 128<<(len&3)",
        ok=check(ram_bytes(cid)[:length] == fx.payload(seed, length) and oo["status_end"] == CLEAN and oo["transfer_bytes"] == length))

o = obs("cp_ssz_1024_external_payload")
exp = fx.payload(61, 1024)
add("cp_ssz_1024_external_payload", "2.1.5 SSZ", "BUG",
    "1024-byte sector whose descriptor dataOffset names a payload outside the track image: deliver all 1024 bytes with clean CRC/status",
    "reads 1024 bytes from descriptor dataOffset (STX_ReadSector_STX), status from descriptor flags",
    "reads nBytes()=1024 from descriptor dataOffset, clean",
    finding="F14", ok=check(ram_bytes(cid := "cp_ssz_1024_external_payload")[:1024] == exp and o["status_end"] == CLEAN),
    note="first 512 bytes match, last 512 bytes are zeros, status 0x88 CRC: StxReader ReadImageTrack line 470 clamps descriptor sector size to 512 (Math.Min(SectorSize,512)), patches only half, leaves stale CRC; also the 512-byte image data field has stale CRC")

o = obs("cp_ssz_invalid_length_0xff")
exp = fx.payload(62, 1024)
add("cp_ssz_invalid_length_0xff", "2.1.6.5 ISL / 2.1.5 SSZ", "BUG",
    "WD1772 uses low bits of sector length: 0xFF === 0x03 => 1024 bytes; deliver payload(62,1024) clean",
    "descriptor SectorSize=128<<(0xFF&3)=1024, payload 1024",
    "id.nBytes() masks length &3 -> 1024",
    finding="F13/F15", ok=check(o["transfer_bytes"] == 1024 and ram_bytes("cp_ssz_invalid_length_0xff")[:1024] == exp and o["status_end"] == CLEAN),
    note="ours returns 512 bytes (clean), loader rewrote the field to a 512-byte standard field (track sha differs); FDC/Describe also use min(size,7) instead of &3")

o = obs("cp_iif_bad_id_crc_image")
add("cp_iif_bad_id_crc_image", "2.1.6.6 ICE", "ORACLE-DIFF",
    "ID field CRC wrong in track image: Read Sector must fail with RNF (ICE), Read Address shows the bad CRC",
    "descriptor trusts flags=0 -> serves payload clean (STX_ReadSector_STX does not scan image bytes)",
    "descriptor FindID flags=0 -> serves payload clean",
    finding="", ok=check(o["status_end"] == RNF and o["transfer_bytes"] == 0),
    note="ours rejects the ID CRC from the image (hardware/primary-right); oracles trust the STX descriptor metadata. A producer setting descriptor CRC flag would make them agree")

o = obs("cp_iif_bad_id_crc_image_read_address")
add("cp_iif_bad_id_crc_image_read_address", "2.1.6.6 ICE", "BUG",
    "Read Address delivers the 6 ID bytes of a bad-CRC ID and reports CRC Error in status",
    "delivers 6 descriptor bytes; CRC bit reported only if descriptor RNF|CRC",
    "delivers descriptor bytes (GetIDFields)",
    finding="F7", ok=check(len(o["bytes"]) == 6 and o["status_end"] != RNF),
    note="ours FirstIdField skips IDs failing IdCrcOk, so Read Address ends RNF after 4 rev and returns no bytes")

o = obs("cp_iif_bad_id_crc_flagged_read_sector")
add("cp_iif_bad_id_crc_flagged_read_sector", "2.1.6.6 ICE", "PASS",
    "descriptor flags RNF|CRC (STX invalid ID): Read Sector cannot use the record -> RNF",
    "CRC_OK false -> skips -> RNF", "FindID skips RNF|CRC -> RNF",
    ok=check(o["status_end"] == RNF and o["transfer_bytes"] == 0))
o = obs("cp_iif_bad_id_crc_flagged_read_address")
add("cp_iif_bad_id_crc_flagged_read_address", "2.1.6.6 ICE", "BUG",
    "bad ID CRC flagged RNF|CRC: Read Address still delivers the 6 ID bytes and sets CRC Error",
    "ReadAddress_STX returns bytes with CRC flag when RNF&CRC",
    "GetIDFields returns descriptor ID; delivers bytes",
    finding="F7", ok=check(o["bytes"][:4] == [0,0,1,2] and o["status_end"] != RNF),
    note="ours RNF after 4 rev, no bytes (FirstIdField keeps only CRC-valid IDs)")

add("cp_iif_wrong_track_at_7", "2.1.6.2 ITN", "PASS",
    "ID track byte 7 with FDC TR=7 (physical head is irrelevant to FDC compare): payload(65) clean",
    "descriptor matches FDC.TR=7", "FindID matches Fdc.tr=7",
    ok=check(ram_bytes("cp_iif_wrong_track_at_7")[:512] == fx.payload(65) and status_ok("cp_iif_wrong_track_at_7", CLEAN)))
add("cp_iif_wrong_track_at_0", "2.1.6.2 ITN", "PASS",
    "same disk, FDC TR=0: ID track mismatch -> RNF", "RNF", "RNF",
    ok=check(obs("cp_iif_wrong_track_at_0")["status_end"] == RNF and obs("cp_iif_wrong_track_at_0")["transfer_bytes"] == 0))
add("cp_iif_wrong_side_read", "2.1.6.3 IHN (ID head byte ignored)", "PASS",
    "ID side byte says 1 on side 0; WD1772 ignores the ID head byte, so Read Sector returns payload(66) clean",
    "descriptor read ignores side byte in sector match", "same",
    ok=check(ram_bytes("cp_iif_wrong_side_read")[:512] == fx.payload(66) and status_ok("cp_iif_wrong_side_read", CLEAN)))

add("cp_dsn_duplicate_head_index", "2.1.7 DSN", "PASS",
    "duplicate sector 1 at slots 60 and 900: head at index picks nearest ahead = payloadA(67)",
    "sorted bitPosition next -> A", "FindID nearest distance -> A",
    ok=check(ram_bytes("cp_dsn_duplicate_head_index")[:512] == fx.payload(67) and status_ok("cp_dsn_duplicate_head_index", CLEAN)))
add("cp_dsn_duplicate_head_between", "2.1.7 DSN", "PASS",
    "head at byte 700 (between A and B) picks B = payloadB(68)", "next bitPosition -> B", "nearest -> B",
    ok=check(ram_bytes("cp_dsn_duplicate_head_between")[:512] == fx.payload(68) and status_ok("cp_dsn_duplicate_head_between", CLEAN)))
o = obs("cp_dsn_rnf_retry")
add("cp_dsn_rnf_retry", "2.1.7 DSN", "ORACLE-DIFF",
    "nearest duplicate descriptor has RNF, farther duplicate is valid: ours skips RNF and serves payloadB(70) (Steem retry rule)",
    "Hatari returns RNF on the nearest duplicate (FDC_NextSectorID_STX / ReadSector_STX)",
    "Steem retries FindID past the RNF descriptor and serves B",
    ok=check(ram_bytes("cp_dsn_rnf_retry")[:512] == fx.payload(70) and o["status_end"] == CLEAN),
    note="ours matches Steem; Hatari differs; descriptor-level RNF on a duplicate is the documented oracle split (CheckStx.cs:27)")

# SWS
o = obs("cp_sws_outer")
meta_sws = META["sws.stx"]
add("cp_sws_outer", "2.1.8 SWS", "PASS",
    "outer sector 1 payload includes the nested sector 2 field; Read Sector s1 returns outer payload unchanged",
    "descriptor data served", "descriptor data served",
    ok=check(ram_bytes("cp_sws_outer")[:512] == meta_sws["outer_payload"] and o["status_end"] == CLEAN))
o = obs("cp_sws_inner")
add("cp_sws_inner", "2.1.8 SWS", "PASS",
    "Read Sector s2 finds the nested ID/data inside outer data and returns 256-byte inner payload",
    "descriptor data served", "descriptor data served",
    ok=check(ram_bytes("cp_sws_inner")[:256] == fx.payload(80, 256) and o["status_end"] == CLEAN and o["transfer_bytes"] == 256))

# NSD / NSI / SNI / SND / DCE / DTT / HDG / HDT / IDG / ISS / PUT / FZS / timings
o = obs("cp_nsd_deleted_f8")
add("cp_nsd_deleted_f8", "2.1.9 NSD", "PASS",
    "$F8 DAM = deleted; Read Sector returns payload(81) with RecordType bit5 set (status 0xA0)",
    "descriptor flags=0 would serve normal (oracle ignores image mark)",
    "same", finding="", ok=check(ram_bytes("cp_nsd_deleted_f8")[:512] == fx.payload(81) and o["status_end"] == DELETED),
    note="ours reads the mark and sets RT; oracles need descriptor bit5 (producer convention); hardware matches ours")
o = obs("cp_nsd_deleted_f9")
add("cp_nsd_deleted_f9", "2.1.9 NSD", "BUG",
    "$F9 === $F8 (WD1772 ignores mark LSB): Read Sector must return payload(82) with RecordType bit5 set",
    "descriptor flags=0 -> normal payload clean (ignores image mark)",
    "same",
    finding="F15", ok=check(ram_bytes("cp_nsd_deleted_f9")[:512] == fx.payload(82) and o["status_end"] == DELETED),
    note="ours status 0x80 normal: Describe only recognises exact $F8/$FB, so StxReader placed a standard $FB field over the $F9 field (media track sha differs from fixture)")
o = obs("cp_nsd_normal_fa")
add("cp_nsd_normal_fa", "2.1.9 NSD", "PASS",
    "$FA === $FB (LSB ignored): normal DAM; payload(83) clean",
    "descriptor serves normal", "descriptor serves normal",
    ok=check(ram_bytes("cp_nsd_normal_fa")[:512] == fx.payload(83) and o["status_end"] == CLEAN),
    note="CPU-visible result is right, but only because loader rewrote $FA to $FB (F15 track mutation)")
o = obs("cp_nsi_nonstd_idam_fc_sector")
add("cp_nsi_nonstd_idam_fc_sector", "2.1.6.1 NSI", "PASS",
    "$FC IDAM (=== $FE, LSB ignored): Read Sector returns payload(84) clean",
    "descriptor serves payload", "descriptor serves payload",
    ok=check(ram_bytes("cp_nsi_nonstd_idam_fc_sector")[:512] == fx.payload(84) and o["status_end"] == CLEAN),
    note="CPU-visible sector read right, but loader rewrote $FC to $FE (F15); see the Read Address row for the CRC consequence")
o = obs("cp_nsi_nonstd_idam_fc_address")
add("cp_nsi_nonstd_idam_fc_address", "2.1.6.1 NSI", "BUG",
    "Read Address of $FC IDAM returns ID bytes [0,0,1,2] and the CRC of the $FC field (0x8E,0xEC); SR <- 0",
    "Hatari returns descriptor ID bytes 0,0,1,2,CA,6F (ignores image CRC bytes)",
    "Steem returns descriptor ID bytes with its stored CRC",
    finding="F15/F6", ok=check(o["bytes"][:4] == [0,0,1,2] and o["bytes"][4:] == [0x8E,0xEC] and o["sector_register"] == 0),
    note=f"observed bytes {[hex(b) for b in o['bytes']]} SR={o['sector_register']}: the $FC field was rewritten to $FE (CRC CA6F), changing CPU-visible ID CRC bytes; and SR is not updated (F6)")
o = obs("cp_sni_no_id_read_sector")
add("cp_sni_no_id_read_sector", "2.1.10 SNI", "PASS",
    "data field with no ID: Read Sector sector 1 finds no ID -> RNF",
    "no descriptor -> RNF", "no descriptor -> RNF",
    ok=check(o["status_end"] == RNF and o["transfer_bytes"] == 0))
o = obs("cp_sni_no_id_read_track")
add("cp_sni_no_id_read_track", "2.1.10 SNI", "UNSUPPORTED",
    "only Read Track can detect a data field without ID: return track image bytes",
    "Read Track returns image bytes", "Read Track returns image bytes",
    finding="F4", ok=check(o["transfer_bytes"] >= 6000))
o = obs("cp_snd_no_data_read_address")
img_snd = META["snd.stx"]["image"]
expected_snd_id_crc = bytes([(fx.crc16(bytes([0xA1,0xA1,0xA1,0xFE,0,0,3,2])) >> 8) & 0xFF,
                             fx.crc16(bytes([0xA1,0xA1,0xA1,0xFE,0,0,3,2])) & 0xFF])
add("cp_snd_no_data_read_address", "2.1.11 SND", "BUG",
    "ID without data: Read Address finds the ID, returns 6 bytes and updates SR to track byte 0",
    "returns descriptor bytes; SR update", "returns ID bytes; SR update",
    finding="F6", ok=check(o["bytes"] == [0,0,3,2] + list(expected_snd_id_crc) and o["sector_register"] == 0),
    note=f"bytes {[hex(b) for b in o['bytes']]} match image CRC 0xAC0D (ours right vs descriptor CA6F), but SR stays {o['sector_register']} (F6)")
o = obs("cp_snd_no_data_read_sector")
add("cp_snd_no_data_read_sector", "2.1.11 SND", "PASS",
    "ID without DAM within 43 bytes: Read Sector searches and ends RNF",
    "descriptor RNF flag -> RNF (fast)", "RNF after timer",
    ok=check(o["status_end"] == RNF and o["transfer_bytes"] == 0),
    note="ours 800 ms primary 4-rev search; oracles 1 s/5 rev as usual")
o = obs("cp_dce_bad_data_crc")
add("cp_dce_bad_data_crc", "2.1.12 DCE", "ORACLE-DIFF",
    "data CRC corrupted in track image, descriptor flags=0: Read Sector delivers payload(86) with CRC Error (0x88)",
    "descriptor flags=0 -> serves payload clean (ignores image CRC bytes)",
    "descriptor flags=0 -> serves payload clean",
    ok=check(ram_bytes("cp_dce_bad_data_crc")[:512] == fx.payload(86) and o["status_end"] == CRC),
    note="ours computes CRC over image bytes (hardware/primary-right); oracles trust descriptor metadata; populates the CRC flag in a proper STX would align them")
o = obs("cp_dtt_data_track_read_track")
add("cp_dtt_data_track_read_track", "2.1.13 DTT", "UNSUPPORTED",
    "data track: only Read Track can read the single data field; return track image bytes",
    "Read Track returns image bytes", "Read Track returns image bytes",
    finding="F4", ok=check(o["transfer_bytes"] >= 6000))
o = obs("cp_hdg_hidden_gap_sector")
add("cp_hdg_hidden_gap_sector", "2.1.14 HDG", "PASS",
    "hidden sector 9 in the gap does not disturb Read Sector 1: payload(87) clean",
    "descriptor serves sector 1", "same",
    ok=check(ram_bytes("cp_hdg_hidden_gap_sector")[:512] == fx.payload(87) and o["status_end"] == CLEAN))
o = obs("cp_hdg_hidden_gap_read_track")
add("cp_hdg_hidden_gap_read_track", "2.1.14 HDG", "UNSUPPORTED",
    "hidden gap bytes only detectable by Read Track: return image including hidden field",
    "Read Track returns image bytes", "Read Track returns image bytes",
    finding="F4", ok=check(o["transfer_bytes"] >= 6000))
o = obs("cp_hdt_track79_read_track")
add("cp_hdt_track79_read_track", "2.1.15 HDT", "UNSUPPORTED",
    "nonstandard track 79: Read Track returns image bytes", "Read Track returns track 79 bytes", "same",
    finding="F4", ok=check(o["transfer_bytes"] >= 6000))
o = obs("cp_idg_invalid_gap_sector")
add("cp_idg_invalid_gap_sector", "2.1.16 IDG", "PASS",
    "invalid $F5/$F6/$F7 bytes in gap do not disturb sector 1: payload(89) clean",
    "descriptor serves sector 1", "same",
    ok=check(ram_bytes("cp_idg_invalid_gap_sector")[:512] == fx.payload(89) and o["status_end"] == CLEAN))
o = obs("cp_idg_invalid_gap_read_track")
add("cp_idg_invalid_gap_read_track", "2.1.16 IDG", "UNSUPPORTED",
    "invalid gap bytes only readable with Read Track: return image bytes",
    "Read Track returns image bytes", "Read Track returns image bytes",
    finding="F4", ok=check(o["transfer_bytes"] >= 6000))
o = obs("cp_iss_false_sync_sector1")
add("cp_iss_false_sync_sector1", "2.1.17 ISS", "PASS",
    "false 2-byte sync sequence does not disturb sector 1: payload(90) clean",
    "descriptor serves sector 1", "same",
    ok=check(ram_bytes("cp_iss_false_sync_sector1")[:512] == fx.payload(90) and o["status_end"] == CLEAN))
o = obs("cp_iss_false_sync_sector8")
add("cp_iss_false_sync_sector8", "2.1.17 ISS", "PASS",
    "ID behind only two A1s (invalid sync) must not be found by Read Sector -> RNF",
    "no descriptor -> RNF", "same",
    ok=check(o["status_end"] == RNF and o["transfer_bytes"] == 0),
    note="our Search requires A1 A1 A1 + IDAM; RNF after 4 rev")
o = obs("cp_iss_false_sync_read_track")
add("cp_iss_false_sync_read_track", "2.1.17 ISS", "UNSUPPORTED",
    "Read Track returns exact image bytes (false sync + valid sector)",
    "Read Track returns image bytes", "same", finding="F4", ok=check(o["transfer_bytes"] >= 6000))
o = obs("cp_put_partial_sector1")
add("cp_put_partial_sector1", "2.1.18 PUT", "PASS",
    "partially formatted track: known sector 1 readable = payload(91) clean",
    "descriptor serves sector 1", "same",
    ok=check(ram_bytes("cp_put_partial_sector1")[:512] == fx.payload(91) and o["status_end"] == CLEAN))
o = obs("cp_put_partial_sector2")
add("cp_put_partial_sector2", "2.1.18 PUT", "PASS",
    "no second sector exists -> RNF",
    "no descriptor -> RNF", "same",
    ok=check(o["status_end"] == RNF and o["transfer_bytes"] == 0))
o = obs("cp_put_partial_read_track")
add("cp_put_partial_read_track", "2.1.18 PUT", "UNSUPPORTED",
    "Read Track returns the partially formatted image",
    "Read Track returns image bytes", "same", finding="F4", ok=check(o["transfer_bytes"] >= 6000))

o = obs("cp_fzs_fuzzy_sector")
a = ram_bytes("cp_fzs_fuzzy_sector", "ram_hex"); b = ram_bytes("cp_fzs_fuzzy_sector", "ram2_hex")
stable = a[:256] == fx.payload(92)[:256] and b[:256] == fx.payload(92)[:256]
varies = sum(x != y for x, y in zip(a[256:512], b[256:512]))
add("cp_fzs_fuzzy_sector", "2.1.19 FZS", "PASS",
    "fuzzy sector: two reads return the same stable bytes (mask 0xFF) and differ where mask=0; status RT clear",
    "FDC_ReadSector_STX fuzzy table applies per read", "fuzzy table pointer advances, bFuzzySector",
    ok=check(stable and varies > 0),
    note=f"stable half identical, unstable half differs in {varies}/256 bytes; second read CRC error 0x88 because fuzzy bytes also change the CRC (hardware may too; existing CheckStx.cs only asserts RT clear)")

# timings
o = obs("cp_lgs_long_readtime")
exp_ms = (120 * 1024 + 30000 * 32 + 2 * 1024 + 768) / 32000.0
add("cp_lgs_long_readtime", "2.2.1 LGS", "PASS",
    f"ReadTime=30000 us replaces data span: expected completion ~{exp_ms:.2f} ms; payload(93) clean",
    "FDC_ReadSector_STX adds ReadTime*32 ticks", "SectorTiming from readTime*NORMAL_TIMING/(32*nbytes)",
    ok=check(abs(o["busy_clear_ms"] - exp_ms) <= 1.2 and ram_bytes("cp_lgs_long_readtime")[:512] == fx.payload(93) and o["status_end"] == CLEAN),
    note=f"observed {o['busy_clear_ms']} ms vs {exp_ms:.2f} ms")
o = obs("cp_shs_short_readtime")
exp_ms = (734 * 1024 + 5000 * 32 + 2 * 1024 + 768) / 32000.0
add("cp_shs_short_readtime", "2.2.1 SHS", "PASS",
    f"ReadTime=5000 us short sector2 (data at offset 734): expected ~{exp_ms:.2f} ms; payload(94) clean",
    "same ReadTime formula", "same",
    ok=check(abs(o["busy_clear_ms"] - exp_ms) <= 1.2 and ram_bytes("cp_shs_short_readtime")[:512] == fx.payload(94) and o["status_end"] == CLEAN),
    note=f"observed {o['busy_clear_ms']} ms vs {exp_ms:.2f} ms")

# SBV expected data span from Hatari formula
table = [0x20] * 32
span = 0
for tval in table:
    T = tval * 32.0 + 28.0
    prev = 0
    for step in range(16):
        cur = T * (step + 1) / 16.0
        cycles = round(cur - prev)
        prev += cycles
        span += cycles * 4
exp_ms = (120 * 1024 + span + 2 * 1024 + 768) / 32000.0
o = obs("cp_sbv_timing_table")
add("cp_sbv_timing_table", "2.2.3 SBV", "PASS",
    f"revision-2 per-16-byte timing table (32×0x20): expected data span {span} ticks, completion ~{exp_ms:.2f} ms; payload(95) clean",
    "Hatari applies table: T=value*32+28 cycles, 4 ticks/cycle",
    "Steem ignores the per-block table (only whole-sector ReadTime)",
    ok=check(abs(o["busy_clear_ms"] - exp_ms) <= 0.4 and ram_bytes("cp_sbv_timing_table")[:512] == fx.payload(95) and o["status_end"] == CLEAN),
    note=f"observed {o['busy_clear_ms']} ms vs {exp_ms:.2f} ms; a Steem-like model would take ~mask_nominal 20.3 ms")
o = obs("cp_lgt_long_track")
# end instant = index + 634*Rev/len + 768 ticks; busy measured from cmd at index
exp_long_ms = (634 * 6_400_000 / 6283 + 768) / 32000.0
add("cp_lgt_long_track", "2.2.2 LGT", "PASS",
    f"6283-byte long track cadence (1018.6 ticks/byte): expected ~{exp_long_ms:.2f} ms; payload(96) clean",
    "track image length 6283, byte timing follows MFMSize",
    "track length from STX MFMSize",
    ok=check(abs(o["busy_clear_ms"] - exp_long_ms) <= 0.25 and ram_bytes("cp_lgt_long_track")[:512] == fx.payload(96) and o["status_end"] == CLEAN),
    note=f"observed {o['busy_clear_ms']} ms vs {exp_long_ms:.2f} ms")
o = obs("cp_sht_short_track")
exp_short_ms = (634 * 6_400_000 / 6000 + 768) / 32000.0
add("cp_sht_short_track", "2.2.2 SHT", "PASS",
    f"6000-byte short track cadence (1066.7 ticks/byte): expected ~{exp_short_ms:.2f} ms; payload(96) clean",
    "same cadence rule", "same",
    ok=check(abs(o["busy_clear_ms"] - exp_short_ms) <= 0.25 and ram_bytes("cp_sht_short_track")[:512] == fx.payload(96) and o["status_end"] == CLEAN),
    note=f"observed {o['busy_clear_ms']} ms vs {exp_short_ms:.2f} ms (long track completes faster)")

# ---------------------------------------------------------------------------------------------
# Findings
# ---------------------------------------------------------------------------------------------
FINDINGS = [
    ("F1", "HIGH", "Type I Step ignores the u bit and direction memory",
     "type1_step_u_direction",
     "Step In/Out with u=0 moves the Track Register anyway (observed TR=1 for u=0 Step In; TR=0 for u=0 Step Out after TR=1), and plain Step ($2x/$3x) always steps inward instead of keeping the last Seek/Step direction (observed TR=2, TR00 clear). WD1772 CR_U gates track-register update; a direction latch persists across commands. Hatari FDC_TypeI_StepIn/StepOut/Step and Steem fdc.cpp CR_U / d all implement it."),
    ("F2", "HIGH", "Type I step rates are 32× too fast (us constants used as 32 MHz ticks)",
     "type1_seek_rate_0..3",
     "StepMilliseconds returns 6000/12000/2000/3000 ticks (0.1875/0.375/0.0625/0.09375 ms) where the datasheet/Steem/Hatari rates are 6/12/2/3 ms = 192000/384000/64000/96000 ticks. Probe measured completions at 0.22/0.38/0.06/0.22 ms (poll grid). CheckFdc.cs also asserts 6000 etc while calling them ms, so the existing suite missed the unit error."),
    ("F3", "HIGH", "15 ms head-settle / E-bit delays are 32× too short",
     "type1_verify_retry_second_id, type1_verify_missing_track, read_sector_missing_e0/e1",
     "Floppy.cs uses 15_000 ticks (0.47 ms) for the 15 ms verify settle and for the Type II/III E settling bit (line 1022/1099/1262). Datasheet prose says 15000 FDC cycles (~1.9 ms) — Hatari FDC_DELAY_US_HEAD_LOAD=15000 us and Steem milliseconds_to_hbl(15) both use 15 ms, and the project research/design records 15 ms; no source supports 0.47 ms. Probe: verify missing track clears BUSY at 0.53 ms; Read Sector $8C vs $88 aligned to index adds 1 ms (poll grid) instead of 15 ms."),
    ("F4", "HIGH", "Read Track ($E0-$EF) is an unimplemented stub",
     "read_track_standard + 10 cp_*_read_track cases",
     "Execute($0E) increments UnsupportedCommands, sets _typeOneImage=true, _busy=false and returns: zero DMA bytes, no INTRQ, Type I status (0x84/0x80) instead of one revolution of track bytes. Both oracles implement Read Track (STX image bytes for image tracks; synthesized for ST). Blocks detection of TLP, NOS, SNI, DTT, HDG, HDT, IDG, ISS, PUT and all Read-Track-only protections."),
    ("F5", "MEDIUM", "DMA pointer low byte bit 0 is not forced to 0",
     "dma_pointer_alignment",
     "Writing $FF860D=0xFF reads back 0xFF; Hatari masks the low bit (dma mask 0xff00fffe) and Steem masks io_src_w&0xfe, so the word-aligned pointer reads 0x...FE. High byte 22-bit mask (0x0C) and mid byte match. DMA transfers words at even addresses; bit0 should read 0."),
    ("F6", "MEDIUM", "Read Address does not load the Sector Register with the ID track byte",
     "read_address_standard, cp_ioi_*_read_address, cp_snd_no_data_read_address, cp_nsi_*_address, cp_iif_*_read_address",
     "All Read Address tests return the six ID bytes correctly but SectorRegister remains the value software wrote before (observed 9). Datasheet and both oracles copy the ID's first byte (track) into SR (Hatari FDC.SR = ID byte 0; Steem fdc.cpp Fdc.sr = ID track)."),
    ("F7", "HIGH", "Read Address hides bad-CRC IDs instead of delivering them with CRC Error",
     "cp_iif_bad_id_crc_image_read_address, cp_iif_bad_id_crc_flagged_read_address",
     "FirstIdField skips every ID whose CRC is bad; Read Address then searches 4 revolutions and ends RNF with no bytes. Primary/DrCoolZic ICE: Read Address must return the 6 ID bytes and report CRC Error; Hatari ReadAddress_STX returns bytes with CRC flag when descriptor RNF|CRC; Steem GetIDFields delivers descriptor IDs. (For a valid ID whose descriptor flags are 0, our Read Sector rejection is primary-right — see oracle-diff rows.)"),
    ("F8", "HIGH", "Type I verify reads only the first ID field and never scans the track",
     "type1_verify_retry_second_id, type1_verify_missing_track",
     "Verify uses FirstIdField + immediate compare: a track whose first ID has track byte 7 and second ID has track byte 0 yields Seek Error 0x94 (should find the second ID and complete without SE). On a blank track it finishes in 0.53 ms instead of waiting 15 ms settle + up to 5 revolutions (~1 s). Hatari/Steem loop sector headers/IDs until a matching valid ID or the 5-rev bound."),
    ("F9", "HIGH", "Write Sector is refused when the CPU polls status during the write (side-change timestamp updated on every disk access)",
     "write_sector_status_polling",
     "Disk.ApplyBoard() runs on every Disk register access and calls DiskDrive.Side()/SetSide() unconditionally, setting _lastSideTick=instant even when the PSG port A side line did not change. With status polling (50 us period, realistic TOS polling), CanWriteAt(gateStart) sees _lastSideTick newer than gateStart (or within 100 us) and refuses the write: status 0xC0 WPRT, RefusedWrites=1, track unchanged. Without polling, the same write succeeds (write_sector_dma_roundtrip). Only an actual side change should update the timestamp."),
    ("F10", "HIGH", "Write Track cannot write a track: no DRQ/Request to DMA, transfer length capped at 512, no F5/F6/F7 track-language translation",
     "write_track_raw_bytes, write_track_f5_f6_f7_language",
     "WriteTrack sets _writing and settles, but never calls _signals.Request(true/false,...), so U300 never sees DRQ and never supplies bytes; WriteTransfer also clamps Bytes = Math.Min(_transferBytes=6250, _transferDataBytes=512), leaving _transferDataBytes at 512. Result: _writeBytes stays all zero, the drive overwrites the track with 6 250 zeros, status ends 0x84 (LOST), and readback fails. Independently, the write path copies $F5/$F6/$F7 literally instead of writing A1 sync/C2 pre-mark/CRC (DrCoolZic §4.3/WD1772 track language). Oracles: Steem's format parser handles the standard stream; Hatari STX raw-write stores bytes but .st path does not support; primary requires translation."),
    ("F11", "HIGH", "Multiple-sector Read/Write terminate on DMA SectorCount instead of FDC search end/RNF/Force Interrupt",
     "multi_sector_read_dma_count1, multi_sector_write_dma_count1",
     "With m=1 ($98 read / $B8 write) and DMA sector count=1, one sector is transferred, status ends clean 0x80, SR stays 1. WD1772 has no DMA-count input: it advances SR and reads/writes consecutive sectors until Force Interrupt or RNF past the last sector; Hatari/Steem continue and eventually raise RNF (DMA drops overflow blocks when count=0). Our loop bound `_signals?.SectorCount` in ReadSector and WriteSector makes the FDC depend on U300 state; CheckDisk's existing MultiSector row and design/disk-path docs encode the old count-gated law and must move with the fix."),
    ("F12", "MEDIUM", "Force Interrupt $D4 (interrupt on index) never fires",
     "force_interrupt_d4_index",
     "ForceInterrupt sets _aborted=true and then awaits SettleAt(next); SettleAt returns !Superseded() && !_aborted, always false, so SetInterrupt(true,next) is skipped. Probe saw no GPIP5 low across a 250 ms window though the next index was 168.75 ms away. Datasheet Type IV i2=1 = interrupt every index; Steem implements D4 via agenda_fdc_finished; Hatari implements only immediate $D8."),
    ("F13", "HIGH", "FDC/Describe sector-length masking uses min(size,7) instead of size&3 (0xFF alias broken)",
     "cp_ssz_invalid_length_0xff",
     "WD1772 uses the low bits of the ID length: 0xFF === 0x03 => 1024 bytes (DrCoolZic 2.1.6.5). Floppy.ReadSector/WriteSector and DiskLayout.Describe use 128 << Math.Min(size,7), which for 0xFF gives 16384 and fails field recognition; StxReader then rewrites a 512-byte field (F15). Observed: Read Sector returns 512 bytes clean instead of 1024-byte payload; Hatari/Steem descriptors use 128<<(len&3)."),
    ("F14", "HIGH", "STX 1024-byte external payloads are truncated to 512 and patched without CRC update",
     "cp_ssz_1024_external_payload",
     "StxReader.ReadImageTrack uses size = Math.Min(descriptor.SectorSize, 512) and patches only that many payload bytes into a 1024-byte image field, leaving the second half old bytes and the CRC computed over old bytes. Observed: first 512 bytes match, bytes 512..1023 are zeros, status 0x88 CRC error; expected all 1024 payload bytes clean. Hatari/Steem read the descriptor dataOffset directly for all 1024 bytes."),
    ("F15", "HIGH", "STX loader rewrites non-standard marks/lengths, destroying preserved track bytes",
     "cp_nsd_deleted_f9, cp_nsd_normal_fa, cp_nsi_* , cp_ssz_invalid_length_0xff",
     "DiskLayout.Describe only recognises exact $FE/$FB/$F8 IDAM/DAM and size min(...,7); StxReader then 'places' a standard field (FE/FB, size code 2) at bitPosition/8-16, mutating the track image (track sha differs). Consequences: $F9 (=== $F8 deleted) becomes $FB normal (status loses RecordType); $FA (=== $FB) becomes $FB; $FC (=== $FE) becomes $FE and its ID CRC changes from 0x8EEC to 0xCA6F (CPU-visible Read Address bytes wrong); 0xFF length becomes 512 bytes. WD1772 ignores mark LSBs and uses length low bits; track bytes must be preserved for the byte model and Read Track."),
]

# ---------------------------------------------------------------------------------------------
# Capability matrix from DrCoolZic rev 1.4
# ---------------------------------------------------------------------------------------------
CAPABILITY = [
    ("2.1.1.1", "NOT / EXT (extra tracks)", "cp_not_extra_track_80, cp_not_extra_track_81", "SUPPORTED", "reads work after physical Seek; STX geometry raises MaxTrack"),
    ("2.1.1.2", "NOT / TNF (missing tracks)", "cp_tnf_missing_track", "SUPPORTED", "missing map -> zero bytes -> RNF after 4 rev (oracle latency differs)"),
    ("2.1.2.1", "SFT shifted track", "cp_sft_shifted_track, cp_sft_shifted_track_read_track", "PARTIAL", "Read Sector works; Read Track missing (F4)"),
    ("2.1.2.2", "SFT data over index (DOI)", "cp_doi_data_over_index", "SUPPORTED", "circular search/read delivers payload across index"),
    ("2.1.2.3", "SFT ID over index (IOI)", "cp_ioi_id_over_index_read_sector, cp_ioi_id_over_index_read_address", "PARTIAL", "sector bytes work; Read Address SR update missing (F6)"),
    ("2.1.2.4", "SFT ID beyond index (IBI)", "cp_ibi_beyond_index_read_sector", "SUPPORTED", "ID at end/data at start read cleanly"),
    ("2.1.3", "TLP track layout pattern", "cp_tlp_read_sector, cp_tlp_read_track", "PARTIAL", "Read Sector works; Read Track missing (F4)"),
    ("2.1.4", "NOS number of sectors", "cp_nos_5_sectors_s1/s5, cp_nos_10_sectors_s10, cp_nos_11_sectors_s11, cp_nos_10_read_track, cp_nos_11_read_track", "PARTIAL", "5/10/11-sector images read; Read Track missing (F4)"),
    ("2.1.5", "SSZ sector sizes", "cp_ssz_128/256/512/1024_image, cp_ssz_1024_external_payload, cp_ssz_invalid_length_0xff", "PARTIAL", "128/256/512/1024-in-image OK; 1024 external truncated (F14); 0xFF length broken (F13/F15)"),
    ("2.1.6.1", "IIF / NSI non-standard IDAM ($FC-$FF)", "cp_nsi_nonstd_idam_fc_sector, cp_nsi_nonstd_idam_fc_address", "PARTIAL", "works only after loader rewrites $FC to $FE; Read Address CRC bytes wrong (F15)"),
    ("2.1.6.2", "IIF / ITN invalid track number in ID", "cp_iif_wrong_track_at_7, cp_iif_wrong_track_at_0, type1_verify_retry_second_id", "PARTIAL", "Read Sector matches FDC TR; Type I verify does not scan IDs (F8)"),
    ("2.1.6.3", "IIF / IHN invalid head (side) byte", "cp_iif_wrong_side_read", "SUPPORTED", "ID side byte ignored by FDC match, as hardware/oracles"),
    ("2.1.6.4", "IIF / ISN invalid sector number 245-247", "none (cannot be formatted on Atari: $F5-$F7 are track-language commands; master-only)", "N/A (write-track language)", "requires F5/F6/F7 write translation (F10) and master-made STX; STX can describe it; not exercised"),
    ("2.1.6.5", "IIF / ISL invalid sector length >3", "cp_ssz_invalid_length_0xff", "BROKEN", "0xFF should equal 1024; ours 512 due min(size,7) + loader rewrite (F13/F15)"),
    ("2.1.6.6", "IIF / ICE ID CRC error", "cp_iif_bad_id_crc_image, cp_iif_bad_id_crc_image_read_address, cp_iif_bad_id_crc_flagged_*", "PARTIAL", "Read Sector rejects bad ID CRC (hardware-right; oracles descriptor-differ); Read Address does not deliver + CRC error (F7)"),
    ("2.1.7", "DSN duplicate sector numbers", "cp_dsn_duplicate_head_index, cp_dsn_duplicate_head_between, cp_dsn_rnf_retry", "SUPPORTED", "nearest ahead selection; RNF retry matches Steem, differs Hatari"),
    ("2.1.8", "SWS sector within sector", "cp_sws_outer, cp_sws_inner", "SUPPORTED", "outer payload and nested inner sector both read cleanly"),
    ("2.1.9", "NSD non-standard DAM ($F8-$FB)", "cp_nsd_deleted_f8/f9, cp_nsd_normal_fa", "PARTIAL", "$F8 works; $F9/FA loader rewrite loses mark identity (F15)"),
    ("2.1.10", "SNI sector with no ID", "cp_sni_no_id_read_sector, cp_sni_no_id_read_track", "PARTIAL", "Read Sector RNF right; Read Track missing (F4)"),
    ("2.1.11", "SND sector with no data", "cp_snd_no_data_read_address, cp_snd_no_data_read_sector", "PARTIAL", "Read Address bytes right (SR update F6); Read Sector RNF right"),
    ("2.1.12", "DCE data CRC error", "cp_dce_bad_data_crc", "SUPPORTED", "delivers payload with CRC error (ours hardware-right; oracles descriptor flags0 serve clean)"),
    ("2.1.13", "DTT data track", "cp_dtt_data_track_read_track", "UNSUPPORTED", "Read Track missing (F4)"),
    ("2.1.14", "HDG hidden data in gap", "cp_hdg_hidden_gap_sector, cp_hdg_hidden_gap_read_track", "PARTIAL", "normal sector unaffected; Read Track missing (F4)"),
    ("2.1.15", "HDT hidden data in nonstandard track", "cp_hdt_track79_read_track", "UNSUPPORTED", "Read Track missing (F4)"),
    ("2.1.16", "IDG invalid data in gap", "cp_idg_invalid_gap_sector, cp_idg_invalid_gap_read_track", "PARTIAL", "normal sector unaffected; Read Track missing (F4)"),
    ("2.1.17", "ISS invalid sync-mark sequence", "cp_iss_false_sync_sector1/sector8/read_track", "PARTIAL", "false 2-A1 sync ignored and sector1 reads; Read Track missing (F4)"),
    ("2.1.18", "PUT partially formatted track", "cp_put_partial_sector1/sector2/read_track", "PARTIAL", "known sector reads, missing RNF; Read Track missing (F4)"),
    ("2.1.19", "FZS fuzzy sector", "cp_fzs_fuzzy_sector", "SUPPORTED", "stable bits preserved, unstable bytes vary between reads (250+ bytes differ)"),
    ("2.1.20", "FZT fuzzy track", "none (not movable in STX: fuzzy table only names sector data fields; requires flux or extended container)", "N/A (STX limit)", "out of scope for STX; needs flux layer"),
    ("2.2.1", "LGS / SHS long/short sector", "cp_lgs_long_readtime, cp_shs_short_readtime", "SUPPORTED", "ReadTime applied, timing matches formula to <1 ms; oracles also apply"),
    ("2.2.2", "LGT / SHT long/short track", "cp_lgt_long_track, cp_sht_short_track", "SUPPORTED", "6283/6000-byte cadence follows track length, timing matches"),
    ("2.2.3", "SBV sector bit-rate variation", "cp_sbv_timing_table", "SUPPORTED", "revision-2 per-16-byte table applied with Hatari formula; Steem ignores table"),
    ("2.2.4", "NFA no flux area", "none (not representable in STX; flux-level)", "N/A (STX limit)", "deferred to flux layer (ladder D3)"),
    ("4.12", "Write splices", "none (not represented in STX; derives from writes/flux)", "N/A (STX limit)", "model marks splice blocks on writes but STX has no metadata to carry it; flux-level"),
]

# ---------------------------------------------------------------------------------------------
# Report
# ---------------------------------------------------------------------------------------------
def write_report():
    from collections import Counter
    verdicts = Counter(r["verdict"] for r in rows)
    bugs = [r for r in rows if r["verdict"] in ("BUG", "UNSUPPORTED")]
    # results json
    json.dump({"rows": rows, "findings": [{"id": f[0], "severity": f[1], "title": f[2], "tests": f[3], "detail": f[4]} for f in FINDINGS],
               "capability": [{"section": c[0], "mechanism": c[1], "tests": c[2], "status": c[3], "note": c[4]} for c in CAPABILITY]},
              open(os.path.join(OUT, "results.json"), "w"), indent=1)

    lines = []
    lines.append("# Disk subsystem CPU-visible audit — comparisons against Steem SSE and Hatari\n")
    lines.append("Date: 2026-12-16. Branch/worktree: audit tool in `tools/disk-fdc-audit/` "
                 "(no production code modified).\n")
    lines.append("## What was measured and how\n")
    lines.append("- **Instrument**: `tools/disk-fdc-audit/Probe` — a real `Machine` with the 68000 stopped, driven by a raw bus master through the SCU's decode. Every observation is a real 68000 bus cycle on `$FF8604/$FF8606`, the PSG ports `$FF8800/$FF8802`, the MFP GPIP at `$FFFA01` or DMA memory transfers. No disk register was called directly.\n")
    lines.append("- **Fixtures**: `build_fixtures.py` builds 39 synthetic `.stx` fixtures (image tracks, descriptors, fuzzy masks, revision-2 timing table, long/short tracks, all DrCoolZic mechanisms that STX can carry). `DiskImageLoader.Open` loads them exactly as the emulator does.\n")
    lines.append("- **Oracles**: Steem SSE v4.2.0 R10 (`steem/fdc.cpp`, `disk_stx.cpp`, `floppy_disk.cpp`) and Hatari (`src/floppies/fdc.c`, `stx.c`, `floppy.c`) are read-only in the repo. Primary sources: WD1772 datasheet as transcribed in `research/standard-parts-implementation.md` / `design/disk-drive-model.md`, and DrCoolZic *Atari Floppy Disk Copy Protection* rev 1.4 (`/opt/data/cache/scratch/cp/acp.txt`).\n")
    lines.append("- **Execution**: `python3 tools/disk-fdc-audit/run_suite.py` builds fixtures, runs the probe, runs `make_report.py`. Raw observations are in `out/observations.json`, machine-readable rows in `out/results.json`.\n")
    lines.append(f"- **Cases**: {len(MAN)} probe cases in {len(rows)} report rows (the four seek-rate probes share one row); verdict counts: " + ", ".join(f"{k}={v}" for k, v in sorted(verdicts.items())) + ". "
                 f"Verdicts `BUG`/`UNSUPPORTED` mark places where our implementation differs from the primary/our oracles; `ORACLE-DIFF` marks places where our model matches the primary source while at least one oracle differs (recorded, not silently copied).\n")

    lines.append("## Verdict summary\n")
    lines.append("| section | result |\n|---|---|\n")
    lines.append("| Read Track ($E0-$EF) | **unimplemented stub** (F4) — blocks all Read-Track-only protections |\n")
    lines.append("| Type I Step u bit / direction | **bug** (F1) |\n")
    lines.append("| Type I step rates | **bug — 32x too fast** (F2); existing check-fdc test codifies the wrong ticks |\n")
    lines.append("| 15 ms head settle / E bit | **bug — 32x too short** (F3) |\n")
    lines.append("| Type I verify | **bug** — first ID only, no ID scan, no 5-rev wait (F3/F8) |\n")
    lines.append("| Write Sector with status polling | **bug** — side-change timestamp updated on every Disk access (F9) |\n")
    lines.append("| Write Track | **broken** — no DRQ/Request to DMA, 512-byte cap, zeroed track + LOST; no F5/F6/F7 language (F10) |\n")
    lines.append("| Multiple-sector Read | **bug** — stops on DMA sector count instead of FDC search/RNF (F11) |\n")
    lines.append("| Force Interrupt $D4 | **bug** — dead branch, never interrupts (F12) |\n")
    lines.append("| DMA pointer bit 0 | **bug** — reads odd pointer (F5) |\n")
    lines.append("| Read Address | **bug** — SR not updated (F6), bad-CRC ID hidden (F7) |\n")
    lines.append("| Sector length / STX loader | **bug** — min(size,7) instead of &3 (F13); 1024 external payload truncated to 512 (F14); nonstandard marks/lengths rewritten on load (F15) |\n")
    lines.append("| Correct against primary where oracles differ | 16 us re-access rule, four-revolution RNF window, DCE CRC from image bytes, bad-ID-CRC Read Sector rejection, $F8 deleted mark, RNF duplicate retry (Steem-compatible vs Hatari) |\n")
    lines.append("| Supported mechanisms | extra/missing tracks, DOI, IBI, DSN, SWS, DCE, FZS, LGS/SHS, LGT/SHT, SBV, PSG side/drive select, standard read/write round trip |\n")
    lines.append("| Not representable in STX | FZT, NFA, write splices (flux layer, deferred) |\n\n")

    def esc(x):
        return str(x).replace("|", "\\|").replace("\n", " ")
    lines.append("## All cases — our observation, primary expectation, oracle differences, verdict\n")
    lines.append("| case | category | our observation | primary / datasheet | Hatari | Steem | verdict | finding |\n|---|---|---|---|---|---|---|---|\n")
    for r in rows:
        lines.append("| " + " | ".join(["`" + esc(r["id"]) + "`", esc(r["category"]), esc(r["ours"]),
                                       esc(r["primary"]), esc(r["hatari"]), esc(r["steem"]),
                                       "**" + esc(r["verdict"]) + "**", esc(r["finding"])]) + " |\n")
        if r["note"]:
            lines.append(f"|  |  | *{esc(r['note'])}* |  |  |  |  |  |\n")

    lines.append("\n## Findings (sorted by severity)\n")
    for fid, sev, title, tests, detail in FINDINGS:
        lines.append(f"### {fid} — {title} ({sev})\n")
        lines.append(f"Tests: `{tests}`\n\n{detail}\n\n")

    lines.append("## Copy-protection capability matrix (DrCoolZic rev 1.4)\n")
    lines.append("| § | Mechanism | Tests | Status | Notes |\n|---|---|---|---|---|\n")
    for sec, mech, tests, status, note in CAPABILITY:
        lines.append("| " + " | ".join([esc(sec), esc(mech), esc(tests), "**" + esc(status) + "**", esc(note)]) + " |\n")
    lines.append("\nLegend: SUPPORTED = CPU-visible behaviour matches primary/oracles in the tested classes; PARTIAL = some sub-cases work, others blocked by a finding; BROKEN/UNSUPPORTED = gap; N/A (STX limit) = the Pasti container cannot express the protection, deferred to a flux layer.\n")

    lines.append("\n## Oracle divergences recorded (Hatari/Steem are comparison points, not authorities)\n")
    lines.append("1. **16 us re-access stale read** (`fdc_reaccess_16us`): ours implements the WD1772 datasheet rule; both oracles return the new value immediately. Ours is right.\n")
    lines.append("2. **RNF search window** (`read_sector_rnf_timing`, `cp_tnf_missing_track`): ours 4 revolutions = 800 ms (datasheet wording quoted in research:295); Hatari 5 index pulses = 1000 ms; Steem 1-second timer. Latency-only; ours follows the project's primary reading.\n")
    lines.append("3. **Bad data CRC from image bytes** (`cp_dce_bad_data_crc`): ours sets status 0x88 from the track bytes; oracles with descriptor flags=0 serve clean because they never scan CRC bytes. A producer that sets the STX CRC flag makes all agree; ours matches the hardware byte stream.\n")
    lines.append("4. **Bad ID CRC in image** (`cp_iif_bad_id_crc_image`): ours rejects the sector (RNF) from the image CRC; oracles with flags=0 serve the descriptor payload. Same conclusion.\n")
    lines.append("5. **$F8 deleted mark** (`cp_nsd_deleted_f8`): ours reports RecordType from the image mark; oracles rely on the descriptor Deleted bit (flags=0 in our fixture -> they would report normal). Hardware matches ours.\n")
    lines.append("6. **RNF duplicate retry** (`cp_dsn_rnf_retry`): ours serves the farther valid duplicate (Steem retry); Hatari returns RNF on the nearest duplicate. The oracle split is documented in CheckStx.cs:27; ours chose Steem-compatible behaviour.\n")
    lines.append("7. **Read Address ID CRC source** (`cp_snd_no_data_read_address`): ours returns the CRC bytes actually in the track image (0xAC0D); oracles return the STX descriptor IdCrc field (0xCA6F). Hardware has only the track bytes; ours is right. (Compare F15 where the loader rewrote the image, corrupting this.)\n")
    lines.append("8. **Steem ignores the revision-2 per-block timing table** (`cp_sbv_timing_table`): ours follows Hatari's formula and the #360 ruling; Steem uses only whole-sector ReadTime.\n")
    lines.append("9. **Hatari lacks $D4 interrupt-on-index** (`force_interrupt_d4_index`): Steem and datasheet have it; ours intended it but the branch is dead (F12).\n")
    lines.append("10. **Byte access to $FF8604/$FF8606** (`bus_byte_access_faults`): ours raises BERR per the project's word-only ruling (#340/#350); both oracles accept byte accesses without bus error.\n")

    lines.append("\n## Deferred / out of STX capability\n")
    lines.append("- **No Flux Area (2.2.4 NFA)**, **Fuzzy Track (2.1.20 FZT)**, **write splices (4.12)**: require flux-level timing/revolution data that Pasti STX does not carry. Deferred to the flux layer (ladder D3). The byte model has no flux transition representation; a zero-filled gap is not an NFA.\n")
    lines.append("- **Invalid sector number 245-247 (2.1.6.4 ISN)**: cannot be formatted on an Atari because $F5-$F7 are Write Track language commands; master-made images can be described in STX but our Write Track cannot create them (F10).\n")
    lines.append("- **Read Track** is the single largest blocker: 10 of the 34 mechanism rows need it and every one fails until F4 is fixed.\n")
    lines.append("- **No production code was changed**; this pass is measurement + oracle reasoning only.\n")

    open(os.path.join(OUT, "report.md"), "w").write("".join(lines))
    print(f"wrote out/report.md ({len(rows)} rows), out/results.json; verdicts: {dict(verdicts)}")
    # sanity: every manifest id has a row
    covered = {r['id'] for r in rows}
    missing = [m for m in MAN if m not in covered and not (m.startswith("type1_seek_rate_") and "type1_seek_rate_0..3" in covered)]
    if missing:
        print("WARNING manifest cases without rows:", missing)


if __name__ == "__main__":
    write_report()
