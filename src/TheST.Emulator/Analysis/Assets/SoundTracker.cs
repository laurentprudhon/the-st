using System.Collections.Immutable;
using System.Globalization;
using TheST.Emulator.Analysis.Disassembly;

namespace TheST.Emulator.Analysis.Assets;

/// <summary>One YM2149 register write the rendered tracker produces (#487): the register and the byte.</summary>
public readonly record struct TrackerRegisterWrite(byte Register, byte Value);

/// <summary>
/// One entry of the engine's 29 × 8-byte channel table (#487): the booking's command (0 music,
/// 1 effect, 2 timer effect), its parameter (the song number, the effect index or the timer lane)
/// and the long stream pointer (used by command 2 only).
/// </summary>
public readonly record struct TrackerChannelEntry(int Index, int Command, int Param, uint StreamPointer);

/// <summary>One decoded tracker command: its kind, the driver-relative offset of its opcode and its operands.</summary>
public enum TrackerCommandKind
{
    /// <summary>A pattern-stream tick count (<c>0x80..0xBD</c>): the value is the byte's low five bits.</summary>
    TickCount,

    /// <summary>A pattern-stream transpose (<c>0xFE</c> + a signed byte).</summary>
    Transpose,

    /// <summary>A pattern-stream note-stream selector (a byte below <c>0x80</c>): the value is its note-offset index.</summary>
    Phrase,

    /// <summary>A pattern-stream scratch write (<c>0xC0..0xC7</c> + a byte): the value is the scratch slot, Second the byte.</summary>
    ScratchWrite,

    /// <summary>The stream's end (<c>0xFF</c>): pattern stream → the channel stops; note stream → back to the pattern stream.</summary>
    End,

    /// <summary>A note (below <c>0x80</c>) with its duration in ticks.</summary>
    Note,

    /// <summary>A raw period (<c>0x7E</c> hi lo) with its duration in ticks.</summary>
    RawPeriod,

    /// <summary>A rest (<c>0x7F</c>) with its duration in ticks.</summary>
    Rest,

    /// <summary>An instrument select in a note stream (<c>0x80..0x88</c>): value is the scratch slot.</summary>
    Instrument,

    /// <summary>A flag nibble (<c>0x89..0xBF</c>): value is the low nibble written to the channel's flag byte.</summary>
    Flags,

    /// <summary>A skipped effect command (<c>0xC0..0xFD</c>): value is the opcode, Second the bytes after it.</summary>
    Effect,
}

/// <summary>One decoded tracker command with the offset of its opcode byte in the driver.</summary>
public sealed record TrackerCommand(TrackerCommandKind Kind, int Offset, int Value, int Second = 0);

/// <summary>One note-stream phrase: the shared blob offset it starts at and its decoded commands up to <c>0xFF</c>.</summary>
public sealed record TrackerPhrase(int Selector, int StreamOffset, ImmutableArray<TrackerCommand> Commands);

/// <summary>One channel of a decoded song: its song-stream bytes and the phrases it selects.</summary>
public sealed record TrackerSongChannel(int Channel, int StreamOffset, ImmutableArray<TrackerCommand> Commands, ImmutableArray<TrackerPhrase> Phrases);

/// <summary>One decoded song: its booking (the channel-table index that starts it) and its three channels.</summary>
public sealed record TrackerSongDecode(int Song, int Booking, ImmutableArray<TrackerSongChannel> Channels);

/// <summary>One song's rendered ticks: the register writes each tick emitted, in bus order.</summary>
public sealed record TrackerSongRender(int Song, int Booking, ImmutableArray<ImmutableArray<TrackerRegisterWrite>> Ticks);

/// <summary>
/// The measured layout of the tracker engine's driver region (#487, `formats.md` §5.5): 8 070 bytes
/// — code with data islands, then the tables — all offsets relative to the driver's first byte
/// (body address <c>0x367FC</c>). The engine's own routines address these cells absolutely or
/// PC-relatively; the code spans below are the four linear-decodable instruction runs.
/// </summary>
public static class TrackerLayout
{
    /// <summary>The engine's contiguous region: code and data, 8 070 bytes.</summary>
    public const int RegionBytes = 8070;

    /// <summary>The original body address of the driver's first byte (the absolute references' base).</summary>
    public const uint OriginalBase = 0x00367FC;

    public const int ChannelTable = 0x2F8;
    public const int ChannelCount = 29;
    public const int ChannelBytes = 8;

    public const int TimerTable = 0x3E0;          // 0x36BDC: 6 × (TACR, TADR)
    public const int TimerStreamPointer = 0x3EC;  // 0x36BE8 long
    public const int Tacr = 0x3F0;                // 0x36BEC
    public const int Tadr = 0x3F1;                // 0x36BED
    public const int EngineMode = 0x3F2;          // 0x36BEE: 0 stopped, 1 music, 2 timer effect, $FF muted
    public const int Toggle = 0x3F3;              // 0x36BEF
    public const int ReplayFlag = 0x3F4;          // 0x36BF0
    public const int Booking = 0x3F5;             // 0x36BF1
    public const int EngineState = 0x486;         // 0x36C82 (byte; the word at +0 is tested)
    public const int ChannelStructs = 0x488;      // 0x36C84: 3 × 0x22
    public const int ChannelStructBytes = 0x22;
    public const int Scratch = 0x4ED;             // 0x36CE9: 24 bytes (3 × 8 scratch slots)
    public const int Mixer = 0x82A;               // 0x37026: the R7 shadow byte
    public const int PsgStructs = 0x82C;          // 0x37028: 3 × 0x1A
    public const int PsgStructBytes = 0x1A;

    public const int NotePeriods = 0xB10;         // 0x3730C: 84 words
    public const int PeriodCount = 84;
    public const int TimerPsgCell = 0xBB8;        // 0x373B4: the timer ISR's stream-pointer cell
    public const int TimerPsgTable = 0xBBC;       // 0x373B8: 3 lanes × 1024 bytes
    public const int TimerPsgLaneBytes = 1024;
    public const int Instruments = 0x17BC;        // 0x37FB8: 9 × 10
    public const int InstrumentCount = 9;
    public const int InstrumentBytes = 10;
    public const int Effects = 0x1816;            // 0x38012: 20 × 13
    public const int EffectCount = 20;
    public const int EffectBytes = 13;
    public const int NoteStreams = 0x191A;        // 0x38116: 1032 bytes
    public const int NoteStreamBytes = 1032;
    public const int SongTable = 0x1D22;          // 0x3851E: 9 × 6 (three word offsets relative to the table)
    public const int SongCount = 9;
    public const int SongGraphBytes = 6;
    public const int SongStreams = 0x1D58;        // 0x38554: 408 bytes
    public const int SongStreamBytes = 408;
    public const int NoteOffsets = 0x1EF0;        // 0x386EC: 51 words into the note streams
    public const int NoteOffsetCount = 51;
    public const int Envelopes = 0x1F56;          // 0x38752: 6 × 8
    public const int EnvelopeCount = 6;
    public const int EnvelopeBytes = 8;

    /// <summary>The engine's four linear-decodable code spans (driver-relative): start and exclusive end.</summary>
    public static readonly ImmutableArray<(int Start, int End)> CodeSpans =
    [
        (0x000, ChannelTable),
        (0x3F6, EngineState),
        (0x506, Mixer),
        (0x87A, NotePeriods),
    ];

