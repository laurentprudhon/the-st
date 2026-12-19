using TheST.Machine.Chips;
using TheST.Machine.Cpu;
using TheST.Stores;

namespace TheST.Machine;

/// <summary>
/// The machine as the host sees it: one engine, the nine virtual chips and the two stores. Eight
/// chips are members here — the stores are data, not members with pins (ADR 0014) — plus the
/// Blitter, which since #164 has a register file, an operation loop and a window of its own behind
/// the pads: `$FF8A00–$FF8A3F` still faults until the decode flip (#165).
/// </summary>
public sealed partial class Machine : MachineView
{
    /// <summary>The tube the host plugged in: the start-up input <see cref="Monitor"/> describes.</summary>
    public Monitor Monitor { get; }

    /// <summary>The chip ids the record stream carries. One driver per wire in the catalogue.</summary>
    public const int CpuId = 10;

    /// <summary>
    /// The reset network, the wire's second driver (#239). It sits beside the fixture's 0 in the ids
    /// below 10 that are otherwise free, because "two drivers, one level" (`design/crossings.md` §3's
    /// `RESET` row) needs the second one to have a name the record stream can carry — and that id is
    /// folded into the digest, so it can never be the CPU's.
    /// </summary>
    public const int ResetId = 9;

    public const int ScuId = 11;
    public const int VideoId = 12;
    public const int TimersId = 13;
    public const int SoundId = 14;
    public const int DiskId = 15;
    public const int ControllersId = 16;
    public const int BlitterId = 17;

    /// <summary>
    /// Which tube is plugged in, fixed for the machine's life. A start-up input, not a register
    /// (<see cref="TheST.Machine.Monitor"/>): the host chooses it before the chips launch, and from
    /// there it is one pin level — `MONOMON` — that only the MFP's `GPIP7` gate can see. Defaults to
    /// the colour tube, which is the machine every boot and every pair on this tree was measured on.
    /// </summary>
    public Machine(Monitor monitor = Monitor.Colour)
    {
        Monitor = monitor;

        Engine = new Engine();
        Grant = new BusGrant(Engine, ScuId, BlitterId);
        Ram = new Ram();
        Rom = new Rom();

        SystemControlUnit = new SystemControlUnit(Engine, ScuId, this, Ram, Rom);
        Tube = new Tube(monitor);
        Video = new Video(Engine, VideoId, this);
        Timers = new TimersAndEvents(Engine, TimersId, this, SystemControlUnit);

        // The blitter is the third bus master (#164): constructed after Timers because its `INT`
        // leaves on `BINT` to the MFP's `GPIP3`, and after the System Control Unit because its
        // accesses are that chip's decode of the memory it drives. Its coroutine is idle without a
        // `BUSY` write — one subscription, no record, no wake — which is why the boot cannot move.
        Blitter = new Blitter(Engine, BlitterId, Grant, SystemControlUnit, Timers);

        // The wire's second driver (#239): `/RESET` is a wired-OR with two declared lanes — the CPU's
        // `RESET` instruction and the reset network — and one level. The net is not `_exclusive`: both
        // pulling is normal operation (a guest's `RESET` inside the host's hold), which is exactly what
        // `BR`'s resolver says of two requesters (`BusGrant.cs`'s header).
        ResetNet = new BusGrant.WiredOr(Engine, Wires.Reset, exclusive: false, mask: 0x0001, CpuId, ResetId);

        Cpu = new M68000(Engine, CpuId, Grant, ResetNet);
        ResetNetwork = new ResetNetwork(Engine, ResetId, ResetNet, Cpu);

        // The sound path's one timeline: the PSG (#157) and, since #158, the requester that owns
        // `SREQ`/`SLOAD` and the four-word FIFO. One chip, one coroutine — the design's own rule
        // (`design/sound-path.md` §1): the PSG, the requester, the Microwire controller and the LMC
        // share a timeline, so they share a chip, even though the pins sit on three packages.
        Sound = new Sound(Engine, SoundId, "Sound", SystemControlUnit);

        // The keyboard link, as the board carries it: U201 (the keyboard's ACIA) and U200 (MIDI's),
        // both inside `Chips/Controllers` behind the IKBD's transposed program, the 120-cell matrix
        // and its walk. It is wired here, not in the test path (#149): the part answers the boot's
        // own handshake — `$80 $01` and the `$F1` that follows one character later — and its IRQ
        // leaves on `GPIP4`, which is why the constructor takes the machine's Timers.
        Controllers = new Controllers(Engine, ControllersId, "Controllers", Timers);

        // The disk system is the DMA controller U300 with the WD1772 U301 behind its device window,
        // plus the two drives the board wires to them; the PSG's port A is the board's select lines
        // (`design/disk-path.md` §4). INTRQ leaves the chip as the FDINT record and the MFP's I05
        // waits for #130's acknowledge path (measured: #125's record).
        Disk = new Disk(Engine, DiskId, SystemControlUnit, Sound);

        Engine.Add(Cpu);
        Engine.Add(SystemControlUnit);
        Engine.Add(Video);
        Engine.Add(Timers);
        Engine.Add(Sound);
        Engine.Add(Disk);
        Engine.Add(Controllers);
        Engine.Add(Controllers.Keyboard);   // U201's own coroutine: the character's instant
        Engine.Add(Controllers.Midi);       // U200's, with no peer: it can never transmit or receive
        Engine.Add(Blitter);                // #164: idle until a `BUSY` write — last, so the ties
                                            // among the chips' dates keep the order they had
        Engine.Add(ResetNetwork);           // #239: no coroutine and no date — the host's verb owns the
                                            // hold's timing, so this part is never among the ties

        // #426: the machine is its own debugger view — the ENGINE holds the reference typed as
        // MachineView, and passes it by reference to each BreakCondition.
        Engine.AttachView(this);
    }

