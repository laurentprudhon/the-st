using System.Collections.Immutable;
using TheST.Emulator.View;
using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Emulator.Debugger;

/// <summary>
/// One sector read by the FDC: the row of the sector-read ledger (design/analysis-toolchain.md
/// §4.1; ticket #427's second question).
///
/// <para><b>The row shape.</b> <see cref="Instant"/> is the machine time the controller accepted
/// the read command; <see cref="Track"/>, <see cref="Side"/> and <see cref="Sector"/> are the
/// controller's registers and the selected drive's head at that instant; <see cref="DmaAddress"/> is
/// the U300 pointer the loader wrote; <see cref="Pc"/> is the processor's program counter at the
/// command's own boundary — the instruction that drove the FDC. The four fields after them are the
/// row's provenance: the selected drive, the command byte, and whether the command was the
/// multiple-sector form (one row is the command's starting sector; the controller advances its own
/// register through the rest).</para>
/// </summary>
public readonly record struct SectorReadRow(
    long Instant,
    int Track,
    int Side,
    int Sector,
    uint DmaAddress,
    uint Pc,
    int Drive = -1,
    byte Command = 0,
    bool Multiple = false);

/// <summary>One loading phase: a run of consecutive ledger rows the same PC landed in one DMA range.</summary>
public sealed record PhaseRow(
    int Phase,
    uint Pc,
    int Drive,
    uint DmaStart,
    uint DmaEnd,
    ImmutableArray<int> Tracks,
    ImmutableArray<int> Sides,
    ImmutableArray<int> Sectors,
    long FirstInstant,
    long LastInstant,
    int Reads)
{
    /// <summary>The bytes the phase landed: <see cref="DmaEnd"/> − <see cref="DmaStart"/>.</summary>
    public uint Length => DmaEnd >= DmaStart ? DmaEnd - DmaStart : 0;
}

/// <summary>
/// The sector-read ledger and the loading-phase map derived from it: rows grouped by the PC that
/// issued the read and the contiguous DMA destination it landed at (design/analysis-toolchain.md
/// §4.1, the study's §4.3 phase table).
/// </summary>
public sealed record SectorLedger(ImmutableArray<SectorReadRow> Rows)
{
    /// <summary>An empty ledger.</summary>
    public static SectorLedger Empty => new(ImmutableArray<SectorReadRow>.Empty);

    /// <summary>One phase per run of rows with the same PC and drive and a contiguous DMA destination.</summary>
    public ImmutableArray<PhaseRow> Phases
    {
        get
        {
            if (Rows.IsEmpty)
            {
                return ImmutableArray<PhaseRow>.Empty;
            }

            var phases = ImmutableArray.CreateBuilder<PhaseRow>();
            int index = 0;
            int phase = 0;
            while (index < Rows.Length)
            {
                int start = index;
                SectorReadRow first = Rows[index];
                uint dmaStart = first.DmaAddress;
                uint dmaEnd = first.DmaAddress + 512;
                int lastSector = first.Sector;
                var tracks = new List<int> { first.Track };
                var sides = new List<int> { first.Side };
                var sectors = new List<int> { first.Sector };
                long firstInstant = first.Instant;
                long lastInstant = first.Instant;
                int reads = 1;
                index++;

                while (index < Rows.Length)
                {
                    SectorReadRow next = Rows[index];
                    uint nextEnd = next.DmaAddress + 512;
                    bool contiguous = next.DmaAddress >= dmaStart && next.DmaAddress <= dmaEnd + 4096;
                    if (next.Pc != first.Pc || next.Drive != first.Drive || !contiguous)
                    {
                        break;
                    }

                    dmaEnd = Math.Max(dmaEnd, nextEnd);
                    if (!tracks.Contains(next.Track)) tracks.Add(next.Track);
                    if (!sides.Contains(next.Side)) sides.Add(next.Side);
                    if (!sectors.Contains(next.Sector)) sectors.Add(next.Sector);
                    lastInstant = next.Instant;
                    reads++;
                    lastSector = next.Sector;
                    index++;
                }

                _ = lastSector;
                phases.Add(new PhaseRow(
                    Phase: phase,
                    Pc: first.Pc,
                    Drive: first.Drive,
                    DmaStart: dmaStart,
                    DmaEnd: dmaEnd,
                    Tracks: [.. tracks],
                    Sides: [.. sides],
                    Sectors: [.. sectors],
                    FirstInstant: firstInstant,
                    LastInstant: lastInstant,
                    Reads: reads));
                phase++;
            }

            return phases.ToImmutable();
        }
    }
}

