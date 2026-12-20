using System.Collections.Immutable;
using System.Text;

namespace TheST.Emulator.Analysis;

/// <summary>The verdict of reading a file as a GEMDOS program: never "unpacked" for anything else.</summary>
public enum PrgVerdict
{
    Prg,
    NotPrg,
    Short
}

/// <summary>Which segment a DRI symbol's value is relative to (DRI type bits $0100/$0200/$0400).</summary>
public enum PrgSymbolSection
{
    Absolute,
    Text,
    Data,
    Bss
}

/// <summary>The 28-byte big-endian GEMDOS header: magic, five longs, flags (long at 22), absflag (word at 26).</summary>
public sealed record PrgHeader(
    ushort Magic,
    int Tsize,
    int Dsize,
    int Bsize,
    int Ssize,
    uint Reserved,
    uint Flags,
    int AbsFlag);

/// <summary>One 14-byte DRI symbol row: kept raw, with its section derived from the type bits.</summary>
public sealed record PrgSymbol(string Name, ushort Type, uint Value, PrgSymbolSection Section);

/// <summary>A named reading error from the program reader.</summary>
public sealed record PrgError(string Kind, string Detail);

/// <summary>The relocated image and the fixup list that produced it.</summary>
public sealed record PrgRelocatedImage(byte[] Bytes, ImmutableArray<uint> Fixups);

/// <summary>
/// The GEMDOS program reader: the big-endian sibling of <see cref="Volume"/>'s little-endian volume
/// reader. Pure bytes, no machine code: header, TEXT/DATA/SYMBOLS/relocation slices, DRI symbols and
/// the relocation stream whose <c>1</c> byte advances the cursor 254 bytes and fixes up nothing
/// (the study's [143]/[177] rule; treating <c>1</c> as a fixup corrupts a program that ran).
/// </summary>
public sealed class PrgFile
{
    public const int HeaderLength = 28;
    public const ushort Magic = 0x601A;
    public const int SymbolEntryLength = 14;

    readonly byte[] _bytes;

    PrgFile(byte[] bytes)
    {
        _bytes = bytes;
    }

    public PrgVerdict Verdict { get; private init; }
    public ushort ObservedMagic { get; private init; }
    public PrgHeader? Header { get; private init; }
    public byte[] Text { get; private init; } = [];
    public byte[] Data { get; private init; } = [];
    public byte[] SymbolBytes { get; private init; } = [];
    public byte[] RelocationStream { get; private init; } = [];
    public ImmutableArray<PrgSymbol> Symbols { get; private init; } = ImmutableArray<PrgSymbol>.Empty;
    public ImmutableArray<PrgError> Errors { get; private init; } = ImmutableArray<PrgError>.Empty;
    public ImmutableArray<uint> Fixups { get; private init; } = ImmutableArray<uint>.Empty;
    public bool RelocationsAbsent { get; private init; }
    public uint RelocationOffset { get; private init; }
    public uint TextOffset => HeaderLength;
    public uint DataOffset => HeaderLength + (uint)(Header?.Tsize ?? 0);
    public uint SymbolsOffset => DataOffset + (uint)(Header?.Dsize ?? 0);
    public uint RelocationOffsetFromHeader => SymbolsOffset + (uint)(Header?.Ssize ?? 0);
    public int ExecutableLength => (Header?.Tsize ?? 0) + (Header?.Dsize ?? 0);
    public byte[] Bytes => _bytes;

    /// <summary>The entry is the first TEXT byte at <c>loadBase + 28</c>.</summary>
    public uint EntryAddress(uint loadBase) => unchecked(loadBase + HeaderLength);

