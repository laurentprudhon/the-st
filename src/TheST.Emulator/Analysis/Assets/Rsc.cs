using System.Collections.Immutable;
using System.Text;

namespace TheST.Emulator.Analysis.Assets;

/// <summary>
/// The 36-byte RSC header — eighteen big-endian 16-bit fields in the order EmuTOS 1.4's own
/// <c>include/rsdefs.h</c> and <c>tools/draft.c</c> declare them:
/// <c>vrsn, object, tedinfo, iconblk, bitblk, frstr, string, imdata, frimg, trindex, nobs, ntree,
/// nted, nib, nbb, nstring, nimages, rssize</c>. Every offset is from the start of the file.
/// <c>rsh_vrsn</c>'s bit <c>0x0004</c> is <c>NEW_FORMAT_RSC</c> (colour icons, 32-bit offsets; the
/// actual size then sits in a long at offset <c>rsh_rssize</c>, <c>aes/gemrslib.c</c>'s
/// <c>rs_readit</c>).
/// </summary>
public sealed record RscHeader(
    int Version,
    int ObjectOffset,
    int TedInfoOffset,
    int IconBlockOffset,
    int BitBlockOffset,
    int FreeStringIndexOffset,
    int StringOffset,
    int ImageDataOffset,
    int FreeImageIndexOffset,
    int TreeIndexOffset,
    int Objects,
    int Trees,
    int TedInfos,
    int Icons,
    int BitBlocks,
    int FreeStrings,
    int FreeImages,
    int ResourceSize)
{
    /// <summary>Whether the header carries <c>NEW_FORMAT_RSC</c>.</summary>
    public bool NewFormat => (Version & RscFile.NewFormatFlag) != 0;
}

/// <summary>
/// One GEM OBJECT (24 bytes, big-endian): <c>ob_next, ob_head, ob_tail</c> (signed words, −1 is
/// NIL), <c>ob_type, ob_flags, ob_state</c> (unsigned words), <c>ob_spec</c> (a big-endian long —
/// an offset for a string or bitmap object, an inline value otherwise), <c>ob_x, ob_y, ob_width,
/// ob_height</c> (signed words). <c>LASTOB</c> (bit <c>0x0020</c> of the flags) marks the last
/// object of a tree.
/// </summary>
public sealed record RscObject(
    int Next,
    int Head,
    int Tail,
    int Type,
    int Flags,
    int State,
    uint Spec,
    int X,
    int Y,
    int Width,
    int Height,
    string? Text = null,
    int ImageIndex = -1)
{
    /// <summary>G_STRING — the object's spec is the offset of a NUL-terminated string.</summary>
    public const int GString = 28;

    /// <summary>G_BUTTON — the object's spec is the offset of a NUL-terminated string.</summary>
    public const int GButton = 26;

    /// <summary>G_TITLE — the object's spec is the offset of a NUL-terminated string.</summary>
    public const int GTitle = 32;

    /// <summary>G_IMAGE — the object's spec is the offset of a BITBLK.</summary>
    public const int GImage = 23;

    /// <summary>The <c>LASTOB</c> flag bit.</summary>
    public const int LastObFlag = 0x0020;

    /// <summary>Whether the object's spec names a string (<c>G_STRING</c>, <c>G_BUTTON</c>, <c>G_TITLE</c>).</summary>
    public bool IsStringType => Type is GString or GButton or GTitle;

    /// <summary>Whether the object's spec names a BITBLK (<c>G_IMAGE</c>).</summary>
    public bool IsImageType => Type == GImage;

    /// <summary>Whether the object ends its tree.</summary>
    public bool IsLast => (Flags & LastObFlag) != 0;
}

/// <summary>One object tree: the tree index entry's offset and the objects it holds in order.</summary>
public sealed record RscTree(int Index, int Offset, ImmutableArray<RscObject> Objects);

