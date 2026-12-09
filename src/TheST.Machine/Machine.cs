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
public sealed class Machine
{
    /// <summary>The tube the host plugged in: the start-up input <see cref="Monitor"/> describes.</summary>
    public Monitor Monitor { get; }

    /// <summary>The chip ids the record stream carries. One driver per wire in the catalogue.</summary>
    public const int CpuId = 10;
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
        Video = new Video(Engine, VideoId, this);
        Timers = new TimersAndEvents(Engine, TimersId, this, SystemControlUnit);

        // The blitter is the third bus master (#164): constructed after Timers because its `INT`
        // leaves on `BINT` to the MFP's `GPIP3`, and after the System Control Unit because its
        // accesses are that chip's decode of the memory it drives. Its coroutine is idle without a
        // `BUSY` write — one subscription, no record, no wake — which is why the boot cannot move.
        Blitter = new Blitter(Engine, BlitterId, Grant, SystemControlUnit, Timers);

        Cpu = new M68000(Engine, CpuId, Grant);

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
    }

    public Engine Engine { get; }
    public Ram Ram { get; }
    public Rom Rom { get; }

    /// <summary>The bus's three nets and their resolvers (ADR 0019 §2): `BR`, `BG`, `BGACK`.</summary>
    public BusGrant Grant { get; }

    public SystemControlUnit SystemControlUnit { get; }
    public Blitter Blitter { get; }
    public Video Video { get; }
    public TimersAndEvents Timers { get; }
    public Sound Sound { get; }
    public Disk Disk { get; }
    public Controllers Controllers { get; }
    public M68000 Cpu { get; }

    /// <summary>Copies the boot image into the ROM store (the provisioning path, ADR 0010).</summary>
    public void LoadRom(ReadOnlySpan<byte> image)
    {
        Span<byte> target = Rom.MachineBytes;
        image[..Math.Min(image.Length, target.Length)].CopyTo(target);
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

    public int SystemControlUnitLineAt(long instant) => SystemControlUnit.LineAt(instant);

    /// <summary>Reads a byte of machine RAM through the host's view — the G6 probes use this.</summary>
    public byte PeekByte(uint address) => Ram.MachineBytes[(int)(address & 0xFFFFF)];

    public uint PeekLong(uint address) =>
        ((uint)PeekByte(address) << 24) |
        ((uint)PeekByte(address + 1) << 16) |
        ((uint)PeekByte(address + 2) << 8) |
        PeekByte(address + 3);

    public int PeekWord(uint address) => (PeekByte(address) << 8) | PeekByte(address + 1);
}
