using System.Collections.Immutable;
using TheST.Machine;

namespace TheST.Emulator.Analysis.Assets;

/// <summary>
/// One YM2149 register write, as the machine's bus recorded it: the instant of the write's bus
/// cycle, the video frame that instant falls in, the register (0–15) and the byte written.
/// </summary>
public readonly record struct PsgWrite(long Instant, int Frame, byte Register, byte Value);

/// <summary>One video frame's register writes, in the order the bus carried them.</summary>
public sealed record PsgFrame(int Frame, ImmutableArray<PsgWrite> Writes);

/// <summary>
/// The YM2149 register-write capture, cut at the video frame boundaries: frame <c>f</c> opens at
/// <c>f × Ticks.Frame</c> (the machine's own 313-line PAL frame, 641 024 ticks — not the 640 000-tick
/// idealisation), and a write belongs to the frame its own instant falls in.
///
/// <para><b>A register write is the data-port write to a selected register 0–15.</b> A write to the
/// PSG's address port (<c>$FF8800</c> and its mirrors) selects the register; a write to the data
/// port (<c>$FF8802</c> and its mirrors) while a register 0–15 is selected is the write captured
/// here. Writes to the odd byte of either pair, or data-port writes while a select above 15 is
/// selected, are ignored by the chip (<c>TheST.Machine.Chips.Sound.Register</c>) and counted in
/// <see cref="IgnoredWrites"/> instead.</para>
/// </summary>
public sealed class PsgCapture
{
    public PsgCapture(
        ImmutableArray<PsgWrite> writes, int frames, long frameTicks = Ticks.Frame,
        int selectWrites = 0, int ignoredWrites = 0)
    {
        if (frameTicks <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(frameTicks), "a frame is a positive number of ticks");
        }

        Writes = writes;
        Frames = frames;
        FrameTicks = frameTicks;
        SelectWrites = selectWrites;
        IgnoredWrites = ignoredWrites;
    }

    /// <summary>Every captured register write, in bus order.</summary>
    public ImmutableArray<PsgWrite> Writes { get; }

    /// <summary>How many video frames the capture spans.</summary>
    public int Frames { get; }

    /// <summary>One frame's length in machine ticks (the PAL 313-line frame by default).</summary>
    public long FrameTicks { get; }

    /// <summary>Address-port writes that selected a register (including selects above 15).</summary>
    public int SelectWrites { get; }

    /// <summary>PSG writes the chip ignores: the odd byte of a pair, or a data write with no register selected.</summary>
    public int IgnoredWrites { get; }

    /// <summary>The frame an instant falls in: <c>instant / frameTicks</c>, frame 0 opening at tick 0.</summary>
    public static int FrameOf(long instant, long frameTicks = Ticks.Frame)
    {
        if (frameTicks <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(frameTicks), "a frame is a positive number of ticks");
        }

        return instant <= 0 ? 0 : (int)(instant / frameTicks);
    }

    /// <summary>The writes grouped by frame, one <see cref="PsgFrame"/> per frame that carried any.</summary>
    public ImmutableArray<PsgFrame> ByFrame()
    {
        var frames = ImmutableArray.CreateBuilder<PsgFrame>();
        var current = new List<PsgWrite>();
        int open = -1;
        foreach (PsgWrite write in Writes)
        {
            if (write.Frame != open)
            {
                if (open >= 0 && current.Count > 0)
                {
                    frames.Add(new PsgFrame(open, [.. current]));
                }

                current.Clear();
                open = write.Frame;
            }

            current.Add(write);
        }

        if (open >= 0 && current.Count > 0)
        {
            frames.Add(new PsgFrame(open, [.. current]));
        }

        return frames.ToImmutable();
    }

    /// <summary>The register writes of one frame, in order (empty when the frame carried none).</summary>
    public ImmutableArray<PsgWrite> WritesIn(int frame)
    {
        var list = ImmutableArray.CreateBuilder<PsgWrite>();
        foreach (PsgWrite write in Writes)
        {
            if (write.Frame == frame)
            {
                list.Add(write);
            }
        }

        return list.ToImmutable();
    }
}

