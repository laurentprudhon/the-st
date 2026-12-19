namespace TheST.Machine;

/// <summary>RAM at logical 68000 addresses, mapped through the System Control Unit's own MMU decode.</summary>
public interface IMemoryView
{
    /// <summary>The byte at logical <paramref name="address"/> (odd addresses are the low lane).</summary>
    byte Byte(uint address);

    /// <summary>The big-endian word at an even <paramref name="address"/>.</summary>
    ushort Word(uint address);

    /// <summary>The big-endian long at an even <paramref name="address"/>.</summary>
    uint Long(uint address);

    /// <summary>The instant the byte at <paramref name="address"/> was last written, or -1.</summary>
    long SetAt(uint address);

    /// <summary>The byte at <paramref name="address"/> held before its last write.</summary>
    byte Previous(uint address);

    /// <summary>The instant <see cref="Previous"/> was written, or -1 when the cell was never written before.</summary>
    long PreviousSetAt(uint address);
}

/// <summary>The bus grant chain at the instant: the three levels and who is pulling them.</summary>
public interface IBusView
{
    bool Br { get; }
    bool Bg { get; }
    bool Bgack { get; }
    bool ScuRequests { get; }
    bool BlitterRequests { get; }
    bool ScuAcknowledges { get; }
    bool BlitterAcknowledges { get; }
    long Conflicts { get; }
}

/// <summary>The 68000's current bus cycle as the bus wire carries it.</summary>
public readonly record struct CpuBusCycle(uint Address, ushort Control, ushort Data, bool Asserted, bool Faulted)
{
    public bool IsWrite => (Control & 0x0100) != 0;
    public bool IsWord => (Control & 0x0010) != 0;
}

/// <summary>The 68000's register file, pipeline, instruction counter and last bus cycle (live).</summary>
public interface ICpuView
{
    uint D0 { get; }
    uint D1 { get; }
    uint D2 { get; }
    uint D3 { get; }
    uint D4 { get; }
    uint D5 { get; }
    uint D6 { get; }
    uint D7 { get; }

    uint A0 { get; }
    uint A1 { get; }
    uint A2 { get; }
    uint A3 { get; }
    uint A4 { get; }
    uint A5 { get; }
    uint A6 { get; }
    uint A7 { get; }
    uint USP { get; }
    uint SSP { get; }
    uint PC { get; }
    ushort SR { get; }

    /// <summary>The word being executed, the queue head and the word behind it.</summary>
    ushort Ird { get; }
    ushort Ir { get; }
    ushort Irc { get; }
    bool IrcValid { get; }

    /// <summary>Instructions retired.</summary>
    long Instructions { get; }

    /// <summary>True in the STOP state / true when halted on a double fault.</summary>
    bool Stopped { get; }
    bool Halted { get; }

    /// <summary>The most recent bus cycle at or before the chip's clock.</summary>
    CpuBusCycle Cycle { get; }
}

/// <summary>The System Control Unit's raster and latch state (live).</summary>
public interface IScuView
{
    int Line { get; }
    long LineStart { get; }
    int Group { get; }
    bool De { get; }
    bool Blank { get; }
    bool Vbl { get; }
    bool Hbl { get; }
    int ResolvedLevel { get; }
    int MemConfig { get; }
    bool RomAtZero { get; }
}

/// <summary>The Shifter's mode, plane latch, palette latches and pixel clock (live).</summary>
public interface IVideoView
{
    Chips.VideoMode Mode { get; }
    int PlaneLatch { get; }
    Chips.VideoRaster Raster { get; }
    bool Stopped { get; }
    bool Prefetch { get; }
    int PixelOffset { get; }
    int TicksPerPixel { get; }
    long NextPixelTick { get; }
    bool ClockRunning { get; }
    bool De { get; }
    int Line { get; }
    long LineStart { get; }
    int PixelCounter { get; }
    int PixelBit { get; }
    ushort Palette(int index);
}

/// <summary>The MFP's four counters, expiries, lines and interrupt state (live).</summary>
public interface ITimersView
{
    int TimerA { get; }
    int TimerB { get; }
    int TimerC { get; }
    int TimerD { get; }
    long AExpiry { get; }
    long AEdge { get; }
    long BExpiry { get; }
    long CExpiry { get; }
    long DExpiry { get; }
    long ARemainder { get; }
    long CRemainder { get; }
    byte Lines { get; }
    ushort Pending { get; }
    ushort Enabled { get; }
    ushort Masked { get; }
    ushort InService { get; }
    bool Irq { get; }
}