    public const int PsgReset = 0x000;
    public const int SoundPlay = 0x0BE;
    public const int SoundTick = 0x1FC;
    public const int SoundTimerInstall = 0x3F6;
    public const int SoundTimerIsr = 0x412;
    public const int SoundLoadTrack = 0x506;
    public const int SoundUpdateChannels = 0x5CA;
    public const int SoundStepChannel = 0x61C;
    public const int SoundTrackCommand = 0x732;
    public const int Sub36F78 = 0x77C;
    public const int SoundApplyChannel = 0x87A;
    public const int PsgMute = 0x918;
    public const int SoundMixUpdate = 0x95E;
    public const int Sub37222 = 0xA26;
    public const int VolAttack = 0xA5E;
    public const int VolDecay = 0xA80;
    public const int VolSustain = 0xAA4;
    public const int VolRelease = 0xAB4;
    public const int Sub372D4 = 0xAD8;
}

/// <summary>
/// The decoded tracker driver: its tables, its songs and their byte-stream opcodes read from the
/// engine's own readers (#487). <see cref="Read"/> validates the shape (length, the code spans'
/// linear decode, the song and note-offset ranges) and refuses anything else by name.
/// </summary>
public sealed class SoundTrackerDriver
{
    readonly byte[] _bytes;

    SoundTrackerDriver(
        byte[] bytes, ImmutableArray<TrackerChannelEntry> channels,
        ImmutableArray<ushort> periods, ImmutableArray<ushort> noteOffsets,
        ImmutableArray<byte> instruments, ImmutableArray<byte> effects, ImmutableArray<byte> envelopes,
        ImmutableArray<int> songBookings)
    {
        _bytes = bytes;
        Channels = channels;
        Periods = periods;
        NoteOffsets = noteOffsets;
        Instruments = instruments;
        Effects = effects;
        Envelopes = envelopes;
        SongBookings = songBookings;
    }

    /// <summary>The driver's bytes, 8 070 long.</summary>
    public ReadOnlyMemory<byte> Bytes => _bytes;

    public ImmutableArray<TrackerChannelEntry> Channels { get; }

    /// <summary>The 84 note periods (0x3730C), big-endian words.</summary>
    public ImmutableArray<ushort> Periods { get; }

    /// <summary>The 51 note-stream offsets (0x386EC), words into the shared note-stream blob.</summary>
    public ImmutableArray<ushort> NoteOffsets { get; }

    /// <summary>The 9 × 10 instrument bytes (0x37FB8).</summary>
    public ImmutableArray<byte> Instruments { get; }

    /// <summary>The 20 × 13 effect bytes (0x38012).</summary>
    public ImmutableArray<byte> Effects { get; }

    /// <summary>The 6 × 8 envelope rows (0x38752).</summary>
    public ImmutableArray<byte> Envelopes { get; }

    /// <summary>Per song 0..8, its music booking (the channel-table index) or -1 when no booking selects it.</summary>
    public ImmutableArray<int> SongBookings { get; }

    /// <summary>Read and validate a tracker driver: 8 070 bytes (or more, the first 8 070 are used).</summary>
    public static SoundTrackerDriver Read(ReadOnlySpan<byte> driver)
    {
        if (driver.Length < TrackerLayout.RegionBytes)
        {
            throw new InvalidDataException($"the tracker driver is {driver.Length} bytes where the engine region is {TrackerLayout.RegionBytes}: {TrackerLayout.RegionBytes - driver.Length} short");
        }

        byte[] bytes = driver[..TrackerLayout.RegionBytes].ToArray();

        var channels = ImmutableArray.CreateBuilder<TrackerChannelEntry>(TrackerLayout.ChannelCount);
        for (int index = 0; index < TrackerLayout.ChannelCount; index++)
        {
            int at = TrackerLayout.ChannelTable + (index * TrackerLayout.ChannelBytes);
            int command = Word(bytes, at);
            int param = Word(bytes, at + 2);
            uint pointer = Long(bytes, at + 4);
            if (command is < 0 or > 2)
            {
                throw new InvalidDataException($"channel-table entry {index} carries command {command}, not 0 (music), 1 (effect) or 2 (timer effect)");
            }

            if (command == 0 && param >= TrackerLayout.SongCount)
            {
                throw new InvalidDataException($"channel-table entry {index} is a music booking whose song number {param} is past the {TrackerLayout.SongCount}-song table");
            }

            channels.Add(new TrackerChannelEntry(index, command, param, pointer));
        }

        // The song table's nine records: three word offsets relative to the table, each inside the
        // song-stream blob (the region between the song table's end and the note-offset table).
        int songMin = TrackerLayout.SongStreams - TrackerLayout.SongTable;
        int songMax = TrackerLayout.NoteOffsets - TrackerLayout.SongTable;
        var songStarts = new int[TrackerLayout.SongCount][];
        var songBookings = ImmutableArray.CreateBuilder<int>(TrackerLayout.SongCount);
        for (int song = 0; song < TrackerLayout.SongCount; song++)
        {
            songStarts[song] = new int[3];
            for (int channel = 0; channel < 3; channel++)
            {
                int at = TrackerLayout.SongTable + (song * TrackerLayout.SongGraphBytes) + (channel * 2);
                int offset = Word(bytes, at);
                if (offset < songMin || offset >= songMax)
                {
                    throw new InvalidDataException($"song {song} channel {channel} points at offset 0x{offset:X4} from the song table, outside the song streams 0x{songMin:X4}–0x{songMax:X4}");
                }

                songStarts[song][channel] = TrackerLayout.SongTable + offset;
            }

            int booking = -1;
            foreach (TrackerChannelEntry entry in channels)
            {
                if (entry.Command == 0 && entry.Param == song)
                {
                    booking = entry.Index;
                }
            }

            songBookings.Add(booking);
        }

        var periods = ImmutableArray.CreateBuilder<ushort>(TrackerLayout.PeriodCount);
        for (int index = 0; index < TrackerLayout.PeriodCount; index++)
        {
            periods.Add((ushort)Word(bytes, TrackerLayout.NotePeriods + (index * 2)));
        }

        var noteOffsets = ImmutableArray.CreateBuilder<ushort>(TrackerLayout.NoteOffsetCount);
        for (int index = 0; index < TrackerLayout.NoteOffsetCount; index++)
        {
            int offset = Word(bytes, TrackerLayout.NoteOffsets + (index * 2));
            if (offset >= TrackerLayout.NoteStreamBytes)
            {
                throw new InvalidDataException($"note offset {index} is 0x{offset:X4}, outside the {TrackerLayout.NoteStreamBytes}-byte note-stream blob");
            }

            noteOffsets.Add((ushort)offset);
        }

        var instruments = ImmutableArray.CreateBuilder<byte>(TrackerLayout.InstrumentCount * TrackerLayout.InstrumentBytes);
        for (int index = 0; index < TrackerLayout.InstrumentCount * TrackerLayout.InstrumentBytes; index++)
        {
            instruments.Add(bytes[TrackerLayout.Instruments + index]);
        }

        var effects = ImmutableArray.CreateBuilder<byte>(TrackerLayout.EffectCount * TrackerLayout.EffectBytes);
        for (int index = 0; index < TrackerLayout.EffectCount * TrackerLayout.EffectBytes; index++)
        {
            effects.Add(bytes[TrackerLayout.Effects + index]);
        }

        var envelopes = ImmutableArray.CreateBuilder<byte>(TrackerLayout.EnvelopeCount * TrackerLayout.EnvelopeBytes);
        for (int index = 0; index < TrackerLayout.EnvelopeCount * TrackerLayout.EnvelopeBytes; index++)
        {
            envelopes.Add(bytes[TrackerLayout.Envelopes + index]);
        }

        ValidateCodeSpans(bytes);

        return new SoundTrackerDriver(
            bytes, channels.MoveToImmutable(), periods.MoveToImmutable(), noteOffsets.MoveToImmutable(),
            instruments.MoveToImmutable(), effects.MoveToImmutable(), envelopes.MoveToImmutable(),
            songBookings.MoveToImmutable());
    }

