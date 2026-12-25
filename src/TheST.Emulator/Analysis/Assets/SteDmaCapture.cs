using System.Collections.Immutable;
using TheST.Emulator.View;
using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;
using MachineSound = TheST.Machine.Chips.Sound;

namespace TheST.Emulator.Analysis.Assets;

/// <summary>
/// One programmed-state write the STE DMA sound path received on the shared bus wire: the
/// instant of the write's bus cycle, the sound block it falls in, the canonical register address
/// and the value the register took under the part's own decode.
///
/// <para><b>The register's address is its canonical one.</b> The SNDCS page's three 16-bit
/// registers are named by their even address — <c>$FF8920</c> SAMPMOD, <c>$FF8922</c> the
/// Microwire shift word, <c>$FF8924</c> its mask — and a byte write to either byte of the pair is
/// one write to that register (U401 has no A0: the byte is duplicated on both halves). The System
/// Control Unit's sound channel is the odd byte registers themselves (<c>$FF8901</c> SCNTL,
/// <c>$FF8903/05/07</c> the frame base, <c>$FF890F/11/13</c> the frame top); a word cycle at an
/// even address is that odd register's store, its low byte the value. The value is the one the
/// register took, after the part's masks (SAMPMOD <c>&amp; $83</c>, SCNTL <c>&amp; $03</c>, the
/// base/top high bytes <c>&amp; $3F</c>, the low bytes <c>&amp; $FE</c>). A store the decode ignores
/// (a read-only count register, an even hole, the void bytes of the page's window) is not recorded;
/// a Microwire shift-word write the chip ignores while a transfer runs <i>is</i> recorded — it was
/// a bus write, and the capture's transfer/abort counts say which writes took effect.</para>
/// </summary>
public readonly record struct SteDmaWrite(long Instant, int Block, uint Register, ushort Value);

/// <summary>One <c>SLOAD</c> strobe: the instant, the block, and the word the System Control Unit fetched into the requester's FIFO.</summary>
public readonly record struct SteDmaLoad(long Instant, int Block, ushort Word);

/// <summary>One <c>SREQ</c> level record: <c>true</c> = the requester asks for words (playing and FIFO not full).</summary>
public readonly record struct SteDmaRequest(long Instant, int Block, bool Level);

/// <summary>
/// One Microwire command: the sixteen-bit word written to <c>$FF8922</c>, as the Sound chip's own
/// <see cref="MachineSound.MicrowireLog"/> record carries it (the command in bits 11..1 and the stop
/// bit in bit 0; the LMC latches the last eleven mask-shifted bits). It is the machine's only record
/// of the LMC1992's volume and mixer settings.
/// </summary>
public readonly record struct SteDmaMicrowireCommand(long Instant, int Block, ushort Word);

/// <summary>
/// The STE DMA sound capture, cut at the Sound chip's completed blocks — not at video frames: the
/// block's own stamp (<c>BlockFirstTick</c>, <c>BlockCompletions</c>, <c>BlockCount</c>) is its
/// boundary, and a block is the <see cref="FrameBlock"/> the machine committed (the
/// <c>FrameSnapshotProjection.Of</c> path: 16-bit signed stereo interleaved samples, the raster's
/// own entry count).
///
/// <para><b>The three decisions this capture fixes</b> (<c>design/analysis-toolchain.md</c> §6):</para>
/// <list type="number">
/// <item><description><b>Whose record is the reference.</b> The samples are the Sound chip's committed
/// <see cref="FrameBlock"/> — the machine's own published block, never a second oscillator. The
/// programmed-state writes (<c>$FF8900–$FF8915</c> and <c>$FF8920–$FF8925</c>) are decoded from the
/// shared bus wire, because <c>Channels.AudioFifo</c> (0x4D) is registered with no writer; the
/// <c>SREQ</c>/<c>SLOAD</c> events are the chip's own wires and the Microwire commands its own
/// <see cref="MachineSound.MicrowireLog"/>.</description></item>
/// <item><description><b>The block cut is the completed block.</b> A record's <see cref="SteDmaWrite.Block"/>
/// is the completed block whose own stamp <c>FirstTick</c> opens the span the record's instant falls
/// in — the last captured block stamped at or before the instant (a record in the block still
/// filling when the capture ends carries the last captured block's index). The cut is the machine's
/// stamps, never a video-frame grid of the capture's: on the reset 60 Hz field the blocks turn over
/// at 534 416 ticks where <c>Ticks.Frame</c> is 641 024.</description></item>
/// <item><description><b>The mixer's volume writes belong in the same capture</b>, as
/// <see cref="SteDmaMicrowireCommand"/> records indexed by block: the Microwire command stream is the
/// only record the machine keeps of the LMC1992's volume, selector, faders and tone shelves.</description></item>
/// </list>
/// </summary>
public sealed class SteDmaCapture
{
    public SteDmaCapture(
        ImmutableArray<FrameBlock> blocks,
        ImmutableArray<SteDmaWrite> writes,
        ImmutableArray<SteDmaLoad> loads,
        ImmutableArray<SteDmaRequest> requests,
        ImmutableArray<SteDmaMicrowireCommand> microwire,
        long microwireTransfers,
        long microwireAborts)
    {
        Blocks = blocks;
        Writes = writes;
        Loads = loads;
        Requests = requests;
        MicrowireCommands = microwire;
        MicrowireTransfers = microwireTransfers;
        MicrowireAborts = microwireAborts;
    }

