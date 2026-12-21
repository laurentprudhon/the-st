namespace TheST.Machine.Chips;

/// <summary>
/// The synthetic layout: what a sector image's track looks like when the file carries no gaps
/// (<c>design/disk-loader.md</c> §4, ruled 2026-11-29 on #67).
///
/// <para>
/// <b>One teachable rule: the sectors-per-track names the layout, and the layout is a table.</b> A
/// sector image carries the payload of every sector and nothing about the space between them, so the
/// loader lays the gaps down from the row its sector count selects — never from a single layout with
/// the count as a multiplier. The table exists because of eleven: at the standard 614-byte sector
/// eleven sectors are 6 814 bytes in a 6 250-byte revolution, and the 566-byte sector (a 3-byte
/// lock-up, one <c>$FF</c> after the data field, no <c>$4E</c>) is what a real 880 KB formatter laid
/// down. Hatari's <c>FDC_ReadTrack_ST</c> keeps one 614-byte layout for every count and emits a
/// stream longer than the track it times — the counter-example this table exists to avoid.
/// </para>
///
/// <para>
/// <b>Nine, ten, eleven and eighteen close the revolution; twelve is the flagged compatibility row.</b>
/// The tail gap absorbs the difference between the track's length and the sectors it carries, so the
/// sector geometry never moves: 9 → 60 + 9 × 614 + 664 = 6 250; 10 → 22 + 10 × 614 + 88 = 6 250;
/// 11 → 10 + 11 × 566 + 14 = 6 250; 18 on an HD track → 60 + 18 × 614 + 1 388 = 12 500. The constants
/// are Steem's (<c>steemsse-V4.2.0_R10/steem/floppy_disk.cpp</c>'s <c>PostIndexGap</c>/
/// <c>PreDataGap</c>/<c>PostDataGap</c>/<c>RecordLength</c> and <c>disk_stw.cpp</c>'s <c>STtoSTW</c>),
/// read rather than remembered; Steem's own rows sum to its 6 256-byte track and ours to ours.
/// </para>
///
/// <para>
/// <b>Twelve does not close, and is admitted anyway (owner ruling 2026-12-16, #356).</b> Steem's
/// defaults give a 12-sector track of 60 + 12 × 614 = 7 428 bytes — past the 6 250-byte DD
/// revolution, even with the 566-byte sector row (10 + 12 × 566 = 6 802). The owner overruled the
/// refusal for compatibility with Hatari/Steem — <i>"compatibility rather than purity on an disk
/// format that is invented anyway"</i> — so the row is a real 7 428-byte track, never a 6 250-byte
/// one with a negative tail (slot 11 sits at 6 814, past 6 250). Every load whose geometry uses it
/// carries the compatibility flag; HD stays reserved for 18.
/// </para>
///
/// <para>
/// <b>The interleave is a property of the format, not a guess about the file.</b> For exactly one
/// count the physical order is skewed — eleven sectors are laid down <c>1 7 2 8 3 9 4 10 5 11 6</c>
/// (<c>DISK_11SEC_INTERLEAVE</c> = 6; Steem's comment names <b>Pang</b> as the title that needs it).
/// The file's logical order stays 1..N and the FDC searches by ID, so nothing but a Read Track or a
/// timing measurement can tell the difference.
/// </para>
/// </summary>
public static class DiskFormat
{
    /// <summary>The double-density revolution: <see cref="DiskLayout.TrackBytes"/>.</summary>
    public const int DoubleDensityLength = DiskLayout.TrackBytes;

    /// <summary>The high-density revolution: 12 500 bytes at 500 kbit/s.</summary>
    public const int HighDensityLength = 12_500;

    /// <summary>The payload of one sector: 512 bytes at every count and both densities.</summary>
    public const int SectorDataBytes = DiskLayout.DataBytes;

    /// <summary>The 11-sector record's own lock-up and the byte that follows its data field.</summary>
    public const int CompressedLockUpBytes = 3;

    public const byte CompressedGapByte = 0xFF;