    /// <summary>Driver-relative offset of song <paramref name="song"/> channel <paramref name="channel"/>'s song stream.</summary>
    public int SongStream(int song, int channel)
    {
        if (song < 0 || song >= TrackerLayout.SongCount)
        {
            throw new ArgumentOutOfRangeException(nameof(song), $"song {song} is outside 0..{TrackerLayout.SongCount - 1}");
        }

        if (channel < 0 || channel >= 3)
        {
            throw new ArgumentOutOfRangeException(nameof(channel), $"channel {channel} is outside 0..2");
        }

        int offset = Word(_bytes, TrackerLayout.SongTable + (song * TrackerLayout.SongGraphBytes) + (channel * 2));
        return TrackerLayout.SongTable + offset;
    }

    /// <summary>
    /// Driver-relative offset of the note stream note-offset <paramref name="selector"/> names: the
    /// word at 0x386EC + selector*2, read without a bound exactly as the engine's reader does — so
    /// selectors 51..54 read the four words that follow the 51-word table (envelope row 0's first
    /// four words, 0x03DE..0x03F6, still inside the 1 032-byte note-stream blob), and a selector
    /// whose word names nothing inside the blob is refused by name.
    /// </summary>
    public int NoteStream(int selector)
    {
        if (selector < 0 || (selector * 2) + 2 > TrackerLayout.RegionBytes)
        {
            throw new InvalidDataException($"note-stream selector {selector} reads past the driver region");
        }

        int offset = Word(_bytes, TrackerLayout.NoteOffsets + (selector * 2));
        if (offset >= TrackerLayout.NoteStreamBytes)
        {
            throw new InvalidDataException($"note-stream selector {selector} names offset 0x{offset:X4}, outside the {TrackerLayout.NoteStreamBytes}-byte note-stream blob");
        }

        return TrackerLayout.NoteStreams + offset;
    }

    /// <summary>
    /// Decode song <paramref name="song"/> (0..8): its booking, each channel's pattern stream
    /// commands from the stream's start to <c>0xFF</c> and the phrases the stream selects, each read
    /// from its note-stream entry point to its <c>0xFF</c>.
    /// </summary>
    public TrackerSongDecode DecodeSong(int song)
    {
        if (song < 0 || song >= TrackerLayout.SongCount)
        {
            throw new ArgumentOutOfRangeException(nameof(song), $"song {song} is outside 0..{TrackerLayout.SongCount - 1}");
        }

        int booking = SongBookings[song];
        if (booking < 0)
        {
            throw new InvalidDataException($"song {song} has no music booking in the channel table");
        }

        var channels = ImmutableArray.CreateBuilder<TrackerSongChannel>(3);
        for (int channel = 0; channel < 3; channel++)
        {
            int streamOffset = SongStream(song, channel);
            ImmutableArray<TrackerCommand> commands = DecodePatternStream(streamOffset);
            var phrases = ImmutableArray.CreateBuilder<TrackerPhrase>();
            var seen = new HashSet<int>();
            foreach (TrackerCommand command in commands)
            {
                if (command.Kind == TrackerCommandKind.Phrase && seen.Add(command.Value))
                {
                    int at = NoteStream(command.Value);
                    phrases.Add(new TrackerPhrase(command.Value, at, DecodeNoteStream(at)));
                }
            }

            channels.Add(new TrackerSongChannel(channel, streamOffset, commands, phrases.ToImmutable()));
        }

        return new TrackerSongDecode(song, booking, channels.MoveToImmutable());
    }

    /// <summary>
    /// Decode a pattern (song) stream: <c>0xFE</c> + transpose, <c>0xFF</c> end, a byte below
    /// <c>0xC0</c> a tick count (low five bits), <c>0xC0..0xC7</c> + byte a scratch write, a byte
    /// below <c>0x80</c> a note-stream selector — the readings of <c>sound_step_channel</c>.
    /// </summary>
    public ImmutableArray<TrackerCommand> DecodePatternStream(int streamOffset)
    {
        var commands = ImmutableArray.CreateBuilder<TrackerCommand>();
        int at = streamOffset;
        int guard = 0;
        while (true)
        {
            if (at < 0 || at >= TrackerLayout.RegionBytes || ++guard > TrackerLayout.RegionBytes)
            {
                throw new InvalidDataException($"the pattern stream at 0x{streamOffset:X} leaves the driver region");
            }

            int opcodeAt = at;
            byte opcode = _bytes[at++];
            if ((opcode & 0x80) == 0)
            {
                try
                {
                    _ = NoteStream(opcode);
                }
                catch (InvalidDataException exception)
                {
                    throw new InvalidDataException($"pattern stream at 0x{opcodeAt:X}: {exception.Message}");
                }

                commands.Add(new TrackerCommand(TrackerCommandKind.Phrase, opcodeAt, opcode));
                continue;
            }

            if (opcode == 0xFE)
            {
                commands.Add(new TrackerCommand(TrackerCommandKind.Transpose, opcodeAt, (sbyte)_bytes[at++]));
                continue;
            }

            if (opcode == 0xFF)
            {
                commands.Add(new TrackerCommand(TrackerCommandKind.End, opcodeAt, 0));
                return commands.ToImmutable();
            }

            if (opcode < 0xC0)
            {
                commands.Add(new TrackerCommand(TrackerCommandKind.TickCount, opcodeAt, opcode & 0x1F));
                continue;
            }

            commands.Add(new TrackerCommand(TrackerCommandKind.ScratchWrite, opcodeAt, opcode & 7, _bytes[at++]));
        }
    }