    /// <summary>Every completed block the capture saw, in completion order (block 0 first).</summary>
    public ImmutableArray<FrameBlock> Blocks { get; }

    /// <summary>Every programmed-state write, in bus order.</summary>
    public ImmutableArray<SteDmaWrite> Writes { get; }

    /// <summary>Every <c>SLOAD</c> word, in bus order.</summary>
    public ImmutableArray<SteDmaLoad> Loads { get; }

    /// <summary>Every <c>SREQ</c> level record, in bus order.</summary>
    public ImmutableArray<SteDmaRequest> Requests { get; }

    /// <summary>Every Microwire command word, in start order.</summary>
    public ImmutableArray<SteDmaMicrowireCommand> MicrowireCommands { get; }

    /// <summary>Microwire transfers the Sound chip had started when the capture was taken.</summary>
    public long MicrowireTransfers { get; }

    /// <summary>Mask writes that landed on a running transfer when the capture was taken.</summary>
    public long MicrowireAborts { get; }

    /// <summary>
    /// The block an instant falls in: the completed block whose own <c>FirstTick</c> is the last at
    /// or before the instant (block 0 before the first stamp, the last captured block's index once
    /// past it).
    /// </summary>
    public int BlockOf(long instant) => BlockIndex(Blocks, instant);

    /// <summary>The programmed-state writes of one block, in bus order.</summary>
    public ImmutableArray<SteDmaWrite> WritesIn(int block) => Where(Writes, block, write => write.Block);

    /// <summary>The <c>SLOAD</c> words of one block, in bus order.</summary>
    public ImmutableArray<SteDmaLoad> LoadsIn(int block) => Where(Loads, block, load => load.Block);

    /// <summary>The <c>SREQ</c> records of one block, in bus order.</summary>
    public ImmutableArray<SteDmaRequest> RequestsIn(int block) => Where(Requests, block, request => request.Block);

    /// <summary>The Microwire commands of one block, in start order.</summary>
    public ImmutableArray<SteDmaMicrowireCommand> MicrowireIn(int block) =>
        Where(MicrowireCommands, block, command => command.Block);

    internal static int BlockIndex(ImmutableArray<FrameBlock> blocks, long instant)
    {
        int index = 0;

        for (int block = 0; block < blocks.Length; block++)
        {
            if (instant < blocks[block].FirstTick)
            {
                break;
            }

            index = block;
        }

        return index;
    }

    static ImmutableArray<T> Where<T>(ImmutableArray<T> records, int block, Func<T, int> index)
    {
        var list = ImmutableArray.CreateBuilder<T>();

        foreach (T record in records)
        {
            if (index(record) == block)
            {
                list.Add(record);
            }
        }

        return list.ToImmutable();
    }
}