    /// <summary>
    /// The machine as the debugger sees it — the live machine typed as the <see cref="MachineView"/>
    /// interface: no copy, no separate object, always in sync.
    /// </summary>
    public MachineView View => this;

    // ---- MachineView: the read-only surface, explicit so the public machine surface stays what it is ----

    long MachineView.Instant => Engine.MachineTime;

    ChipRuns MachineView.Runs => Engine.Runs;

    ICpuView MachineView.Cpu => Cpu;
    IScuView MachineView.Scu => SystemControlUnit;
    IVideoView MachineView.Video => Video;
    ITimersView MachineView.Timers => Timers;
    ISoundView MachineView.Sound => Sound;
    IDiskView MachineView.Disk => Disk;
    IControllersView MachineView.Controllers => Controllers;
    IBlitterView MachineView.Blitter => Blitter;

    IBusView MachineView.Bus => Grant;

    IMemoryView MachineView.Memory => SystemControlUnit;

    ushort MachineView.Wire(Channel channel) => Engine.Log(channel).ValueAt(Engine.MachineTime);

    IWireLog MachineView.Log(Channel channel) => Engine.Log(channel);

    public Engine Engine { get; }
    public Ram Ram { get; }
    public Rom Rom { get; }

    /// <summary>The bus's three nets and their resolvers (ADR 0019 §2): `BR`, `BG`, `BGACK`.</summary>
    public BusGrant Grant { get; }

    /// <summary>`/RESET`'s net (ADR 0007's resolver, #239): two declared drivers — the CPU and the network.</summary>
    public BusGrant.WiredOr ResetNet { get; }

    /// <summary>The host's pull on `/RESET` — the wire's second driver.</summary>
    public ResetNetwork ResetNetwork { get; }

    public SystemControlUnit SystemControlUnit { get; }

    /// <summary>
    /// The simulated tube — the monitor plugged onto the RGB/sync pins, part of the machine's
    /// output (design/beam-raster.md §6): the GSTMCU's beam and the Shifter's pins drive it, and its
    /// committed face is the machine's display output. Started with <see cref="Monitor"/>.
    /// </summary>
    public Tube Tube { get; }

    public Blitter Blitter { get; }
    public Video Video { get; }
    public TimersAndEvents Timers { get; }
    public Sound Sound { get; }
    public Disk Disk { get; }
    public Controllers Controllers { get; }
    public M68000 Cpu { get; }