    /// <summary>Steem's <c>DISK_11SEC_INTERLEAVE</c>: the skew of an eleven-sector track.</summary>
    public const int ElevenSectorInterleave = 6;

    /// <summary>One row of the table: everything a synthesised track of this count is made of.</summary>
    public readonly record struct Layout(
        int SectorsPerTrack,
        int SectorBytes,
        int IndexGap,
        int TrackLength)
    {
        /// <summary>What is left for the gap before the index mark — the row's closure.</summary>
        public int TailBytes => TrackLength - IndexGap - (SectorsPerTrack * SectorBytes);

        /// <summary>Bytes before the <c>A1 A1 A1</c> run of the ID field: 12, or 3 on the 566 row.</summary>
        public int LockUpBytes => SectorBytes == 566 ? CompressedLockUpBytes : 12;

        /// <summary>The gap after the data field's CRC: 40 <c>$4E</c>, or one <c>$FF</c>.</summary>
        public int PostDataBytes => SectorBytes == 566 ? 1 : 40;

        public bool Compressed => SectorBytes == 566;
    }

    /// <summary>
    /// The row a sector count selects, or null when the table has none. Null is a refusal at the
    /// loader's end (<c>design/disk-loader.md</c> §6: "a header whose geometry matches no legal
    /// row"), never a default row — that is Hatari's bug, one layout for every count.
    /// </summary>
    public static Layout? Of(int sectorsPerTrack, bool highDensity) => sectorsPerTrack switch
    {
        9 => new Layout(9, 614, 60, DoubleDensityLength),
        10 => new Layout(10, 614, 22, DoubleDensityLength),
        11 => new Layout(11, 566, 10, DoubleDensityLength),
        12 => new Layout(12, 614, 60, 7_428),
        18 => new Layout(18, 614, 60, HighDensityLength),
        _ => null
    };

    /// <summary>The revolution a count and a density give, or 0 with no row.</summary>
    public static int TrackLength(int sectorsPerTrack, bool highDensity) =>
        Of(sectorsPerTrack, highDensity)?.TrackLength ?? 0;

    /// <summary>
    /// The logical sector at each physical slot, 1-based: <c>slot i holds logical order[i]</c>. Nine
    /// and ten sectors are in logical order; eleven are skewed by six.
    /// </summary>
    public static int[] SlotOrder(int sectorsPerTrack)
    {
        var order = new int[sectorsPerTrack];
        for (int slot = 0; slot < sectorsPerTrack; slot++)
        {
            order[slot] = sectorsPerTrack == 11
                ? ((slot * ElevenSectorInterleave) % 11) + 1
                : slot + 1;
        }

        return order;
    }

    /// <summary>Byte 0 of the sector in a physical slot, after the index gap.</summary>
    public static int SlotOffset(in Layout layout, int slot) => layout.IndexGap + (slot * layout.SectorBytes);

    /// <summary>
    /// How many bytes <see cref="WriteField"/> writes for a payload of <paramref name="dataBytes"/>
    /// bytes: the lock-up, the two A1 runs and marks, the ID and its CRC, the gap, the payload and
    /// its CRC, and the compressed row's trailing <c>$FF</c>. Everything after it to the next slot
    /// is the formatter's filler, which the field does not own.
    /// </summary>
    public static int FieldBytes(in Layout layout, int dataBytes) =>
        layout.LockUpBytes + 50 + dataBytes + (layout.Compressed ? 1 : 0);

    /// <summary>
    /// <see cref="WriteField"/> on a circular track: a field whose span crosses the index wraps
    /// around the track's end instead of being clipped (#494 — Xenon II disk 2's track 0 holds
    /// sector 1 at bit 50 152 of a 6 295-byte image, its ID at byte 6 268 and its data field in the
    /// first 532 bytes). Same bytes as <see cref="WriteField"/> makes, laid at a circular offset.
    /// </summary>
    public static void WriteFieldCircular(
        Span<byte> track,
        int at,
        int trackNumber,
        int side,
        int sector,
        ReadOnlySpan<byte> payload,
        in Layout layout,
        int sizeCode = 0x02,
        int idCrc = -1)
    {
        int fieldBytes = FieldBytes(layout, payload.Length);
        var field = new byte[fieldBytes];
        WriteField(field, 0, trackNumber, side, sector, payload, layout, sizeCode, idCrc);
        int offset = ((at % track.Length) + track.Length) % track.Length;
        for (int index = 0; index < fieldBytes; index++)
        {
            track[offset] = field[index];
            offset++;
            if (offset == track.Length)
            {
                offset = 0;
            }
        }
    }

