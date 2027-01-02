namespace TheST.Machine;

/// <summary>
/// Why the engine resumed a chip (#132's witness): the one fact a chip cannot observe about itself.
///
/// <para>
/// The engine knows the wake, not the reason — <c>WaitFor(deadline, params Channel[])</c> arms on a
/// date and on several wires, and the resume only says that <i>something</i> fired. Deriving the
/// reason from the log afterwards was the alternative, and it is ambiguous whenever two wires share
/// an instant and silent when the wake came from the chip's own date; so the engine records it at
/// dispatch instead, on <see cref="Chip.LastWake"/>, where a check can read it in Debug.
/// </para>
/// </summary>
public enum WakeKind : byte
{
    /// <summary>The instant the chip computed for itself, held in the chip and never queued (#40).</summary>
    Date = 0,

    /// <summary>A record on a wire this chip subscribed to — the catalogue's crossing (ADR 0006).</summary>
    Wire = 1,

    /// <summary>The chip's own <c>await WriteAndWait</c>: the resume behind the firings of its own record.</summary>
    OwnWrite = 2,
}

#if DEBUG
/// <summary>
/// One wake's reason, stamped by the engine when it dispatches the resume and readable at
/// <see cref="Chip.LastWake"/>. A value type of three words, written only by the Debug wake
/// instrument: the assignment lives in a partial method, so a Release build has neither the field
/// write nor the branch (ADR 0008 §6's rule, which is what keeps G8 honest).
/// </summary>
public readonly struct WakeReason
{
    WakeReason(WakeKind kind, Channel channel, long seq)
    {
        Kind = kind;
        Channel = channel;
        Seq = seq;
    }

    public WakeKind Kind { get; }

    /// <summary>The wire that fired, for <see cref="WakeKind.Wire"/> and <see cref="WakeKind.OwnWrite"/>.</summary>
    public Channel Channel { get; }

    /// <summary>The firing record's sequence number — the discriminator a subscription compares against.</summary>
    public long Seq { get; }

    public static WakeReason AtDate => new(WakeKind.Date, default, 0);

    public static WakeReason OnWire(Channel channel, long seq) => new(WakeKind.Wire, channel, seq);

    public static WakeReason OnOwnWrite(Channel channel) => new(WakeKind.OwnWrite, channel, 0);
}
#else
/// <summary>
/// Release build: no wake witness is carried (ADR 0008 §6). The type stays for the public surface
/// with no payload, so the engine never constructs a reason on the hot path and every reader sees
/// the same defaults it saw when the Debug-only assignment was compiled out.
/// </summary>
public readonly struct WakeReason
{
    public WakeKind Kind => WakeKind.Date;

    public Channel Channel => default;

    public long Seq => 0;

    public static WakeReason AtDate => default;

    public static WakeReason OnWire(Channel channel, long seq) => default;

    public static WakeReason OnOwnWrite(Channel channel) => default;
}
#endif

/// <summary>
/// The fold the witness uses for "the whole register file" and "the records this wake appended"
/// (#132): FNV-1a, the same arithmetic the per-instant digest hashes with, so one reader learns one
/// mixing rule. A folded word is a reading, never a source: when a golden's fold moves, the check
/// prints the line and the field, and `--re-bless` prints what changed.
/// </summary>
public static class TraceFold
{
    public const ulong Offset = 14695981039346656037UL;
    public const ulong Prime = 1099511628211UL;

    public static ulong Mix(ulong fold, ulong value)
    {
        fold ^= value;
        return fold * Prime;
    }
}