/// <summary>A NUL-terminated GEM string and the file offset it sat at.</summary>
public sealed record RscString(int Offset, string Text);

/// <summary>
/// One BITBLK and the bitmap bytes it points at: <c>bi_pdata</c> (long offset), <c>bi_wb</c> (bytes
/// a row), <c>bi_hl</c> (rows), <c>bi_x, bi_y, bi_color</c> — fourteen big-endian bytes; the data
/// is <c>bi_wb × bi_hl</c> bytes at <c>bi_pdata</c>.
/// </summary>
public sealed record RscBitBlock(
    int Index,
    int StructOffset,
    int DataOffset,
    int WidthBytes,
    int Height,
    int X,
    int Y,
    int Colour,
    ImmutableArray<byte> Data);

/// <summary>
/// A GEM <c>.RSC</c> resource file — the ST's resource container (<c>research/st-disk-image-analysis.md</c>
/// §6.4 names the file and carries no format facts; the shape here is grounded in EmuTOS 1.4's own
/// <c>include/rsdefs.h</c>, <c>aes/gemrslib.c</c> and <c>tools/draft.c</c>):
///
/// <list type="bullet">
/// <item><b>the header</b>: eighteen big-endian words, 36 bytes (<see cref="RscHeader"/>);</item>
/// <item><b>the trees</b>: <c>ntree</c> longs at <c>rsh_trindex</c>, each the offset of a run of
/// 24-byte objects ending with <c>LASTOB</c>;</item>
/// <item><b>the strings</b>: <c>rsh_frstr</c> indexes <c>nstring</c> longs at NUL-terminated texts;
/// a string-type object's <c>ob_spec</c> is itself the offset of a NUL-terminated text; the
/// texts after <c>rsh_string</c> are the object strings;</item>
/// <item><b>the bitmaps</b>: <c>rsh_nbb</c> 14-byte BITBLKs at <c>rsh_bitblk</c> pointing at
/// <c>bi_wb × bi_hl</c> bytes near <c>rsh_imdata</c>.</item>
/// </list>
///
/// <para><b>Scope, stated rather than implied:</b> <see cref="Read"/> parses the header, the trees
/// and their objects, the free strings, the string-type objects' texts and the BITBLK bitmaps, and
/// validates every offset against the file. <c>TEDINFO</c> and <c>ICONBLK</c> structures are
/// counted from the header but not decoded (their payloads are not read), and
/// <see cref="Write"/> emits the canonical layout EmuTOS's <c>analyse_resource</c> writes for a
/// model with no <c>TEDINFO</c>, no <c>ICONBLK</c> and no free images; on that model
/// <c>Write(Read(bytes))</c> is byte-identical.</para>
/// </summary>
public sealed class RscFile
{
    /// <summary>The header's length: eighteen words.</summary>
    public const int HeaderBytes = 36;

    /// <summary>An OBJECT's length: twelve words.</summary>
    public const int ObjectBytes = 24;

    /// <summary>A BITBLK's length: seven words.</summary>
    public const int BitBlockBytes = 14;

    /// <summary>The <c>NEW_FORMAT_RSC</c> bit in <c>rsh_vrsn</c>.</summary>
    public const int NewFormatFlag = 0x0004;

    readonly int _version;
    readonly int _tedInfos;
    readonly int _icons;
    readonly int _freeImages;
    RscHeader _header;

    RscFile(
        RscHeader header,
        ImmutableArray<RscTree> trees,
        ImmutableArray<RscString> freeStrings,
        ImmutableArray<RscBitBlock> bitBlocks,
        ImmutableArray<RscString> objectStrings)
    {
        _header = header;
        _version = header.Version;
        _tedInfos = header.TedInfos;
        _icons = header.Icons;
        _freeImages = header.FreeImages;
        Trees = trees;
        FreeStrings = freeStrings;
        BitBlocks = bitBlocks;
        ObjectStrings = objectStrings;
    }