/// <summary>
/// The STE DMA sound recorder over a live machine, in the <see cref="PsgRecorder"/> shape: it
/// observes the machine's own records at batch boundaries — the shared bus wire's writes on
/// <c>$FF8900–$FF899F</c>, the <c>SREQ</c>/<c>SLOAD</c> wires and the Sound chip's Microwire
/// command log — and copies the committed <see cref="FrameBlock"/> from
/// <see cref="FrameSnapshotProjection.Of"/> each time the chip completes one. It appends no record,
/// arms no wake and moves no fold: it is an observer.
///
/// <para><b>The bus wire's decode is the parts' own.</b> The SNDCS page (<c>$FF8920–$FF8925</c>) is
/// read with <c>Sound.Page</c>'s rule (a byte write duplicates on both halves, a word write is the
/// word), and the System Control Unit's sound channel (<c>$FF8900–$FF8913</c>) with
/// <c>AccessSoundChannel</c>'s (a word at an even address stores its low byte into the odd register
/// beside the hole; the count triple is read only).</para>
///
/// <para><b>A slot collision to expect:</b> <c>Sound.MicrowireLog</c> and
/// <c>Channels.BlitterCommand</c> are both <c>Internal 0x44</c> and <c>Engine.Log</c> keys internal
/// logs by id, so the two share one ring. The recorder reads <see cref="MachineSound.MicrowireLog"/>
/// (never a bare slot number) and keeps only records whose driver is the Sound chip — a blitter
/// control record is not a Microwire command. The re-assignment of one slot is a machine change.</para>
/// </summary>
public sealed class SteDmaRecorder
{
    readonly MachineModel _machine;
    readonly Engine _engine;
    readonly MachineSound _sound;

    readonly List<FrameBlock> _blocks = [];
    readonly List<SteDmaWrite> _writes = [];
    readonly List<SteDmaLoad> _loads = [];
    readonly List<SteDmaRequest> _requests = [];
    readonly List<SteDmaMicrowireCommand> _microwire = [];

    bool _haveHigh;
    bool _haveLow;
    bool _expectData;
    ushort _addressHigh;
    ushort _addressLow;
    ushort _control;
    ushort _data;

    long _busSeq;
    long _loadSeq;
    long _requestSeq;
    long _microwireSeq;
    long _seenCompletions;

    /// <summary>Arm the recorder over a machine at its current instant.</summary>
    public SteDmaRecorder(MachineModel machine)
    {
        ArgumentNullException.ThrowIfNull(machine);
        _machine = machine;
        _engine = machine.Engine;
        _sound = machine.Sound;
        _busSeq = NewestSeq(_engine.Log(Wires.Bus));
        _loadSeq = NewestSeq(_engine.Log(Wires.SoundLoad));
        _requestSeq = NewestSeq(_engine.Log(Wires.SoundRequest));
        _microwireSeq = NewestSeq(_engine.Log(MachineSound.MicrowireLog));
        _seenCompletions = _sound.BlockCompletions;
    }

    /// <summary>
    /// Advance the machine to <paramref name="endInstant"/>, observing every record on the way;
    /// answers the instant reached. The machine must not be paused by another condition.
    /// </summary>
    public long RunTo(long endInstant)
    {
        if (_engine.Paused)
        {
            throw new InvalidOperationException("the machine is paused — resume it before running the STE DMA recorder");
        }

        _engine.RunUntil(Observe, endInstant);
        return _engine.MachineTime;
    }

    /// <summary>The capture so far: the completed blocks, the records indexed by block, and the Microwire counters.</summary>
    public SteDmaCapture Capture()
    {
        ImmutableArray<FrameBlock> blocks = [.. _blocks];
        ImmutableArray<SteDmaWrite> writes =
            [.. _writes.Select(write => write with { Block = SteDmaCapture.BlockIndex(blocks, write.Instant) })];
        ImmutableArray<SteDmaLoad> loads =
            [.. _loads.Select(load => load with { Block = SteDmaCapture.BlockIndex(blocks, load.Instant) })];
        ImmutableArray<SteDmaRequest> requests =
            [.. _requests.Select(request => request with { Block = SteDmaCapture.BlockIndex(blocks, request.Instant) })];
        ImmutableArray<SteDmaMicrowireCommand> microwire =
            [.. _microwire.Select(command => command with { Block = SteDmaCapture.BlockIndex(blocks, command.Instant) })];

        return new SteDmaCapture(
            blocks, writes, loads, requests, microwire, _sound.MicrowireTransfers, _sound.MicrowireAborts);
    }

