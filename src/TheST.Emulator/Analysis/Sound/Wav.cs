using System.Buffers.Binary;

namespace TheST.Emulator.Analysis.Sound;

/// <summary>
/// One RIFF/WAVE file as this toolchain writes and reads it: PCM (format tag 1), 16-bit signed
/// samples, interleaved channels — the one shape the machine's sound block already speaks
/// (<c>Sound.Block</c> is 16-bit signed stereo interleaved) and every player reads.
/// </summary>
public sealed record WavFile(int SampleRate, int Channels, int BitsPerSample, short[] Samples)
{
    /// <summary>Frames (samples a channel) the file carries.</summary>
    public int SampleFrames => Channels > 0 ? Samples.Length / Channels : 0;
}

/// <summary>
/// The WAV writer and reader (#516, <c>design/analysis-toolchain.md</c> §7.1): the analysis
/// toolchain's audio counterpart of <see cref="Assets.Png"/>. No package: the header is 44 bytes of
/// little-endian RIFF, the payload is the interleaved PCM the resampler produced, and the bytes are
/// a function of the samples alone — no timestamp, no host fact, so two runs of one recording are
/// byte-identical.
/// </summary>
public static class Wav
{
    /// <summary>The canonical 44-byte PCM header: RIFF, fmt (16 bytes) and data.</summary>
    public const int HeaderBytes = 44;

    /// <summary>The one format tag this codec carries: uncompressed PCM.</summary>
    public const int FormatPcm = 1;

    /// <summary>
    /// Write interleaved 16-bit signed samples as a RIFF/WAVE file: <paramref name="channels"/>
    /// interleaved channels at <paramref name="sampleRate"/> Hz. The header's sizes are computed
    /// from the payload, never passed in.
    /// </summary>
    public static byte[] Write(int sampleRate, int channels, ReadOnlySpan<short> samples)
    {
        if (sampleRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate), sampleRate, "a WAV needs a positive sample rate");
        }

        if (channels <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(channels), channels, "a WAV needs at least one channel");
        }

        if ((samples.Length % channels) != 0)
        {
            throw new ArgumentException(
                $"the sample run carries {samples.Length} shorts, not a whole number of {channels}-channel frames",
                nameof(samples));
        }

        int dataBytes = samples.Length * 2;
        byte[] bytes = new byte[HeaderBytes + dataBytes];
        Span<byte> header = bytes.AsSpan(0, HeaderBytes);

        header[0] = (byte)'R';
        header[1] = (byte)'I';
        header[2] = (byte)'F';
        header[3] = (byte)'F';
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..8], (uint)(HeaderBytes - 8 + dataBytes));
        header[8] = (byte)'W';
        header[9] = (byte)'A';
        header[10] = (byte)'V';
        header[11] = (byte)'E';

        header[12] = (byte)'f';
        header[13] = (byte)'m';
        header[14] = (byte)'t';
        header[15] = (byte)' ';
        BinaryPrimitives.WriteUInt32LittleEndian(header[16..20], 16);
        BinaryPrimitives.WriteUInt16LittleEndian(header[20..22], FormatPcm);
        BinaryPrimitives.WriteUInt16LittleEndian(header[22..24], (ushort)channels);
        BinaryPrimitives.WriteUInt32LittleEndian(header[24..28], (uint)sampleRate);
        BinaryPrimitives.WriteUInt32LittleEndian(header[28..32], (uint)(sampleRate * channels * 2));
        BinaryPrimitives.WriteUInt16LittleEndian(header[32..34], (ushort)(channels * 2));
        BinaryPrimitives.WriteUInt16LittleEndian(header[34..36], 16);

        header[36] = (byte)'d';
        header[37] = (byte)'a';
        header[38] = (byte)'t';
        header[39] = (byte)'a';
        BinaryPrimitives.WriteUInt32LittleEndian(header[40..44], (uint)dataBytes);

        Span<byte> payload = bytes.AsSpan(HeaderBytes);
        for (int index = 0; index < samples.Length; index++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(payload[(index * 2)..], samples[index]);
        }

        return bytes;
    }

    /// <summary>
    /// Read a RIFF/WAVE file this codec wrote (or any PCM 16-bit file of the same shape): the
    /// signature, the sizes and the format tag are all checked, and the samples come back as
    /// interleaved shorts.
    /// </summary>
    public static WavFile Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < HeaderBytes)
        {
            throw new InvalidDataException($"a WAV is at least {HeaderBytes} bytes; this file carries {bytes.Length}");
        }

        if (!bytes[0..4].SequenceEqual("RIFF"u8) || !bytes[8..12].SequenceEqual("WAVE"u8))
        {
            throw new InvalidDataException("not a RIFF/WAVE file: the 'RIFF'…'WAVE' signature is absent");
        }

        uint declared = BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..8]);
        if (declared != bytes.Length - 8)
        {
            throw new InvalidDataException(
                $"the RIFF size names {declared} bytes after the header; the file carries {bytes.Length - 8}");
        }

        if (!bytes[12..16].SequenceEqual("fmt "u8) || BinaryPrimitives.ReadUInt32LittleEndian(bytes[16..20]) != 16)
        {
            throw new InvalidDataException("a WAV chunk 'fmt ' of 16 bytes is not where the PCM header expects it");
        }

        int format = BinaryPrimitives.ReadUInt16LittleEndian(bytes[20..22]);
        int channels = BinaryPrimitives.ReadUInt16LittleEndian(bytes[22..24]);
        int rate = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes[24..28]);
        int byteRate = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes[28..32]);
        int blockAlign = BinaryPrimitives.ReadUInt16LittleEndian(bytes[32..34]);
        int bits = BinaryPrimitives.ReadUInt16LittleEndian(bytes[34..36]);

        if (format != FormatPcm || bits != 16)
        {
            throw new InvalidDataException($"this reader wants PCM 16-bit: the file carries format {format}, {bits} bits");
        }

        if (channels <= 0 || rate <= 0 || blockAlign != channels * 2 || byteRate != rate * channels * 2)
        {
            throw new InvalidDataException(
                $"the WAV format is inconsistent: {channels} channel(s), {rate} Hz, blockAlign {blockAlign}, byteRate {byteRate}");
        }

        if (!bytes[36..40].SequenceEqual("data"u8))
        {
            throw new InvalidDataException("a WAV chunk 'data' is not where the PCM header expects it");
        }

        int dataBytes = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes[40..44]);
        if (dataBytes != bytes.Length - HeaderBytes || (dataBytes % blockAlign) != 0)
        {
            throw new InvalidDataException(
                $"the data chunk names {dataBytes} bytes; the file carries {bytes.Length - HeaderBytes}, and a frame is {blockAlign}");
        }

        var samples = new short[dataBytes / 2];
        for (int index = 0; index < samples.Length; index++)
        {
            samples[index] = BinaryPrimitives.ReadInt16LittleEndian(bytes[(HeaderBytes + (index * 2))..]);
        }

        return new WavFile(rate, channels, bits, samples);
    }
}