    /// <summary>The header: as parsed by <see cref="Read"/>, or the canonical layout's by construction.</summary>
    public RscHeader Header => _header;

    /// <summary>The object trees, in tree-index order.</summary>
    public ImmutableArray<RscTree> Trees { get; }

    /// <summary>The free strings, in free-string-index order.</summary>
    public ImmutableArray<RscString> FreeStrings { get; }

    /// <summary>The BITBLKs, in bitblk-array order.</summary>
    public ImmutableArray<RscBitBlock> BitBlocks { get; }

    /// <summary>The texts the string-type objects point at, in first-reference order.</summary>
    public ImmutableArray<RscString> ObjectStrings { get; }

    /// <summary>
    /// Build a model for <see cref="Write"/>: object <see cref="RscObject.Spec"/> values are filled
    /// in by the writer for string-type objects (from <see cref="ObjectStrings"/>, matched in
    /// first-reference order) and for G_IMAGE objects (as the BITBLK's struct offset).
    /// </summary>
    public RscFile(
        ImmutableArray<RscTree> trees,
        ImmutableArray<RscString> freeStrings,
        ImmutableArray<RscBitBlock> bitBlocks,
        int version = 0)
    {
        _version = version;
        _tedInfos = 0;
        _icons = 0;
        _freeImages = 0;
        Trees = trees;
        FreeStrings = freeStrings;
        BitBlocks = bitBlocks;
        ObjectStrings = CollectObjectStrings(trees);
        _header = EmptyHeader(version);
        LayoutResult layout = ComputeLayout();
        _header = layout.Header;
    }