    /// <summary>Drop the captured records and keep watching from the logs' newest records.</summary>
    public void Clear()
    {
        _blocks.Clear();
        _writes.Clear();
        _loads.Clear();
        _requests.Clear();
        _microwire.Clear();
        _haveHigh = _haveLow = _expectData = false;
        _busSeq = NewestSeq(_engine.Log(Wires.Bus));
        _loadSeq = NewestSeq(_engine.Log(Wires.SoundLoad));
        _requestSeq = NewestSeq(_engine.Log(Wires.SoundRequest));
        _microwireSeq = NewestSeq(_engine.Log(MachineSound.MicrowireLog));
        _seenCompletions = _sound.BlockCompletions;
    }

    static long NewestSeq(IWireLog log) => log.Count > 0 ? log[log.Count - 1].Seq : long.MinValue;

    bool Observe(long instant, in ChipRuns runs, MachineView view)
    {
        _ = instant;
        _ = runs;
        _ = view;

        ScanBus();
        ScanLoads();
        ScanRequests();
        ScanMicrowire();
        CaptureCompletedBlock();
        return false;
    }

    void ScanBus()
    {
        IWireLog bus = _engine.Log(Wires.Bus);

        if (bus.Count == 0 || bus[bus.Count - 1].Seq == _busSeq)
        {
            return;
        }

        int after = bus.IndexAfter(_busSeq);
        if (after < 0)
        {
            // The ring wrapped past our cursor between two boundaries — cannot happen while the
            // condition runs at every batch.
            _busSeq = bus[bus.Count - 1].Seq;
            return;
        }

        for (int index = after; index < bus.Count; index++)
        {
            Record record = bus[index];
            _busSeq = record.Seq;
            ParseBus(record);
        }
    }

    void ScanLoads()
    {
        IWireLog log = _engine.Log(Wires.SoundLoad);

        if (log.Count == 0 || log[log.Count - 1].Seq == _loadSeq)
        {
            return;
        }

        int after = log.IndexAfter(_loadSeq);
        if (after < 0)
        {
            _loadSeq = log[log.Count - 1].Seq;
            return;
        }

        for (int index = after; index < log.Count; index++)
        {
            Record record = log[index];
            _loadSeq = record.Seq;
            _loads.Add(new SteDmaLoad(record.Instant, 0, record.Value));
        }
    }

    void ScanRequests()
    {
        IWireLog log = _engine.Log(Wires.SoundRequest);

        if (log.Count == 0 || log[log.Count - 1].Seq == _requestSeq)
        {
            return;
        }

        int after = log.IndexAfter(_requestSeq);
        if (after < 0)
        {
            _requestSeq = log[log.Count - 1].Seq;
            return;
        }

        for (int index = after; index < log.Count; index++)
        {
            Record record = log[index];
            _requestSeq = record.Seq;
            _requests.Add(new SteDmaRequest(record.Instant, 0, (record.Value & 1) != 0));
        }
    }

    void ScanMicrowire()
    {
        IWireLog log = _engine.Log(MachineSound.MicrowireLog);

        if (log.Count == 0 || log[log.Count - 1].Seq == _microwireSeq)
        {
            return;
        }

        int after = log.IndexAfter(_microwireSeq);
        if (after < 0)
        {
            _microwireSeq = log[log.Count - 1].Seq;
            return;
        }

        for (int index = after; index < log.Count; index++)
        {
            Record record = log[index];
            _microwireSeq = record.Seq;

            // Internal 0x44 is claimed by both Sound.MicrowireLog and Channels.BlitterCommand and
            // Engine.Log keys by id: only the Sound chip's own records are Microwire commands.
            if (record.Driver != _sound.Id)
            {
                continue;
            }

            _microwire.Add(new SteDmaMicrowireCommand(record.Instant, 0, record.Value));
        }
    }

    void CaptureCompletedBlock()
    {
        long completions = _sound.BlockCompletions;

        if (completions == _seenCompletions)
        {
            return;
        }

        FrameSnapshot? snapshot = FrameSnapshotProjection.Of(_machine.Video, _sound, _machine.Tube);
        if (snapshot is null)
        {
            // The picture has not committed yet: try again at the next boundary rather than
            // capturing a block the projection cannot name.
            return;
        }

        _blocks.Add(snapshot.Block);
        _seenCompletions = completions;
    }

