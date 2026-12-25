using System.Globalization;

namespace TheST.Emulator.Analysis;

/// <summary>The decoded GEMDOS program: the PRG bytes, the declared output length, the 32-bit words consumed and the header the output carries.</summary>
public sealed record MedwayDepackResult(byte[] Prg, int OutLen, int Words, PrgHeader Header);

/// <summary>
/// The Medway Boys / Zippy packer decoder (#479): a pure function of the packed GEMDOS PRG's file
/// bytes — no machine, no clock, no in-place write.
///
/// <para>The packed file is a GEMDOS PRG (<c>$601A</c>) whose TEXT holds a loader followed by the
/// packed stream. The stream lives at the end of TEXT and is read backwards in big-endian 32-bit
/// words: <c>text_end - 4</c> is <c>outlen</c>, <c>text_end - 8</c> a dead seed word (the loader's
/// <c>d5</c> XOR accumulator, never read again, but occupying its place), <c>text_end - 12</c> the
/// first bit word <c>d0</c>, and every further word is read at <c>a0 -= 4</c>. Bits are consumed LSB
/// first; a refill sets <c>X = 1</c> and rotates the new word right through <c>X</c>
/// (<c>0x80000000 | (w &gt;&gt; 1)</c>) so the first bit taken is <c>w &amp; 1</c> and the sentinel
/// at bit 31 is discarded by the next refill. Multi-bit fields are assembled MSB-first.</para>
///
/// <para>The output is a standard GEMDOS PRG built backwards from <c>a2 = outlen</c>: a literal run
/// writes the byte the field carries (first field byte to the highest address), and a copy step is
/// <c>a2 -= 1; out[a2] = out[a2 + offset]</c> byte by byte (overlap legal, source toward higher,
/// already-written addresses). The loop stops when <c>a2</c> reaches 0.</para>
///
/// <para>Tokens: <c>0 0</c> literal run (3-bit n, n+1 bytes); <c>0 1</c> copy 2 bytes with an 8-bit
/// offset; <c>1 k</c> with k = 0 copy 3 bytes (9-bit offset), k = 1 copy 4 bytes (10-bit offset),
/// k = 2 copy m+1 bytes (8-bit m, 12-bit offset), k = 3 literal run (8-bit v, v+9 bytes).</para>
///
/// <para>A stream that is not the format, is truncated, reads past the start of TEXT, copies from
/// an offset that reaches beyond the written output, would pass <c>outlen</c>, or whose decoded
/// output is not a GEMDOS PRG with sizes fitting the output is refused by name with an
/// <see cref="InvalidDataException"/> — never a silent truncation and never a write past the output.</para>
/// </summary>
public static class MedwayPack
{
    /// <summary>The GEMDOS PRG header's length; the packed file's TEXT starts right after it.</summary>
    public const int HeaderLength = PrgFile.HeaderLength;

    /// <summary>The three words at the end of TEXT: outlen, the dead seed (d5) and seed 0 (d0).</summary>
    public const int EndLayoutLength = 12;

    /// <summary>The decoder's named ceiling on <c>outlen</c> (a declared length, checked before allocation).</summary>
    public const int MaxOutLen = 32 * 1024 * 1024;