    /// <summary>
    /// Decode a note stream from <paramref name="streamOffset"/> to its <c>0xFF</c>: a byte below
    /// <c>0x80</c> is a note, a raw period (<c>0x7E</c> hi lo) or a rest (<c>0x7F</c>), each
    /// followed by its duration; <c>0x80..0x88</c> selects a scratch slot's instrument,
    /// <c>0x89..0xBF</c> writes the flag nibble, <c>0xC0..0xFD</c> is a skipped effect command
    /// (<c>0xC2</c> alone, the others with three bytes) — the readings of <c>sound_track_command</c>
    /// and the note parse of <c>sound_step_channel</c>.
    /// </summary>
    public ImmutableArray<TrackerCommand> DecodeNoteStream(int streamOffset)
    {
        var commands = ImmutableArray.CreateBuilder<TrackerCommand>();
        int at = streamOffset;
        int guard = 0;
        while (true)
        {
            if (at < 0 || at >= TrackerLayout.RegionBytes || ++guard > TrackerLayout.RegionBytes)
            {
                throw new InvalidDataException($"the note stream at 0x{streamOffset:X} leaves the driver region without a 0xFF end");
            }

            int opcodeAt = at;
            byte opcode = _bytes[at++];
            if ((opcode & 0x80) == 0)
            {
                if (opcode == 0x7F)
                {
                    commands.Add(new TrackerCommand(TrackerCommandKind.Rest, opcodeAt, 0, _bytes[at++]));
                    continue;
                }

                if (opcode == 0x7E)
                {
                    int hi = _bytes[at++];
                    int lo = _bytes[at++];
                    commands.Add(new TrackerCommand(TrackerCommandKind.RawPeriod, opcodeAt, (hi << 8) | lo, _bytes[at++]));
                    continue;
                }

                commands.Add(new TrackerCommand(TrackerCommandKind.Note, opcodeAt, opcode, _bytes[at++]));
                continue;
            }

            if (opcode <= 0x88)
            {
                commands.Add(new TrackerCommand(TrackerCommandKind.Instrument, opcodeAt, opcode & 7));
                continue;
            }

            if (opcode <= 0xBF)
            {
                commands.Add(new TrackerCommand(TrackerCommandKind.Flags, opcodeAt, opcode & 0x0F));
                continue;
            }

            if (opcode == 0xFF)
            {
                commands.Add(new TrackerCommand(TrackerCommandKind.End, opcodeAt, 0));
                return commands.ToImmutable();
            }

            int skip = opcode == 0xC2 ? 0 : 3;
            commands.Add(new TrackerCommand(TrackerCommandKind.Effect, opcodeAt, opcode, skip));
            at += skip;
        }
    }

    /// <summary>
    /// The four code spans must linear-decode to their exact ends with the engine's own decoder —
    /// the proof that a span has no data island the relocation scan would read as instructions.
    /// </summary>
    static void ValidateCodeSpans(byte[] bytes)
    {
        foreach ((int start, int end) in TrackerLayout.CodeSpans)
        {
            int at = start;
            while (at < end)
            {
                Instruction? instruction = InstructionAt(bytes, at);
                if (instruction is null || instruction.Address != TrackerLayout.OriginalBase + (uint)at || instruction.Length <= 0)
                {
                    throw new InvalidDataException($"the driver's code span 0x{start:X3}–0x{end:X3} does not decode at offset 0x{at:X3}: this is not the tracker engine the layout describes");
                }

                at += instruction.Length;
            }

            if (at != end)
            {
                throw new InvalidDataException($"the driver's code span 0x{start:X3}–0x{end:X3} decodes past its end to 0x{at:X3}: this is not the tracker engine the layout describes");
            }
        }
    }

    internal static Instruction? InstructionAt(byte[] bytes, int offset) =>
        TheST.Emulator.Analysis.Disassembly.InstructionReader.Read(
            bytes, TrackerLayout.OriginalBase, TrackerLayout.OriginalBase + (uint)offset);

    internal static int Word(byte[] bytes, int at) => (bytes[at] << 8) | bytes[at + 1];

    internal static uint Long(byte[] bytes, int at) =>
        ((uint)bytes[at] << 24) | ((uint)bytes[at + 1] << 16) | ((uint)bytes[at + 2] << 8) | bytes[at + 3];
}

/// <summary>
/// A port of the tracker engine's music path (#487): the engine's own state cells kept in a copy of
/// the driver's 8 070 bytes, its routines transcribed from the 68000 (<c>sound_play</c>,
/// <c>sound_load_track</c>, <c>sound_tick</c>, <c>sound_mix_update</c>, <c>sound_apply_channel</c>,
/// the volume ramps, the vibrato and the arpeggio/envelope reader), rendering the YM2149 register
/// writes each tick emits in bus order. <see cref="Play"/> is the SNDH init (a booking and the
/// replay flag), <see cref="Tick"/> the per-VBL play entry.
/// </summary>
public sealed class TrackerEngine
{
    readonly SoundTrackerDriver _driver;
    readonly byte[] _ram;
    readonly ReadOnlyMemory<byte> _body;
    readonly uint _bodyBase;
    byte _d1;
    int _effectVoice = -1;

    public TrackerEngine(SoundTrackerDriver driver)
        : this(driver, ReadOnlyMemory<byte>.Empty, 0)
    {
    }

    /// <summary>
    /// The engine with the body image around the driver: the timer lanes' byte streams live outside
    /// the 8 070-byte region (the body's own data, at absolute addresses — <c>0x3FB72</c> and its two
    /// neighbours on the first title), so the Timer A ISR reads them through the body window while
    /// the region's own bytes are the engine's mutable state. Without a body only the region is
    /// readable and a stream pointer outside it is refused by name (#561).
    /// </summary>
    public TrackerEngine(SoundTrackerDriver driver, ReadOnlyMemory<byte> body, uint bodyBase)
    {
        ArgumentNullException.ThrowIfNull(driver);
        _driver = driver;
        _ram = driver.Bytes.ToArray();
        _body = body;
        _bodyBase = bodyBase;
    }

    /// <summary>The driver's 8 070 bytes as the engine's state (mutated as the engine runs).</summary>
    public byte[] State => _ram;

    /// <summary>The engine's mode byte: 0 stopped, 1 music, 2 timer effect armed, $FF muted; a high bit set means busy.</summary>
    public int Mode => _ram[TrackerLayout.EngineMode];

    /// <summary>The voice the last effect booking was applied to (0, 1 or 2) — <c>sound_play</c>'s <c>d6</c>: 2 for the alternate voice, else the toggle.</summary>
    public int EffectVoice { get => _effectVoice; private set => _effectVoice = value; }

    /// <summary>
    /// True while the last effect booking's voice still holds its note: <c>sound_apply_channel</c> and
    /// the one-shot's own <c>bset.b #7,24(a6)</c> set the voice's flag bit 7, and the release's end or
    /// <c>sound_voice_mute</c> clears it again — the engine's own word for "the effect is over".
    /// </summary>
    public bool EffectSounding =>
        EffectVoice >= 0 && (_ram[TrackerLayout.PsgStructs + (EffectVoice * TrackerLayout.PsgStructBytes) + 0x18] & 0x80) != 0;

    /// <summary>True when all three channels have ended (<c>sound_channels_active</c>, the word at 0x36C82, reads 0).</summary>
    public bool Finished => (_ram[TrackerLayout.EngineState] | _ram[TrackerLayout.EngineState + 1]) == 0;