/// <summary>The PSG's register file, envelope, DMA requester and FIFO (live).</summary>
public interface ISoundView
{
    int SelectedRegister { get; }
    byte Psg(int index);
    int TonePeriod(int channel);
    bool ToneHigh(int channel);
    int NoisePeriod { get; }
    bool NoiseHigh { get; }
    int EnvelopePeriod { get; }
    int EnvelopeShape { get; }
    int EnvelopeCount { get; }
    int EnvelopePosition { get; }
    long EnvelopeSteps { get; }
    ushort SampleMode { get; }
    bool Playing { get; }
    bool SoundRequest { get; }
    int FifoOccupancy { get; }
    long NextSample { get; }
    byte LeftLatch { get; }
    byte RightLatch { get; }
    long WordsLatched { get; }
    long SamplesDrained { get; }
    long Underruns { get; }
    bool MicrowireShift { get; }
    ushort MicrowireWord { get; }
    ushort MicrowireMask { get; }
}

/// <summary>The disk DMA controller, the WD1772 and both drives (live).</summary>
public interface IDiskView
{
    ushort Mode { get; }
    int SectorCount { get; }
    int BytesInSector { get; }
    uint DmaAddress { get; }
    bool DmaWrite { get; }
    int SelectedDrive { get; }
    ushort LastWindow { get; }
    bool DmaError { get; }
    IFloppyView Fdc { get; }
    IDriveView Drive0 { get; }
    IDriveView Drive1 { get; }
}

/// <summary>The WD1772's register file, command state and computed status (live).</summary>
public interface IFloppyView
{
    byte CommandRegister { get; }
    int TrackRegister { get; }
    int SectorRegister { get; }
    byte DataRegister { get; }
    ushort Status(long now);
    bool Running { get; }
    bool InterruptRequest { get; }
    bool DriveSelected { get; }
    bool Density { get; }
    bool MotorOn { get; }
    bool Outwards { get; }
    bool Writing { get; }
    bool RawTrackWrite { get; }
    int TransferBytes { get; }
    int TransferDataBytes { get; }
    long Commands { get; }
    long Interrupts { get; }
}

/// <summary>One floppy drive's mechanical state and media (already a snapshot record).</summary>
public interface IDriveView
{
    Chips.DriveSnapshot Snapshot(long now);

    /// <summary>The drive's snapshot, track under the head and media descriptor as one value.</summary>
    Chips.DriveView View(long now);

    /// <summary>The track map of <paramref name="track"/>/<paramref name="side"/> on the mounted medium, or null.</summary>
    Chips.TrackMap? Track(int track, int side);
}

/// <summary>The ACIA's control, receive/transmit state and IRQ level (live).</summary>
public interface IAciaView
{
    byte ControlRegister { get; }
    int Divisor { get; }
    bool Programmed { get; }
    byte Received { get; }
    bool ReceiveFull { get; }
    bool Receiving { get; }
    bool IrqAsserted { get; }
    bool Pending { get; }
    byte PendingByte { get; }
    long PendingAt { get; }
    bool TransmitterEmpty(long instant);
}

/// <summary>The IKBD's matrix, pointer, stick, modes, buffers and the two ACIAs (live).</summary>
public interface IControllersView
{
    bool AbsoluteMode { get; }
    bool KeycodeMode { get; }
    Chips.StickMode Mode { get; }
    int Column { get; }
    ushort Pattern { get; }
    byte InputLines { get; }
    int PressedCells { get; }
    bool CellClosed(int cell);
    int Pending(int axis);
    int Phase(int axis);
    int Accumulator(int axis);
    int Threshold(int axis);
    int YOrigin { get; }
    bool MouseOn { get; }
    int StickLevel { get; }
    bool TriggerLevel { get; }
    int Stick0Level { get; }
    bool Trigger0Level { get; }
    bool BothReporting { get; }
    bool LeftButton { get; }
    bool RightButton { get; }
    byte DirectionLines { get; }
    byte ButtonLines { get; }
    int RingUsed { get; }
    bool ResetWindowOpen { get; }
    long ResetWindowClosesAt { get; }
    int BufferCount { get; }
    int CommandBufferMissing { get; }
    bool InputFull { get; }
    int DrainLeft { get; }
    int DataLeft { get; }
    long MonitorAt { get; }
    long MonitorTicks { get; }
    IAciaView Keyboard { get; }
    IAciaView Midi { get; }
}

/// <summary>The Blitter's register file and the transfer in flight (live).</summary>
public interface IBlitterView
{
    ushort SourceXIncrement { get; }
    ushort SourceYIncrement { get; }
    uint SourceAddress { get; }
    ushort EndMask1 { get; }
    ushort EndMask2 { get; }
    ushort EndMask3 { get; }
    ushort DestXIncrement { get; }
    ushort DestYIncrement { get; }
    uint DestAddress { get; }
    int XCount { get; }
    int YCount { get; }
    byte Hop { get; }
    byte Lop { get; }
    byte Control { get; }
    int LineNumber { get; }
    bool Busy { get; }
    bool Hog { get; }
    bool Smudge { get; }
    bool Paused { get; }
    byte SkewByte { get; }
    bool Fxsr { get; }
    bool Nfsr { get; }
    int Skew { get; }
    bool Armed { get; }
    bool Requesting { get; }
    bool Owning { get; }
    bool WordStarted { get; }
    int Edges { get; }
    ushort BusWord { get; }
    ushort Halftone(int index);
}
