#!/usr/bin/env python3
"""Build the synthetic .stx fixtures for the disk / FDC CPU-visible audit.

Every fixture is declared here, so the bytes the FDC sees and the bytes the
oracle models expect share one source.  Format: Pasti STX v3, little-endian fields,
16-byte file header, 16-byte track records, 16-byte sector descriptors; the six
ID bytes and CRCs are big-endian as in Hatari's STX_BuildStruct / StxReader.
"""
import os, struct

TRACK_BYTES = 6250
SECTOR_BYTES = 614
INDEX_GAP = 60
DATA_BYTES = 512
SYNC = 0xA1
IDAM = 0xFE
DAM = 0xFB
GAP = 0x4E
ZERO = 0x00

FLAG_VAR_TIME = 1 << 0
FLAG_CRC = 1 << 3
FLAG_RNF = 1 << 4
FLAG_DELETED = 1 << 5
FLAG_FUZZY = 1 << 7
TRACK_SECTORS = 1 << 0
TRACK_IMAGE = 1 << 6


def crc16(data: bytes) -> int:
    crc = 0xFFFF
    for b in data:
        crc ^= b << 8
        for _ in range(8):
            crc = ((crc << 1) ^ 0x1021) & 0xFFFF if (crc & 0x8000) else (crc << 1) & 0xFFFF
    return crc