/// <summary>The WD1772's live register file and command state, in the debugger's own words.</summary>
public readonly record struct FdcState(
    byte Command,
    int Track,
    int Sector,
    byte Data,
    ushort Status,
    bool Running,
    bool InterruptRequest,
    bool DriveSelected,
    bool Density,
    bool MotorOn,
    bool Outwards,
    bool Writing,
    bool RawTrackWrite,
    int TransferBytes,
    int TransferDataBytes,
    long Commands,
    long Interrupts);

/// <summary>One drive's mechanical state at the queried instant.</summary>
public readonly record struct DriveState(
    bool Present,
    bool WriteProtected,
    bool MotorOn,
    bool Ready,
    int Track,
    int Side,
    bool HeadLoaded,
    int BytePosition,
    int TrackLength,
    int SectorUnderHead,
    double RotationDegrees,
    int Rpm,
    bool WriteGate,
    TheST.Emulator.View.DriveActivity Activity);

/// <summary>The disk system at one instant: the U300, the WD1772 and both drives.</summary>
public readonly record struct DiskState(
    ushort Mode,
    int SectorCount,
    int BytesInSector,
    uint DmaAddress,
    bool DmaWrite,
    int SelectedDrive,
    ushort LastWindow,
    bool DmaError,
    FdcState Fdc,
    DriveState Drive0,
    DriveState Drive1);

/// <summary>
/// The protection facts beside a sector's bytes: the data field as the medium holds it and the
/// flags its block description carries (fuzzy mask, CRC, deleted, splice, synthetic, variable time,
/// write protection). A finding to report, never a thing to circumvent.
/// </summary>
public sealed record SectorFacts(
    int Drive,
    int Track,
    int Side,
    int Sector,
    bool Present,
    ImmutableArray<byte> Bytes,
    TrackBlockFlags Flags,
    bool Deleted,
    bool CrcError,
    bool Fuzzy,
    bool WriteProtected,
    bool HighDensity,
    int TrackLength)
{
    /// <summary>The protecting fact's one-line summary, or <c>none</c>.</summary>
    public string ProtectionSummary
    {
        get
        {
            var facts = new List<string>();
            if (Fuzzy) facts.Add("fuzzy");
            if (CrcError) facts.Add("crc");
            if (Deleted) facts.Add("deleted");
            if (Flags.HasFlag(TrackBlockFlags.WriteSplice)) facts.Add("write-splice");
            if (Flags.HasFlag(TrackBlockFlags.Synthetic)) facts.Add("synthetic");
            if (Flags.HasFlag(TrackBlockFlags.VariableTime)) facts.Add("variable-time");
            if (WriteProtected) facts.Add("write-protected");
            return facts.Count == 0 ? "none" : string.Join(", ", facts);
        }
    }
}

/// <summary>
/// The debugger's disk view (design/analysis-toolchain.md §4.1): the FDC and the drives in the
/// drive's terms, the sector-read ledger with its phase map, and the protection facts beside the
/// bytes. Live state is read through the machine view; the ledger is filled by
/// <see cref="MachineDebugger"/>'s observation loop.
/// </summary>
public sealed class DiskView
{
    readonly MachineView _view;
    readonly SectorReadRow[] _rows = new SectorReadRow[4096];
    int _rowCount;
    SectorLedger _ledger = SectorLedger.Empty;

    /// <summary>Create the view over a machine's live debug interface.</summary>
    public DiskView(MachineView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        _view = view;
    }

    // ---- live state -------------------------------------------------------------------------------

    public uint DmaAddress => _view.Disk.DmaAddress;
    public ushort Mode => _view.Disk.Mode;
    public int SectorCount => _view.Disk.SectorCount;
    public int BytesInSector => _view.Disk.BytesInSector;
    public int SelectedDrive => _view.Disk.SelectedDrive;
    public bool DmaWrite => _view.Disk.DmaWrite;
    public bool DmaError => _view.Disk.DmaError;

    /// <summary>The FDC's live register file and command state.</summary>
    public FdcState Fdc
    {
        get
        {
            IFloppyView fdc = _view.Disk.Fdc;
            long now = _view.Instant;
            return new FdcState(
                Command: fdc.CommandRegister,
                Track: fdc.TrackRegister,
                Sector: fdc.SectorRegister,
                Data: fdc.DataRegister,
                Status: fdc.Status(now),
                Running: fdc.Running,
                InterruptRequest: fdc.InterruptRequest,
                DriveSelected: fdc.DriveSelected,
                Density: fdc.Density,
                MotorOn: fdc.MotorOn,
                Outwards: fdc.Outwards,
                Writing: fdc.Writing,
                RawTrackWrite: fdc.RawTrackWrite,
                TransferBytes: fdc.TransferBytes,
                TransferDataBytes: fdc.TransferDataBytes,
                Commands: fdc.Commands,
                Interrupts: fdc.Interrupts);
        }
    }

