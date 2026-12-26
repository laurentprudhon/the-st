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

    /// <summary>
    /// The IKBD's inbound byte (#146): the keyboard ACIA's <c>TXD</c> reaches the processor's <c>RXD</c>
    /// one character later, so the part's <c>Transmit</c> appends here at <c>instant + 40 960</c> and the
    /// chip's coroutine wakes on that date. A bus write cannot wake a chip that awaits a date, so the
    /// command sink is a log the chip both writes and subscribes to (<c>engine-seams.md</c>).
    /// </summary>
    public static readonly Channel KeyboardCommand = new(ChannelKind.Internal, 0x43, "IKBD command");

    /// <summary>
    /// The two ACIAs' TDR writes (#379): a byte waits in TDR until the bit clock's first tick moves it to
    /// the shift register, so each part's coroutine must wake at that bit-clock date — and a bus write
    /// cannot wake a chip that awaits a date (<c>engine-seams.md</c>). Each instance keeps its own log,
    /// because a shared one would wake the keyboard's part for a byte MIDI's part was given.
    /// </summary>
    public static readonly Channel KeyboardAciaTransmit =
        new(ChannelKind.Internal, 0x45, "ACIA IKBD transmit");

    public static readonly Channel MidiAciaTransmit =
        new(ChannelKind.Internal, 0x46, "ACIA MIDI transmit");

    /// <summary>
    /// The Blitter's control write (#164): the one register that starts, pauses and resumes a
    /// transfer. `$FF8A3C` is answered synchronously on the bus cycle's instant — the register file
    /// has to be — so the write itself is the only moment the command arrives, and a coroutine
    /// waiting on a date could never be woken by it (`engine-seams.md`). The chip writes this log
    /// and subscribes to it; every other register takes effect where the loop next reads it.
    /// </summary>
    public static readonly Channel BlitterCommand = new(ChannelKind.Internal, 0x44, "blitter control");

    // ---- the coverage audit's channel homes (#426, design/analysis-toolchain.md §3.2) --------
    // Fields that change and have no history today are findings, not oversights. Each gets a named
    // internal channel here (the next free slots, 0x47+; 0x55 is Sound's `MicrowireLog` in
    // Sound.cs — #528 gave it its own slot, 0x44 being `BlitterCommand`; the next free is 0x56).
    // Registering a channel writes no record, so the boot pair does not move; a writer lands when
    // its ticket takes the finding.

    /// <summary>CPU register file, PC, SR and stack pointers — no anchor exists today.</summary>
    public static readonly Channel CpuRegisters = new(ChannelKind.Internal, 0x47, "CPU registers");

    /// <summary>CPU pipeline cells (IRD/IR/IRC) and the STOP/HALT latches — no anchor exists today.</summary>
    public static readonly Channel CpuPrefetch = new(ChannelKind.Internal, 0x48, "CPU prefetch");

    /// <summary>Shifter pixel clock, pixel counter/bit and next-pixel tick — no anchor exists today.</summary>
    public static readonly Channel VideoPixel = new(ChannelKind.Internal, 0x49, "video pixel");

    /// <summary>MFP Timer D — arithmetic by ADR 0013 §4, so no anchor exists today.</summary>
    public static readonly Channel TimerD = new(ChannelKind.Internal, 0x4A, "timer D");

    /// <summary>
    /// PSG register file writes (#451): one anchor per accepted data-port write — the register
    /// (0–15) in bits 11–8 and the byte the port received in bits 7–0, full mask
    /// (<c>Sound.Register</c>). A select write and the writes the chip ignores (the odd alias, a
    /// data write with no register selected) append nothing.
    /// </summary>
    public static readonly Channel PsgRegisters = new(ChannelKind.Internal, 0x4B, "PSG registers");

    /// <summary>
    /// PSG tone/noise/envelope counters and levels — arithmetic over the register file by ADR 0013
    /// §4, a named exception like <see cref="TimerD"/>: registered, no anchor owed (#451).
    /// </summary>
    public static readonly Channel PsgEnvelope = new(ChannelKind.Internal, 0x4C, "PSG envelope");

    /// <summary>The audio requester's FIFO occupancy and latches — no anchor exists today.</summary>
    public static readonly Channel AudioFifo = new(ChannelKind.Internal, 0x4D, "audio FIFO");

    /// <summary>Blitter operation state in flight (source/dest, masks, word remainder) — no anchor today.</summary>
    public static readonly Channel BlitterOperation = new(ChannelKind.Internal, 0x4E, "blitter operation");

    /// <summary>IKBD host input (matrix cells, pointer counts, stick switches) — no anchor exists today.</summary>
    public static readonly Channel IkbdInput = new(ChannelKind.Internal, 0x4F, "IKBD input");

    /// <summary>FDC transfer progress (transfer bytes/offset/head position) — no anchor exists today.</summary>
    public static readonly Channel FdcTransfer = new(ChannelKind.Internal, 0x50, "FDC transfer");

    /// <summary>Disk DMA burst progress (burst word/length/active) — no anchor exists today.</summary>
    public static readonly Channel DiskDma = new(ChannelKind.Internal, 0x51, "disk DMA");

    /// <summary>IKBD command buffer, output ring and clock cells — no anchor exists today.</summary>
    public static readonly Channel IkbdBuffers = new(ChannelKind.Internal, 0x52, "IKBD buffers");

    /// <summary>SCU register-file writes other than line/refresh (MMU config, sync, timing) — bus wire only today.</summary>
    public static readonly Channel ScuRegisters = new(ChannelKind.Internal, 0x53, "SCU registers");

    /// <summary>The floppy drives' mechanical state (motor, track, side, write gate) — no anchor exists today.</summary>
    public static readonly Channel DriveMotion = new(ChannelKind.Internal, 0x54, "drive state");
}