def payload(seed: int, length: int = DATA_BYTES) -> bytes:
    return bytes(((seed * 37 + i * 7 + (i // 128) * 3) % 0x7F) for i in range(length))


def mask_bytes(even_byte: int, salt: int, length: int = DATA_BYTES) -> bytes:
    return bytes((even_byte if (i + salt) % 3 == 0 else 0xFF) for i in range(length))


def new_image(length: int = TRACK_BYTES, fill: int = GAP) -> bytearray:
    return bytearray([fill]) * length


def circ_put(image: bytearray, at: int, data: bytes):
    n = len(image)
    for i, b in enumerate(data):
        image[(at + i) % n] = b


def circ_fill(image: bytearray, at: int, count: int, value: int):
    n = len(image)
    for i in range(count):
        image[(at + i) % n] = value


def write_field(image: bytearray, at: int, track: int, side: int, sector: int,
                size_code: int, data_payload: bytes, *,
                idam: int = IDAM, dam: int = DAM,
                id_crc_bad: bool = False, data_crc_bad: bool = False,
                id_size_byte: int | None = None,
                id_crc_override: bytes | None = None,
                data_bytes_override: int | None = None):
    """Write one complete sector field, circularly, into the image.

    Returns a dict with bitPosition, mark, idam, id_offset, data_offset, crc etc.
    id_size_byte lets the ID carry 0xFF while the data field is still 1024 bytes.
    """
    n = len(image)
    size_byte = size_code if id_size_byte is None else id_size_byte
    data_bytes = data_bytes_override if data_bytes_override is not None else (128 << (size_code & 3))
    circ_fill(image, at, 12, ZERO)
    idam_at = at + 15
    circ_put(image, idam_at - 3, bytes([SYNC, SYNC, SYNC]))
    circ_put(image, idam_at, bytes([idam, track & 0xFF, side & 0xFF, sector & 0xFF, size_byte & 0xFF]))
    id_body = bytes([SYNC, SYNC, SYNC, idam, track & 0xFF, side & 0xFF, sector & 0xFF, size_byte & 0xFF])
    id_crc = crc16(id_body)
    if id_crc_bad:
        id_crc ^= 0x0100
    if id_crc_override is not None:
        id_crc_bytes = id_crc_override
    else:
        id_crc_bytes = bytes([(id_crc >> 8) & 0xFF, id_crc & 0xFF])
    circ_put(image, idam_at + 5, id_crc_bytes)
    circ_fill(image, idam_at + 29, 12, ZERO)
    dam_at = at + 59
    circ_put(image, dam_at - 3, bytes([SYNC, SYNC, SYNC]))
    circ_put(image, dam_at, bytes([dam]))
    circ_put(image, dam_at + 1, data_payload[:data_bytes])
    data_crc = crc16(bytes([SYNC, SYNC, SYNC, dam]) + data_payload[:data_bytes])
    if data_crc_bad:
        data_crc ^= 0x0100
    circ_put(image, dam_at + 1 + data_bytes, bytes([(data_crc >> 8) & 0xFF, data_crc & 0xFF]))
    return {
        "bit_position": ((idam_at + 1) % n) * 8,
        "idam_at": idam_at % n,
        "id_offset": (idam_at + 1) % n,
        "mark": dam_at % n,
        "data_offset": (dam_at + 1) % n,
        "payload_offset": (dam_at + 1) % n,
        "id_crc": id_crc_bytes,
        "data_crc": bytes([(data_crc >> 8) & 0xFF, data_crc & 0xFF]),
        "data_bytes": data_bytes,
    }


def descriptor(data_offset: int, bit_position: int, read_time: int,
               track: int, side: int, sector: int, size_code: int,
               status: int = 0, id_crc: bytes = b"\xCA\x6F") -> bytes:
    return (struct.pack("<IHH", data_offset, bit_position, read_time)
            + bytes([track & 0xFF, side & 0xFF, sector & 0xFF, size_code & 0xFF])
            + id_crc[:2] + bytes([status & 0xFF, 0]))


def track_record(track: int, side: int, flags: int, sector_count: int,
                 mfm_size: int, descriptors: bytes = b"", fuzzy: bytes = b"",
                 image: bytes | None = None, payloads: bytes = b"",
                 timing: bytes = b"") -> bytes:
    body = bytearray()
    body += descriptors
    body += fuzzy
    if image is not None:
        body += struct.pack("<H", len(image)) + image
    body += payloads
    body += timing
    block_size = 16 + len(body)
    hdr = struct.pack("<IIHHHBB", block_size, len(fuzzy), sector_count, flags,
                      mfm_size, (track & 0x7F) | ((side & 1) << 7), 0)
    return hdr + bytes(body)


def stx_file(records: list[bytes], revision: int = 2) -> bytes:
    hdr = b"RSY\x00" + struct.pack("<HHHBB", 3, 1, 0, len(records), revision) + struct.pack("<I", 0)
    assert len(hdr) == 16
    return hdr + b"".join(records)


def image_track(image: bytearray, descriptors: list[bytes], *,
                track: int = 0, side: int = 0, mfm_size: int | None = None,
                fuzzy: bytes = b"", payloads: bytes = b"", timing: bytes = b"",
                flags_extra: int = 0) -> bytes:
    flags = TRACK_SECTORS | TRACK_IMAGE | flags_extra
    return track_record(track, side, flags, len(descriptors), mfm_size or len(image),
                        b"".join(descriptors), fuzzy, bytes(image), payloads, timing)


def sector_only_track(descriptors: list[bytes], payloads: bytes, *,
                      track: int = 0, side: int = 0, fuzzy: bytes = b"",
                      timing: bytes = b"", mfm_size: int = TRACK_BYTES,
                      flags_extra: int = 0) -> bytes:
    flags = TRACK_SECTORS | flags_extra
    return track_record(track, side, flags, len(descriptors), mfm_size,
                        b"".join(descriptors), fuzzy, None, payloads, timing)


def image_stx_single(image: bytearray, fields: list[dict], *,
                     payload_rows: list[bytes] | None = None,
                     read_times: list[int] | None = None,
                     statuses: list[int] | None = None,
                     sizes: list[int] | None = None,
                     id_tracks: list[int] | None = None,
                     id_sides: list[int] | None = None,
                     id_sectors: list[int] | None = None,
                     fuzzy: bytes = b"", timing: bytes = b"",
                     revision: int = 2) -> bytes:
    """Descriptors whose payloads live inside the image (DataOffset = 2 + payload offset)."""
    descs = []
    n = len(fields)
    for i, f in enumerate(fields):
        sector = f["sector"] if "sector" in f else (id_sectors[i] if id_sectors else i + 1)
        size = sizes[i] if sizes else f.get("size_code", 2)
        rt = read_times[i] if read_times else 0
        st = statuses[i] if statuses else 0
        tr = id_tracks[i] if id_tracks else 0
        sd = id_sides[i] if id_sides else 0
        idx_sector = id_sectors[i] if id_sectors else sector
        payload_off = f["data_offset"]
        descs.append(descriptor(2 + payload_off, f["bit_position"], rt, tr, sd, idx_sector, size, st, f.get("id_crc", b"\xCA\x6F")))
    return stx_file([image_track(image, descs, fuzzy=fuzzy, timing=timing)], revision)


def build_all(outdir: str):
    os.makedirs(outdir, exist_ok=True)
    meta = {}

    def save(name: str, data: bytes, info: dict | None = None):
        if not data.startswith(b"RSY\x00"):
            data = stx_file([data])
        path = os.path.join(outdir, name)
        with open(path, "wb") as f:
            f.write(data)
        meta[name] = info or {}

    # ---- verify retry: first ID says track 7, second ID says track 0 ----
    img = new_image()
    f1 = write_field(img, 60, 7, 0, 1, 2, payload(71))
    f2 = write_field(img, 400, 0, 0, 1, 2, payload(72))
    d1 = descriptor(2 + f1["payload_offset"], f1["bit_position"], 0, 7, 0, 1, 2, 0)
    d2 = descriptor(2 + f2["payload_offset"], f2["bit_position"], 0, 0, 0, 1, 2, 0)
    save("verify_retry.stx", image_track(img, [d1, d2]),
         {"fields": [f1, f2], "image": bytes(img)})

    # ---- blank track record: no map on track 0 ----
    save("blank_track0.stx", stx_file([track_record(0, 0, 0, 0, TRACK_BYTES)]))

    # ---- two sides, different sector 1 payloads ----
    img0 = new_image(); f0 = write_field(img0, 60, 0, 0, 1, 2, payload(10))
    d0 = descriptor(2 + f0["payload_offset"], f0["bit_position"], 0, 0, 0, 1, 2, 0)
    img1 = new_image(); f1 = write_field(img1, 60, 0, 1, 1, 2, payload(11))
    d1 = descriptor(2 + f1["payload_offset"], f1["bit_position"], 0, 0, 1, 1, 2, 0)
    save("side_select.stx", stx_file([
        image_track(img0, [d0], track=0, side=0),
        image_track(img1, [d1], track=0, side=1),
    ]), {"p0": payload(10), "p1": payload(11)})

    # ---- tracks 80 and 81 (extra tracks NOT/EXT) ----
    recs = []
    for t in (0, 80, 81):
        im = new_image(); f = write_field(im, 60, t, 0, 1, 2, payload(100 + t))
        d = descriptor(2 + f["payload_offset"], f["bit_position"], 0, t, 0, 1, 2, 0)
        recs.append(image_track(im, [d], track=t, side=0))
    save("extra_tracks.stx", stx_file(recs))

    # ---- missing track 5: only track 0 is present ----
    im = new_image(); f = write_field(im, 60, 0, 0, 1, 2, payload(5))
    d = descriptor(2 + f["payload_offset"], f["bit_position"], 0, 0, 0, 1, 2, 0)
    save("missing_track.stx", stx_file([image_track(im, [d])]))

    # ---- shifted track: sector 1 at slot 400, rest of the track still gap ----
    im = new_image(); f = write_field(im, 400, 0, 0, 1, 2, payload(31))
    d = descriptor(2 + f["payload_offset"], f["bit_position"], 0, 0, 0, 1, 2, 0)
    save("shifted_track.stx", image_track(im, [d]),
         {"image": bytes(im), "payload": payload(31), "id_offset": f["id_offset"]})

    # ---- data over index: field at 6000, payload wraps around the index ----
    im = new_image()
    f = write_field(im, 6000, 0, 0, 1, 2, payload(32))
    # payload lives outside the image so the descriptor's dataOffset names it in the file
    ext = payload(32)
    # Image keeps the wrapped bytes; external copy is the authoritative payload.
    d = descriptor(2 + len(im), f["bit_position"], 0, 0, 0, 1, 2, 0)
    save("data_over_index.stx", image_track(im, [d], payloads=ext),
         {"image": bytes(im), "payload": ext, "id_offset": f["id_offset"]})

    # ---- ID over index: field starts at 6240, IDAM at 5, data mark at 49 ----
    im = new_image()
    f = write_field(im, 6240, 0, 0, 1, 2, payload(33))
    d = descriptor(2 + f["data_offset"], f["bit_position"], 0, 0, 0, 1, 2, 0)
    save("id_over_index.stx", image_track(im, [d]),
         {"image": bytes(im), "payload": payload(33), "id_offset": f["id_offset"],
          "field": f})

    # ---- ID beyond index: IDAM 6215, data starts after the index at offset 12 ----
    im = new_image()
    circ_fill(im, 6200, 12, ZERO)       # lock-up before the ID sync
    circ_put(im, 6212, bytes([SYNC, SYNC, SYNC]))
    id_bytes = bytes([IDAM, 0, 0, 1, 2])
    circ_put(im, 6215, id_bytes)
    idcrc = crc16(bytes([SYNC, SYNC, SYNC]) + id_bytes)
    circ_put(im, 6220, bytes([(idcrc >> 8) & 0xFF, idcrc & 0xFF]))
    circ_fill(im, 6224, 22, GAP)
    circ_fill(im, 6246, 12, ZERO)       # crosses the index 6246..6249, 0..7
    circ_put(im, 8, bytes([SYNC, SYNC, SYNC]))
    dam_at = 11
    p = payload(34)
    circ_put(im, dam_at, bytes([DAM]) + p)
    dcrc = crc16(bytes([SYNC, SYNC, SYNC, DAM]) + p)
    circ_put(im, dam_at + 1 + len(p), bytes([(dcrc >> 8) & 0xFF, dcrc & 0xFF]))
    d = descriptor(2 + 12, 6216 * 8, 0, 0, 0, 1, 2, 0)
    save("beyond_index.stx", image_track(im, [d]),
         {"image": bytes(im), "payload": p, "id_offset": 6216})

    # ---- TLP: three sectors with wildly varied gaps ----
    im = new_image()
    slots = [60, 800, 1300]
    fs = [write_field(im, s, 0, 0, i + 1, 2, payload(40 + i)) for i, s in enumerate(slots)]
    ds = [descriptor(2 + f["payload_offset"], f["bit_position"], 0, 0, 0, i + 1, 2, 0) for i, f in enumerate(fs)]
    save("tlp.stx", image_track(im, ds), {"image": bytes(im), "payload": payload(40)})

    # ---- NOS: 5 sectors on a 6250-byte track ----
    im = new_image()
    slots = [60, 674, 1288, 1902, 2516]
    fs = []; ds = []
    for i, s in enumerate(slots):
        f = write_field(im, s, 0, 0, i + 1, 2, payload(50 + i))
        fs.append(f)
        ds.append(descriptor(2 + f["payload_offset"], f["bit_position"], 0, 0, 0, i + 1, 2, 0))
    save("nos5.stx", image_track(im, ds), {"image": bytes(im)})

    # ---- NOS: 10 sectors on a 6250-byte track ----
    im = new_image()
    fs = []; ds = []
    for i in range(10):
        s = 60 + i * SECTOR_BYTES
        f = write_field(im, s, 0, 0, i + 1, 2, payload(160 + i))
        fs.append(f)
        ds.append(descriptor(2 + f["payload_offset"], f["bit_position"], 0, 0, 0, i + 1, 2, 0))
    save("nos10.stx", image_track(im, ds), {"image": bytes(im), "id_offset": fs[0]["id_offset"]})

    # ---- SSZ: image track carrying 128/256/512/1024-byte sectors ----
    im = new_image()
    fs = []; ds = []
    for i, (slot, size) in enumerate([(60, 0), (400, 1), (900, 2), (1600, 3)]):
        ln = 128 << size
        f = write_field(im, slot, 0, 0, i + 1, size, payload(60 + i, ln))
        fs.append(f)
        ds.append(descriptor(2 + f["payload_offset"], f["bit_position"], 0, 0, 0, i + 1, size, 0))
    save("ssz_sizes.stx", image_track(im, ds), {"image": bytes(im), "fields": fs})

    # ---- SSZ 1024 external payload: image has a valid 1024 field, payload in file after image ----
    im = new_image()
    f = write_field(im, 60, 0, 0, 1, 3, bytes(1024))
    ext = payload(61, 1024)
    d = descriptor(2 + len(im), f["bit_position"], 0, 0, 0, 1, 3, 0)
    save("ssz1024_ext.stx", image_track(im, [d], payloads=ext),
         {"payload": ext, "image": bytes(im)})

    # ---- SSZ invalid length 0xFF: data field is 1024 bytes, ID size says 0xFF ----
    im = new_image()
    f = write_field(im, 60, 0, 0, 1, 3, bytes(1024), id_size_byte=0xFF, data_bytes_override=1024)
    ext = payload(62, 1024)
    d = descriptor(2 + len(im), f["bit_position"], 0, 0, 0, 1, 0xFF, 0)
    save("ssz_ff.stx", image_track(im, [d], payloads=ext),
         {"payload": ext, "image": bytes(im)})

    # ---- IIF: bad ID CRC, descriptor says ordinary valid sector ----
    im = new_image()
    f = write_field(im, 60, 0, 0, 1, 2, payload(63), id_crc_bad=True)
    d = descriptor(2 + f["payload_offset"], f["bit_position"], 0, 0, 0, 1, 2, 0,
                   id_crc=b"\xCA\x6F")
    save("bad_id_crc_image.stx", image_track(im, [d]),
         {"image": bytes(im), "payload": payload(63), "id_offset": f["id_offset"]})

    # ---- IIF: bad ID CRC and descriptor flags RNF|CRC (the STX way to say invalid ID) ----
    im = new_image()
    f = write_field(im, 60, 0, 0, 1, 2, payload(64), id_crc_bad=True)
    d = descriptor(2 + f["payload_offset"], f["bit_position"], 0, 0, 0, 1, 2,
                   FLAG_RNF | FLAG_CRC, id_crc=f["id_crc"])
    save("bad_id_crc_flag.stx", image_track(im, [d]),
         {"image": bytes(im), "payload": payload(64), "id_offset": f["id_offset"],
          "id_crc": f["id_crc"]})

    # ---- IIF: wrong track + wrong side in the ID field ----
    im = new_image()
    f = write_field(im, 60, 7, 1, 1, 2, payload(65))
    d = descriptor(2 + f["payload_offset"], f["bit_position"], 0, 7, 1, 1, 2, 0)
    save("wrong_track.stx", image_track(im, [d]),
         {"image": bytes(im), "payload": payload(65), "id_offset": f["id_offset"]})

    # ---- IIF: side byte says 1 on a side-0 track; FDC ignores the side byte ----
    im = new_image()
    f = write_field(im, 60, 0, 1, 1, 2, payload(66))
    d = descriptor(2 + f["payload_offset"], f["bit_position"], 0, 0, 1, 1, 2, 0)
    save("wrong_side.stx", image_track(im, [d]),
         {"image": bytes(im), "payload": payload(66), "id_offset": f["id_offset"]})

    # ---- DSN: duplicate sector 1 at slots 60 and 900 ----
    im = new_image()
    fa = write_field(im, 60, 0, 0, 1, 2, payload(67))
    fb = write_field(im, 900, 0, 0, 1, 2, payload(68))
    da = descriptor(2 + fa["payload_offset"], fa["bit_position"], 0, 0, 0, 1, 2, 0)
    db = descriptor(2 + fb["payload_offset"], fb["bit_position"], 0, 0, 0, 1, 2, 0)
    save("duplicates.stx", image_track(im, [da, db]),
         {"image": bytes(im), "payload_a": payload(67), "payload_b": payload(68),
          "id_offset_a": fa["id_offset"], "id_offset_b": fb["id_offset"]})

    # ---- DSN RNF retry: nearer descriptor says RNF, farther one is usable ----
    im = new_image()
    fa = write_field(im, 60, 0, 0, 1, 2, payload(69))
    fb = write_field(im, 900, 0, 0, 1, 2, payload(70))
    da = descriptor(2 + fa["payload_offset"], fa["bit_position"], 0, 0, 0, 1, 2, FLAG_RNF)
    db = descriptor(2 + fb["payload_offset"], fb["bit_position"], 0, 0, 0, 1, 2, 0)
    save("duplicates_rnf.stx", image_track(im, [da, db]),
         {"image": bytes(im), "payload_a": payload(69), "payload_b": payload(70)})

    # ---- SWS: nested ID/data sector 2 inside the outer sector 1 payload ----
    im = new_image()
    outer = write_field(im, 60, 0, 0, 1, 2, bytes(DATA_BYTES))
    nested_slot = 200                   # 80 bytes into outer's data field
    inner = write_field(im, nested_slot, 0, 0, 2, 1, payload(80, 256))
    # outer payload now includes the nested bytes: take the bytes actually in the image
    outer_payload = bytes(im[(outer["data_offset"]):(outer["data_offset"] + DATA_BYTES)])
    ocrc = crc16(bytes([SYNC, SYNC, SYNC, DAM]) + outer_payload)
    im[outer["mark"] + 1 + DATA_BYTES] = (ocrc >> 8) & 0xFF
    im[outer["mark"] + 2 + DATA_BYTES] = ocrc & 0xFF
    do = descriptor(2 + outer["payload_offset"], outer["bit_position"], 0, 0, 0, 1, 2, 0)
    di = descriptor(2 + inner["payload_offset"], inner["bit_position"], 0, 0, 0, 2, 1, 0)
    save("sws.stx", image_track(im, [do, di]),
         {"image": bytes(im), "outer_payload": outer_payload,
          "inner_payload": payload(80, 256)})

    # ---- NSD: non-standard data address marks $F8, $F9, $FA ----
    im = new_image()
    f1 = write_field(im, 60, 0, 0, 1, 2, payload(81), dam=0xF8)
    f2 = write_field(im, 700, 0, 0, 2, 2, payload(82), dam=0xF9)
    f3 = write_field(im, 1400, 0, 0, 3, 2, payload(83), dam=0xFA)
    ds = [descriptor(2 + f["payload_offset"], f["bit_position"], 0, 0, 0, i + 1, 2, 0)
          for i, f in enumerate((f1, f2, f3))]
    save("nsd.stx", image_track(im, ds),
         {"image": bytes(im), "payloads": [payload(81), payload(82), payload(83)]})

    # ---- NSI: non-standard ID address mark $FC ----
    im = new_image()
    f = write_field(im, 60, 0, 0, 1, 2, payload(84), idam=0xFC)
    d = descriptor(2 + f["payload_offset"], f["bit_position"], 0, 0, 0, 1, 2, 0)
    save("nsi.stx", image_track(im, [d]),
         {"image": bytes(im), "payload": payload(84), "id_offset": f["id_offset"]})

    # ---- SNI: a data field with no ID field ----
    im = new_image()
    circ_fill(im, 60, 12, ZERO)
    circ_put(im, 72, bytes([SYNC, SYNC, SYNC, DAM]))
    p = payload(85)
    circ_put(im, 76, p)
    dcrc = crc16(bytes([SYNC, SYNC, SYNC, DAM]) + p)
    circ_put(im, 76 + len(p), bytes([(dcrc >> 8) & 0xFF, dcrc & 0xFF]))
    save("sni.stx", track_record(0, 0, TRACK_IMAGE, 0, TRACK_BYTES, b"", b"", bytes(im)),
         {"image": bytes(im), "payload": p})

    # ---- SND: sector with ID but no data field ----
    im = new_image()
    circ_fill(im, 60, 12, ZERO)
    circ_put(im, 72, bytes([SYNC, SYNC, SYNC]))
    id_body = bytes([IDAM, 0, 0, 3, 2])
    circ_put(im, 75, id_body)
    idcrc = crc16(bytes([SYNC, SYNC, SYNC]) + id_body)
    circ_put(im, 80, bytes([(idcrc >> 8) & 0xFF, idcrc & 0xFF]))
    d = descriptor(0, 76 * 8, 0, 0, 0, 3, 2, FLAG_RNF, b"\xCA\x6F")
    save("snd.stx", image_track(im, [d]),
         {"image": bytes(im), "id_offset": 76})

    # ---- DCE: data CRC corrupted in the image, descriptor carries no CRC flag ----
    im = new_image()
    f = write_field(im, 60, 0, 0, 1, 2, payload(86), data_crc_bad=True)
    d = descriptor(2 + f["payload_offset"], f["bit_position"], 0, 0, 0, 1, 2, 0)
    save("dce.stx", image_track(im, [d]),
         {"image": bytes(im), "payload": payload(86)})

    # ---- DTT: a data track with no standard sector fields ----
    im = new_image()
    for i in range(0, TRACK_BYTES, 37):
        circ_put(im, i, bytes([0x12, 0x34, 0x56, 0x78]))
    save("dtt.stx", track_record(0, 0, TRACK_IMAGE, 0, TRACK_BYTES, b"", b"", bytes(im)),
         {"image": bytes(im)})

    # ---- HDG: hidden field in the gap of an otherwise normal track ----
    im = new_image()
    f = write_field(im, 60, 0, 0, 1, 2, payload(87))
    hidden = write_field(im, 900, 0, 0, 9, 2, payload(88))
    d = descriptor(2 + f["payload_offset"], f["bit_position"], 0, 0, 0, 1, 2, 0)
    save("hdg.stx", image_track(im, [d]),
         {"image": bytes(im), "payload": payload(87), "hidden_payload": payload(88),
          "hidden_id_offset": hidden["id_offset"]})

    # ---- HDT: hidden data in track 79, no standard fields ----
    im = new_image()
    for i in range(0, TRACK_BYTES, 53):
        circ_put(im, i, bytes([0xA5, 0x5A, 0xC3, 0x3C]))
    save("hdt.stx", stx_file([track_record(79, 0, TRACK_IMAGE, 0, TRACK_BYTES, b"", b"", bytes(im))]),
         {"image": bytes(im)})

    # ---- IDG: invalid data bytes in the gap ----
    im = new_image()
    f = write_field(im, 60, 0, 0, 1, 2, payload(89))
    circ_put(im, 900, bytes([0xF5, 0xF6, 0xF7, 0x12, 0x34, 0x56, 0x78, 0x9A]))
    d = descriptor(2 + f["payload_offset"], f["bit_position"], 0, 0, 0, 1, 2, 0)
    save("idg.stx", image_track(im, [d]), {"image": bytes(im), "payload": payload(89)})

    # ---- ISS: invalid sync sequence (two A1s) that must not be an ID ----
    im = new_image()
    f = write_field(im, 60, 0, 0, 1, 2, payload(90))
    circ_put(im, 900, bytes([GAP, GAP, SYNC, SYNC]))
    circ_put(im, 904, bytes([IDAM, 0, 0, 8, 2]))
    idcrc = crc16(bytes([SYNC, SYNC, IDAM, 0, 0, 8, 2]))
    circ_put(im, 909, bytes([(idcrc >> 8) & 0xFF, idcrc & 0xFF]))
    d = descriptor(2 + f["payload_offset"], f["bit_position"], 0, 0, 0, 1, 2, 0)
    save("iss.stx", image_track(im, [d]),
         {"image": bytes(im), "payload": payload(90), "false_id_offset": 905})

    # ---- PUT: partially formatted track, one valid sector in zeros ----
    im = new_image(fill=0x00)
    f = write_field(im, 60, 0, 0, 1, 2, payload(91))
    d = descriptor(2 + f["payload_offset"], f["bit_position"], 0, 0, 0, 1, 2, 0)
    save("put.stx", image_track(im, [d]),
         {"image": bytes(im), "payload": payload(91)})

    # ---- FZS: fuzzy sector with a mask slice ----
    im = new_image()
    f = write_field(im, 60, 0, 0, 1, 2, payload(92))
    d = descriptor(2 + f["payload_offset"], f["bit_position"], 0, 0, 0, 1, 2, FLAG_FUZZY)
    mask = bytes([0xFF] * 256 + [0x00] * 256)
    save("fuzzy.stx", image_track(im, [d], fuzzy=mask),
         {"image": bytes(im), "payload": payload(92), "mask": mask})

    # ---- LGS / SHS: long and short sector ReadTime on one track ----
    im = new_image()
    f1 = write_field(im, 60, 0, 0, 1, 2, payload(93))
    f2 = write_field(im, 674, 0, 0, 2, 2, payload(94))
    d1 = descriptor(2 + f1["payload_offset"], f1["bit_position"], 30000, 0, 0, 1, 2, 0)
    d2 = descriptor(2 + f2["payload_offset"], f2["bit_position"], 5000, 0, 0, 2, 2, 0)
    save("lgs_shs.stx", image_track(im, [d1, d2]),
         {"image": bytes(im), "payloads": [payload(93), payload(94)],
          "data_starts": [f1["data_offset"], f2["data_offset"]]})

    # ---- SBV: revision-2 per-16-byte timing table (all blocks 0x20) ----
    im = new_image()
    f = write_field(im, 60, 0, 0, 1, 2, payload(95))
    d = descriptor(2 + f["payload_offset"], f["bit_position"], 0, 0, 0, 1, 2, FLAG_VAR_TIME)
    table_vals = [0x20] * 32
    timing = struct.pack("<HH", 0, 4 + 2 * len(table_vals)) + b"".join(struct.pack(">H", v) for v in table_vals)
    save("sbv_timing.stx", image_track(im, [d], timing=timing),
         {"image": bytes(im), "payload": payload(95), "table": table_vals})

    # ---- LGT / SHT: 6283-byte long track and 6000-byte short track ----
    for name, length in (("long_track.stx", 6283), ("short_track.stx", 6000)):
        im = new_image(length=length)
        f = write_field(im, 60, 0, 0, 1, 2, payload(96))
        d = descriptor(2 + f["payload_offset"], f["bit_position"], 0, 0, 0, 1, 2, 0)
        save(name, image_track(im, [d], mfm_size=length),
             {"image": bytes(im), "payload": payload(96), "length": length})

    # ---- NOS: 11-sector sector-only STX track (566-byte row, interleaved order) ----
    descs11 = []
    payloads11 = bytearray()
    order11 = [((slot * 6) % 11) + 1 for slot in range(11)]   # DISK_11SEC_INTERLEAVE = 6
    for slot, sector in enumerate(order11):
        bit_pos = (10 + slot * 566 + 7) * 8
        descs11.append(descriptor((sector - 1) * 512, bit_pos, 0, 0, 0, sector, 2, 0))
    for sector in range(1, 12):
        payloads11 += payload(200 + sector)
    save("nos11.stx", sector_only_track(descs11, bytes(payloads11), mfm_size=TRACK_BYTES),
         {"order11": order11, "payload11": payload(211)})

    # ---- NFA / write splice / fuzzy track: STX cannot carry flux-level events ----
    # These are declared capability rows in the runner, not fixtures.

    return meta


if __name__ == "__main__":
    import sys
    meta = build_all(sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "fixtures"))
    print(f"built {len(meta)} fixture definitions")