    /// <summary>One drive's state (0 = A, 1 = B) at the present instant.</summary>
    public DriveState Drive(int drive)
    {
        IDriveView selected = drive switch
        {
            0 => _view.Disk.Drive0,
            1 => _view.Disk.Drive1,
            _ => throw new ArgumentOutOfRangeException(nameof(drive), drive, "the machine has two drives: 0 and 1")
        };
        DriveSnapshot snapshot = selected.Snapshot(_view.Instant);
        return new DriveState(
            Present: snapshot.Present,
            WriteProtected: snapshot.WriteProtected,
            MotorOn: snapshot.MotorOn,
            Ready: snapshot.Ready,
            Track: snapshot.Track,
            Side: snapshot.Side,
            HeadLoaded: snapshot.HeadLoaded,
            BytePosition: snapshot.BytePosition,
            TrackLength: snapshot.TrackLength,
            SectorUnderHead: snapshot.SectorUnderHead,
            RotationDegrees: snapshot.AngleTurns * 360.0,
            Rpm: snapshot.Rpm,
            WriteGate: snapshot.WriteGate,
            Activity: (TheST.Emulator.View.DriveActivity)snapshot.Activity);
    }

    /// <summary>The whole disk system at the present instant.</summary>
    public DiskState State => new(
        Mode: _view.Disk.Mode,
        SectorCount: _view.Disk.SectorCount,
        BytesInSector: _view.Disk.BytesInSector,
        DmaAddress: _view.Disk.DmaAddress,
        DmaWrite: _view.Disk.DmaWrite,
        SelectedDrive: _view.Disk.SelectedDrive,
        LastWindow: _view.Disk.LastWindow,
        DmaError: _view.Disk.DmaError,
        Fdc: Fdc,
        Drive0: Drive(0),
        Drive1: Drive(1));

    // ---- the ledger and its phases ----------------------------------------------------------------

    /// <summary>The sector-read ledger observed so far by <see cref="MachineDebugger"/>.</summary>
    public SectorLedger Ledger => _ledger;

    /// <summary>The loading-phase map derived from the ledger.</summary>
    public ImmutableArray<PhaseRow> Phases => _ledger.Phases;

    internal void AddRow(SectorReadRow row)
    {
        if (_rowCount == _rows.Length)
        {
            return;
        }

        _rows[_rowCount++] = row;
        _ledger = new SectorLedger(ImmutableArray.Create(_rows, 0, _rowCount));
    }

    internal void ClearLedger()
    {
        _rowCount = 0;
        _ledger = SectorLedger.Empty;
    }

    // ---- protection facts beside the bytes --------------------------------------------------------

    /// <summary>
    /// The sector's data field and the facts its description carries. <paramref name="drive"/> is 0
    /// or 1; a missing media, track or sector answers <see cref="SectorFacts.Present"/> false with the
    /// reason in the flags (none) — never a guessed byte.
    /// </summary>
    public SectorFacts Sector(int drive, int track, int side, int sector)
    {
        IDriveView selected = drive switch
        {
            0 => _view.Disk.Drive0,
            1 => _view.Disk.Drive1,
            _ => throw new ArgumentOutOfRangeException(nameof(drive), drive, "the machine has two drives: 0 and 1")
        };

        TheST.Machine.Chips.DriveView live = selected.View(_view.Instant);
        TheST.Machine.Chips.TrackMap? map = selected.Track(track, side);
        MediaDescriptor media = live.Media;
        bool writeProtected = media.WriteProtected;
        bool highDensity = media.HighDensity;
        if (map is null)
        {
            return new SectorFacts(drive, track, side, sector, false, ImmutableArray<byte>.Empty,
                TrackBlockFlags.None, false, false, false, writeProtected, highDensity, 0);
        }

        foreach (Block block in map.Blocks)
        {
            if (block.Kind != BlockKind.Data || block.Sector != sector || block.Length <= 1)
            {
                continue;
            }

            ReadOnlySpan<byte> payload = map.DataField(sector);
            var flags = (TrackBlockFlags)(int)(block.Flags & (BlockFlags)0x7F);
            return new SectorFacts(
                Drive: drive,
                Track: track,
                Side: side,
                Sector: sector,
                Present: true,
                Bytes: ImmutableArray.Create(payload),
                Flags: flags,
                Deleted: (block.Flags & BlockFlags.Deleted) != 0,
                CrcError: (block.Flags & BlockFlags.CrcError) != 0,
                Fuzzy: (block.Flags & BlockFlags.Fuzzy) != 0,
                WriteProtected: writeProtected,
                HighDensity: highDensity,
                TrackLength: map.Length);
        }

        return new SectorFacts(drive, track, side, sector, false, ImmutableArray<byte>.Empty,
            TrackBlockFlags.None, false, false, false, writeProtected, highDensity, map.Length);
    }
}