    /// <summary>
    /// Copies the boot image into the ROM store (the provisioning path, ADR 0010). **The image's first
    /// two longwords are mirrored into the low RAM too** — the oracle's own answer at addresses 0 and 4
    /// (`hatari/src/stMemory.c:251-252`, *Mirror ROM boot vectors*; register M9,
    /// `design/emulator-limitations.md` §5): the reset vector answers the CPU's first two reads whichever
    /// side of the overlay the machine is on. It is what makes a **warm** reset boot (`Reset`, #239): the
    /// pin clears the receivers but does not re-arm the overlay — no source says it does, so no row claims
    /// it — and a machine whose low RAM carried no vectors would re-enter the processor at whatever the
    /// guest left at `$000000`.
    /// </summary>
    public void LoadRom(ReadOnlySpan<byte> image)
    {
        Span<byte> target = Rom.MachineBytes;
        image[..Math.Min(image.Length, target.Length)].CopyTo(target);

        int vectors = Math.Min(8, Math.Min(image.Length, target.Length));
        target[..vectors].CopyTo(Ram.MachineBytes);
    }

    /// <summary>Starts every chip's coroutine. Each runs synchronously to its first suspension.</summary>
    public void Start()
    {
        SystemControlUnit.Launch();
        Video.Launch();
        Timers.Launch();
        Sound.Launch();         // the requester's SREQ level, and the sample clock's first drain
        Disk.Launch();          // launches the WD1772's coroutine behind its device window too
        Controllers.Launch();   // launches both ACIAs' coroutines with its own
        Blitter.Launch();       // the idle subscription; a `BUSY` write is what wakes it
        Cpu.Launch();
    }

    /// <summary>
    /// <para><b>The host's reset</b> — the page's button, and the wire's second driver (#239).
    /// <c>/RESET</c> goes low at the machine's own instant, the machine lives through the hold at its
    /// own instants, and the release is driven at the hold's last tick: two records
    /// <see cref="ResetNetwork.HoldTicks"/> apart (496 ticks, 124 clocks — the same hold the CPU's
    /// <c>RESET</c> instruction gives the line), the first and the second carrying the network's id.</para>
    ///
    /// <para><b>The hold is run, not queued.</b> A release dated into the engine's queue would carry a
    /// value computed now — and the value of this wire at the release is the OR of both lanes at that
    /// instant, which the queue cannot know (a guest executing its own <c>RESET</c> inside the hold
    /// keeps the line low past the host's release). So the verb advances the machine through the hold
    /// itself, and every drive meets the resolver while both lanes are still real.</para>
    ///
    /// <para><b>What it keeps, and what it is not.</b> A warm reset: the RAM, the chips' state the pin
    /// does not reach, and the machine itself all stay — `MachineHost.Restart` (a new machine) is the
    /// cold one. The CPU's own registers are not this verb's either: the pin's rising edge latches the
    /// part's input and the loop enters its reset sequence at its next boundary
    /// (<c>ResetSequenceAsync</c>: <c>SR = $2700</c>, <c>SSP</c>/<c>PC</c> from <c>$000000</c>/<c>$000004</c>).</para>
    /// </summary>
    public void Reset()
    {
        long asserted = Engine.MachineTime;
        long released = asserted + ResetNetwork.HoldTicks;

        ResetNetwork.Assert(asserted);
        Engine.Run(released);                 // the hold, at the machine's instants — never a host ms
        ResetNetwork.Release(released);
    }

    public int SystemControlUnitLineAt(long instant) => SystemControlUnit.LineAt(instant);

    /// <summary>Reads a byte of machine RAM through the host's view — the G6 probes use this.</summary>
    public byte PeekByte(uint address) => Ram.MachineBytes[(int)(address & 0xFFFFF)];

    /// <summary>Writes bytes into machine RAM through the host's view (probes and harnesses).</summary>
    public void PokeBytes(uint address, ReadOnlySpan<byte> bytes) =>
        bytes.CopyTo(Ram.MachineBytes.Slice((int)(address & 0xFFFFF)));

    /// <summary>Fills a run of machine RAM through the host's view.</summary>
    public void FillBytes(uint address, int length, byte fill) =>
        Ram.MachineBytes.Slice((int)(address & 0xFFFFF), length).Fill(fill);

    /// <summary>Reads a run of machine RAM through the host's view.</summary>
    public void PeekBytes(uint address, Span<byte> destination) =>
        Ram.MachineBytes.Slice((int)(address & 0xFFFFF), destination.Length).CopyTo(destination);

    public uint PeekLong(uint address) =>
        ((uint)PeekByte(address) << 24) |
        ((uint)PeekByte(address + 1) << 16) |
        ((uint)PeekByte(address + 2) << 8) |
        PeekByte(address + 3);

    public int PeekWord(uint address) => (PeekByte(address) << 8) | PeekByte(address + 1);
}