    void ParseBus(Record record)
    {
        switch (record.Mask)
        {
            case 0xFF00:
                _addressHigh = record.Value;
                _haveHigh = true;
                break;

            case 0xFFFE:
                _addressLow = record.Value;
                _haveLow = true;
                break;

            case 0x8000:
                break;

            case 0xFFFF:
                if (!_expectData)
                {
                    _control = record.Value;
                    _expectData = true;
                    break;
                }

                _data = record.Value;
                _expectData = false;
                if (!_haveHigh || !_haveLow)
                {
                    break;
                }

                _haveHigh = false;
                _haveLow = false;

                int size = (_control >> 4) & 0x1;
                int lane = _control & 0xF;
                uint address = (((uint)_addressHigh << 16) | _addressLow | (uint)(size == 0 ? (lane & 1) : 0)) & 0x00FFFFFF;
                bool write = (_control & 0x0100) != 0;
                if (write)
                {
                    OnWrite(address, size, _data, record.Instant);
                }

                break;
        }
    }

    void OnWrite(uint address, int size, ushort data, long instant)
    {
        if (address < 0xFF8900 || address > 0xFF899F)
        {
            return;
        }

        if (address <= 0xFF8913)
        {
            OnSoundChannelWrite(address, size, data, instant);
            return;
        }

        if (address is >= 0xFF8920 and <= 0xFF8925)
        {
            OnSoundPageWrite(address, size, data, instant);
        }

        // The rest of the window is void: its stores are ignored by the decode, so nothing is recorded.
    }

    /// <summary>
    /// The System Control Unit's sound channel, with <c>AccessSoundChannel</c>'s rules: a word at an
    /// even address <c>$FF8902–$FF8912</c> is the hole on the high lane and the odd register's byte
    /// on the low lane; <c>$FF8900</c> word and <c>$FF8901</c> byte are SCNTL; the odd bytes
    /// <c>$FF8903–$FF8913</c> are the base and top latches; the count triple ignores every store.
    /// </summary>
    void OnSoundChannelWrite(uint address, int size, ushort data, long instant)
    {
        uint register;

        if (size != 0 && (address & 1) == 0 && address >= 0xFF8902 && address <= 0xFF8912)
        {
            register = address + 1;
        }
        else if (address == 0xFF8901 || (address == 0xFF8900 && size != 0))
        {
            register = 0xFF8901;
        }
        else if (size == 0 && (address & 1) != 0 && address >= 0xFF8903 && address <= 0xFF8913)
        {
            register = address;
        }
        else
        {
            return;   // the even hole at $FF8900 and the other even bytes ignore a store
        }

        int value = data & 0xFF;

        switch (register)
        {
            case 0xFF8901:
                value &= 0x03;          // SCNTL: enable and repeat
                break;
            case 0xFF8903:
            case 0xFF890F:
                value &= 0x3F;          // base/top high: six bits
                break;
            case 0xFF8905:
            case 0xFF8911:
                break;                  // base/top middle: the full byte
            case 0xFF8907:
            case 0xFF8913:
                value &= 0xFE;          // base/top low: bit 0 is the DRAM's
                break;
            default:
                return;                 // the count triple is read only: no store lands
        }

        _writes.Add(new SteDmaWrite(instant, 0, register, (ushort)value));
    }

    /// <summary>
    /// The SNDCS page's three 16-bit registers, with <c>Sound.Page</c>'s rule: a byte write
    /// duplicates its byte on both halves (<c>byte × $0101</c>) because U401 has no A0; a word write
    /// is the word. SAMPMOD keeps its implemented bits (<c>&amp; $83</c>) in the low byte; the
    /// Microwire shift word and mask are recorded whole.
    /// </summary>
    void OnSoundPageWrite(uint address, int size, ushort data, long instant)
    {
        bool isByte = size == 0;
        byte written = (byte)(data & 0xFF);
        ushort word = isByte ? (ushort)(written * 0x0101) : data;
        int index = (int)(address & 0xFF);

        if (index is 0x20 or 0x21)
        {
            _writes.Add(new SteDmaWrite(instant, 0, 0xFF8920, (ushort)((word & 0xFF) & 0x83)));
            return;
        }

        if (index is 0x22 or 0x23)
        {
            _writes.Add(new SteDmaWrite(instant, 0, 0xFF8922, word));
            return;
        }

        if (index is 0x24 or 0x25)
        {
            _writes.Add(new SteDmaWrite(instant, 0, 0xFF8924, word));
        }
    }
}