    public static PrgFile Parse(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        ushort magic = bytes.Length >= 2 ? (ushort)((bytes[0] << 8) | bytes[1]) : (ushort)0;

        if (bytes.Length < HeaderLength)
        {
            return new PrgFile(bytes)
            {
                Verdict = PrgVerdict.Short,
                ObservedMagic = magic,
                Errors = ImmutableArray.Create(new PrgError("Short",
                    $"file is {bytes.Length} bytes, shorter than the 28-byte PRG header"))
            };
        }

        if (magic != Magic)
        {
            return new PrgFile(bytes)
            {
                Verdict = PrgVerdict.NotPrg,
                ObservedMagic = magic,
                RelocationsAbsent = true,
                Errors = ImmutableArray.Create(new PrgError("NotPrg",
                    $"magic is ${magic:X4}, not the GEMDOS program magic $601A (packed or not a program)"))
            };
        }

        var errors = ImmutableArray.CreateBuilder<PrgError>();
        long tsize = ReadLong(bytes, 2);
        long dsize = ReadLong(bytes, 6);
        long bsize = ReadLong(bytes, 10);
        long ssize = ReadLong(bytes, 14);
        uint reserved = (uint)ReadLong(bytes, 18);
        uint flags = (uint)ReadLong(bytes, 22);
        int absFlag = ReadWord(bytes, 26);

        if (tsize > int.MaxValue || dsize > int.MaxValue || bsize > int.MaxValue || ssize > int.MaxValue)
        {
            errors.Add(new PrgError("Header", "a segment size does not fit a 32-bit reader"));
            tsize = Math.Min(tsize, int.MaxValue);
            dsize = Math.Min(dsize, int.MaxValue);
            bsize = Math.Min(bsize, int.MaxValue);
            ssize = Math.Min(ssize, int.MaxValue);
        }

        var header = new PrgHeader(magic, (int)tsize, (int)dsize, (int)bsize, (int)ssize, reserved, flags, absFlag);

        int textStart = HeaderLength;
        int textAvailable = Math.Max(0, Math.Min((int)tsize, bytes.Length - textStart));
        byte[] text = Slice(bytes, textStart, textAvailable);
        int dataStart = textStart + (int)tsize;
        int dataAvailable = Math.Max(0, Math.Min((int)dsize, bytes.Length - dataStart));
        byte[] data = Slice(bytes, dataStart, dataAvailable);
        int symbolsStart = dataStart + (int)dsize;
        int symbolsAvailable = Math.Max(0, Math.Min((int)ssize, bytes.Length - symbolsStart));
        byte[] symbolBytes = Slice(bytes, symbolsStart, symbolsAvailable);
        int relocStart = symbolsStart + (int)ssize;
        byte[] reloc = relocStart <= bytes.Length ? Slice(bytes, relocStart, bytes.Length - relocStart) : [];

        long expected = (long)HeaderLength + tsize + dsize + ssize;
        if (expected > bytes.Length)
        {
            errors.Add(new PrgError("Truncated",
                $"header sizes name {expected} bytes but the file is {bytes.Length}"));
        }

        var symbols = ParseSymbols(symbolBytes, errors);

        var fixups = ImmutableArray<uint>.Empty;
        bool absent = absFlag != 0;
        if (absent)
        {
            // No relocation stream at all: report "none" and no fixups.
        }
        else if (reloc.Length == 0)
        {
            errors.Add(new PrgError("RelocationTruncated", "absflag is 0 but no relocation stream is present"));
        }
        else if (reloc.Length < 4)
        {
            errors.Add(new PrgError("RelocationTruncated",
                $"relocation stream is {reloc.Length} bytes, shorter than the initial 4-byte offset"));
        }
        else
        {
            fixups = ParseRelocations(reloc, header, errors);
        }

        return new PrgFile(bytes)
        {
            Verdict = PrgVerdict.Prg,
            ObservedMagic = magic,
            Header = header,
            Text = text,
            Data = data,
            SymbolBytes = symbolBytes,
            RelocationStream = reloc,
            Symbols = symbols,
            Errors = errors.ToImmutable(),
            Fixups = fixups,
            RelocationsAbsent = absent,
            RelocationOffset = (uint)relocStart
        };
    }

    static ImmutableArray<PrgSymbol> ParseSymbols(byte[] symbolBytes, ImmutableArray<PrgError>.Builder errors)
    {
        if (symbolBytes.Length == 0)
        {
            return ImmutableArray<PrgSymbol>.Empty;
        }

        if (symbolBytes.Length % SymbolEntryLength != 0)
        {
            errors.Add(new PrgError("Symbols",
                $"symbol table is {symbolBytes.Length} bytes, not a multiple of {SymbolEntryLength}"));
        }

        int count = symbolBytes.Length / SymbolEntryLength;
        var symbols = ImmutableArray.CreateBuilder<PrgSymbol>(count);
        for (int index = 0; index < count; index++)
        {
            int at = index * SymbolEntryLength;
            string name = ReadName(symbolBytes.AsSpan(at, 8));
            ushort type = (ushort)((symbolBytes[at + 8] << 8) | symbolBytes[at + 9]);
            uint value = ((uint)symbolBytes[at + 10] << 24) | ((uint)symbolBytes[at + 11] << 16) |
                         ((uint)symbolBytes[at + 12] << 8) | symbolBytes[at + 13];
            PrgSymbolSection section = (type & 0x0400) != 0 ? PrgSymbolSection.Data
                : (type & 0x0200) != 0 ? PrgSymbolSection.Text
                : (type & 0x0100) != 0 ? PrgSymbolSection.Bss
                : PrgSymbolSection.Absolute;
            symbols.Add(new PrgSymbol(name, type, value, section));
        }

        return symbols.ToImmutable();
    }

