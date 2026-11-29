namespace TheST.Emulator.Media;

/// <summary>
/// A load the loader refused, with a reason a host can show (<c>design/disk-loader.md</c> §6: "Refuse
/// only what cannot be represented; flag everything else", ruled 2026-11-29 on #67).
///
/// <para>
/// <b>The reason is part of the contract.</b> A refusal is a sentence naming what could not be
/// represented — a wrapper, a size the table cannot place, an RLE run past its track, a declared
/// geometry longer than the file — never a bare "invalid image"; the alternative to each is a
/// medium the model would have had to invent, and the sentence is what tells the user which.
/// Everything representable is flagged instead: bad CRC, RNF, duplicate IDs, non-512 sizes, deleted
/// DAMs, a long track, the extra tracks, unknown bytes, a disagreeing BPB, a mismatched extension
/// and a partial image all load.
/// </para>
/// </summary>
public sealed class ImageLoadException : Exception
{
    public ImageLoadException(string reason)
        : base(reason) => Reason = reason;

    /// <summary>The named reason, as the check prints it and the host shows it.</summary>
    public string Reason { get; }
}