/// <summary>
/// The PSG write recorder over a live machine: it observes the machine's own bus-wire records (the
/// one record of every write the guest makes — <c>Wires.Bus</c>) at every batch boundary and
/// decodes the PSG page <c>$FF8800–$FF88FF</c> with the chip's own lane rule (a byte cycle carries
/// its byte in the low lane; a word cycle uses the high byte, the PSG's D15–D8 wiring —
/// <c>SystemControlUnit.AccessIo</c>).
///
/// <para><b>Why the bus wire and not <c>Channels.PsgRegisters</c>:</b> until #451 that channel was
/// registered (slot <c>0x4B</c>, the coverage audit's home for the finding) with no writer, and the
/// machine's own comment said PSG register writes were "visible only on the shared bus wire".
/// #451 gave the channel its anchor — one record per accepted data-port write, Value = register
/// bits 11–8 and byte bits 7–0 — but this capture stays on the bus wire, unchanged: its public
/// shape and its frames (cut at the CPU's assertion record's instant) are what #430 landed, and
/// the channel's records equal its writes in register and value (the anchor is stamped with the
/// cycle's answer instant, when the store landed — <c>check-sound</c>'s anchor row). The capture
/// reads the machine's records and does not touch it, so the boot pair and the folds do not move
/// by the reading.</para>
/// </summary>
public sealed class PsgRecorder
{
    readonly Engine _engine;
    readonly MachineView _view;
    readonly List<PsgWrite> _writes = [];

    bool _haveHigh;
    bool _haveLow;
    bool _expectData;
    ushort _addressHigh;
    ushort _addressLow;
    ushort _control;
    ushort _data;
    byte _selected;
    int _selects;
    int _ignored;
    long _scanSeq;

    /// <summary>Arm the recorder over a machine at its current instant.</summary>
    public PsgRecorder(Engine engine, MachineView view)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(view);
        _engine = engine;
        _view = view;
        _scanSeq = NewestSeq(view.Log(Wires.Bus));
    }

    /// <summary>
    /// Advance the machine to <paramref name="endInstant"/>, scanning every bus record on the way;
    /// answers the instant reached. The machine must not be paused by another condition.
    /// </summary>
    public long RunTo(long endInstant)
    {
        if (_engine.Paused)
        {
            throw new InvalidOperationException("the machine is paused — resume it before running the PSG recorder");
        }

        _engine.RunUntil(Observe, endInstant);
        return _engine.MachineTime;
    }

    /// <summary>
    /// The capture so far: <paramref name="frames"/> frames spanned (defaulting to the last write's
    /// frame plus one, or zero when nothing was captured).
    /// </summary>
    public PsgCapture Capture(int? frames = null)
    {
        int covered = frames ?? (_writes.Count == 0 ? 0 : _writes[^1].Frame + 1);
        return new PsgCapture([.. _writes], covered, Ticks.Frame, _selects, _ignored);
    }

    /// <summary>Drop the captured writes and keep watching from the bus's newest record.</summary>
    public void Clear()
    {
        _writes.Clear();
        _selects = 0;
        _ignored = 0;
        _haveHigh = _haveLow = _expectData = false;
        _scanSeq = NewestSeq(_view.Log(Wires.Bus));
    }

    static long NewestSeq(IWireLog log) => log.Count > 0 ? log[log.Count - 1].Seq : long.MinValue;

    bool Observe(long instant, in ChipRuns runs, MachineView view)
    {
        _ = instant;
        _ = runs;

        IWireLog bus = view.Log(Wires.Bus);
        if (bus.Count == 0 || bus[bus.Count - 1].Seq == _scanSeq)
        {
            return false;
        }

        int after = bus.IndexAfter(_scanSeq);
        if (after < 0)
        {
            // The ring wrapped past our cursor between two boundaries — cannot happen while the
            // condition runs at every batch (at most a few records a batch against 256 slots).
            _scanSeq = bus[bus.Count - 1].Seq;
            return false;
        }

        for (int index = after; index < bus.Count; index++)
        {
            Record record = bus[index];
            _scanSeq = record.Seq;
            Parse(record);
        }

        return false;
    }

    void Parse(Record record)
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
                    OnWrite(address, size, record.Instant);
                }

                break;
        }
    }

    void OnWrite(uint address, int size, long instant)
    {
        if (address < 0xFF8800 || address > 0xFF88FF)
        {
            return;
        }

        // The PSG repeats every four bytes: bit 1 picks data (1) or select (0), bit 0 is the void
        // odd byte (Sound.Register ignores a store there and floats $FF on a read).
        int offset = (int)(address & 0xFF);
        if ((offset & 0x01) != 0)
        {
            _ignored++;
            return;
        }

        byte value = size == 0 ? (byte)(_data & 0xFF) : (byte)(_data >> 8);
        if ((offset & 0x02) == 0)
        {
            _selected = value;
            _selects++;
            return;
        }

        if (_selected >= 16)
        {
            _ignored++;
            return;
        }

        _writes.Add(new PsgWrite(instant, PsgCapture.FrameOf(instant, Ticks.Frame), _selected, value));
    }
}