    static ImmutableArray<uint> ParseRelocations(byte[] stream, PrgHeader header,
                                                 ImmutableArray<PrgError>.Builder errors)
    {
        var fixups = ImmutableArray.CreateBuilder<uint>();
        uint first = ReadU32(stream, 0);
        if (first == 0)
        {
            return ImmutableArray<uint>.Empty;
        }

        // The offsets count from the start of TEXT (GEMDOS's rule): valid from 0 up to TEXT+DATA.
        uint usableEnd = (uint)(header.Tsize + header.Dsize);
        bool RangeOk(uint offset) => offset + 4 <= usableEnd;

        if (!RangeOk(first))
        {
            errors.Add(new PrgError("OutOfRange",
                $"fixup offset ${first:X6} is outside TEXT+DATA ($000000..${usableEnd:X6})"));
            return ImmutableArray<uint>.Empty;
        }

        uint cursor = first;
        fixups.Add(cursor);
        bool terminated = false;

        for (int index = 4; index < stream.Length; index++)
        {
            byte value = stream[index];
            if (value == 0)
            {
                terminated = true;
                break;
            }

            if (value == 1)
            {
                // The 1-byte rule: advance 254 bytes and fix up nothing.
                cursor = unchecked(cursor + 254);
                continue;
            }

            if ((value & 1) != 0)
            {
                errors.Add(new PrgError("Malformed",
                    $"odd relocation byte ${value:X2} at stream offset {index} (only 1 is a skip)"));
                return fixups.ToImmutable();
            }

            cursor = unchecked(cursor + value);
            if (!RangeOk(cursor))
            {
                errors.Add(new PrgError("OutOfRange",
                    $"fixup offset ${cursor:X6} is outside TEXT+DATA ($000000..${usableEnd:X6})"));
                return fixups.ToImmutable();
            }

            fixups.Add(cursor);
        }

        if (!terminated)
        {
            errors.Add(new PrgError("MissingTerminator",
                "the relocation stream ended without a 0 terminator"));
        }

        return fixups.ToImmutable();
    }

    /// <summary>
    /// <para><b>A relocation offset counts from the start of TEXT</b> (GEMDOS's own rule: the loader adds
    /// the TEXT's load address to the longword at <c>text + offset</c>), so the longword sits at
    /// <c>HeaderLength + offset</c> in the file and holds <c>target − textBase</c> before the load.</para>
    ///
    /// <para><paramref name="loadBase"/> is the address of the PRG's first byte (the magic): the TEXT
    /// starts at <c>loadBase + 28</c>, which is <see cref="EntryAddress"/>. The applied value is
    /// <c>stored + textBase</c>, i.e. the address the longword names once the program is loaded.</para>
    /// </summary>
    public PrgRelocatedImage ApplyRelocations(uint loadBase, byte[]? image = null)
    {
        byte[] source = image ?? _bytes;
        byte[] relocated = (byte[])source.Clone();
        uint textBase = unchecked(loadBase + HeaderLength);
        foreach (uint offset in Fixups)
        {
            long at = (long)offset + HeaderLength;
            if (at + 4 > relocated.Length)
            {
                continue;
            }

            int index = (int)at;
            uint value = ((uint)relocated[index] << 24) | ((uint)relocated[index + 1] << 16) |
                         ((uint)relocated[index + 2] << 8) | relocated[index + 3];
            uint moved = unchecked(value + textBase);
            relocated[index] = (byte)(moved >> 24);
            relocated[index + 1] = (byte)(moved >> 16);
            relocated[index + 2] = (byte)(moved >> 8);
            relocated[index + 3] = (byte)moved;
        }

        return new PrgRelocatedImage(relocated, Fixups);
    }

    static string ReadName(ReadOnlySpan<byte> field)
    {
        int length = field.IndexOf((byte)0);
        if (length < 0)
        {
            length = field.Length;
        }

        return Encoding.ASCII.GetString(field[..length]).TrimEnd(' ');
    }

    static byte[] Slice(byte[] source, int offset, int length)
    {
        if (length <= 0 || offset >= source.Length)
        {
            return [];
        }

        int count = Math.Min(length, source.Length - offset);
        var result = new byte[count];
        Array.Copy(source, offset, result, 0, count);
        return result;
    }

    static ushort ReadWord(byte[] bytes, int at) => (ushort)((bytes[at] << 8) | bytes[at + 1]);

    static long ReadLong(byte[] bytes, int at) =>
        ((long)bytes[at] << 24) | ((long)bytes[at + 1] << 16) | ((long)bytes[at + 2] << 8) | bytes[at + 3];

    static uint ReadU32(byte[] bytes, int at) =>
        ((uint)bytes[at] << 24) | ((uint)bytes[at + 1] << 16) | ((uint)bytes[at + 2] << 8) | bytes[at + 3];
}