    /// <summary>
    /// Read a resource file: validate the header and every offset, parse the trees, the free
    /// strings, the string-type objects' texts and the BITBLK bitmaps, and answer the model.
    /// </summary>
    public static RscFile Read(ReadOnlySpan<byte> source)
    {
        byte[] bytes = source.ToArray();
        if (bytes.Length < HeaderBytes)
        {
            throw new InvalidDataException($"an RSC file opens with a {HeaderBytes}-byte header: {bytes.Length} bytes");
        }

        int Word(int offset) => (bytes[offset] << 8) | bytes[offset + 1];
        int Long(int offset) => (bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3];
        uint ULong(int offset) => ((uint)bytes[offset] << 24) | ((uint)bytes[offset + 1] << 16) | ((uint)bytes[offset + 2] << 8) | bytes[offset + 3];
        short Short(int offset) => (short)Word(offset);

        int version = Word(0);
        int resourceSize = Word(34);
        int limit = bytes.Length;
        if ((version & NewFormatFlag) != 0)
        {
            if (resourceSize + 4 > bytes.Length)
            {
                throw new InvalidDataException($"NEW_FORMAT_RSC puts its size at offset {resourceSize}, beyond the {bytes.Length}-byte file");
            }

            int actual = Long(resourceSize);
            if (actual < HeaderBytes || actual > bytes.Length)
            {
                throw new InvalidDataException($"NEW_FORMAT_RSC actual size {actual} is outside {HeaderBytes}–{bytes.Length}");
            }

            limit = actual;
        }
        else if (resourceSize != bytes.Length)
        {
            throw new InvalidDataException($"the old-format RSC's rsh_rssize {resourceSize} does not equal the file length {bytes.Length} (draft.c's own check)");
        }

        var header = new RscHeader(
            Version: version,
            ObjectOffset: Word(2),
            TedInfoOffset: Word(4),
            IconBlockOffset: Word(6),
            BitBlockOffset: Word(8),
            FreeStringIndexOffset: Word(10),
            StringOffset: Word(12),
            ImageDataOffset: Word(14),
            FreeImageIndexOffset: Word(16),
            TreeIndexOffset: Word(18),
            Objects: Word(20),
            Trees: Word(22),
            TedInfos: Word(24),
            Icons: Word(26),
            BitBlocks: Word(28),
            FreeStrings: Word(30),
            FreeImages: Word(32),
            ResourceSize: resourceSize);

        void CheckBounds(int offset, int length, string what)
        {
            if (offset < 0 || length < 0 || offset + length > limit)
            {
                throw new InvalidDataException($"{what} at offset {offset} + {length} is outside the {limit}-byte resource");
            }
        }

        string ReadCString(int offset, string what)
        {
            CheckBounds(offset, 1, what);
            int end = offset;
            while (end < limit && bytes[end] != 0)
            {
                end++;
            }

            if (end >= limit)
            {
                throw new InvalidDataException($"{what} at offset {offset} has no NUL terminator");
            }

            return Encoding.Latin1.GetString(bytes, offset, end - offset);
        }

        // ---- the bitblks first: the objects' image specs point at their struct offsets --------------
        var bitBlocks = ImmutableArray.CreateBuilder<RscBitBlock>(Math.Max(0, header.BitBlocks));
        for (int index = 0; index < header.BitBlocks; index++)
        {
            int at = header.BitBlockOffset + (index * BitBlockBytes);
            CheckBounds(at, BitBlockBytes, $"BITBLK {index}");
            uint dataOffset = ULong(at);
            int widthBytes = Short(at + 4);
            int height = Short(at + 6);
            if (widthBytes < 0 || height < 0 || (long)widthBytes * height > int.MaxValue)
            {
                throw new InvalidDataException($"BITBLK {index} is {widthBytes} bytes × {height} rows");
            }

            int dataLength = widthBytes * height;
            if (dataOffset > (uint)limit || dataLength > limit - (int)dataOffset)
            {
                throw new InvalidDataException($"BITBLK {index}'s data at offset {dataOffset} + {dataLength} is outside the {limit}-byte resource");
            }

            bitBlocks.Add(new RscBitBlock(
                Index: index,
                StructOffset: at,
                DataOffset: (int)dataOffset,
                WidthBytes: widthBytes,
                Height: height,
                X: Short(at + 8),
                Y: Short(at + 10),
                Colour: Short(at + 12),
                Data: ImmutableArray.Create(bytes, (int)dataOffset, dataLength)));
        }

        // ---- the trees and their objects -----------------------------------------------------------
        var trees = ImmutableArray.CreateBuilder<RscTree>(Math.Max(0, header.Trees));
        var objectStrings = ImmutableArray.CreateBuilder<RscString>();
        int objectCount = 0;
        for (int treeIndex = 0; treeIndex < header.Trees; treeIndex++)
        {
            int entryAt = header.TreeIndexOffset + (treeIndex * 4);
            CheckBounds(entryAt, 4, $"tree index {treeIndex}");
            int treeOffset = Long(entryAt);
            CheckBounds(treeOffset, ObjectBytes, $"tree {treeIndex}");

            var objects = ImmutableArray.CreateBuilder<RscObject>();
            int objectAt = treeOffset;
            bool last = false;
            while (!last)
            {
                CheckBounds(objectAt, ObjectBytes, $"object {objects.Count} of tree {treeIndex}");
                int next = Short(objectAt);
                int head = Short(objectAt + 2);
                int tail = Short(objectAt + 4);
                int type = Word(objectAt + 6);
                int flags = Word(objectAt + 8);
                int state = Word(objectAt + 10);
                uint spec = ULong(objectAt + 12);
                int x = Short(objectAt + 16);
                int y = Short(objectAt + 18);
                int width = Short(objectAt + 20);
                int height = Short(objectAt + 22);

                last = (flags & RscObject.LastObFlag) != 0;
                string? text = null;
                int imageIndex = -1;
                if (type is RscObject.GString or RscObject.GButton or RscObject.GTitle)
                {
                    if (spec > (uint)limit)
                    {
                        throw new InvalidDataException($"a string object of tree {treeIndex} points at offset {spec}, beyond the {limit}-byte resource");
                    }

                    text = ReadCString((int)spec, $"string object of tree {treeIndex}");
                    objectStrings.Add(new RscString((int)spec, text));
                }
                else if (type == RscObject.GImage)
                {
                    for (int candidate = 0; candidate < bitBlocks.Count; candidate++)
                    {
                        if ((uint)bitBlocks[candidate].StructOffset == spec)
                        {
                            imageIndex = candidate;
                            break;
                        }
                    }

                    if (imageIndex < 0)
                    {
                        throw new InvalidDataException($"a G_IMAGE object of tree {treeIndex} points at offset {spec}, which is no BITBLK");
                    }
                }

                objects.Add(new RscObject(next, head, tail, type, flags, state, spec, x, y, width, height, text, imageIndex));
                objectCount++;
                objectAt += ObjectBytes;
                if (objects.Count > header.Objects + 1)
                {
                    throw new InvalidDataException($"tree {treeIndex} runs past the header's {header.Objects} objects without a LASTOB");
                }
            }

            trees.Add(new RscTree(treeIndex, treeOffset, objects.ToImmutable()));
        }

        if (objectCount != header.Objects)
        {
            throw new InvalidDataException($"the trees hold {objectCount} objects where the header says {header.Objects}");
        }

        // ---- the free strings ----------------------------------------------------------------------
        var freeStrings = ImmutableArray.CreateBuilder<RscString>(Math.Max(0, header.FreeStrings));
        for (int index = 0; index < header.FreeStrings; index++)
        {
            int entryAt = header.FreeStringIndexOffset + (index * 4);
            CheckBounds(entryAt, 4, $"free string index {index}");
            int offset = Long(entryAt);
            string text = ReadCString(offset, $"free string {index}");
            freeStrings.Add(new RscString(offset, text));
        }

        return new RscFile(header, trees.MoveToImmutable(), freeStrings.MoveToImmutable(), bitBlocks.MoveToImmutable(), objectStrings.ToImmutable());
    }