    /// <summary>sound_play: start the booking (0..28) — command 0 music, 1 effect, 2 timer effect.</summary>
    public ImmutableArray<TrackerRegisterWrite> Play(int booking, int replayFlag)
    {
        var writes = ImmutableArray.CreateBuilder<TrackerRegisterWrite>();
        int d0 = booking & 0xFF;
        int d1 = replayFlag & 0xFF;
        int a0 = TrackerLayout.ChannelTable + ((d0 & 0xFF) << 3);
        int command = Word(a0);

        if (command == 1)
        {
            if (_ram[TrackerLayout.EngineMode] == 1 || (_ram[TrackerLayout.EngineMode] & 0x80) != 0)
            {
                return writes.ToImmutable();
            }

            int d6 = 2;
            if (d1 == 0)
            {
                d6 = _ram[TrackerLayout.Toggle];
                _ram[TrackerLayout.Toggle] = (byte)(_ram[TrackerLayout.Toggle] + 1);
                if (_ram[TrackerLayout.Toggle] == 2)
                {
                    _ram[TrackerLayout.Toggle] = 0;
                }
            }

            EffectVoice = d6;
            int a6 = TrackerLayout.PsgStructs + (d6 * TrackerLayout.PsgStructBytes);
            int param = Word(a0 + 2);
            int a5 = TrackerLayout.Effects + (param * TrackerLayout.EffectBytes);
            int period = (_ram[a5 + 0x0B] << 8) | _ram[a5 + 0x0A];
            int duration = _ram[a5 + 0x0C];
            SoundApplyChannel(a6, a5, period, duration, writes);
            _ram[a6 + 0x18] |= 0x80;
            _ram[TrackerLayout.EngineState] = 0;
            _ram[TrackerLayout.Tacr] = 0;
            _ram[TrackerLayout.EngineMode] = 0;
            return writes.ToImmutable();
        }

        if (command == 2)
        {
            if (_ram[TrackerLayout.EngineMode] == 1 || (_ram[TrackerLayout.EngineMode] & 0x80) != 0)
            {
                return writes.ToImmutable();
            }

            _ram[TrackerLayout.Booking] = (byte)d0;
            _ram[TrackerLayout.ReplayFlag] = 0;
            int param = Word(a0 + 2);
            int a1 = TrackerLayout.TimerTable + (param << 1);
            _ram[TrackerLayout.Tacr] = _ram[a1];
            _ram[TrackerLayout.Tadr] = _ram[a1 + 1];
            WriteLong(TrackerLayout.TimerStreamPointer, Long(a0 + 4));
            _ram[TrackerLayout.EngineState] = 0;
            _ram[TrackerLayout.EngineMode] = 2;
            return writes.ToImmutable();
        }

        _ram[TrackerLayout.Booking] = (byte)d0;
        _ram[TrackerLayout.ReplayFlag] = (byte)d1;
        int song = Word(a0 + 2);
        SoundLoadTrack(song, writes);
        _ram[TrackerLayout.Tacr] = 0;
        _ram[TrackerLayout.EngineMode] = 1;
        return writes.ToImmutable();
    }

    /// <summary>sound_tick: one VBL tick — the mix update, then the channel step; answers the tick's writes.</summary>
    public ImmutableArray<TrackerRegisterWrite> Tick()
    {
        var writes = ImmutableArray.CreateBuilder<TrackerRegisterWrite>();
        if ((_ram[TrackerLayout.EngineMode] & 0x80) != 0)
        {
            return writes.ToImmutable();
        }

        SoundMixUpdate(writes);
        byte mode = _ram[TrackerLayout.EngineMode];
        if (mode == 0)
        {
            return writes.ToImmutable();
        }

        if (mode != 1)
        {
            // The timer-effect path (sound_tick's L_00036A54): R7 |= $3F (a floating $FF read), the
            // registers silenced, the timer stream pointer re-armed and Timer A reloaded.
            _ram[TrackerLayout.EngineMode] = 0xFF;
            writes.Add(new TrackerRegisterWrite(7, 0xFF));
            foreach (byte register in new byte[] { 0, 1, 2, 3, 4, 5, 6, 0x0B, 0x0C, 0x0D, 0x08, 0x09, 0x0A })
            {
                writes.Add(new TrackerRegisterWrite(register, 0));
            }

            WriteLong(TrackerLayout.TimerPsgCell, Long(TrackerLayout.TimerStreamPointer));
            return writes.ToImmutable();
        }

        if ((_ram[TrackerLayout.EngineState] | _ram[TrackerLayout.EngineState + 1]) != 0)
        {
            SoundUpdateChannels(writes);
            return writes.ToImmutable();
        }

        if (_ram[TrackerLayout.ReplayFlag] != 0)
        {
            ImmutableArray<TrackerRegisterWrite> reload = Play(_ram[TrackerLayout.Booking], 1);
            writes.AddRange(reload);
        }
        else
        {
            PsgReset(writes);
            return writes.ToImmutable();
        }

        SoundUpdateChannels(writes);
        return writes.ToImmutable();
    }

    /// <summary>
    /// <c>sound_timer_isr</c> (0x00036C0E): the Timer A interrupt's one event. It reads the byte the
    /// cell <c>sound_timer_psg_cell</c> points at and steps the cell; a non-zero byte indexes the
    /// three 1 024-byte lanes at <c>0x373B8 + byte × 4</c> (lane 0 channel A's level, lane 1 channel
    /// B's, lane 2 channel C's — two of its 256 entries write R13 instead) and each lane's longword
    /// is a selected register in byte 2 and its data in byte 4 as the bus reads a long at $FF8800
    /// (the even bytes select and write; the odd bytes are the YM's void aliases). A zero byte ends
    /// the stream: replay flag 0 stops the timer (the shadow TACR cleared, the engine back to mode
    /// 0), a non-zero replay flag reloads the cell from <c>sound_timer_stream</c>.
    /// </summary>
    public ImmutableArray<TrackerRegisterWrite> TimerInterrupt()
    {
        var writes = ImmutableArray.CreateBuilder<TrackerRegisterWrite>();
        uint cell = Long(TrackerLayout.TimerPsgCell);
        byte index = ReadByteAt(cell);

        if (index == 0)
        {
            if (_ram[TrackerLayout.ReplayFlag] == 0)
            {
                _ram[TrackerLayout.Tacr] = 0;
                _ram[TrackerLayout.EngineMode] = 0;
                return writes.ToImmutable();
            }

            WriteLong(TrackerLayout.TimerPsgCell, Long(TrackerLayout.TimerStreamPointer));
            return writes.ToImmutable();
        }

        WriteLong(TrackerLayout.TimerPsgCell, cell + 1);
        for (int lane = 0; lane < 3; lane++)
        {
            int at = TrackerLayout.TimerPsgTable + (lane * TrackerLayout.TimerPsgLaneBytes) + (index * 4);
            uint entry = Long(at);
            writes.Add(new TrackerRegisterWrite((byte)(entry >> 24), (byte)(entry >> 8)));
        }

        return writes.ToImmutable();
    }

    /// <summary>
    /// One byte of the engine's address space: the region's own mutable state when the address is
    /// inside it, the body window otherwise. A pointer outside both is refused by name.
    /// </summary>
    public byte ReadByteAt(uint address)
    {
        if (address >= TrackerLayout.OriginalBase && address < TrackerLayout.OriginalBase + TrackerLayout.RegionBytes)
        {
            return _ram[address - TrackerLayout.OriginalBase];
        }

        if (!_body.IsEmpty && address >= _bodyBase && (long)address - _bodyBase < _body.Length)
        {
            return _body.Span[(int)(address - _bodyBase)];
        }

        throw new InvalidDataException(
            $"the engine reads address 0x{address.ToString("X6", CultureInfo.InvariantCulture)}, outside the driver region 0x{TrackerLayout.OriginalBase.ToString("X6", CultureInfo.InvariantCulture)}–0x{(TrackerLayout.OriginalBase + TrackerLayout.RegionBytes).ToString("X6", CultureInfo.InvariantCulture)}{(_body.IsEmpty ? " and with no body image supplied" : $" and the {_body.Length}-byte body image at 0x{_bodyBase.ToString("X6", CultureInfo.InvariantCulture)}")}");
    }