    /// <summary>
    /// One sector's fields written at <paramref name="at"/>: the row's lock-up, the <c>A1 A1 A1</c>
    /// runs, the ID and its CRC, the data mark, the payload and its CRC, and the row's post-data
    /// filler. Public because the <c>.stx</c> reader needs the same field to place a sector whose
    /// image does not carry a byte-aligned ID run (#123), and one implementation of a field is one
    /// place for its CRC to be wrong.
    /// </summary>
    public static void WriteField(
        Span<byte> track,
        int at,
        int trackNumber,
        int side,
        int sector,
        ReadOnlySpan<byte> payload,
        in Layout layout,
        int sizeCode = 0x02,
        int idCrc = -1)
    {
        int lockUp = layout.LockUpBytes;
        int dataBytes = payload.Length;
        track.Slice(at, lockUp).Fill(DiskLayout.Zero);

        int idam = at + lockUp + 3;
        track[idam - 3] = DiskLayout.Sync;
        track[idam - 2] = DiskLayout.Sync;
        track[idam - 1] = DiskLayout.Sync;
        track[idam] = DiskLayout.Idam;
        track[idam + 1] = (byte)trackNumber;
        track[idam + 2] = (byte)side;
        track[idam + 3] = (byte)sector;
        track[idam + 4] = (byte)sizeCode;
        ushort crc = idCrc >= 0 ? (ushort)idCrc : DiskLayout.Crc16(track.Slice(idam - 3, 8));
        track[idam + 5] = (byte)(crc >> 8);
        track[idam + 6] = (byte)crc;

        int preamble = idam + 7 + 22;                            // the ID's CRC, the 22-byte gap, then
        track.Slice(preamble, 12).Fill(DiskLayout.Zero);         // the data field's 12 × $00

        int dam = preamble + 12 + 3;
        track[dam - 3] = DiskLayout.Sync;
        track[dam - 2] = DiskLayout.Sync;
        track[dam - 1] = DiskLayout.Sync;
        track[dam] = DiskLayout.DataMark;
        payload.CopyTo(track[(dam + 1)..]);

        crc = DiskLayout.Crc16(track.Slice(dam - 3, 4 + dataBytes));
        track[dam + 1 + dataBytes] = (byte)(crc >> 8);
        track[dam + 2 + dataBytes] = (byte)crc;

        if (layout.Compressed)
        {
            track[dam + 3 + dataBytes] = CompressedGapByte;
        }
    }

    /// <summary>
    /// A synthesised track: the row's gaps, the logical sector's ID and data fields with their CRCs,
    /// laid down in the row's physical order, the tail filled with <c>$4E</c>. Every byte is the
    /// formatter's, so the track's described blocks are the stream's and not a table beside it.
    /// </summary>
    /// <param name="payload">The 512 bytes of logical sector <c>n</c> (1-based).</param>
    public static byte[] SyntheticTrack(
        int track,
        int side,
        in Layout layout,
        Func<int, byte[]> payload)
    {
        var bytes = new byte[layout.TrackLength];
        Array.Fill(bytes, DiskLayout.Gap);

        int[] order = SlotOrder(layout.SectorsPerTrack);
        for (int slot = 0; slot < order.Length; slot++)
        {
            int sector = order[slot];
            byte[] data = payload(sector);
            if (data.Length != SectorDataBytes)
            {
                throw new ArgumentException($"sector {sector} is {data.Length} bytes, not {SectorDataBytes}", nameof(payload));
            }

            WriteField(bytes, SlotOffset(layout, slot), track, side, sector, data, layout);
        }

        return bytes;
    }
}