    /// <summary>
    /// Write the canonical layout (EmuTOS <c>tools/draft.c</c>'s <c>analyse_resource</c> order):
    /// header, tree index, objects, (no TEDINFO), (no ICONBLK), bitblk structs, free-string index,
    /// free strings, object strings, free-image index, image data. The writer recomputes every
    /// offset and every string/image spec; on a model read from a canonical file the bytes are
    /// identical to the file.
    /// </summary>
    public byte[] Write()
    {
        LayoutResult layout = ComputeLayout();
        _header = layout.Header;
        byte[] bytes = new byte[layout.Header.ResourceSize];
        RscHeader header = layout.Header;

        void PutWord(int offset, int value)
        {
            bytes[offset] = (byte)(value >> 8);
            bytes[offset + 1] = (byte)value;
        }

        void PutLong(int offset, uint value)
        {
            bytes[offset] = (byte)(value >> 24);
            bytes[offset + 1] = (byte)(value >> 16);
            bytes[offset + 2] = (byte)(value >> 8);
            bytes[offset + 3] = (byte)value;
        }

        PutWord(0, header.Version);
        PutWord(2, header.ObjectOffset);
        PutWord(4, header.TedInfoOffset);
        PutWord(6, header.IconBlockOffset);
        PutWord(8, header.BitBlockOffset);
        PutWord(10, header.FreeStringIndexOffset);
        PutWord(12, header.StringOffset);
        PutWord(14, header.ImageDataOffset);
        PutWord(16, header.FreeImageIndexOffset);
        PutWord(18, header.TreeIndexOffset);
        PutWord(20, header.Objects);
        PutWord(22, header.Trees);
        PutWord(24, header.TedInfos);
        PutWord(26, header.Icons);
        PutWord(28, header.BitBlocks);
        PutWord(30, header.FreeStrings);
        PutWord(32, header.FreeImages);
        PutWord(34, header.ResourceSize);

        // tree index, then each tree's objects (the trees are placed one after another)
        int objectAt = header.ObjectOffset;
        for (int treeIndex = 0; treeIndex < Trees.Length; treeIndex++)
        {
            PutLong(header.TreeIndexOffset + (treeIndex * 4), (uint)objectAt);
            objectAt += Trees[treeIndex].Objects.Length * ObjectBytes;
        }

        int stringCursor = header.StringOffset;
        objectAt = header.ObjectOffset;
        for (int treeIndex = 0; treeIndex < Trees.Length; treeIndex++)
        {
            RscTree tree = Trees[treeIndex];
            for (int objectIndex = 0; objectIndex < tree.Objects.Length; objectIndex++)
            {
                RscObject item = tree.Objects[objectIndex];
                uint spec = item.Spec;
                if (item.IsStringType)
                {
                    string text = item.Text ?? throw new InvalidOperationException(
                        $"object {objectIndex} of tree {treeIndex} is a string type with no text");
                    spec = (uint)stringCursor;
                    byte[] textBytes = Encoding.Latin1.GetBytes(text);
                    Buffer.BlockCopy(textBytes, 0, bytes, stringCursor, textBytes.Length);
                    stringCursor += textBytes.Length + 1;
                }
                else if (item.IsImageType)
                {
                    if (item.ImageIndex < 0 || item.ImageIndex >= BitBlocks.Length)
                    {
                        throw new InvalidOperationException(
                            $"object {objectIndex} of tree {treeIndex} names bitmap {item.ImageIndex}, outside the {BitBlocks.Length} bitblk(s)");
                    }

                    spec = (uint)(header.BitBlockOffset + (item.ImageIndex * BitBlockBytes));
                }

                PutWord(objectAt + 0, item.Next);
                PutWord(objectAt + 2, item.Head);
                PutWord(objectAt + 4, item.Tail);
                PutWord(objectAt + 6, item.Type);
                PutWord(objectAt + 8, item.Flags);
                PutWord(objectAt + 10, item.State);
                PutLong(objectAt + 12, spec);
                PutWord(objectAt + 16, item.X);
                PutWord(objectAt + 18, item.Y);
                PutWord(objectAt + 20, item.Width);
                PutWord(objectAt + 22, item.Height);
                objectAt += ObjectBytes;
            }
        }

        // free strings: index table then the NUL-terminated texts
        int freeStringCursor = header.FreeStringIndexOffset + (FreeStrings.Length * 4);
        for (int index = 0; index < FreeStrings.Length; index++)
        {
            PutLong(header.FreeStringIndexOffset + (index * 4), (uint)freeStringCursor);
            byte[] textBytes = Encoding.Latin1.GetBytes(FreeStrings[index].Text);
            Buffer.BlockCopy(textBytes, 0, bytes, freeStringCursor, textBytes.Length);
            freeStringCursor += textBytes.Length + 1;
        }

        // bitblk structs then the image data, at its own offset
        int dataCursor = header.ImageDataOffset;
        for (int index = 0; index < BitBlocks.Length; index++)
        {
            RscBitBlock block = BitBlocks[index];
            int at = header.BitBlockOffset + (index * BitBlockBytes);
            PutLong(at, (uint)dataCursor);
            PutWord(at + 4, block.WidthBytes);
            PutWord(at + 6, block.Height);
            PutWord(at + 8, block.X);
            PutWord(at + 10, block.Y);
            PutWord(at + 12, block.Colour);
            Buffer.BlockCopy(block.Data.ToArray(), 0, bytes, dataCursor, block.Data.Length);
            dataCursor += block.Data.Length;
        }

        return bytes;
    }