    /// <summary>
    /// The rate the MFP's Timer A interrupts at for a control byte (<c>sound_tacr</c>: bits 3–0 pick
    /// the prescaler — 1 = /4, 2 = /10, 3 = /16, 4 = /50, 5 = /64, 6 = /100, 7 = /200, 0 = stopped) and
    /// a reload (<c>sound_tadr</c>, 0 = 256), from the MFP's own 2.4576 MHz clock: 0 when stopped.
    /// </summary>
    public static double TimerRate(int tacr, int tadr)
    {
        int divider = TimerDivider(tacr);
        if (divider == 0)
        {
            return 0;
        }

        int count = tadr == 0 ? 256 : tadr;
        return 2_457_600.0 / divider / count;
    }

    /// <summary>The Timer A prescaler a control byte's low three bits name; 0 for stopped (or an event-count mode).</summary>
    public static int TimerDivider(int tacr) => (tacr & 0x0F) switch
    {
        1 => 4,
        2 => 10,
        3 => 16,
        4 => 50,
        5 => 64,
        6 => 100,
        7 => 200,
        _ => 0,
    };

    /// <summary>Render a song: its booking's Play, then <paramref name="ticks"/> ticks.</summary>
    public static TrackerSongRender RenderSong(SoundTrackerDriver driver, int song, int ticks)
    {
        ArgumentNullException.ThrowIfNull(driver);
        int booking = driver.SongBookings[song];
        if (booking < 0)
        {
            throw new InvalidDataException($"song {song} has no music booking in the channel table");
        }

        var engine = new TrackerEngine(driver);
        var rendered = ImmutableArray.CreateBuilder<ImmutableArray<TrackerRegisterWrite>>(ticks);
        ImmutableArray<TrackerRegisterWrite> play = engine.Play(booking, 1);
        for (int tick = 0; tick < ticks; tick++)
        {
            ImmutableArray<TrackerRegisterWrite> writes = engine.Tick();
            rendered.Add(tick == 0 ? [.. play, .. writes] : writes);
        }

        return new TrackerSongRender(song, booking, rendered.MoveToImmutable());
    }

    // ----------------------------------------------------------------------------------------
    // The routines, transcribed from the driver's own 68000 (offsets in TrackerLayout).
    // ----------------------------------------------------------------------------------------

    void PsgReset(ImmutableArray<TrackerRegisterWrite>.Builder writes)
    {
        writes.Add(new TrackerRegisterWrite(7, 0xFF));   // R7 |= $3F against a floating $FF read
        foreach (byte register in new byte[] { 0, 1, 2, 3, 4, 5, 6, 0x0B, 0x0C, 0x0D, 0x08, 0x09, 0x0A })
        {
            writes.Add(new TrackerRegisterWrite(register, 0));
        }

        _ram[TrackerLayout.EngineState] = 0;
        _ram[TrackerLayout.EngineState + 1] = 0;
        _ram[TrackerLayout.EngineMode] = 0;
        _ram[TrackerLayout.Toggle] = 0;
        _ram[TrackerLayout.ReplayFlag] = 0;
        _ram[TrackerLayout.Booking] = 0;
        _ram[TrackerLayout.Tacr] = 0;
        _ram[TrackerLayout.Tadr] = 0;
    }

    void PsgMute(ImmutableArray<TrackerRegisterWrite>.Builder writes)
    {
        _ram[TrackerLayout.Mixer] |= 0x3F;
        writes.Add(new TrackerRegisterWrite(7, _ram[TrackerLayout.Mixer]));
        writes.Add(new TrackerRegisterWrite(8, 0));
        writes.Add(new TrackerRegisterWrite(9, 0));
        writes.Add(new TrackerRegisterWrite(10, 0));
        for (int channel = 0; channel < 3; channel++)
        {
            _ram[TrackerLayout.PsgStructs + (channel * TrackerLayout.PsgStructBytes) + 0x18] = 0;
        }
    }

    void SoundLoadTrack(int song, ImmutableArray<TrackerRegisterWrite>.Builder writes)
    {
        PsgMute(writes);
        song &= 0xFF;
        int a4 = TrackerLayout.SongTable + (song * 0x06);
        for (int channel = 0; channel < 3; channel++)
        {
            int aStruct = TrackerLayout.ChannelStructs + (channel * TrackerLayout.ChannelStructBytes);
            int offset = Word(a4 + (channel * 2));
            WriteLong(aStruct + 2, (uint)(TrackerLayout.SongTable + offset));
            _ram[aStruct + 0x13] = 0;
            _ram[aStruct + 0x18] = 0;
            _ram[aStruct + 0x14] = 1;
            _ram[aStruct + 0x12] = 1;
            _ram[aStruct + 0x15] = 1;
            WriteLong(aStruct + 0x0E, (uint)TrackerLayout.Instruments);
            _ram[aStruct + 0x16] = 0xFF;
        }

        // The scratch table: three passes of 0, 10, 20 … 70 (the instrument offsets 0..7).
        int at = TrackerLayout.Scratch;
        for (int pass = 0; pass < 3; pass++)
        {
            int value = 0;
            while (true)
            {
                _ram[at++] = (byte)value;
                value += 0x0A;
                if (value == 0x50)
                {
                    break;
                }
            }
        }

        _ram[TrackerLayout.EngineState] = 0xFF;
    }

    void SoundUpdateChannels(ImmutableArray<TrackerRegisterWrite>.Builder writes)
    {
        if (_ram[TrackerLayout.EngineState] == 0)
        {
            return;
        }

        byte state = (byte)(_ram[TrackerLayout.ChannelStructs + 0x16]
                            | _ram[TrackerLayout.ChannelStructs + TrackerLayout.ChannelStructBytes + 0x16]
                            | _ram[TrackerLayout.ChannelStructs + (2 * TrackerLayout.ChannelStructBytes) + 0x16]);
        _ram[TrackerLayout.EngineState] = state;
        if (state == 0)
        {
            if ((_ram[TrackerLayout.Mixer] & 0x3F) == 0x3F)
            {
                return;
            }

            _ram[TrackerLayout.EngineState] = 1;
            return;
        }

        for (int channel = 0; channel < 3; channel++)
        {
            SoundStepChannel(
                TrackerLayout.PsgStructs + (channel * TrackerLayout.PsgStructBytes),
                TrackerLayout.ChannelStructs + (channel * TrackerLayout.ChannelStructBytes),
                writes);
        }
    }

