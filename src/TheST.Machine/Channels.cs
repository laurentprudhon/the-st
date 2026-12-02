namespace TheST.Machine;

/// <summary>
/// The chip-internal register logs ADR 0008 §6 asks for: one per register, counter or flag group, so a
/// frame can be reconstructed from the values that entered the arithmetic. Slot 0 is the single
/// "register" log a simple chip keeps; a real chip declares the ones it needs.
/// </summary>
public static class Channels
{
    /// <summary>A chip's general register-file log.</summary>
    public static readonly Channel Register = new(ChannelKind.Internal, 0, "register");

    public static Channel Slot(int slot, string name) => new(ChannelKind.Internal, (ushort)slot, name);

    /// <summary>
    /// The FDC's command register, as a log (#121). It is the one internal log a chip both drives and
    /// subscribes to: the Disk chip's bus side is inside itself (`FDCS` never leaves it,
    /// `design/crossings.md` §7), so the select that wakes the chip's command timeline cannot be a
    /// wire — writing the command register appends here, and the coroutine's wait is what it wakes.
    /// </summary>
    public static readonly Channel FloppyCommand = new(ChannelKind.Internal, 0x40, "FDC command");

    /// <summary>
    /// The two ACIAs' receive offers (#145): the peer starts a character and the part loads it one
    /// character time later. Each part has its own log, because a shared one would wake the keyboard's
    /// coroutine for a byte the MIDI link offered — a wake with no cause.
    /// </summary>
    public static readonly Channel KeyboardAciaReceive =
        new(ChannelKind.Internal, 0x41, "ACIA IKBD receive");

    public static readonly Channel MidiAciaReceive =
        new(ChannelKind.Internal, 0x42, "ACIA MIDI receive");
}
