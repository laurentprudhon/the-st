using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace TheST.Emulator.Analysis.Assets;

/// <summary>One SNDH tag: a four-character identifier and its data block.</summary>
public sealed record SndhTag(string Id, byte[] Data);

/// <summary>
/// A wrapped SNDH tune: the three entry offsets relative to the player's own code, the tags, and
/// the player's bytes exactly as the driver was given.
/// </summary>
public sealed record SndhImage(
    int Init,
    int Exit,
    int Play,
    ImmutableArray<SndhTag> Tags,
    byte[] Code,
    int CodeOffset);

/// <summary>
/// The SNDH container (<c>research/st-disk-image-analysis.md</c> §6.3): three <c>bra.w</c> entry
/// branches at offsets 0 (init, subtune number in <c>d0.w</c>), 4 (exit) and 8 (play), the
/// <c>'SNDH'</c> signature at offset 12, then the tags, then the player's own code — all Motorola
/// big-endian.
///
/// <para><b>Tag framing, as implemented here:</b> each tag is its four ASCII bytes, a big-endian
/// 32-bit data length, the data, and one zero pad byte when the length is odd (so the stream stays
/// word-aligned); the block ends with the tag <c>'HDNS'</c> and a zero length. The study fixes the
/// branches and the signature and says "then tags and the player's own code"; the framing is stated
/// here and pinned by the round trip: <see cref="Read"/> of <see cref="Wrap"/> answers the entry
/// offsets, the tags and the driver's bytes unchanged.</para>
/// </summary>
public static class Sndh
{
    /// <summary>The offset the <c>'SNDH'</c> signature sits at.</summary>
    public const int SignatureOffset = 12;

    /// <summary>The offset the first tag sits at.</summary>
    public const int TagsOffset = 16;

    /// <summary>The terminator tag's identifier.</summary>
    public const string Terminator = "HDNS";

    /// <summary>The <c>bra.w</c> opcode's high word (<c>0110 0000 0000 0000</c>).</summary>
    public const ushort BranchWordOpcode = 0x6000;

    /// <summary>
    /// Wrap an unmodified driver in the SNDH header: three <c>bra.w</c> branches to the code
    /// placed after the tags, <c>'SNDH'</c> at 12, the tags, the <c>'HDNS'</c> terminator, then the
    /// driver's bytes. <paramref name="initOffset"/>, <paramref name="exitOffset"/> and
    /// <paramref name="playOffset"/> are offsets inside the driver's own bytes.
    /// </summary>
    public static byte[] Wrap(
        ReadOnlySpan<byte> driver, int initOffset, int exitOffset, int playOffset,
        IEnumerable<SndhTag>? tags = null)
    {
        if (driver.IsEmpty)
        {
            throw new ArgumentException("an SNDH wrap needs a driver", nameof(driver));
        }

        foreach ((string name, int offset) in new[] { ("init", initOffset), ("exit", exitOffset), ("play", playOffset) })
        {
            if (offset < 0 || offset >= driver.Length)
            {
                throw new ArgumentOutOfRangeException(name, $"{name} offset {offset} is outside the {driver.Length}-byte driver");
            }
        }

        var list = tags is null ? ImmutableArray<SndhTag>.Empty : [.. tags];
        int tagsBytes = 0;
        foreach (SndhTag tag in list)
        {
            ValidateTag(tag);
            tagsBytes += 8 + tag.Data.Length + (tag.Data.Length & 1);
        }

        int codeOffset = TagsOffset + tagsBytes + 8;   // the terminator is 'HDNS' + a zero length
        int[] targets = [codeOffset + initOffset, codeOffset + exitOffset, codeOffset + playOffset];

        byte[] image = new byte[codeOffset + driver.Length];
        for (int branch = 0; branch < 3; branch++)
        {
            int branchOffset = branch * 4;
            int displacement = targets[branch] - (branchOffset + 2);
            if (displacement is < short.MinValue or > short.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(driver), "the entry branch's displacement does not fit a bra.w");
            }

            image[branchOffset + 0] = (byte)(BranchWordOpcode >> 8);
            image[branchOffset + 1] = (byte)(BranchWordOpcode & 0xFF);
            image[branchOffset + 2] = (byte)((ushort)displacement >> 8);
            image[branchOffset + 3] = (byte)displacement;
        }

        Encoding.ASCII.GetBytes("SNDH").CopyTo(image, SignatureOffset);

        int at = TagsOffset;
        foreach (SndhTag tag in list)
        {
            Encoding.ASCII.GetBytes(tag.Id).CopyTo(image, at);
            WriteU32(image.AsSpan(at + 4, 4), (uint)tag.Data.Length);
            Buffer.BlockCopy(tag.Data, 0, image, at + 8, tag.Data.Length);
            at += 8 + tag.Data.Length + (tag.Data.Length & 1);
        }