    void SoundStepChannel(int a6, int a4, ImmutableArray<TrackerRegisterWrite>.Builder writes)
    {
        Sub36F78(a6, a4);
        int a0;
        bool pattern = _ram[a4 + 0x14] != 0;
        while (true)
        {
            if (pattern)
            {
                pattern = false;
                _ram[a4 + 0x12] = (byte)(_ram[a4 + 0x12] - 1);
                if (_ram[a4 + 0x12] == 0)
                {
                    // L_36E38: read the pattern stream up to its next phrase selector.
                    _ram[a4 + 0x12] = 1;
                    a0 = (int)Long(a4 + 2);
                    bool selected = false;
                    while (!selected)
                    {
                        byte d0 = _ram[a0++];
                        if ((d0 & 0x80) != 0)
                        {
                            if (d0 == 0xFE)
                            {
                                _ram[a4 + 0x13] = _ram[a0++];
                                continue;
                            }

                            if (d0 == 0xFF)
                            {
                                _ram[a4 + 0x16] = 0;
                                return;
                            }

                            if (d0 < 0xC0)
                            {
                                _ram[a4 + 0x12] = (byte)(d0 & 0x1F);
                                continue;
                            }

                            int slot = (d0 & 7) + Word(a4);
                            _ram[TrackerLayout.Scratch + slot] = _ram[a0++];
                            continue;
                        }

                        _ram[a4 + 0x14] = 0;
                        WriteLong(a4 + 2, (uint)a0);
                        int streamOffset = Word(TrackerLayout.NoteOffsets + (d0 * 2));
                        if (streamOffset >= TrackerLayout.NoteStreamBytes)
                        {
                            throw new InvalidDataException($"a pattern stream selects note stream {d0} at 0x{a0 - 1:X}, whose word 0x{streamOffset:X4} is outside the {TrackerLayout.NoteStreamBytes}-byte note-stream blob");
                        }

                        WriteLong(a4 + 6, (uint)(TrackerLayout.NoteStreams + streamOffset));
                        a0 = (int)Long(a4 + 6);
                        selected = true;
                    }
                }
                else
                {
                    // L_36E24 → L_36E30: the phrase repeats; rewind to its start.
                    WriteLong(a4 + 0x0A, Long(a4 + 6));
                    _ram[a4 + 0x14] = 0;
                    a0 = (int)Long(a4 + 0x0A);
                }
            }
            else
            {
                a0 = (int)Long(a4 + 0x0A);
            }

            // L_36EA4: the note's tick counter.
            _ram[a4 + 0x15] = (byte)(_ram[a4 + 0x15] - 1);
            if (_ram[a4 + 0x15] != 0)
            {
                if ((_ram[a0] & 0x80) != 0)
                {
                    a0 = SoundTrackCommand(a0, a4);
                }

                WriteLong(a4 + 0x0A, (uint)a0);
                return;
            }

            // L_36EB8: the counter expired — drain the commands, then take the next note.
            while ((_ram[a0] & 0x80) != 0)
            {
                a0 = SoundTrackCommand(a0, a4);
                if (_ram[a4 + 0x14] != 0)
                {
                    pattern = true;
                    break;
                }
            }

            if (pattern)
            {
                continue;
            }

            int at = a0;
            byte noteByte = _ram[at++];
            int period;
            if (noteByte == 0x7F)
            {
                _ram[a4 + 0x15] = _ram[at++];
                WriteLong(a4 + 0x0A, (uint)at);
                return;
            }

            if (noteByte == 0x7E)
            {
                int hi = _ram[at++];
                int lo = _ram[at++];
                period = (hi << 8) | lo;
            }
            else
            {
                byte index = (byte)(noteByte + _ram[a4 + 0x13] + 0x0C);
                _ram[a4 + 0x17] = index;
                int signedIndex = (sbyte)index;
                if (signedIndex < 0 || signedIndex >= TrackerLayout.PeriodCount)
                {
                    throw new InvalidDataException($"a note at 0x{at - 1:X} maps to period index {signedIndex}, outside the {TrackerLayout.PeriodCount}-word period table");
                }

                period = _driver.Periods[signedIndex];
            }

            _ram[a4 + 0x20] = (byte)(_ram[a4 + 0x18] | 0xC0);
            byte duration = _ram[at++];
            _ram[a4 + 0x15] = duration;
            WriteLong(a4 + 0x0A, (uint)at);
            int a5 = (int)Long(a4 + 0x0E);
            if ((_ram[a6 + 0x18] & 0x80) != 0)
            {
                return;
            }

            SoundApplyChannel(a6, a5, period, duration, writes);
            return;
        }
    }

    int SoundTrackCommand(int a0, int a4)
    {
        byte d0 = _ram[a0++];
        if (d0 <= 0x88)
        {
            int slot = (d0 & 7) + Word(a4);
            int instrumentOffset = _ram[TrackerLayout.Scratch + slot];
            WriteLong(a4 + 0x0E, (uint)(TrackerLayout.Instruments + instrumentOffset));
            return a0;
        }

        if (d0 == 0xFF)
        {
            _ram[a4 + 0x14] = 0xFF;
            return a0;
        }

        if (d0 >= 0xC0)
        {
            return d0 == 0xC2 ? a0 : a0 + 3;
        }

        _ram[a4 + 0x18] = (byte)(d0 & 0x0F);
        return a0;
    }

    void Sub36F78(int a6, int a4)
    {
        if ((_ram[a6 + 0x18] & 0x80) != 0)
        {
            return;
        }

        byte flags = _ram[a4 + 0x20];
        if ((flags & 0x80) == 0)
        {
            return;
        }

        if ((flags & 0x3F) == 0)
        {
            _ram[a4 + 0x20] &= 0x7F;
            return;
        }

        int periodIndex;
        if ((_ram[a4 + 0x20] & 0x40) == 0)
        {
            _ram[a4 + 0x1E] = (byte)(_ram[a4 + 0x1E] - 1);
            if (_ram[a4 + 0x1E] != 0)
            {
                return;
            }

            _ram[a4 + 0x1F] = (byte)(_ram[a4 + 0x1F] - 1);
            if (_ram[a4 + 0x1F] != 0)
            {
                int a0 = (int)Long(a4 + 0x1A);
                byte d = _ram[a0++];
                WriteLong(a4 + 0x1A, (uint)a0);
                _ram[a4 + 0x1E] = (byte)(d & 7);
                byte note = (byte)(((d >> 3) & 0x1F) + _ram[a4 + 0x17]);
                periodIndex = (sbyte)note;
                WritePeriod(a6, periodIndex);
                return;
            }
        }

        int row = TrackerLayout.Envelopes + ((_ram[a4 + 0x20] << 3) & 0xFF);
        if ((sbyte)_ram[row] >= 0 && (_ram[a4 + 0x20] & 0x40) == 0)
        {
            _ram[a4 + 0x1F] = 1;
            return;
        }

        _ram[a4 + 0x20] &= 0xBF;
        _ram[a4 + 0x1E] = (byte)((_ram[row] >> 3) & 7);
        _ram[a4 + 0x1F] = (byte)((_ram[row] & 7) + 1);
        WriteLong(a4 + 0x1A, (uint)(row + 1));
        periodIndex = (sbyte)_ram[a4 + 0x17];
        WritePeriod(a6, periodIndex);
    }

    void WritePeriod(int a6, int periodIndex)
    {
        if (periodIndex < 0 || periodIndex >= TrackerLayout.PeriodCount)
        {
            throw new InvalidDataException($"the arpeggio maps to period index {periodIndex}, outside the {TrackerLayout.PeriodCount}-word period table");
        }

        WriteWord(a6 + 4, _driver.Periods[periodIndex]);
    }

    void SoundApplyChannel(int a6, int a5, int period, int duration, ImmutableArray<TrackerRegisterWrite>.Builder writes)
    {
        WriteLong(a6 + 0x14, (uint)a5);
        WriteWord(a6 + 4, (ushort)period);
        WriteWord(a6 + 8, (ushort)duration);
        _ram[a6 + 0x0A] = _ram[a5 + 5];
        byte vibrato = (byte)(_ram[a5 + 6] & 0x7F);
        int half = vibrato >> 1;
        if ((vibrato & 1) != 0)
        {
            half++;
        }

        _ram[a6 + 0x0B] = (byte)half;
        _ram[a6 + 0x0F] = _ram[a5 + 7];
        _ram[a6 + 0x0E] = _ram[a5 + 8];
        WriteWord(a6 + 0x0C, 0);

        byte mixer = (byte)(_ram[TrackerLayout.Mixer] | _ram[a6 + 2]);
        _ram[a6 + 0x18] = _ram[a5 + 9];
        if ((_ram[a6 + 0x18] & 1) != 0)
        {
            mixer &= _ram[a6 + 0];
        }

        if ((_ram[a6 + 0x18] & 2) != 0)
        {
            mixer &= _ram[a6 + 1];
        }

        _ram[TrackerLayout.Mixer] = mixer;
        if ((_ram[a6 + 0x18] & 4) != 0)
        {
            writes.Add(new TrackerRegisterWrite(0x0D, _ram[a5]));
            writes.Add(new TrackerRegisterWrite(0x0B, _ram[a5 + 4]));
            writes.Add(new TrackerRegisterWrite(0x0C, 0));
            _ram[a6 + 6] = 0xFF;
            return;
        }

        WriteLong(a6 + 0x10, (uint)TrackerLayout.VolAttack);
    }

