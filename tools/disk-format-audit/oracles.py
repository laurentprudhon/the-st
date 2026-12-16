"""Independent transcriptions of the vendored reference emulators' disk-image readers
and writers, for the disk-format conformance audit.

Everything here is transcribed from files in this repository and carries the source
location it comes from:

  Hatari (hatari/src/...):
    - floppies/st.c IT_ST_ReadDisk: whole file as sector data (no validation).
    - floppies/msa.c MSA_UnCompress (lines 118-250) and MSA_WriteDisk (lines 310-430).
    - floppies/dim.c DIM_ReadDisk (lines 62-95); DIM_WriteDisk is compiled out
      (`#undef SAVE_TO_DIM_IMAGES` at line 25) and returns false.
    - floppy.c Floppy_FindDiskDetails / Floppy_DoubleCheckFormat (lines 760-860).
    - floppies/stx.c STX_ReadDisk / STX_BuildStruct (lines 326-345, 989-1320).

  Steem SSE (steemsse-V4.2.0_R10/steem/...):
    - diskman.cpp TSF314::SetDisk regular-image branch (lines 6480-6890):
      ST/DIM body and BPB handling, MSA decompression to a temp ST.
    - diskman.cpp MSA write-back (lines 7200-7280): uncompressed tracks.
    - fdc.cpp type-II write path (lines 1280-1330) and write-track guard (line 1906).
    - floppy_disk.cpp TFloppyDisk::SeekSector / GetIDFields / GetRawTrackData
      (lines 300-370, 475-600).
    - disk_stx.cpp TImageSTX::Open / LoadTrack / GetSector (entire file).
    - diskman.cpp STT header/table reader (lines 6690-6730).
"""

from __future__ import annotations

import struct
from dataclasses import dataclass, field

TRACK_BYTES = 6250
DD_TRACK_BYTES_STEEM = 6256
DATA_BYTES = 512


def be16(b, at):
    return (b[at] << 8) | b[at + 1]


def le16(b, at):
    return b[at] | (b[at + 1] << 8)


def le32(b, at):
    return b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24)


@dataclass
class OracleResult:
    ok: bool
    decoded: bytes | None = None
    error: str = ""
    warnings: list[str] = field(default_factory=list)
    geometry: dict | None = None
    details: dict = field(default_factory=dict)


# =====================================================================================
# Hatari
# =====================================================================================