        Encoding.ASCII.GetBytes(Terminator).CopyTo(image, at);
        WriteU32(image.AsSpan(at + 4, 4), 0);
        driver.CopyTo(image.AsSpan(codeOffset));

        return image;
    }

    /// <summary>
    /// Read an SNDH image back: verify the signature, the three <c>bra.w</c> branches and the tag
    /// framing, resolve the branches to driver-relative offsets and answer the driver's bytes.
    /// </summary>
    public static SndhImage Read(ReadOnlySpan<byte> image)
    {
        if (image.Length < TagsOffset + 8)
        {
            throw new InvalidDataException($"an SNDH image carries at least a header and a terminator: {image.Length} bytes");
        }

        if (Encoding.ASCII.GetString(image.Slice(SignatureOffset, 4)) != "SNDH")
        {
            throw new InvalidDataException($"the SNDH signature at offset {SignatureOffset} is absent: '{Encoding.ASCII.GetString(image.Slice(SignatureOffset, 4))}'");
        }

        int[] targets = new int[3];
        for (int branch = 0; branch < 3; branch++)
        {
            int branchOffset = branch * 4;
            ushort opcode = (ushort)((image[branchOffset] << 8) | image[branchOffset + 1]);
            if (opcode != BranchWordOpcode)
            {
                throw new InvalidDataException($"the entry branch at offset {branchOffset} is ${opcode:X4}, not a bra.w (${BranchWordOpcode:X4})");
            }

            short displacement = (short)((image[branchOffset + 2] << 8) | image[branchOffset + 3]);
            targets[branch] = branchOffset + 2 + displacement;
        }

        var tags = ImmutableArray.CreateBuilder<SndhTag>();
        int at = TagsOffset;
        bool terminated = false;
        while (at + 8 <= image.Length)
        {
            string id = Encoding.ASCII.GetString(image.Slice(at, 4));
            uint length = ReadU32(image.Slice(at + 4, 4));
            at += 8;
            if (id == Terminator)
            {
                if (length != 0)
                {
                    throw new InvalidDataException($"the '{Terminator}' terminator carries a length of {length}");
                }

                terminated = true;
                break;
            }

            if (length > (uint)(image.Length - at))
            {
                throw new InvalidDataException($"the tag '{id}' claims {length} bytes beyond the image");
            }

            int dataLength = (int)length;
            byte[] data = image.Slice(at, dataLength).ToArray();
            tags.Add(new SndhTag(id, data));
            at += dataLength + (dataLength & 1);
        }

        if (!terminated)
        {
            throw new InvalidDataException("the SNDH tags have no 'HDNS' terminator");
        }

        int codeOffset = at;
        if (codeOffset >= image.Length)
        {
            throw new InvalidDataException("the SNDH image carries no player code after its tags");
        }

        int[] relative = new int[3];
        for (int branch = 0; branch < 3; branch++)
        {
            relative[branch] = targets[branch] - codeOffset;
            if (relative[branch] < 0 || relative[branch] >= image.Length - codeOffset)
            {
                throw new InvalidDataException($"the entry branch at offset {branch * 4} targets {targets[branch]}, outside the code at {codeOffset}–{image.Length}");
            }
        }

        return new SndhImage(
            Init: relative[0],
            Exit: relative[1],
            Play: relative[2],
            Tags: tags.ToImmutable(),
            Code: image[codeOffset..].ToArray(),
            CodeOffset: codeOffset);
    }

    static void ValidateTag(SndhTag tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        if (tag.Id is null || tag.Id.Length != 4)
        {
            throw new ArgumentException($"an SNDH tag identifier is four characters: '{tag.Id}'");
        }

        foreach (char c in tag.Id)
        {
            if (c is < ' ' or > '~')
            {
                throw new ArgumentException($"an SNDH tag identifier is ASCII: '{tag.Id}'");
            }
        }

        if (tag.Id == Terminator)
        {
            throw new ArgumentException($"'{Terminator}' is the terminator tag, not a payload tag");
        }

        ArgumentNullException.ThrowIfNull(tag.Data);
    }

    static void WriteU32(Span<byte> target, uint value)
    {
        target[0] = (byte)(value >> 24);
        target[1] = (byte)(value >> 16);
        target[2] = (byte)(value >> 8);
        target[3] = (byte)value;
    }

    static uint ReadU32(ReadOnlySpan<byte> source) =>
        ((uint)source[0] << 24) | ((uint)source[1] << 16) | ((uint)source[2] << 8) | source[3];
}