    void SoundMixUpdate(ImmutableArray<TrackerRegisterWrite>.Builder writes)
    {
        for (int channel = 0; channel < 3; channel++)
        {
            Sub37222(TrackerLayout.PsgStructs + (channel * TrackerLayout.PsgStructBytes), writes);
        }

        writes.Add(new TrackerRegisterWrite(7, _ram[TrackerLayout.Mixer]));
        for (int channel = 0; channel < 3; channel++)
        {
            int a6 = TrackerLayout.PsgStructs + (channel * TrackerLayout.PsgStructBytes);
            int value = (Word(a6 + 4) + Word(a6 + 0x0C)) & 0xFFFF;
            if ((_ram[a6 + 0x18] & 2) != 0)
            {
                _d1 = (byte)value;
            }

            writes.Add(new TrackerRegisterWrite((byte)(channel * 2), (byte)value));
            writes.Add(new TrackerRegisterWrite((byte)((channel * 2) + 1), (byte)(value >> 8)));
        }

        writes.Add(new TrackerRegisterWrite(6, (byte)(_d1 >> 3)));
        writes.Add(new TrackerRegisterWrite(8, (byte)(_ram[TrackerLayout.PsgStructs + 6] >> 3)));
        writes.Add(new TrackerRegisterWrite(9, (byte)(_ram[TrackerLayout.PsgStructs + TrackerLayout.PsgStructBytes + 6] >> 3)));
        writes.Add(new TrackerRegisterWrite(10, (byte)(_ram[TrackerLayout.PsgStructs + (2 * TrackerLayout.PsgStructBytes) + 6] >> 3)));
    }

    void Sub37222(int a6, ImmutableArray<TrackerRegisterWrite>.Builder writes)
    {
        byte masked = (byte)(_ram[TrackerLayout.Mixer] & _ram[a6 + 2]);
        if (masked == _ram[a6 + 2])
        {
            return;
        }

        int a5 = (int)Long(a6 + 0x14);
        int duration = Word(a6 + 8);
        if (duration != 0 && duration != 0xFFFF)
        {
            WriteWord(a6 + 8, (ushort)(duration - 1));
        }

        Sub372D4(a6, a5);
        if ((_ram[a6 + 0x18] & 4) != 0)
        {
            if (Word(a6 + 8) != 0)
            {
                return;
            }

            _ram[a6 + 6] = 0;
            _ram[TrackerLayout.Mixer] |= _ram[a6 + 2];
            _ram[a6 + 0x18] &= 0x7F;
            return;
        }

        int routine = (int)Long(a6 + 0x10);
        if (routine == TrackerLayout.VolAttack)
        {
            VolumeAttack(a6, a5);
        }
        else if (routine == TrackerLayout.VolDecay)
        {
            VolumeDecay(a6, a5);
        }
        else if (routine == TrackerLayout.VolSustain)
        {
            VolumeSustain(a6, a5, writes);
        }
        else if (routine == TrackerLayout.VolRelease)
        {
            VolumeRelease(a6, a5);
        }
    }

    void VolumeAttack(int a6, int a5)
    {
        _ram[a6 + 6] = (byte)(_ram[a6 + 6] + _ram[a5]);
        if ((sbyte)_ram[a6 + 6] < 0)
        {
            goto Set;
        }

        if ((sbyte)_ram[a5 + 4] > (sbyte)_ram[a6 + 6])
        {
            return;
        }

    Set:
        _ram[a6 + 6] = _ram[a5 + 4];
        WriteLong(a6 + 0x10, (uint)TrackerLayout.VolDecay);
    }

    void VolumeDecay(int a6, int a5)
    {
        _ram[a6 + 6] = (byte)(_ram[a6 + 6] + _ram[a5 + 1]);
        if ((sbyte)_ram[a6 + 6] < 0)
        {
            goto Set;
        }

        if ((sbyte)_ram[a5 + 2] < (sbyte)_ram[a6 + 6])
        {
            return;
        }

    Set:
        _ram[a6 + 6] = _ram[a5 + 2];
        WriteLong(a6 + 0x10, (uint)TrackerLayout.VolSustain);
    }

    void VolumeSustain(int a6, int a5, ImmutableArray<TrackerRegisterWrite>.Builder writes)
    {
        _ = a5;
        _ = writes;
        if (Word(a6 + 8) != 0)
        {
            return;
        }

        WriteLong(a6 + 0x10, (uint)TrackerLayout.VolRelease);
    }

    void VolumeRelease(int a6, int a5)
    {
        _ram[a6 + 6] = (byte)(_ram[a6 + 6] + _ram[a5 + 3]);
        if ((sbyte)_ram[a6 + 6] >= 0)
        {
            return;
        }

        _ram[a6 + 6] = 0;
        _ram[TrackerLayout.Mixer] |= _ram[a6 + 2];
        _ram[a6 + 0x18] &= 0x7F;
    }

    void Sub372D4(int a6, int a5)
    {
        byte delay = _ram[a6 + 0x0A];
        if (delay != 0)
        {
            if (delay == 0xFF)
            {
                return;
            }

            _ram[a6 + 0x0A] = (byte)(delay - 1);
            if (_ram[a6 + 0x0A] != 0)
            {
                return;
            }
        }

        WriteWord(a6 + 0x0C, (ushort)(Word(a6 + 0x0C) + Word(a6 + 0x0E)));
        _ram[a6 + 0x0B] = (byte)(_ram[a6 + 0x0B] - 1);
        if (_ram[a6 + 0x0B] != 0)
        {
            return;
        }

        byte period = _ram[a5 + 6];
        if (period == 0)
        {
            return;
        }

        if ((period & 0x80) == 0)
        {
            _ram[a6 + 0x0B] = period;
            WriteWord(a6 + 0x0E, (ushort)(-Word(a6 + 0x0E)));
            return;
        }

        _ram[a6 + 0x0A] = 0xFF;
    }

    int Word(int at) => (int)(((uint)_ram[at] << 8) | _ram[at + 1]);

    uint Long(int at) =>
        ((uint)_ram[at] << 24) | ((uint)_ram[at + 1] << 16) | ((uint)_ram[at + 2] << 8) | _ram[at + 3];

    void WriteWord(int at, ushort value)
    {
        _ram[at] = (byte)(value >> 8);
        _ram[at + 1] = (byte)value;
    }

    void WriteLong(int at, uint value)
    {
        _ram[at] = (byte)(value >> 24);
        _ram[at + 1] = (byte)(value >> 16);
        _ram[at + 2] = (byte)(value >> 8);
        _ram[at + 3] = (byte)value;
    }
}
