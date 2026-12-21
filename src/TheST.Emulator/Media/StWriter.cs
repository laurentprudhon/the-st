namespace TheST.Emulator.Media;

/// <summary>
/// A <c>.st</c> writer: <see cref="StReader"/>'s inverse. A <c>.st</c> file is nothing but the
/// logical sector dump — track-major, side-minor, 512-byte sectors concatenated with no header, no
/// gaps, no IDs and no geometry of its own (<c>StReader</c>'s own description of the format), so the
/// encoder validates the length against the geometry table <see cref="StReader"/> reads with and
/// writes the bytes verbatim: the boot sector is not a filesystem and is never "fixed".
///
/// <para>
/// The geometry is therefore a consequence of the length, exactly as it is on read: an array whose
/// length matches no <see cref="DiskImageLoader.LookupSize"/> row is refused by name rather than
/// wrapped in a container no reader would accept.
/// </para>
/// </summary>
public static class StWriter
{
    /// <summary>Write the flat logical image as a <c>.st</c> file at <paramref name="path"/>; the path is the host's.</summary>
    public static void Write(ReadOnlySpan<byte> logical, string path) => File.WriteAllBytes(path, Encode(logical));

    /// <summary>The <c>.st</c> container's bytes — the logical image verbatim, after the length check.</summary>
    public static byte[] Encode(ReadOnlySpan<byte> logical)
    {
        if (DiskImageLoader.LookupSize(logical.Length) is not { } row)
        {
            throw new ImageLoadException(
                $"a sector image of {logical.Length:N0} bytes matches no row of the geometry table; " +
                "a .st carries no geometry of its own, so its length must name one");
        }

        if (row.Bytes != logical.Length)
        {
            throw new ImageLoadException(
                $"the geometry table's row for {logical.Length:N0} bytes claims {row.Bytes:N0}");
        }

        return logical.ToArray();
    }
}