    /// <summary>
    /// Decode a packed GEMDOS PRG file into the GEMDOS PRG it holds. The input is only read; the
    /// output is a fresh array, never an in-place write.
    /// </summary>
    public static MedwayDepackResult Depack(byte[] file)
    {
        ArgumentNullException.ThrowIfNull(file);

        if (file.Length < HeaderLength)
        {
            throw new InvalidDataException(
                $"the file is {file.Length} bytes, shorter than the {HeaderLength}-byte GEMDOS PRG header");
        }

        ushort magic = ReadBE16(file, 0);
        if (magic != PrgFile.Magic)
        {
            throw new InvalidDataException(
                $"not a GEMDOS PRG: magic is ${magic.ToString("X4", CultureInfo.InvariantCulture)}, expected $601A");
        }

        uint tlenRaw = ReadBE32(file, 2);
        if (tlenRaw < EndLayoutLength)
        {
            throw new InvalidDataException(
                $"TEXT length {tlenRaw} is too short to carry the end-of-TEXT layout " +
                $"({EndLayoutLength} bytes: outlen and two seed words)");
        }

        if (tlenRaw > int.MaxValue || HeaderLength + (long)tlenRaw > file.Length)
        {
            throw new InvalidDataException(
                $"TEXT length {tlenRaw} does not fit the {file.Length}-byte file");
        }

        int tlen = (int)tlenRaw;
        int textStart = HeaderLength;
        int textEnd = HeaderLength + tlen;
        int cursor = textEnd;
        int words = 0;

        uint ReadWord()
        {
            if (cursor - 4 < textStart)
            {
                throw new InvalidDataException(
                    $"the packed stream runs past the start of TEXT (read at file offset {cursor - 4})");
            }

            cursor -= 4;
            words++;
            return ReadBE32(file, cursor);
        }

        uint outLenRaw = ReadWord();
        if (outLenRaw < HeaderLength)
        {
            throw new InvalidDataException(
                $"output length {outLenRaw} is smaller than the {HeaderLength}-byte GEMDOS PRG header");
        }

        if (outLenRaw > MaxOutLen)
        {
            throw new InvalidDataException(
                $"output length {outLenRaw} exceeds the decoder's {MaxOutLen}-byte limit");
        }

        int outLen = (int)outLenRaw;
        _ = ReadWord();   // the second seed word (d5's XOR accumulator) is dead; it occupies its place at text_end - 8
        uint d0 = ReadWord();

        byte[] output = new byte[outLen];
        int a2 = outLen;

        // The bit machine: LSB-first shifts of d0; a refill sets X=1 and rotates the new word right
        // through it, so the first bit is w & 1 and the sentinel at bit 31 is consumed by the next refill.
        uint Refill()
        {
            uint w = ReadWord();
            d0 = 0x80000000u | (w >> 1);
            return w & 1u;
        }

        int NextBit()
        {
            uint bit = d0 & 1u;
            d0 >>= 1;
            if (d0 == 0)
            {
                bit = Refill();
            }

            return (int)bit;
        }

        int Bits(int count)
        {
            int value = 0;
            for (int i = 0; i < count; i++)
            {
                value = (value << 1) | NextBit();
            }

            return value;
        }

        void Literal(int count)
        {
            if (count > a2)
            {
                throw new InvalidDataException(
                    $"a literal run of {count} bytes would pass the output length {outLen}");
            }

            for (int i = 0; i < count; i++)
            {
                a2--;
                output[a2] = (byte)Bits(8);
            }
        }

        void Copy(int count, int offset)
        {
            if (count > a2)
            {
                throw new InvalidDataException(
                    $"a copy of {count} bytes would pass the output length {outLen}");
            }

            if (offset == 0)
            {
                throw new InvalidDataException(
                    $"copy offset 0 does not reach an already-written byte (output length {outLen})");
            }

            for (int i = 0; i < count; i++)
            {
                a2--;
                int source = a2 + offset;
                if (source >= outLen)
                {
                    throw new InvalidDataException(
                        $"copy offset {offset} reaches beyond the written output (output length {outLen})");
                }

                output[a2] = output[source];
            }
        }

        while (true)
        {
            if (NextBit() != 0)
            {
                int k = Bits(2);
                if (k < 2)
                {
                    int offset = Bits(9 + k);
                    Copy(3 + k, offset);
                }
                else if (k == 3)
                {
                    int v = Bits(8);
                    Literal(v + 9);
                }
                else
                {
                    int m = Bits(8);
                    int offset = Bits(12);
                    Copy(m + 1, offset);
                }
            }
            else if (NextBit() != 0)
            {
                int offset = Bits(8);
                Copy(2, offset);
            }
            else
            {
                int n = Bits(3);
                Literal(n + 1);
            }

            if (a2 <= 0)
            {
                break;
            }
        }

        PrgHeader header = DecodedHeader(output, outLen);
        return new MedwayDepackResult(output, outLen, words, header);
    }