def hatari_find_disk_details(buf: bytes) -> dict:
    """floppy.c:840 Floppy_FindDiskDetails + :766 Floppy_DoubleCheckFormat."""
    size = len(buf)
    if size < 28:
        # Hatari dereferences bytes 19-20 and 24-27 unconditionally; a file shorter than
        # that is a read past the buffer in the C code, so callers should gate it.
        return {"spt": 0, "sides": 0, "tracks": 0, "invalid": True}
    spt = buf[24] | (buf[25] << 8)
    sides = buf[26] | (buf[27] << 8)
    total = buf[19] | (buf[20] << 8)
    note = "bpb"
    if total != size // 512 or sides == 0 or sides > 2 or spt == 0 or spt > 48:
        note = "size-rule"
        sides_fixed = 1 if size < 500 * 1024 else 2
        total_sectors = size // 512
        spt_fixed = None
        for s in (9, 10, 11, 12):
            for tr in range(80, 85):
                if total_sectors == tr * s * sides_fixed:
                    spt_fixed = s
                    break
            if spt_fixed is not None:
                break
        if spt_fixed is None:
            if 5 <= spt <= 48:
                spt_fixed = spt
                note = "size-rule (spt from BPB)"
            else:
                spt_fixed = total_sectors // 80 // sides_fixed
                note = "size-rule (80 tracks guess)"
        sides = sides_fixed
        spt = spt_fixed
    tracks = (size // 512) // spt // sides if spt and sides else 0
    return {"spt": spt, "sides": sides, "tracks": tracks, "note": note}


def hatari_st(data: bytes) -> OracleResult:
    """st.c:ST_ReadDisk accepts every file; geometry is floppy.c's job."""
    if len(data) < 28:
        return OracleResult(False, error="ST_ReadDisk: file too short for Floppy_FindDiskDetails")
    g = hatari_find_disk_details(data)
    return OracleResult(True, decoded=data, geometry=g)


def hatari_msa(data: bytes) -> OracleResult:
    """msa.c:118 MSA_UnCompress, transcribed line for line."""
    if len(data) < 10:
        return OracleResult(False, error="MSA header truncated")
    ident = be16(data, 0)
    spt = be16(data, 2)
    sides_m1 = be16(data, 4)
    start = be16(data, 6)
    end = be16(data, 8)
    if ident != 0x0E0F or end > 86 or start > end or spt > 56 or sides_m1 > 1 or len(data) <= 10:
        return OracleResult(False, error="MSA_UnCompress: bad header")
    sides = sides_m1 + 1
    out = bytearray()
    at = 10
    left = len(data) - 10
    warnings = []
    for track in range(start, end + 1):
        for side in range(sides):
            if left - 2 < 0:
                return OracleResult(False, error="MSA: premature end of file")
            track_bytes = DATA_BYTES * spt
            stored = be16(data, at)
            at += 2
            left -= 2
            if stored == track_bytes:
                left -= stored
                if left < 0:
                    return OracleResult(False, error="MSA: premature end of file")
                out.extend(data[at:at + track_bytes])
                at += stored
            else:
                written = 0
                while written < track_bytes:
                    left -= 1
                    if left < 0:
                        return OracleResult(False, error="MSA: premature end of file")
                    byte = data[at]
                    at += 1
                    if byte != 0xE5:
                        out.append(byte)
                        written += 1
                    else:
                        left -= 3
                        if left < 0:
                            return OracleResult(False, error="MSA: premature end of file")
                        filler = data[at]
                        run = be16(data, at + 1)
                        at += 3
                        if run + written > track_bytes:
                            warnings.append(
                                f"track {track} side {side}: run {run} clamped to {track_bytes - written}")
                            run = track_bytes - written
                        out.extend(bytes([filler]) * run)
                        written += run
    result = bytes(out)
    g = hatari_find_disk_details(result)
    return OracleResult(True, decoded=result, warnings=warnings, geometry=g,
                        details={"header": {"spt": spt, "sides": sides, "first": start, "last": end}})


def hatari_dim(data: bytes) -> OracleResult:
    """dim.c:62 DIM_ReadDisk: header check, strip 32 bytes, then .st semantics."""
    if len(data) < 32:
        return OracleResult(False, error="DIM_ReadDisk: file shorter than the header it indexes")
    if data[0] != 0x42 or data[1] != 0x42 or data[3] != 0 or data[0x0A] != 0:
        return OracleResult(False, error="DIM_ReadDisk: not a valid DIM image")
    body = data[32:]
    if len(body) < 28:
        return OracleResult(False, error="DIM body too short for Floppy_FindDiskDetails")
    g = hatari_find_disk_details(body)
    return OracleResult(True, decoded=body, geometry=g,
                        details={"header": {"used": data[3], "sides": data[6] + 1, "spt": data[8],
                                            "first": data[0x0A], "last": data[0x0C],
                                            "hd": data[0x0D]}})


def _hatari_find_run(buf: bytes, at: int, remaining: int) -> int:
    """msa.c:300 MSA_FindRunOfBytes."""
    is_marker = buf[at] == 0xE5
    if remaining < 2:
        return 1 if remaining == 1 and is_marker else 0
    total = 1
    scanned = buf[at]
    i = 1
    while i < remaining:
        if buf[at + i] == scanned:
            total += 1
        else:
            break
        i += 1
    if total < 4 and not is_marker:
        total = 0
    return total


def hatari_msa_encode(st_bytes: bytes) -> bytes:
    """msa.c:310 MSA_WriteDisk: header, then Hatari's RLE-or-raw per track."""
    g = hatari_find_disk_details(st_bytes)
    spt, sides = g["spt"], g["sides"]
    track_bytes = spt * DATA_BYTES
    tracks = (len(st_bytes) // DATA_BYTES) // spt // sides if spt and sides else 0
    out = bytearray()
    out += struct.pack(">HHHHH", 0x0E0F, spt, sides - 1, 0, tracks - 1)
    for track in range(tracks):
        for side in range(sides):
            base = track * sides * track_bytes + side * track_bytes
            src = st_bytes[base:base + track_bytes]
            enc = bytearray()
            at = 0
            while at < len(src):
                run = _hatari_find_run(src, at, len(src) - at)
                if run == 0:
                    enc.append(src[at])
                    at += 1
                else:
                    enc += bytes([0xE5, src[at]]) + struct.pack(">H", run)
                    at += run
            if len(enc) < track_bytes:
                out += struct.pack(">H", len(enc)) + enc
            else:
                out += struct.pack(">H", track_bytes) + src
    return bytes(out)


def hatari_geometry_from_msa_file(data: bytes) -> dict:
    return hatari_find_disk_details(data)


# =====================================================================================
# Steem SSE
# =====================================================================================

def _steem_bpb_geometry(body: bytes, file_len: int) -> dict:
    """diskman.cpp:6760-6860: BPB validation and the guess loop after it."""
    if len(body) < 28:
        return {"ok": False, "error": "body too short for BPB"}
    bytes_per_sector = le16(body, 0x0B)
    total = le16(body, 0x13)
    spt = le16(body, 0x18)
    sides = le16(body, 0x1A)
    corrupt = bytes_per_sector not in (128, 256, 512, 1024) or spt < 1 or spt > 26 or sides < 1 or sides > 2
    valid = not corrupt and total * bytes_per_sector == file_len
    note = "bpb"
    if not valid:
        note = "guess"
        if corrupt:
            bytes_per_sector = 512
        spt = 0
        total = file_len // bytes_per_sector
        sides = 1 if total < 1100 else 2
        found = False
        t_scan = total
        while True:
            for t in range(75, 86):
                for s in range(8, 14):
                    if t_scan == (t + 1) * s * sides:
                        spt = s
                        found = True
                        break
                if found:
                    break
            if found:
                break
            if t_scan < 10:
                break
            t_scan -= 1
        if not found:
            return {"ok": False, "error": "FIMAGE_WRONGFORMAT (no geometry matched)", "note": note}
        total = t_scan
    tracks = (total // spt) // sides if spt and sides else 0
    return {"ok": True, "spt": spt, "sides": sides, "tracks": tracks,
            "bytes_per_sector": bytes_per_sector, "valid_bpb": valid, "note": note}


def steem_st(data: bytes) -> OracleResult:
    """diskman.cpp SetDisk regular image branch for .st (lines 6640-6800)."""
    if len(data) < 512:
        return OracleResult(False, error="FIMAGE_WRONGFORMAT: file shorter than 512 bytes")
    g = _steem_bpb_geometry(data, len(data))
    if not g.get("ok"):
        return OracleResult(False, error=g.get("error", "refused"))
    return OracleResult(True, decoded=data, geometry=g)


def steem_msa(data: bytes) -> OracleResult:
    """diskman.cpp:6510-6645 (MSA -> temp ST), plus :6790-6820 (geometry override)."""
    if len(data) < 512:
        return OracleResult(False, error="FIMAGE_WRONGFORMAT: file shorter than 512 bytes")
    if len(data) < 10:
        return OracleResult(False, error="MSA header truncated")
    ident = be16(data, 0)
    spt = be16(data, 2)
    sides_m1 = be16(data, 4)
    start = be16(data, 6)
    end = be16(data, 8)
    if (spt < 1 or spt > 26 or sides_m1 < 0 or sides_m1 > 1 or start < 0 or start > 85
            or start >= end or end < 1 or end > 85):
        return OracleResult(False, error="FIMAGE_WRONGFORMAT: MSA header rejected by Steem")
    sides = sides_m1 + 1
    track_bytes = spt * DATA_BYTES
    temp = bytearray()
    at = 10
    for n in range(0, end + 1):
        for s in range(sides):
            if n < start:
                continue
            if at + 2 > len(data):
                return OracleResult(False, error="FIMAGE_WRONGFORMAT: MSA file ends before its tracks")
            length = be16(data, at)
            at += 2
            if length > track_bytes or length == 0:
                return OracleResult(False, error="FIMAGE_WRONGFORMAT: bad MSA track length")
            if at + length > len(data):
                return OracleResult(False, error="FIMAGE_WRONGFORMAT: MSA track runs past the file")
            chunk = data[at:at + length]
            at += length
            if length == track_bytes:
                temp += chunk
            else:
                out = bytearray()
                p = 0
                while p < length and len(out) < track_bytes + 8:
                    dat = chunk[p]
                    p += 1
                    if dat == 0xE5:
                        if p + 3 > length:
                            return OracleResult(False, error="FIMAGE_WRONGFORMAT: MSA run truncated")
                        filler = chunk[p]
                        run = be16(chunk, p + 1)
                        p += 3
                        for _ in range(run):
                            if len(out) >= track_bytes + 8:
                                break
                            out.append(filler)
                    else:
                        out.append(dat)
                if len(out) >= track_bytes + 8:
                    return OracleResult(False, error="FIMAGE_WRONGFORMAT: MSA track overrun")
                if len(out) < track_bytes:
                    # Steem does not check the fill count: the rest of its STBuf is what the
                    # heap held. Model it as zeros but record the fact.
                    out += bytes(track_bytes - len(out))
                temp += out[:track_bytes]
    temp_bytes = bytes(temp)
    # geometry from the temp ST's BPB, with Steem's MSA override when the BPB is invalid
    g = _steem_bpb_geometry(temp_bytes, len(temp_bytes))
    if not g.get("ok"):
        # MSA always fills the geometry from its header when the BPB is invalid:
        # bpbi.SectorsPerTrack = MSA_SecsPerTrack; bpbi.Sides = MSA_Sides+1;
        # bpbi.Sectors = (MSA_EndTrack+1)*spt*sides
        g = {"ok": True, "spt": spt, "sides": sides,
             "tracks": ((end + 1) * spt * sides) // spt // sides,
             "valid_bpb": False, "note": "msa-header override"}
    return OracleResult(True, decoded=temp_bytes, geometry=g,
                        details={"header": {"spt": spt, "sides": sides, "first": start, "last": end}})


def steem_msa_encode(decoded_st: bytes, spt: int, sides: int, start: int = 0, end: int | None = None) -> bytes:
    """diskman.cpp:7201-7270: uncompressed tracks written back on close."""
    if end is None:
        end = ((len(decoded_st) // DATA_BYTES) // spt // sides) - 1
    track_bytes = spt * DATA_BYTES
    out = bytearray()
    out += struct.pack(">HHHHH", 0x0E0F, spt, sides - 1, start, end)
    for t in range(0, end + 1):
        for s in range(sides):
            base = t * sides * track_bytes + s * track_bytes
            chunk = decoded_st[base:base + track_bytes]
            if len(chunk) < track_bytes:
                chunk = chunk + bytes(track_bytes - len(chunk))
            out += struct.pack(">H", track_bytes) + chunk
    return bytes(out)


def steem_dim(data: bytes) -> OracleResult:
    """diskman.cpp:6740-6760: magic + all-sectors byte, header stripped, .st body."""
    if len(data) < 512:
        return OracleResult(False, error="FIMAGE_WRONGFORMAT: file shorter than 512 bytes")
    if data[0] != 0x42 or data[1] != 0x42:
        return OracleResult(False, error="FIMAGE_DIMNOMAGIC")
    if data[3] != 0:
        return OracleResult(False, error="FIMAGE_DIMTYPENOTSUPPORTED")
    body = data[32:]
    g = _steem_bpb_geometry(body, len(body))
    if not g.get("ok"):
        return OracleResult(False, error=g.get("error", "FIMAGE_WRONGFORMAT"))
    return OracleResult(True, decoded=body, geometry=g)


# =====================================================================================
# STX / STT parsing (Steem and Hatari acceptance + structure)
# =====================================================================================

def steem_stx_open(data: bytes) -> OracleResult:
    """disk_stx.cpp TImageSTX::Open (lines 198-275)."""
    if len(data) < 16:
        return OracleResult(False, error="STX shorter than the header")
    if data[0:3] != b"RSY":
        return OracleResult(False, error="not RSY")
    version = le16(data, 4)
    if version < 3:
        return OracleResult(False, error=f"version {version} < 3")
    track_count = data[10]
    revision = data[11]
    pos = 16
    tracks = []
    table = {}
    max_track = 0
    has_side1 = False
    # Steem does not bounds check the record chain; the audit guards so a corrupt fixture
    # reports an oracle over-read instead of crashing the suite.
    for i in range(track_count):
        if pos + 16 > len(data):
            return OracleResult(False, error="Steem would read past the buffer (no bounds check)")
        rec_size = le32(data, pos)
        fuzzy = le32(data, pos + 4)
        sec_count = le16(data, pos + 8)
        flags = le16(data, pos + 10)
        track_length = le16(data, pos + 12)
        track_number = data[pos + 14]
        t = track_number & 0x7F
        side = (track_number >> 7) & 1
        if side:
            has_side1 = True
        max_track = max(max_track, t)
        tracks.append({"i": i, "trackNumber": track_number, "track": t, "side": side,
                       "recordSize": rec_size, "fuzzyCount": fuzzy, "sectorCount": sec_count,
                       "flags": flags, "trackLength": track_length})
        table[track_number] = len(tracks) - 1
        pos += rec_size
    return OracleResult(True, geometry={"tracks": max_track + 1, "sides": 2 if has_side1 else 1},
                        details={"version": version, "revision": revision, "trackCount": track_count,
                                 "tracks": tracks, "table": table})


def hatari_stx_open(data: bytes) -> OracleResult:
    """stx.c:326 STX_ReadDisk (4-byte header id only) + STX_BuildStruct header reads."""
    if len(data) <= 4 or data[0:4] != b"RSY\0":
        return OracleResult(False, error="not a valid STX image (header magic)")
    if len(data) < 16:
        return OracleResult(False, error="STX shorter than 16-byte header; parser would over-read")
    version = le16(data, 4)
    track_count = data[10]
    revision = data[11]
    pos = 16
    tracks = []
    for i in range(track_count):
        if pos + 16 > len(data):
            return OracleResult(False, error="Hatari would read past the buffer (no bounds check)")
        rec_size = le32(data, pos)
        fuzzy = le32(data, pos + 4)
        sec_count = le16(data, pos + 8)
        flags = le16(data, pos + 10)
        mfm = le16(data, pos + 12)
        tn = data[pos + 14]
        simple = sec_count > 0 and (flags & 1) == 0
        tracks.append({"i": i, "track": tn & 0x7F, "side": (tn >> 7) & 1,
                       "recordSize": rec_size, "fuzzyCount": fuzzy,
                       "sectorCount": sec_count, "flags": flags, "mfmSize": mfm,
                       "simple": simple})
        if rec_size <= 0:
            return OracleResult(False, error="Hatari would loop forever on a zero record size")
        pos += rec_size
    return OracleResult(True, details={"version": version, "revision": revision,
                                       "trackCount": track_count, "tracks": tracks})


def steem_stt_open(data: bytes) -> OracleResult:
    """diskman.cpp:6690-6730 STT file header and table."""
    if len(data) < 14:
        return OracleResult(False, error="STT shorter than header")
    magic = data[0:4]
    version = le16(data, 4)
    all_flags = le16(data, 8)
    track_count = le16(data, 10)
    sides = le16(data, 12)
    if magic != b"STEM" or version != 1 or (all_flags & 1) == 0:
        return OracleResult(False, error="FIMAGE_WRONGFORMAT (STEM/version/all-track flags)")
    table = []
    pos = 14
    truncated = False
    for s in range(sides):
        for t in range(track_count):
            if pos + 6 > len(data):
                truncated = True
                table.append({"side": s, "track": t, "offset": 0, "length": 0})
                pos += 6
                continue
            table.append({"side": s, "track": t, "offset": le32(data, pos), "length": le16(data, pos + 4)})
            pos += 6
    return OracleResult(True, details={"trackCount": track_count, "sides": sides,
                                       "table": table, "truncated": truncated})


def steem_stt_track_ids(data: bytes, track_start: int) -> OracleResult:
    """floppy_disk.cpp:300 GetIDFields for STT (sector section)."""
    if track_start == 0:
        return OracleResult(True, details={"ids": [], "note": "track absent (offset 0)"})
    if track_start + 6 > len(data):
        return OracleResult(False, error="track start past the file")
    if data[track_start:track_start + 4] != b"TRCK":
        return OracleResult(False, error="TRCK magic missing")
    data_flags = le16(data, track_start + 4)
    if not (data_flags & 1):
        return OracleResult(True, details={"ids": [], "note": "raw-only or no sector section"})
    pos = track_start + 6
    if pos + 6 > len(data):
        return OracleResult(False, error="sector section header truncated")
    # offset is ignored by GetIDFields, flags ignored, count read
    count = le16(data, pos + 4)
    pos += 6
    ids = []
    for _ in range(count):
        if pos + 10 > len(data):
            return OracleResult(False, error="sector entry truncated")
        ids.append({
            "track": data[pos], "side": data[pos + 1], "number": data[pos + 2],
            "sizeCode": data[pos + 3],
            "crc": (data[pos + 4] << 8) | data[pos + 5],
            "offset": le16(data, pos + 6), "length": le16(data, pos + 8),
        })
        pos += 10
    return OracleResult(True, details={"ids": ids, "dataFlags": data_flags})


def steem_stt_raw(data: bytes, track_start: int):
    """floppy_disk.cpp:561 GetRawTrackData for STT."""
    if track_start == 0 or track_start + 6 > len(data) or data[track_start:track_start + 4] != b"TRCK":
        return None
    flags = le16(data, track_start + 4)
    pos = track_start + 6
    if flags & 1:
        if pos + 2 > len(data):
            return None
        off = le16(data, pos)
        pos = track_start + off
    if flags & 2:
        if pos + 8 > len(data):
            return None
        # offset, flags, trackDataOffset, trackDataLen
        toff = le16(data, pos + 4)
        tlen = le16(data, pos + 6)
        start = track_start + toff
        if start + tlen > len(data):
            return None
        return data[start:start + tlen]
    return None
