#!/usr/bin/env python3
"""Disk-format reader/writer conformance audit for `the-st`.

Generates deterministic fixtures for the five containers (.st, .msa, .dim, .stx, .stt),
runs the repository's loader/writers through the `probe` tool, runs independent
transcriptions of Hatari's and Steem SSE's readers/writers (`oracles.py`) plus the
stand-alone Hatari oracle binary (`tools/image-oracle/oracle.c`), and writes the
divergence matrix to results.json and REPORT.md.
"""

from __future__ import annotations

import hashlib
import json
import os
import shutil
import struct
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent
WORKTREE = ROOT.parents[1]
PROBE_DLL = ROOT / "Probe" / "bin" / "Debug" / "net11.0" / "probe.dll"
OUT = ROOT / "out"
ORACLE_BIN = OUT / "oracle_hatari"
REAL_DIR = Path("/opt/data/cache/disk-images/images")
FIX = ROOT / "fixtures"

DOTNET_ENV = os.environ.copy()
DOTNET_ENV["DOTNET_ROOT"] = "/opt/data/.dotnet"
DOTNET_ENV["PATH"] = "/opt/data/.dotnet:" + DOTNET_ENV.get("PATH", "")
DOTNET_ENV["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1"
DOTNET_ENV["TMPDIR"] = "/opt/data/cache/scratch/disk-format-audit/tmp"

sys.path.insert(0, str(ROOT))
import oracles  # noqa: E402


def sha(data: bytes | bytearray) -> str:
    return hashlib.sha256(bytes(data)).hexdigest()


def run_probe(args: list[str]) -> dict:
    proc = subprocess.run(["dotnet", str(PROBE_DLL), *args], capture_output=True, text=True, env=DOTNET_ENV)
    if proc.returncode != 0 and not proc.stdout.strip():
        return {"ok": False, "error": f"probe exit {proc.returncode}: {proc.stderr.strip()[:300]}"}
    try:
        return json.loads(proc.stdout)
    except Exception as exc:  # noqa: BLE001
        return {"ok": False, "error": f"probe json: {exc}: {proc.stdout[:200]} {proc.stderr[:200]}"}


def probe_summary(path: Path) -> dict:
    return run_probe(["summary", str(path)])


def probe_sector_image(path: Path, out: Path) -> bytes | None:
    r = run_probe(["sector-image", str(path), str(out)])
    if not r.get("ok"):
        return None
    return out.read_bytes()


def oracle_hatari_binary(path: Path, out: Path) -> tuple[int, str, bytes | None]:
    proc = subprocess.run([str(ORACLE_BIN), str(path), str(out)], capture_output=True, text=True)
    data = out.read_bytes() if proc.returncode == 0 and out.exists() else None
    return proc.returncode, (proc.stderr or "").strip(), data


# =====================================================================================
# Fixtures
# =====================================================================================

def payload(track: int, side: int, sector: int) -> bytes:
    return bytes((track * 7 + side * 3 + sector * 11 + i * 5) & 0xFF for i in range(512))


def standard_track(track: int, side: int, spt: int = 9) -> bytes:
    """A 6 250-byte synthetic 9/10/11-sector track (enough for descriptors/track images)."""
    if spt == 11:
        sector_bytes, index_gap, lockup, post = 566, 10, 3, 1
        order = [((slot * 6) % 11) + 1 for slot in range(11)]
    else:
        sector_bytes, index_gap, lockup, post = 614, {9: 60, 10: 22}.get(spt, 60), 12, 40
        order = list(range(1, spt + 1))
    length = 6250 if spt != 18 else 12500
    buf = bytearray([0x4E] * length)
    for slot, sector in enumerate(order):
        at = index_gap + slot * sector_bytes
        buf[at:at + lockup] = b"\x00" * lockup
        idam = at + lockup + 3
        buf[idam - 3:idam] = b"\xA1\xA1\xA1"
        buf[idam] = 0xFE
        buf[idam + 1] = track & 0xFF
        buf[idam + 2] = side & 0xFF
        buf[idam + 3] = sector
        buf[idam + 4] = 2
        crc = crc16(bytes(buf[idam - 3:idam + 5]))
        buf[idam + 5] = (crc >> 8) & 0xFF
        buf[idam + 6] = crc & 0xFF
        beat = at + lockup + 3 + 41
        buf[at + lockup + 3 + 26:at + lockup + 3 + 26 + 12] = b"\x00" * 12
        dam = idam + 44
        buf[dam - 3:dam] = b"\xA1\xA1\xA1"
        buf[dam] = 0xFB
        buf[dam + 1:dam + 1 + 512] = payload(track, side, sector)
        crc = crc16(bytes(buf[dam - 3:dam + 1 + 512]))
        buf[dam + 1 + 512] = (crc >> 8) & 0xFF
        buf[dam + 2 + 512] = crc & 0xFF
    return bytes(buf)


def crc16(data: bytes) -> int:
    crc = 0xFFFF
    for value in data:
        crc ^= value << 8
        for _ in range(8):
            crc = ((crc << 1) ^ 0x1021) & 0xFFFF if crc & 0x8000 else (crc << 1) & 0xFFFF
    return crc


def write_bpb(sector: bytearray, spt: int, sides: int, total: int, bytes_per_sector: int = 512) -> None:
    sector[0x0B:0x0D] = struct.pack("<H", bytes_per_sector)
    sector[0x0D] = 2
    sector[0x0E:0x10] = struct.pack("<H", 1)
    sector[0x10] = 1
    sector[0x11:0x13] = struct.pack("<H", 112)
    sector[0x13:0x15] = struct.pack("<H", total if total < 65536 else 0)
    sector[0x15] = 0xF9
    sector[0x16:0x18] = struct.pack("<H", 5)
    sector[0x18:0x1A] = struct.pack("<H", spt)
    sector[0x1A:0x1C] = struct.pack("<H", sides)
    sector[0x1C:0x20] = b"\x00\x00\x00\x00"
    sector[0x20:0x24] = struct.pack("<I", total)
    sector[0x24] = 0
    sector[0x26] = 0x29
    sector[0x27:0x2B] = struct.pack("<I", 0x12345678)
    sector[0x2B:0x36] = b"TESTDISK   "
    sector[0x36:0x3E] = b"FAT12   "


def st_image(tracks: int, sides: int, spt: int, bpb: tuple[int, int, int] | None = None) -> bytes:
    buf = bytearray()
    for t in range(tracks):
        for s in range(sides):
            for k in range(1, spt + 1):
                buf += payload(t, s, k)
    if bpb is not None:
        write_bpb(buf, bpb[0], bpb[1], bpb[2])
    return bytes(buf)


def rle_encode(data: bytes) -> bytes:
    """A legal MSA RLE stream: literal bytes except 0xE5 runs and runs >= 4."""
    out = bytearray()
    at = 0
    while at < len(data):
        run = 1
        while at + run < len(data) and data[at + run] == data[at]:
            run += 1
        if data[at] == 0xE5 or run >= 4:
            out += bytes([0xE5, data[at]]) + struct.pack(">H", run)
            at += run
        else:
            out.append(data[at])
            at += 1
    return bytes(out)


def msa_build(spt: int, sides: int, first: int, last: int, tracks: list[tuple[bytes, str]]) -> bytes:
    """tracks: per (track, side) in order, (512*spt bytes, 'raw' | 'rle' | custom bytes as hex?)."""
    out = bytearray(struct.pack(">HHHHH", 0x0E0F, spt, sides - 1, first, last))
    for chunk, mode in tracks:
        if isinstance(mode, bytes):
            out += struct.pack(">H", len(mode)) + mode
        elif mode == "raw":
            out += struct.pack(">H", len(chunk)) + chunk
        elif mode == "rle":
            enc = rle_encode(chunk)
            # Hatari's MSA_WriteDisk falls back to a raw track when its RLE stream is not
            # strictly shorter; a fixture must obey the format's own length rule.
            if len(enc) < len(chunk):
                out += struct.pack(">H", len(enc)) + enc
            else:
                out += struct.pack(">H", len(chunk)) + chunk
        else:
            raise ValueError(mode)
    return bytes(out)


def dim_build(body: bytes, sides: int = 1, spt: int = 9, first: int = 0, last: int = 79,
              used: int = 0, hd: int = 0, magic: bytes = b"BB") -> bytes:
    header = bytearray(32)
    header[0:2] = magic
    header[2] = 1
    header[3] = used
    header[6] = sides - 1
    header[8] = spt
    header[0x0A] = first
    header[0x0C] = last
    header[0x0D] = hd
    return bytes(header) + body


def stx_file(version: int, tracks: list[dict], revision: int = 2, tool: int = 0x0001) -> bytes:
    out = bytearray()
    out += b"RSY\x00" + struct.pack("<HHHH", version, tool, 0, 0)
    out = bytearray(b"RSY\x00" + struct.pack("<HHH", version, tool, 0))
    out.append(len(tracks) & 0xFF)
    out.append(revision & 0xFF)
    out += struct.pack("<I", 0)
    for tr in tracks:
        body = bytearray()
        if tr.get("flags", 0) & 1:
            for d in tr.get("descriptors", []):
                body += struct.pack("<IHH", d.get("dataOffset", 0), d.get("bitPosition", 0), d.get("readTime", 0))
                body += bytes([d.get("idTrack", 0), d.get("idSide", 0), d.get("idSector", 1), d.get("idSize", 2)])
                body += struct.pack(">H", d.get("idCrc", 0)) + bytes([d.get("fdcStatus", 0), 0])
        body += tr.get("fuzzy", b"")
        body += tr.get("trackData", b"")
        rec = struct.pack("<IIHHHBB", 16 + len(body), len(tr.get("fuzzy", b"")),
                          tr.get("sectorCount", 0), tr.get("flags", 0), tr.get("mfmSize", 6250),
                          tr.get("trackNumber", 0), 0)
        out += rec + body
    return bytes(out)


def stx_sector_only_fixture(version: int = 3, spt: int = 9, image: bool = False, sync: bool = False,
                            revision: int = 2) -> bytes:
    image_bytes = standard_track(0, 0, spt) if image else b""
    payloads = b"".join(payload(0, 0, k) for k in range(1, spt + 1))
    if image:
        track_data = (struct.pack("<HH", 0, len(image_bytes)) if sync else struct.pack("<H", len(image_bytes))) + image_bytes + payloads
        data_base = len(track_data) - len(payloads)
        flags = 0x41 | (0x80 if sync else 0)
        mfm = len(image_bytes)
    else:
        track_data = payloads
        data_base = 0
        flags = 0x01
        mfm = 6250
    descs = []
    for i in range(spt):
        descs.append({"dataOffset": data_base + i * 512, "bitPosition": (i * 614 + 76) * 8,
                      "readTime": 0, "idTrack": 0, "idSide": 0, "idSector": i + 1, "idSize": 2,
                      "idCrc": 0, "fdcStatus": 0})
    tr = {"trackNumber": 0, "flags": flags, "mfmSize": mfm, "sectorCount": spt,
          "descriptors": descs if flags & 1 else [], "trackData": track_data}
    if flags & 1:
        tr["descriptors"] = descs
    return stx_file(version, [tr], revision=revision)


def stx_simple_fixture(spt: int = 10, mfm_size: int = 6250) -> bytes:
    data = b"".join(payload(0, 0, k) for k in range(1, spt + 1))
    tr = {"trackNumber": 0, "flags": 0, "mfmSize": mfm_size, "sectorCount": spt, "trackData": data}
    return stx_file(3, [tr])


def stx_timing_record(table: list[int]) -> bytes:
    """TimingFlags = 5, TimingSize = 4 + bytes, then big-endian u16 per 16-byte block."""
    body = b"".join(struct.pack(">H", value) for value in table)
    return struct.pack("<HH", 5, 4 + len(body)) + body


def stx_writer_flags_fixture() -> bytes:
    """A 9-sector sector-only .stx carrying every descriptor field StxWriter must round-trip."""
    payloads = b"".join(payload(0, 0, k) for k in range(1, 10))
    mask = bytes(0xFE if i % 2 == 0 else 0xFF for i in range(512))
    timing_table = [0x007E, 0x0081] + [0x007F] * 30
    descs = []
    for i in range(9):
        sector = i + 1
        status = {1: 0x01, 2: 0x10, 3: 0x20, 4: 0x08, 5: 0x80}.get(sector, 0)
        descs.append({"dataOffset": i * 512, "bitPosition": (i * 614 + 76) * 8,
                      "readTime": 16_000 if sector == 1 else 0,
                      "idTrack": 0, "idSide": 0, "idSector": sector, "idSize": 2,
                      "idCrc": 0, "fdcStatus": status})
    tr = {"trackNumber": 0, "flags": 1, "mfmSize": 6250, "sectorCount": 9,
          "descriptors": descs, "fuzzy": mask,
          "trackData": payloads + stx_timing_record(timing_table)}
    return stx_file(3, [tr])


def stx_rev2_timing_fixture() -> bytes:
    """A revision-2 .stx whose sector 1 carries a per-16-byte timing table at the record's end."""
    payloads = b"".join(payload(0, 0, k) for k in range(1, 10))
    timing_table = [0x007C, 0x0083] + [0x007E] * 30
    descs = []
    for i in range(9):
        sector = i + 1
        descs.append({"dataOffset": i * 512, "bitPosition": (i * 614 + 76) * 8,
                      "readTime": 0, "idTrack": 0, "idSide": 0, "idSector": sector, "idSize": 2,
                      "idCrc": 0, "fdcStatus": 0x01 if sector == 1 else 0})
    tr = {"trackNumber": 0, "flags": 1, "mfmSize": 6250, "sectorCount": 9,
          "descriptors": descs, "trackData": payloads + stx_timing_record(timing_table)}
    return stx_file(3, [tr])


def stt_build(tracks: list[dict], track_count: int | None = None, sides: int = 1,
              version: int = 1, all_flags: int = 1, truncate_table: int | None = None) -> bytes:
    """Build a .stt the way Steem's format documents it (info-coach §STT, floppy_disk.cpp).

    A sector descriptor is 10 bytes: track, side, sector, size code, two CRC bytes,
    a 16-bit payload offset (+6) and a 16-bit payload length (+8), matching Steem's
    GetIDFields/SeekSector (floppy_disk.cpp:333-347, 499-520).
    """
    tc = track_count if track_count is not None else len(tracks)
    out = bytearray(b"STEM" + struct.pack("<HHHHH", version, 0, all_flags, tc, sides))
    table_at = len(out)
    out += b"\x00" * (sides * tc * 6)
    records = []
    for idx, tr in enumerate(tracks):
        if tr is None:
            records.append((0, 0))
            continue
        rec = bytearray(b"TRCK")
        data_flags = 0
        if tr.get("sectors") is not None:
            data_flags |= 1
        if tr.get("raw") is not None:
            data_flags |= 2
        rec += struct.pack("<H", data_flags)
        entries = tr.get("sectors") or []
        raw = tr.get("raw")
        sec_header_pos = None
        entries_at = None
        if tr.get("sectors") is not None:
            sec_header_pos = len(rec)
            rec += struct.pack("<HHH", 0, 0, len(entries))
            entries_at = len(rec)
            rec += b"\x00" * (10 * len(entries))
        raw_header_pos = None
        if raw is not None:
            raw_header_pos = len(rec)
            rec += struct.pack("<HHHH", 0, 0, 0, len(raw))
        # payload block starts here (relative to the track record's start)
        payload_base = len(rec)
        payload_store = bytearray()
        if tr.get("sectors") is not None:
            # The sector section's "offset to end of section" points at the next section
            # (the raw header) or the payload block.
            next_section = raw_header_pos if raw_header_pos is not None else payload_base
            rec[sec_header_pos:sec_header_pos + 2] = struct.pack("<H", next_section)
            for i, ent in enumerate(entries):
                size = ent.get("length", len(ent["data"]))
                ent_off = payload_base + len(payload_store)
                e = entries_at + i * 10
                crc = ent.get("crc")
                if crc is None:
                    crc = crc16(bytes([0xA1, 0xA1, 0xA1, 0xFE, ent.get("track", 0), ent.get("side", 0),
                                       ent["sector"], ent.get("sizeCode", 2)]))
                rec[e:e + 10] = bytes([
                    ent.get("track", 0), ent.get("side", 0), ent["sector"], ent.get("sizeCode", 2),
                    (crc >> 8) & 0xFF, crc & 0xFF,
                ]) + struct.pack("<HH", ent_off, size)
                payload_store += ent["data"][:size].ljust(size, b"\x00")
        if raw is not None:
            raw_start = payload_base + len(payload_store)
            rec[raw_header_pos + 4:raw_header_pos + 6] = struct.pack("<H", raw_start)
            rec[raw_header_pos + 6:raw_header_pos + 8] = struct.pack("<H", len(raw))
            rec[raw_header_pos:raw_header_pos + 2] = struct.pack(
                "<H", raw_start + len(raw))
        rec += payload_store
        if raw is not None:
            rec += raw
        records.append((rec, len(rec)))
    offsets = []
    for rec, length in records:
        if length == 0:
            offsets.append((0, 0))
        else:
            offsets.append((len(out), length))
            out += rec
    pos = table_at
    for off, length in offsets:
        out[pos:pos + 6] = struct.pack("<IH", off, length)
        pos += 6
    if truncate_table is not None:
        out = out[:14 + truncate_table]
    return bytes(out)


def stt_sector_fixture(sectors: list[dict], track_count: int = 1, **kw) -> bytes:
    return stt_build([{"sectors": sectors}], track_count=track_count, **kw)


def write_fixture(name: str, data: bytes) -> Path:
    FIX.mkdir(parents=True, exist_ok=True)
    path = FIX / name
    path.write_bytes(data)
    return path


# =====================================================================================
# Reader case collection
# =====================================================================================

CASES: list[dict] = []


def add_reader_case(cid: str, fmt: str, path: Path, hatari, steem, description: str, notes: str = ""):
    ours = probe_summary(path)
    case = {
        "id": cid, "format": fmt, "kind": "reader", "description": description, "notes": notes,
        "file": str(path), "size": path.stat().st_size,
        "ours": ours,
        "hatari": hatari,
        "steem": steem,
    }
    if fmt in ("st", "msa", "dim") and ours.get("ok") and hatari.get("ok"):
        out = OUT / "decoded" / f"{cid}.ours.st"
        decoded_ours = probe_sector_image(path, out)
        case["ours_decoded_sha"] = sha(decoded_ours) if decoded_ours is not None else None
        case["hatari_decoded_sha"] = sha(hatari["decoded"]) if hatari.get("decoded") is not None else None
        case["decoded_equal"] = (decoded_ours is not None and hatari.get("decoded") is not None
                                 and decoded_ours == hatari["decoded"])
        if steem.get("decoded") is not None:
            case["steem_decoded_sha"] = sha(steem["decoded"])
            case["steem_decoded_equal"] = (decoded_ours is not None and decoded_ours == steem["decoded"])
    CASES.append(case)


def build_fixtures() -> None:
    for d in (FIX, OUT, OUT / "decoded", OUT / "writes", Path(DOTNET_ENV["TMPDIR"])):
        d.mkdir(parents=True, exist_ok=True)
    if not ORACLE_BIN.exists():
        r = subprocess.run(
            ["gcc", "-O2", "-o", str(ORACLE_BIN), str(WORKTREE / "tools/image-oracle/oracle.c")],
            capture_output=True, text=True)
        if r.returncode != 0:
            raise SystemExit(f"cannot build tools/image-oracle/oracle.c: {r.stderr}")

    # ---- .st ----
    st_specs = {
        "st-360k": (80, 1, 9, (9, 1, 720)),
        "st-720k": (80, 2, 9, (9, 2, 1440)),
        "st-800k": (80, 2, 10, (10, 2, 1600)),
        "st-880k": (80, 2, 11, (11, 2, 1760)),
        "st-1440k": (80, 2, 18, (18, 2, 2880)),
        "st-82trk": (82, 2, 9, (9, 2, 1476)),
        "st-12spt": (80, 2, 12, (12, 2, 1920)),
    }
    for name, (tr, si, spt, bpb) in st_specs.items():
        data = st_image(tr, si, spt, bpb)
        p = write_fixture(name + ".st", data)
        add_reader_case(name, "st", p, vars(oracles.hatari_st(data)), vars(oracles.steem_st(data)),
                        f"{name}: {tr}×{si}×{spt} with a valid BPB")

    # unknown-size .st: 100 sectors, zeros
    data = bytes(100 * 512)
    p = write_fixture("st-100sec.st", data)
    add_reader_case("st-100sec", "st", p, vars(oracles.hatari_st(data)), vars(oracles.steem_st(data)),
                    "100-sector .st with a zero BPB (outside any table row)")

    # non-512 multiple .st
    data = st_image(80, 2, 9, (9, 2, 1440)) + b"\xAA"
    p = write_fixture("st-non512.st", data)
    add_reader_case("st-non512", "st", p, vars(oracles.hatari_st(data)), vars(oracles.steem_st(data)),
                    "737 281-byte .st (not a multiple of 512)")

    # BPB says 10 spt on a 720k file (total matches size)
    data = bytearray(st_image(80, 2, 9))
    write_bpb(data, 10, 2, 1440)
    data = bytes(data)
    p = write_fixture("st-bpb-spt10.st", data)
    add_reader_case("st-bpb-spt10", "st", p, vars(oracles.hatari_st(data)), vars(oracles.steem_st(data)),
                    "720k .st whose BPB claims 10 spt × 2 sides × 1440 sectors")

    # BPB wrong on 720k (does not match size): size wins
    data = bytearray(st_image(80, 2, 9))
    write_bpb(data, 9, 1, 720)
    data = bytes(data)
    p = write_fixture("st-bpb-bad.st", data)
    add_reader_case("st-bpb-bad", "st", p, vars(oracles.hatari_st(data)), vars(oracles.steem_st(data)),
                    "720k .st whose BPB claims 80×1×9 (total 720 ≠ 1440): size must win")

    # ---- .msa ----
    decoded = st_image(80, 2, 9, (9, 2, 1440))
    tracks = []
    for t in range(80):
        for s in range(2):
            base = (t * 2 + s) * 9 * 512
            tracks.append((decoded[base:base + 9 * 512], "rle" if (t + s) % 3 == 0 else "raw"))
    data = msa_build(9, 2, 0, 79, tracks)
    p = write_fixture("msa-720k.msa", data)
    add_reader_case("msa-720k", "msa", p, vars(oracles.hatari_msa(data)), vars(oracles.steem_msa(data)),
                    "720k .msa, mixed RLE and raw tracks")

    # raw-only msa
    data = msa_build(9, 2, 0, 79, [(decoded[(t * 2 + s) * 9 * 512:(t * 2 + s) * 9 * 512 + 9 * 512], "raw")
                                   for t in range(80) for s in range(2)])
    p = write_fixture("msa-raw.msa", data)
    add_reader_case("msa-raw", "msa", p, vars(oracles.hatari_msa(data)), vars(oracles.steem_msa(data)),
                    "720k .msa with every track stored raw")

    # single-track msa (first == last)
    tr0 = decoded[:9 * 512]
    data = msa_build(9, 1, 0, 0, [(tr0, "raw")])
    p = write_fixture("msa-single.msa", data)
    add_reader_case("msa-single", "msa", p, vars(oracles.hatari_msa(data)), vars(oracles.steem_msa(data)),
                    "single-track .msa (first = last = 0)")

    # partial msa first=2 last=3
    chunk = b"".join(payload(t, 0, k) for t in (2, 3) for k in range(1, 10))
    data = msa_build(9, 1, 2, 3, [(chunk[:9 * 512], "raw"), (chunk[9 * 512:], "raw")])
    p = write_fixture("msa-partial.msa", data)
    add_reader_case("msa-partial", "msa", p, vars(oracles.hatari_msa(data)), vars(oracles.steem_msa(data)),
                    "partial .msa starting at track 2 (tracks 2–3)")

    # overrunning run, big (0xFFFF) and small (+4 bytes)
    tr0 = bytes(9 * 512)
    over_big = bytes([0xE5, 0x00]) + struct.pack(">H", 0xFFFF)
    tr1 = b"\x11" * (9 * 512)
    data = msa_build(9, 1, 0, 1, [(tr0, over_big), (tr1, "raw")])
    p = write_fixture("msa-overrun-big.msa", data)
    add_reader_case("msa-overrun-big", "msa", p, vars(oracles.hatari_msa(data)), vars(oracles.steem_msa(data)),
                    "RLE run of 65 535 zeros into a 4 608-byte track")

    # small overrun: literal stream filling 4608 bytes minus 1 then a run of 5 (ends +4)
    lit = bytes([0x22]) * (9 * 512 - 1)
    small = bytes([0xE5, 0x33]) + struct.pack(">H", 5)
    data = msa_build(9, 1, 0, 1, [(tr0, lit + small), (tr1, "raw")])
    p = write_fixture("msa-overrun-small.msa", data)
    add_reader_case("msa-overrun-small", "msa", p, vars(oracles.hatari_msa(data)), vars(oracles.steem_msa(data)),
                    "RLE run overruns the track by 4 bytes")

    # spt 12, two tracks (Steem needs first < last)
    d12 = st_image(2, 1, 12, (12, 1, 24))
    tracks = [(d12[t * 12 * 512:(t + 1) * 12 * 512], "raw") for t in range(2)]
    data = msa_build(12, 1, 0, 1, tracks)
    p = write_fixture("msa-spt12.msa", data)
    add_reader_case("msa-spt12", "msa", p, vars(oracles.hatari_msa(data)), vars(oracles.steem_msa(data)),
                    "two-track .msa with 12 sectors per track")

    # last track 86
    tr = bytearray()
    for t in range(87):
        for s in range(1):
            chunk = bytes(((t + i) & 0xFF) for i in range(9 * 512))
            tr += struct.pack(">H", len(chunk)) + chunk
    data = struct.pack(">HHHHH", 0x0E0F, 9, 0, 0, 86) + bytes(tr)
    p = write_fixture("msa-last86.msa", data)
    add_reader_case("msa-last86", "msa", p, vars(oracles.hatari_msa(data)), vars(oracles.steem_msa(data)),
                    ".msa whose last track is 86 (Hatari's limit; Steem's is 85)")

    # ---- .dim ----
    st360 = st_image(80, 1, 9, (9, 1, 720))
    data = dim_build(st360, sides=1, spt=9, first=0, last=79)
    p = write_fixture("dim-360k.dim", data)
    add_reader_case("dim-360k", "dim", p, vars(oracles.hatari_dim(data)), vars(oracles.steem_dim(data)),
                    "360k .dim (32-byte header + .st body)")

    st720 = st_image(80, 2, 9, (9, 2, 1440))
    data = dim_build(st720, sides=2, spt=9, first=0, last=79)
    p = write_fixture("dim-720k.dim", data)
    add_reader_case("dim-720k", "dim", p, vars(oracles.hatari_dim(data)), vars(oracles.steem_dim(data)),
                    "720k .dim")

    data = dim_build(st360, sides=1, spt=9, first=0, last=79, used=1)
    p = write_fixture("dim-used.dim", data)
    add_reader_case("dim-used", "dim", p, vars(oracles.hatari_dim(data)), vars(oracles.steem_dim(data)),
                    ".dim with the used-sectors byte set")

    # partial dim first=2 last=79 (78 tracks body)
    body = st360[2 * 9 * 512:]
    data = dim_build(body, sides=1, spt=9, first=2, last=79)
    p = write_fixture("dim-partial.dim", data)
    add_reader_case("dim-partial", "dim", p, vars(oracles.hatari_dim(data)), vars(oracles.steem_dim(data)),
                    ".dim starting at track 2 (78 tracks of body)")

    # header claims single-sided while the body is a 720k double-sided image with valid BPB
    data = dim_build(st720, sides=1, spt=9, first=0, last=79)
    p = write_fixture("dim-header-sides.dim", data)
    add_reader_case("dim-header-sides", "dim", p, vars(oracles.hatari_dim(data)), vars(oracles.steem_dim(data)),
                    ".dim header says 1 side, body is 737 280 bytes with a valid 2-side BPB")

    # header says 9 spt while body BPB says 10 (total still matches size)
    body = bytearray(st720)
    write_bpb(body, 10, 2, 1440)
    data = dim_build(bytes(body), sides=2, spt=9, first=0, last=79)
    p = write_fixture("dim-header-vs-bpb.dim", data)
    add_reader_case("dim-header-vs-bpb", "dim", p, vars(oracles.hatari_dim(data)), vars(oracles.steem_dim(data)),
                    ".dim header says 9 spt, body BPB says 10 spt (total 1440 matches size)")

    # spt 12 dim
    d12 = st_image(80, 2, 12, (12, 2, 1920))
    data = dim_build(d12, sides=2, spt=12, first=0, last=79)
    p = write_fixture("dim-spt12.dim", data)
    add_reader_case("dim-spt12", "dim", p, vars(oracles.hatari_dim(data)), vars(oracles.steem_dim(data)),
                    "80×2×12 .dim (983 040-byte body)")

    # ---- .stx (reader, excluding #342/#343/#344 mechanisms) ----
    sx = stx_sector_only_fixture()
    p = write_fixture("stx-sector-only-9.stx", sx)
    add_reader_case("stx-sector-only-9", "stx", p, vars(oracles.hatari_stx_open(sx)),
                    vars(oracles.steem_stx_open(sx)), "sector-only .stx, 9 descriptors, version 3")

    sx = stx_simple_fixture(10)
    p = write_fixture("stx-simple-10.stx", sx)
    add_reader_case("stx-simple-10", "stx", p, vars(oracles.hatari_stx_open(sx)),
                    vars(oracles.steem_stx_open(sx)), "simple track with 10 512-byte sectors (flag bit 0 clear)")

    sx = stx_simple_fixture(12)
    p = write_fixture("stx-simple-12.stx", sx)
    add_reader_case("stx-simple-12", "stx", p, vars(oracles.hatari_stx_open(sx)),
                    vars(oracles.steem_stx_open(sx)), "simple track with 12 sectors")

    sx = stx_sector_only_fixture(spt=12)
    p = write_fixture("stx-sector-only-12.stx", sx)
    add_reader_case("stx-sector-only-12", "stx", p, vars(oracles.hatari_stx_open(sx)),
                    vars(oracles.steem_stx_open(sx)), "sector-only .stx with 12 descriptors")

    sx = stx_sector_only_fixture(version=4)
    p = write_fixture("stx-version-4.stx", sx)
    add_reader_case("stx-version-4", "stx", p, vars(oracles.hatari_stx_open(sx)),
                    vars(oracles.steem_stx_open(sx)), ".stx header version 4")

    sx = stx_sector_only_fixture(version=2)
    p = write_fixture("stx-version-2.stx", sx)
    add_reader_case("stx-version-2", "stx", p, vars(oracles.hatari_stx_open(sx)),
                    vars(oracles.steem_stx_open(sx)), ".stx header version 2")

    sx = stx_sector_only_fixture(spt=9, image=True, sync=True)
    p = write_fixture("stx-image-sync.stx", sx)
    add_reader_case("stx-image-sync", "stx", p, vars(oracles.hatari_stx_open(sx)),
                    vars(oracles.steem_stx_open(sx)), "image track with flag 7 (sync offset + size header)")

    sx = stx_sector_only_fixture(spt=9, image=True, sync=False)
    p = write_fixture("stx-image-plain.stx", sx)
    add_reader_case("stx-image-plain", "stx", p, vars(oracles.hatari_stx_open(sx)),
                    vars(oracles.steem_stx_open(sx)), "image track with 2-byte size header")

    # blank track
    sx = stx_file(3, [{"trackNumber": 0, "flags": 0, "mfmSize": 6250, "sectorCount": 0}])
    p = write_fixture("stx-blank.stx", sx)
    add_reader_case("stx-blank", "stx", p, vars(oracles.hatari_stx_open(sx)),
                    vars(oracles.steem_stx_open(sx)), "blank track (sectors 0, no image)")

    # zero track count
    sx = stx_file(3, [])
    p = write_fixture("stx-empty.stx", sx)
    add_reader_case("stx-empty", "stx", p, vars(oracles.hatari_stx_open(sx)),
                    vars(oracles.steem_stx_open(sx)), ".stx header with trackCount = 0")

    # revision $CC
    sx = stx_sector_only_fixture(revision=0xCC)
    p = write_fixture("stx-rev-cc.stx", sx)
    add_reader_case("stx-rev-cc", "stx", p, vars(oracles.hatari_stx_open(sx)),
                    vars(oracles.steem_stx_open(sx)), ".stx revision $CC (Dungeon Master's value)")

    # writer-fidelity fixture: every descriptor quality plus ReadTime and fuzzy mask
    sx = stx_writer_flags_fixture()
    p = write_fixture("stx-writer-flags.stx", sx)
    add_reader_case("stx-writer-flags", "stx", p, vars(oracles.hatari_stx_open(sx)),
                    vars(oracles.steem_stx_open(sx)),
                    ".stx carrying ReadTime, CRC/RNF/deleted/fuzzy status, a fuzzy mask and a revision-2 timing table")

    # revision-2 per-16-byte timing table on sector 1
    sx = stx_rev2_timing_fixture()
    p = write_fixture("stx-rev2-timing.stx", sx)
    add_reader_case("stx-rev2-timing", "stx", p, vars(oracles.hatari_stx_open(sx)),
                    vars(oracles.steem_stx_open(sx)),
                    ".stx revision-2 per-16-byte timing table on sector 1")

    # truncated record
    sx = stx_sector_only_fixture()[:-40]
    p = write_fixture("stx-truncated.stx", sx)
    add_reader_case("stx-truncated", "stx", p, vars(oracles.hatari_stx_open(sx)),
                    vars(oracles.steem_stx_open(sx)), ".stx truncated inside its last track record")

    # ---- .stt ----
    t0sectors = [{"sector": k, "track": 0, "side": 0, "sizeCode": 2, "data": payload(0, 0, k)}
                 for k in range(1, 10)]
    raw1 = standard_track(1, 0, 9)
    data = stt_build([{"sectors": t0sectors}, {"raw": raw1}], track_count=2)
    p = write_fixture("stt-2track.stt", data)
    add_reader_case("stt-2track", "stt", p, {"ok": None, "note": "Hatari has no .stt reader"},
                    vars(oracles.steem_stt_open(data)),
                    ".stt: track 0 a 9-sector section, track 1 a raw track")

    # sector IDs non-sequential: 9 entries in an order other than 1..9
    ids = [2, 5, 7, 1, 4, 9, 3, 8, 6]
    secs = [{"sector": k, "track": 0, "side": 0, "sizeCode": 2, "data": payload(0, 0, k)} for k in ids]
    data = stt_build([{"sectors": secs}], track_count=1)
    p = write_fixture("stt-sector-order9.stt", data)
    add_reader_case("stt-sector-order9", "stt", p, {"ok": None, "note": "Hatari has no .stt reader"},
                    vars(oracles.steem_stt_open(data)),
                    ".stt sector section with 9 entries in the order 2,5,7,1,4,9,3,8,6")

    # only 3 sector descriptors on a track
    secs = [{"sector": k, "track": 0, "side": 0, "sizeCode": 2, "data": payload(0, 0, k)} for k in (2, 5, 7)]
    data = stt_build([{"sectors": secs}], track_count=1)
    p = write_fixture("stt-sector-3.stt", data)
    add_reader_case("stt-sector-3", "stt", p, {"ok": None, "note": "Hatari has no .stt reader"},
                    vars(oracles.steem_stt_open(data)),
                    ".stt sector section with 3 descriptors (IDs 2, 5, 7)")

    # sector entry length 256
    secs = [{"sector": k, "track": 0, "side": 0, "sizeCode": 1, "length": 256,
             "data": payload(0, 0, k)[:256]} for k in range(1, 10)]
    data = stt_build([{"sectors": secs}], track_count=1)
    p = write_fixture("stt-sector-256.stt", data)
    add_reader_case("stt-sector-256", "stt", p, {"ok": None, "note": "Hatari has no .stt reader"},
                    vars(oracles.steem_stt_open(data)),
                    ".stt sector section with 256-byte sector entries")

    # ID track field says 1 while the record is track 0
    secs = [{"sector": k, "track": 1, "side": 0, "sizeCode": 2, "data": payload(0, 0, k)}
            for k in range(1, 10)]
    data = stt_build([{"sectors": secs}], track_count=1)
    p = write_fixture("stt-track-id-mismatch.stt", data)
    add_reader_case("stt-track-id-mismatch", "stt", p, {"ok": None, "note": "Hatari has no .stt reader"},
                    vars(oracles.steem_stt_open(data)),
                    ".stt track 0 sector entries whose ID track byte is 1")

    # truncated track table (80 tracks declared, 2 entries present)
    data = stt_build([{"sectors": t0sectors}], track_count=80, truncate_table=12)
    p = write_fixture("stt-truncated-table.stt", data)
    add_reader_case("stt-truncated-table", "stt", p, {"ok": None, "note": "Hatari has no .stt reader"},
                    vars(oracles.steem_stt_open(data)),
                    ".stt declaring 80 tracks with the table cut after two entries")

    # 12-sector track
    secs = [{"sector": k, "track": 0, "side": 0, "sizeCode": 2, "data": payload(0, 0, k)}
            for k in range(1, 13)]
    data = stt_build([{"sectors": secs}], track_count=1)
    p = write_fixture("stt-sector-12.stt", data)
    add_reader_case("stt-sector-12", "stt", p, {"ok": None, "note": "Hatari has no .stt reader"},
                    vars(oracles.steem_stt_open(data)),
                    ".stt sector section with 12 sectors (admitted on the 7 428-byte compatibility row)")

    # bad header sanity cases
    data = stt_build([{"sectors": t0sectors}], track_count=1, version=2)
    p = write_fixture("stt-version-2.stt", data)
    add_reader_case("stt-version-2", "stt", p, {"ok": None, "note": "Hatari has no .stt reader"},
                    vars(oracles.steem_stt_open(data)), ".stt version 2")

    data = stt_build([{"sectors": t0sectors}], track_count=1, all_flags=0)
    p = write_fixture("stt-allflags-0.stt", data)
    add_reader_case("stt-allflags-0", "stt", p, {"ok": None, "note": "Hatari has no .stt reader"},
                    vars(oracles.steem_stt_open(data)), ".stt all-track flags without the sector-section bit")

    # raw-only track sanity
    data = stt_build([{"raw": raw1}], track_count=1)
    p = write_fixture("stt-raw-only.stt", data)
    add_reader_case("stt-raw-only", "stt", p, {"ok": None, "note": "Hatari has no .stt reader"},
                    vars(oracles.steem_stt_open(data)), ".stt with a raw track section only")


# =====================================================================================
# Semantic witnesses for the descriptor-only containers (no sector-image oracle)
# =====================================================================================

def add_semantics() -> None:
    def by_id(cid):
        return next((c for c in CASES if c["id"] == cid), None)

    def track(summary, t=0, s=0):
        if not summary.get("ok"):
            return None
        return next((x for x in summary.get("tracks", []) if x["t"] == t and x["s"] == s), None)

    raw1 = standard_track(1, 0, 9)

    checks = {
        "stx-sector-only-9": lambda c: (track(c["ours"]) or {}).get("payloadShas")
        == [sha(payload(0, 0, k)) for k in range(1, 10)],
        "stx-simple-10": lambda c: (track(c["ours"]) or {}).get("payloadShas")
        == [sha(payload(0, 0, k)) for k in range(1, 11)],
        "stx-image-sync": lambda c: (track(c["ours"]) or {}).get("bytesSha") == sha(standard_track(0, 0, 9)),
        "stx-image-plain": lambda c: (track(c["ours"]) or {}).get("bytesSha") == sha(standard_track(0, 0, 9)),
        "stx-rev-cc": lambda c: (track(c["ours"]) or {}).get("payloadShas")
        == [sha(payload(0, 0, k)) for k in range(1, 10)],
        "stx-rev2-timing": lambda c: c["ours"].get("timingBlocks") == 1
        and (track(c["ours"]) or {}).get("timing") == ["1:32:124"],
        "stx-blank": lambda c: c["ours"].get("ok") and c["ours"].get("trackCount") == 0,
        "stt-2track": lambda c: ((track(c["ours"], 0, 0) or {}).get("payloadShas")
                                 == [sha(payload(0, 0, k)) for k in range(1, 10)]
                                 and (track(c["ours"], 1, 0) or {}).get("bytesSha") == sha(raw1)),
        "stt-sector-order9": lambda c: (track(c["ours"]) or {}).get("payloadShas")
        == [sha(payload(0, 0, k)) for k in (2, 5, 7, 1, 4, 9, 3, 8, 6)]
        and (track(c["ours"]) or {}).get("sectorIds") == [f"{k}:0:0:2" for k in (2, 5, 7, 1, 4, 9, 3, 8, 6)],
        "stt-sector-256": lambda c: (track(c["ours"]) or {}).get("payloadShas")
        == [sha(payload(0, 0, k)[:256]) for k in range(1, 10)],
        "stt-track-id-mismatch": lambda c: (track(c["ours"]) or {}).get("payloadShas")
        == [sha(payload(0, 0, k)) for k in range(1, 10)]
        and (track(c["ours"]) or {}).get("sectorIds") == [f"{k}:1:0:2" for k in range(1, 10)],
        "stt-sector-3": lambda c: (track(c["ours"]) or {}).get("sectorIds") == [f"{k}:0:0:2" for k in (2, 5, 7)],
        "stt-sector-12": lambda c: (track(c["ours"]) or {}).get("sectorIds") == [f"{k}:0:0:2" for k in range(1, 13)]
        and (track(c["ours"]) or {}).get("payloadShas") == [sha(payload(0, 0, k)) for k in range(1, 13)],
        "stt-raw-only": lambda c: (track(c["ours"]) or {}).get("bytesSha") == sha(raw1),
    }
    for cid, fn in checks.items():
        c = by_id(cid)
        if c is None:
            continue
        try:
            c["semantic_equal"] = bool(fn(c))
        except Exception as exc:  # noqa: BLE001
            c["semantic_equal"] = False
            c["semantic_error"] = str(exc)

    # 12 spt is admitted on the 7 428-byte compatibility row (owner ruling 2026-12-16, #356):
    # every 12-spt load carries the named flag, never silently.
    for c in CASES:
        if c["id"] in ("st-12spt", "msa-spt12", "dim-spt12", "stx-simple-12",
                       "stx-sector-only-12", "stt-sector-12"):
            flags = c["ours"].get("flags") or []
            c["compatibility_flag"] = any("admitted for compatibility" in f for f in flags)

    # For the STT fixtures also attach what Steem's own STT parser makes of the same file.
    for c in CASES:
        if c["format"] != "stt" or not c["id"].startswith("stt-"):
            continue
        try:
            data = Path(c["file"]).read_bytes()
            opened = oracles.steem_stt_open(data)
            if not opened.ok or not opened.details:
                continue
            table = opened.details.get("table") or []
            evidence = {}
            if table:
                track_start = table[0]["offset"]
                ids = oracles.steem_stt_track_ids(data, track_start)
                if ids.ok and ids.details is not None:
                    evidence["ids"] = ids.details["ids"]
                raw = oracles.steem_stt_raw(data, track_start)
                if raw is not None:
                    evidence["raw_sha"] = sha(raw)
                    evidence["raw_len"] = len(raw)
            c["steem_stt_evidence"] = evidence
        except Exception as exc:  # noqa: BLE001
            c["steem_stt_evidence"] = {"error": str(exc)}


# =====================================================================================
# Real-image reader check
# =====================================================================================

def real_image_cases() -> None:
    if not REAL_DIR.exists():
        return
    for path in sorted(REAL_DIR.iterdir()):
        if not path.is_file():
            continue
        suffix = path.suffix.lower()
        if suffix not in (".st", ".msa", ".dim", ".stx", ".stt"):
            continue
        data = path.read_bytes()
        fmt = suffix[1:]
        if fmt == "st":
            h, s = oracles.hatari_st(data), oracles.steem_st(data)
        elif fmt == "msa":
            h, s = oracles.hatari_msa(data), oracles.steem_msa(data)
        elif fmt == "dim":
            h, s = oracles.hatari_dim(data), oracles.steem_dim(data)
        elif fmt == "stx":
            h, s = oracles.hatari_stx_open(data), oracles.steem_stx_open(data)
        else:
            h, s = oracles.OracleResult(True, details={"note": "no Hatari reader"}), oracles.steem_stt_open(data)
        add_reader_case("real-" + path.name.replace(" ", "_"), fmt, path, vars(h), vars(s),
                        f"real image: {path.name}")


# =====================================================================================
# Writer tests
# =====================================================================================

WRITER_CASES: list[dict] = []


def record_writer(cid: str, fmt: str, description: str, ours: dict, hatari=None, steem=None, notes: str = ""):
    WRITER_CASES.append({"id": cid, "format": fmt, "kind": "writer", "description": description,
                         "ours": ours, "hatari": hatari, "steem": steem, "notes": notes})


def writer_cases() -> None:
    W = OUT / "writes"
    if W.exists():
        shutil.rmtree(W)
    W.mkdir(parents=True, exist_ok=True)

    # ---- .st sector write ----
    src = FIX / "st-720k.st"
    out = W / "st-720k-written.st"
    r = run_probe(["sector-write", str(src), str(out), "0", "0", "1", "51"])
    after = out.read_bytes() if out.exists() else b""
    before = src.read_bytes()
    diff_offsets = [i for i, (a, b) in enumerate(zip(before, after)) if a != b] if after else []
    reload = probe_summary(out) if out.exists() else {}
    sec1 = None
    if reload.get("ok"):
        tr = next((t for t in reload["tracks"] if t["t"] == 0 and t["s"] == 0), None)
        sec1 = tr["payloadShas"][0] if tr and tr["payloadShas"] else None
    expected_payload = bytes((51 + i) & 0xFF for i in range(512))
    h = oracles.hatari_st(after) if after else oracles.OracleResult(False, error="not written")
    s = oracles.steem_st(after) if after else oracles.OracleResult(False, error="not written")
    record_writer("write-st-sector", "st", "sector 1 write on a 720k .st", {
        "ok": r.get("ok"), "same_size": len(after) == len(before), "changed_bytes": len(diff_offsets),
        "changed_range": [diff_offsets[0], diff_offsets[-1]] if diff_offsets else None,
        "reload_payload_matches": sec1 == sha(expected_payload),
        "reload_geometry": reload.get("geometry") if reload.get("ok") else None,
    }, hatari={"ok": h.ok, "decoded_equal_except_payload": h.ok and _same_except(h.decoded, before, diff_offsets, expected_payload)},
       steem={"ok": s.ok})

    # ---- .dim sector write ----
    src = FIX / "dim-360k.dim"
    out = W / "dim-360k-written.dim"
    r = run_probe(["sector-write", str(src), str(out), "0", "0", "1", "68"])
    before, after = src.read_bytes(), out.read_bytes() if out.exists() else b""
    reload = probe_summary(out) if out.exists() else {}
    h = oracles.hatari_dim(after) if after else oracles.OracleResult(False)
    s = oracles.steem_dim(after) if after else oracles.OracleResult(False)
    record_writer("write-dim-sector", "dim", "sector 1 write on a 360k .dim", {
        "ok": r.get("ok"), "same_size": len(after) == len(before),
        "header_unchanged": after[:32] == before[:32], "changed_bytes": sum(1 for a, b in zip(before, after) if a != b),
        "reload_ok": reload.get("ok"), "reload_geometry": reload.get("geometry") if reload.get("ok") else None,
    }, hatari={"ok": h.ok, "note": "Hatari's DIM_WriteDisk is compiled out (#undef SAVE_TO_DIM_IMAGES)"},
       steem={"ok": s.ok, "note": "Steem edits the body in place through its file handle"})

    # ---- .msa sector write (re-encode) + oracle decode ----
    src = FIX / "msa-720k.msa"
    out = W / "msa-720k-written.msa"
    r = run_probe(["sector-write", str(src), str(out), "0", "0", "1", "85"])
    after = out.read_bytes() if out.exists() else b""
    h = oracles.hatari_msa(after) if after else oracles.OracleResult(False)
    s = oracles.steem_msa(after) if after else oracles.OracleResult(False)
    src_h = oracles.hatari_msa(src.read_bytes())
    expected = bytearray(src_h.decoded) if src_h.ok else bytearray()
    expected[:512] = bytes((85 + i) & 0xFF for i in range(512))
    record_writer("write-msa-sector", "msa", "sector 1 write on a 720k .msa", {
        "ok": r.get("ok"), "output_bytes": len(after), "source_bytes": src.stat().st_size,
        "reload_ok": probe_summary(out).get("ok") if out.exists() else False,
        "oracle_decodes_to_expected": h.ok and h.decoded == bytes(expected),
        "header": h.details.get("header") if h.ok else None,
    }, hatari={"ok": h.ok, "decoded_equal": h.ok and h.decoded == bytes(expected),
               "note": "Hatari's own MSA_WriteDisk would RLE-compress the output"},
       steem={"ok": s.ok, "decoded_equal": s.ok and s.decoded == bytes(expected),
              "note": "Steem's MSA write-back also writes every track uncompressed"})

    # ---- .msa partial writer bug ----
    src = FIX / "msa-partial.msa"
    out = W / "msa-partial-encoded.msa"
    r = run_probe(["encode-msa", str(src), str(out)])
    enc = out.read_bytes() if out.exists() else b""
    h_src = oracles.hatari_msa(src.read_bytes())
    h_enc = oracles.hatari_msa(enc) if enc else oracles.OracleResult(False)
    reload_src = probe_summary(src)
    reload_enc = probe_summary(out) if out.exists() else {}
    record_writer("write-msa-partial", "msa", "MsaWriter.Encode on a partial .msa (first track 2)", {
        "ok": r.get("ok"), "source_tracks": len(reload_src.get("tracks", [])),
        "encoded_tracks": len(reload_enc.get("tracks", [])) if reload_enc.get("ok") else None,
        "source_geometry": reload_src.get("geometry"),
        "encoded_geometry": reload_enc.get("geometry") if reload_enc.get("ok") else None,
        "oracle_source_decoded_len": len(h_src.decoded) if h_src.ok else None,
        "oracle_encoded_decoded_len": len(h_enc.decoded) if h_enc.ok else None,
        "decoded_equal": bool(h_src.ok and h_enc.ok and h_src.decoded == h_enc.decoded),
        "encoded_first_track_sha": reload_enc["tracks"][0]["bytesSha"] if reload_enc.get("ok") and reload_enc["tracks"] else None,
        "source_first_track_sha": reload_src["tracks"][0]["bytesSha"] if reload_src.get("ok") and reload_src["tracks"] else None,
    }, hatari={"ok": h_enc.ok if enc else False, "note": "Hatari's writer resets starting track to 0 and writes tracks 0..n-1"},
       steem={"ok": None, "note": "Steem's MSA write-back preserves the header's start track while writing the temp ST from 0 (also shifts)"})

    # ---- .msa writer vs Steem/Hatari ----
    src = FIX / "st-720k.st"
    out = W / "st-720k-encoded.msa"
    r = run_probe(["encode-msa", str(src), str(out)])
    ours = out.read_bytes() if out.exists() else b""
    st_bytes = src.read_bytes()
    steem_writer = oracles.steem_msa_encode(st_bytes, 9, 2)
    hatari_writer = oracles.hatari_msa_encode(st_bytes)
    h_dec = oracles.hatari_msa(ours) if ours else oracles.OracleResult(False)
    record_writer("write-msa-encode", "msa", "MsaWriter.Encode(.st) vs both oracle writers", {
        "ok": r.get("ok"), "bytes": len(ours),
        "equals_steem_writer": ours == steem_writer,
        "hatari_writer_bytes": len(hatari_writer),
        "equals_hatari_writer": ours == hatari_writer,
        "oracle_decodes_ours_to_source": h_dec.ok and h_dec.decoded == st_bytes,
    }, hatari={"writer_bytes": len(hatari_writer), "writer_compresses": len(hatari_writer) < len(ours)},
       steem={"writer_bytes": len(steem_writer), "exact_match": ours == steem_writer})

    # ---- compressible image: Hatari compresses, ours and Steem write raw tracks ----
    zeros = bytes(80 * 2 * 9 * 512)
    zsrc = write_fixture("st-720k-zeros.st", zeros)
    zout = W / "st-720k-zeros-encoded.msa"
    r = run_probe(["encode-msa", str(zsrc), str(zout)])
    zours = zout.read_bytes() if zout.exists() else b""
    zhatari = oracles.hatari_msa_encode(zeros)
    zsteem = oracles.steem_msa_encode(zeros, 9, 2)
    zh_dec = oracles.hatari_msa(zhatari)
    zo_dec = oracles.hatari_msa(zours) if zours else oracles.OracleResult(False)
    record_writer("write-msa-compressible", "msa", "MsaWriter.Encode vs Hatari's RLE writer on a compressible 720k .st", {
        "ok": r.get("ok"), "ours_bytes": len(zours), "hatari_bytes": len(zhatari), "steem_bytes": len(zsteem),
        "ours_equals_steem": zours == zsteem,
        "hatari_decodes_ours_to_source": zo_dec.ok and zo_dec.decoded == zeros,
        "hatari_decodes_hatari_to_source": zh_dec.ok and zh_dec.decoded == zeros,
        "hatari_compresses": len(zhatari) < len(zours),
    }, hatari={"bytes": len(zhatari), "compresses": len(zhatari) < len(zours)},
       steem={"bytes": len(zsteem), "exact_match": zours == zsteem})

    # ---- .stx sector write (real Pawn) ----
    pawn = REAL_DIR / "The Pawn 2.1.stx"
    if pawn.exists():
        out = W / "pawn-written.stx"
        r = run_probe(["sector-write", str(pawn), str(out), "0", "0", "1", "119"])
        before, after = pawn.read_bytes(), out.read_bytes() if out.exists() else b""
        reload = probe_summary(out) if out.exists() else {}
        src_sum = probe_summary(pawn)
        def sector_sha(summary, track=0, side=0, index=0):
            if not summary.get("ok"):
                return None
            tr = next((t for t in summary["tracks"] if t["t"] == track and t["s"] == side), None)
            return tr["payloadShas"][index] if tr and len(tr["payloadShas"]) > index else None
        expected = bytes((119 + i) & 0xFF for i in range(512))
        record_writer("write-stx-sector", "stx", "sector 1 write on a real .stx (The Pawn)", {
            "ok": r.get("ok"), "same_size": len(after) == len(before),
            "changed_bytes": sum(1 for a, b in zip(before, after) if a != b),
            "source_payload_preserved": sector_sha(reload) == sha(expected),
            "other_sector_unchanged": sector_sha(reload, 0, 0, 1) == sector_sha(src_sum, 0, 0, 1),
        }, hatari={"ok": None, "note": "Hatari writes a .wd1772 sidecar, not a .stx; its reader stays valid"},
           steem={"ok": None, "note": "Steem protects .stx images by default and edits the file only when unprotected"})

    # ---- .stt sector write ----
    src = FIX / "stt-2track.stt"
    out = W / "stt-written.stt"
    r = run_probe(["sector-write", str(src), str(out), "0", "0", "1", "136"])
    before, after = src.read_bytes(), out.read_bytes() if out.exists() else b""
    reload = probe_summary(out) if out.exists() else {}
    expected = bytes((136 + i) & 0xFF for i in range(512))
    def stt_sec_sha(summary):
        if not summary.get("ok"):
            return None
        tr = next((t for t in summary["tracks"] if t["t"] == 0 and t["s"] == 0), None)
        return tr["payloadShas"][0] if tr and tr["payloadShas"] else None
    record_writer("write-stt-sector", "stt", "sector 1 write on a .stt sector-section track", {
        "ok": r.get("ok"), "same_size": len(after) == len(before),
        "changed_bytes": sum(1 for a, b in zip(before, after) if a != b),
        "reload_payload_matches": stt_sec_sha(reload) == sha(expected),
        "raw_track_unchanged": after[after.find(standard_track(1, 0, 9)):] == before[before.find(standard_track(1, 0, 9)):]
        if standard_track(1, 0, 9) in after and standard_track(1, 0, 9) in before else None,
    }, hatari={"ok": None, "note": "Hatari has no .stt reader"},
       steem={"ok": None, "note": "Steem allows sector writes on .stt through its file handle; blocks Write Track"})

    # ---- raw track write (copy-on-write) for each source format ----
    for name, fmt, rel in [
        ("st-720k.st", "st", "st-720k.st"),
        ("msa-720k.msa", "msa", "msa-720k.msa"),
        ("dim-360k.dim", "dim", "dim-360k.dim"),
        ("stt-2track.stt", "stt", "stt-2track.stt"),
        ("stx-sector-only-9.stx", "stx", "stx-sector-only-9.stx"),
    ]:
        src = FIX / rel
        outdir = W / ("raw-" + fmt)
        if outdir.exists():
            shutil.rmtree(outdir)
        r = run_probe(["raw-write", str(src), str(outdir)])
        newpath = Path(r["path"]) if r.get("path") else None
        reload = probe_summary(newpath) if newpath and newpath.exists() else {}
        record_writer(f"write-{fmt}-raw", fmt, f"raw track write on a .{fmt} source", {
            "ok": r.get("ok"), "kind": r.get("kind"), "new_file": str(newpath) if newpath else None,
            "new_file_exists": bool(newpath and newpath.exists()),
            "new_file_format": reload.get("format") if reload.get("ok") else None,
            "new_file_reloads": reload.get("ok", False),
            "source_unchanged": r.get("sourceUnchanged"),
            "copy_unchanged": r.get("originalCopyUnchanged"),
            "segment_ok": True,
        }, hatari={"ok": None, "note": "Hatari writes raw changes back into the original container"},
           steem={"ok": None, "note": "Steem blocks Write Track on .stt and writes others back into the original"})

    # ---- StxWriter on the all-fields fixture ----
    src = FIX / "stx-writer-flags.stx"
    out = W / "writer-flags-roundtrip.stx"
    r = run_probe(["encode-stx", str(src), str(out)])
    before = probe_summary(src)
    after = probe_summary(out) if out.exists() else {}
    record_writer("stx-roundtrip-writer-flags", "stx",
                  "StxWriter.Encode round trip on the all-fields fixture (ReadTime, CRC/RNF/deleted/fuzzy, mask)", {
        "ok": r.get("ok"),
        "source_read_ticks": before.get("readTicks"),
        "encoded_read_ticks": after.get("readTicks"),
        "source_fuzzy_tracks": before.get("fuzzyTracks"), "encoded_fuzzy_tracks": after.get("fuzzyTracks"),
        "source_rnf_blocks": before.get("rnfFlagBlocks"), "encoded_rnf_blocks": after.get("rnfFlagBlocks"),
        "source_deleted_blocks": before.get("deletedFlagBlocks"),
        "encoded_deleted_blocks": after.get("deletedFlagBlocks"),
        "source_crc_blocks": before.get("crcFlagBlocks"), "encoded_crc_blocks": after.get("crcFlagBlocks"),
        "source_timing_blocks": before.get("timingBlocks"), "encoded_timing_blocks": after.get("timingBlocks"),
        "source_track_timing": [t.get("timing") for t in before.get("tracks", [])],
        "encoded_track_timing": [t.get("timing") for t in after.get("tracks", [])],
        "source_provenance": before.get("provenance"), "encoded_provenance": after.get("provenance"),
        "hatari_parses_output": oracles.hatari_stx_open(out.read_bytes()).ok if out.exists() else False,
        "steem_parses_output": oracles.steem_stx_open(out.read_bytes()).ok if out.exists() else False,
    }, hatari={"fuzzy_read_note": "Hatari sets pFuzzyData from the descriptor order even when FuzzySize is 0"},
       steem={"fuzzy_read_note": "Steem only applies a fuzzy table when fuzzyCount != 0"})

    # ---- StxWriter round trips on real images ----
    for fname in ["The Pawn 2.1.stx", "Dungeon Master.stx", "Captain Blood - Mindscape (Disk 1 of 2).stx",
                  "Theme Park Mystery.STX", "pang_ocean_software.STX", "Turrican - Rainbow Arts.stx"]:
        src = REAL_DIR / fname
        if not src.exists():
            continue
        before = probe_summary(src)
        out = W / (src.stem.replace(" ", "_") + "-roundtrip.stx")
        r = run_probe(["encode-stx", str(src), str(out)])
        after = probe_summary(out) if out.exists() else {}
        b_tracks = before.get("tracks", [])
        a_tracks = after.get("tracks", [])
        b_by = {(t["t"], t["s"]): t for t in b_tracks}
        a_by = {(t["t"], t["s"]): t for t in a_tracks}
        lost_payloads = 0
        changed_bytes_tracks = 0
        for key, bt in b_by.items():
            at = a_by.get(key)
            if at is None:
                lost_payloads += 1
                continue
            if bt["payloadShas"] != at["payloadShas"]:
                lost_payloads += 1
            if bt["bytesSha"] != at["bytesSha"]:
                changed_bytes_tracks += 1
        h_parse = oracles.hatari_stx_open(out.read_bytes()) if out.exists() else oracles.OracleResult(False)
        s_parse = oracles.steem_stx_open(out.read_bytes()) if out.exists() else oracles.OracleResult(False)
        record_writer("stx-roundtrip-" + src.stem.replace(" ", "_"), "stx",
                      f"StxWriter.Encode round trip on {fname}", {
            "ok": r.get("ok"), "output_bytes": out.stat().st_size if out.exists() else None,
            "source_tracks": len(b_tracks), "encoded_tracks": len(a_tracks),
            "source_fuzzy_tracks": before.get("fuzzyTracks"), "encoded_fuzzy_tracks": after.get("fuzzyTracks"),
            "source_read_ticks": len(before.get("readTicks") or []), "encoded_read_ticks": len(after.get("readTicks") or []),
            "source_read_tick_sample": (before.get("readTicks") or [])[:6],
            "encoded_read_tick_sample": (after.get("readTicks") or [])[:6],
            "source_flags": before.get("flags"), "encoded_flags": after.get("flags"),
            "payload_or_track_losses": lost_payloads, "track_byte_differences": changed_bytes_tracks,
            "hatari_parses_output": h_parse.ok, "steem_parses_output": s_parse.ok,
        }, hatari={"parses": h_parse.ok, "error": h_parse.error},
           steem={"parses": s_parse.ok, "error": s_parse.error})

    # ---- Hatari binary cross-check of our MSA output ----
    out = W / "st-720k-encoded.msa"
    if out.exists():
        hb_out = W / "hatari-binary-decoded.st"
        rc, err, hb_data = oracle_hatari_binary(out, hb_out)
        record_writer("write-msa-hatari-binary", "msa", "our encoded .msa read by tools/image-oracle/oracle.c", {
            "ok": rc == 0, "decoded_equal_source": hb_data == (FIX / "st-720k.st").read_bytes(),
            "oracle_stderr": err[:200],
        }, hatari={"binary_exit": rc}, steem={"n/a": True})


def _same_except(decoded: bytes | None, before: bytes, diff_offsets: list[int], expected_payload: bytes) -> bool:
    if decoded is None or len(decoded) != len(before):
        return False
    copy = bytearray(before)
    copy[0:512] = expected_payload
    return decoded == bytes(copy)


# =====================================================================================
# Report
# =====================================================================================

def verdict(case: dict) -> str:
    o_ok = bool(case["ours"].get("ok"))
    h_ok = case["hatari"].get("ok") if isinstance(case["hatari"], dict) else None
    s_ok = case["steem"].get("ok") if isinstance(case["steem"], dict) else None
    parts = [f"ours={'accept' if o_ok else 'refuse'}"]
    parts.append(f"H={'accept' if h_ok else ('refuse' if h_ok is False else 'n/a')}")
    parts.append(f"S={'accept' if s_ok else ('refuse' if s_ok is False else 'n/a')}")
    if case.get("decoded_equal") is False:
        parts.append("decoded≠H")
    if case.get("steem_decoded_equal") is False:
        parts.append("decoded≠S")
    return " ".join(parts)


def sanitize(value):
    """Replace embedded decoded byte buffers with their digest/size for results.json."""
    if isinstance(value, (bytes, bytearray)):
        return {"sha256": sha(value), "bytes": len(value)}
    if isinstance(value, dict):
        return {k: sanitize(v) for k, v in value.items()}
    if isinstance(value, (list, tuple)):
        return [sanitize(v) for v in value]
    return value


def make_report() -> None:
    lines = ["# Disk-format audit — generated results", ""]
    lines.append("Generated by `tools/disk-format-audit/run_suite.py`.")
    lines.append("")
    lines.append("## Reader matrix")
    lines.append("")
    lines.append("| case | fmt | ours | Hatari | Steem | decoded |")
    lines.append("|---|---|---|---|---|---|")
    for c in CASES:
        o = c["ours"]
        h = c["hatari"] if isinstance(c["hatari"], dict) else {}
        s = c["steem"] if isinstance(c["steem"], dict) else {}
        def cell(x):
            if x.get("ok") is True:
                return "accept"
            if x.get("ok") is False:
                return "refuse: " + str(x.get("error", ""))[:80]
            return "n/a"
        dec = ""
        if "decoded_equal" in c:
            dec = "ours=Hatari" if c["decoded_equal"] else "DIFF"
            if "steem_decoded_equal" in c:
                dec += " / ours=Steem" if c["steem_decoded_equal"] else " / DIFF"
        lines.append(f"| {c['id']} | {c['format']} | {cell(o)} | {cell(h)} | {cell(s)} | {dec} |")
    lines.append("")
    lines.append("## Writer matrix")
    lines.append("")
    lines.append("| case | fmt | details |")
    lines.append("|---|---|---|")
    for c in WRITER_CASES:
        desc = c["description"]
        details = json.dumps(c["ours"], ensure_ascii=False)
        lines.append(f"| {c['id']} | {c['format']} | {details} |")
    lines.append("")
    (ROOT / "REPORT.md").write_text("\n".join(lines))
    (ROOT / "results.json").write_text(
        json.dumps(sanitize({"reader": CASES, "writer": WRITER_CASES}), indent=2, default=str))


def main() -> int:
    build_fixtures()
    real_image_cases()
    add_semantics()
    writer_cases()
    make_report()
    print(f"reader cases: {len(CASES)}, writer cases: {len(WRITER_CASES)}")
    divergences = []
    for c in CASES:
        o = bool(c["ours"].get("ok"))
        h = c["hatari"].get("ok") if isinstance(c["hatari"], dict) else None
        s = c["steem"].get("ok") if isinstance(c["steem"], dict) else None
        diffs = []
        if h is not None and o != h:
            diffs.append(f"ours vs Hats={'accept' if h else 'refuse'}")
        if s is not None and o != s:
            diffs.append(f"ours vs Steem={'accept' if s else 'refuse'}")
        if c.get("decoded_equal") is False:
            diffs.append("decoded≠Hatari")
        if c.get("steem_decoded_equal") is False:
            diffs.append("decoded≠Steem")
        if c.get("semantic_equal") is False:
            diffs.append("semantic witness FAILED")
        if c.get("compatibility_flag") is False:
            diffs.append("12-spt compatibility flag missing")
        # geometry divergence when both accepted
        ours_g = c["ours"].get("geometry") if c["ours"].get("ok") else None
        if ours_g and isinstance(c["hatari"], dict) and c["hatari"].get("ok"):
            hg = c["hatari"].get("geometry") or {}
            if hg and hg.get("spt") is not None and (ours_g.get("spt") != hg.get("spt") or ours_g.get("sides") != hg.get("sides")
                       or ours_g.get("tracks") != hg.get("tracks")):
                diffs.append(f"geom ours={ours_g.get('tracks')}x{ours_g.get('sides')}x{ours_g.get('spt')} H={hg.get('tracks')}x{hg.get('sides')}x{hg.get('spt')}")
        if ours_g and isinstance(c["steem"], dict) and c["steem"].get("ok"):
            sg = c["steem"].get("geometry") or {}
            if sg and sg.get("spt") is not None and (ours_g.get("spt") != sg.get("spt") or ours_g.get("sides") != sg.get("sides")
                       or ours_g.get("tracks") != sg.get("tracks")):
                diffs.append(f"geom ours={ours_g.get('tracks')}x{ours_g.get('sides')}x{ours_g.get('spt')} S={sg.get('tracks')}x{sg.get('sides')}x{sg.get('spt')}")
        if diffs:
            divergences.append(f"  {c['id']}: " + "; ".join(diffs) + f"  [{verdict(c)}]")
    print(f"reader cases with differences: {len(divergences)}")
    for d in divergences:
        print(d)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