    readonly record struct LayoutResult(RscHeader Header);

    LayoutResult ComputeLayout()
    {
        if ((_version & NewFormatFlag) != 0)
        {
            throw new NotSupportedException("the RSC writer emits the old format only (rsh_vrsn 0); NEW_FORMAT_RSC is a reader-side flag here");
        }

        int nobs = 0;
        int objectStringsBytes = 0;
        for (int treeIndex = 0; treeIndex < Trees.Length; treeIndex++)
        {
            RscTree tree = Trees[treeIndex];
            nobs += tree.Objects.Length;
            foreach (RscObject item in tree.Objects)
            {
                if (item.IsStringType)
                {
                    string text = item.Text ?? throw new InvalidOperationException($"object in tree {treeIndex} is a string type with no text");
                    objectStringsBytes += Encoding.Latin1.GetByteCount(text) + 1;
                }
            }
        }

        int freeStringsBytes = 0;
        foreach (RscString text in FreeStrings)
        {
            freeStringsBytes += Encoding.Latin1.GetByteCount(text.Text) + 1;
        }

        int imageDataBytes = 0;
        foreach (RscBitBlock block in BitBlocks)
        {
            imageDataBytes += block.Data.Length;
        }

        if (_tedInfos != 0 || _icons != 0 || _freeImages != 0)
        {
            throw new NotSupportedException(
                $"the RSC writer covers a resource with no TEDINFO, no ICONBLK and no free image: this model has {_tedInfos}, {_icons}, {_freeImages}");
        }

        int treeIndexOffset = HeaderBytes;
        int objectOffset = treeIndexOffset + (Trees.Length * 4);
        int tedInfoOffset = objectOffset + (nobs * ObjectBytes);
        int iconBlockOffset = tedInfoOffset + (_tedInfos * 28);
        int bitBlockOffset = iconBlockOffset + (_icons * 34);
        int freeStringIndexOffset = bitBlockOffset + (BitBlocks.Length * BitBlockBytes);
        int freeTextStart = freeStringIndexOffset + (FreeStrings.Length * 4);
        int stringOffset = freeTextStart + freeStringsBytes;
        int freeImageIndexOffset = (stringOffset + objectStringsBytes + 1) & ~1;
        int imageDataOffset = freeImageIndexOffset + (_freeImages * 4);
        int total = imageDataOffset + imageDataBytes;

        if (total > ushort.MaxValue)
        {
            throw new NotSupportedException($"the old-format RSC's rsh_rssize is a 16-bit word: {total} bytes do not fit");
        }

        var header = new RscHeader(
            Version: 0,
            ObjectOffset: objectOffset,
            TedInfoOffset: tedInfoOffset,
            IconBlockOffset: iconBlockOffset,
            BitBlockOffset: bitBlockOffset,
            FreeStringIndexOffset: freeStringIndexOffset,
            StringOffset: stringOffset,
            ImageDataOffset: imageDataOffset,
            FreeImageIndexOffset: freeImageIndexOffset,
            TreeIndexOffset: treeIndexOffset,
            Objects: nobs,
            Trees: Trees.Length,
            TedInfos: _tedInfos,
            Icons: _icons,
            BitBlocks: BitBlocks.Length,
            FreeStrings: FreeStrings.Length,
            FreeImages: _freeImages,
            ResourceSize: total);
        return new LayoutResult(header);
    }

    static RscHeader EmptyHeader(int version) => new(
        version, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    static ImmutableArray<RscString> CollectObjectStrings(ImmutableArray<RscTree> trees)
    {
        var strings = ImmutableArray.CreateBuilder<RscString>();
        int offset = 0;
        foreach (RscTree tree in trees)
        {
            foreach (RscObject item in tree.Objects)
            {
                if (item.IsStringType)
                {
                    string text = item.Text ?? throw new InvalidOperationException($"a string-type object of tree {tree.Index} has no text");
                    strings.Add(new RscString(offset, text));
                    offset += Encoding.Latin1.GetByteCount(text) + 1;
                }
            }
        }

        return strings.ToImmutable();
    }
}