    static PrgHeader DecodedHeader(byte[] output, int outLen)
    {
        ushort magic = ReadBE16(output, 0);
        if (magic != PrgFile.Magic)
        {
            throw new InvalidDataException(
                $"decoded output is not a GEMDOS PRG: magic is ${magic.ToString("X4", CultureInfo.InvariantCulture)}, expected $601A");
        }

        uint tsize = ReadBE32(output, 2);
        uint dsize = ReadBE32(output, 6);
        uint bsize = ReadBE32(output, 10);
        uint ssize = ReadBE32(output, 14);
        if (tsize > int.MaxValue || dsize > int.MaxValue || bsize > int.MaxValue || ssize > int.MaxValue)
        {
            throw new InvalidDataException("decoded header carries a segment size that does not fit a 32-bit reader");
        }

        uint reserved = ReadBE32(output, 18);
        uint flags = ReadBE32(output, 22);
        int absFlag = ReadBE16(output, 26);

        // TEXT + DATA + symbols are in the file; BSS is not. An absflag 0 program carries a
        // relocation stream whose first longword at least must fit (the empty stream is 00000000).
        long needed = HeaderLength + (long)tsize + dsize + ssize + (absFlag == 0 ? 4 : 0);
        if (needed > outLen)
        {
            throw new InvalidDataException(
                $"decoded header sizes need {needed} bytes, more than the {outLen}-byte output");
        }

        return new PrgHeader(magic, (int)tsize, (int)dsize, (int)bsize, (int)ssize, reserved, flags, absFlag);
    }

    static ushort ReadBE16(byte[] bytes, int offset) =>
        (ushort)((bytes[offset] << 8) | bytes[offset + 1]);

    static uint ReadBE32(byte[] bytes, int offset) =>
        ((uint)bytes[offset] << 24) | ((uint)bytes[offset + 1] << 16) |
        ((uint)bytes[offset + 2] << 8) | bytes[offset + 3];
}

/// <summary>The <c>depack</c> verb: <c>depack &lt;file&gt; [--out &lt;prg&gt;]</c>.</summary>
public static partial class Cli
{
    static JsonOut DepackVerb(List<string> arguments)
    {
        RequirePositional(arguments, 1, "depack <file> [--out <prg>]");
        string path = arguments[0];
        string? writePath = null;
        for (int index = 1; index < arguments.Count; index++)
        {
            switch (arguments[index])
            {
                case "--out":
                    writePath = Next(arguments, ref index, "--out");
                    break;
                default:
                    throw new ArgumentException(
                        $"unknown depack option '{arguments[index]}'; depack <file> [--out <prg>]");
            }
        }

        byte[] packed = File.ReadAllBytes(path);
        MedwayDepackResult result = MedwayPack.Depack(packed);
        if (writePath is not null)
        {
            File.WriteAllBytes(writePath, result.Prg);
        }

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "depack").Prop("outlen", result.OutLen)
            .Prop("sha256", AnalysisHash.Sha256Hex(result.Prg)).Prop("words", result.Words);
        json.BeginObject("header");
        json.Prop("magic", result.Header.Magic.ToString("X4", CultureInfo.InvariantCulture))
            .Prop("tlen", result.Header.Tsize).Prop("dlen", result.Header.Dsize)
            .Prop("blen", result.Header.Bsize).Prop("slen", result.Header.Ssize)
            .Prop("flags", result.Header.Flags).Prop("absflag", result.Header.AbsFlag).EndObject();
        json.EndObject();
        return json;
    }
}
