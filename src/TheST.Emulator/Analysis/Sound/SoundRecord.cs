using System.Collections.Immutable;
using TheST.Emulator.Audio;
using TheST.Emulator.Debugger;
using TheST.Emulator.Media;
using TheST.Emulator.View;
using TheST.Machine;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Emulator.Analysis.Sound;

/// <summary>
/// One <c>sound-record</c> run's inputs (#516): the image booted as <c>probe</c> boots (ROM, media
/// in drive A, the monitor plugged in), the frames run, the first frame recorded, the WAV's rate,
/// and the RAM peeks asked at frame boundaries. Nothing here names a title: the caller passes what
/// it wants recorded.
/// </summary>
public sealed class SoundRecordOptions
{
    /// <summary>The TOS image loaded at power-on (default <c>roms/emutos-1.4/etos256uk.img</c>, as the probe's).</summary>
    public string RomPath { get; set; } = "roms/emutos-1.4/etos256uk.img";

    /// <summary>The media mounted in drive A at power-on, or null for an empty drive.</summary>
    public string? FloppyPath { get; set; }

    /// <summary>The tube plugged in; the colour raster is the default every boot was measured on.</summary>
    public FrameMonitor Monitor { get; set; } = FrameMonitor.Colour;

    /// <summary>How many frames the run advances (<see cref="Ticks.Frame"/> each; 50 a second).</summary>
    public int Frames { get; set; } = 50;

    /// <summary>The first frame recorded (1-based); earlier frames run and are not captured.</summary>
    public int FromFrame { get; set; } = 1;

    /// <summary>The WAV's sample rate — the resampler's host rate, not the block's 250 000 Hz grid.</summary>
    public int Rate { get; set; } = 44_100;

    /// <summary>The RAM peeks to answer at frame boundaries (<c>FRAME:ADDR:LEN</c>, as the probe's).</summary>
    public List<ReplayPeekRequest> Peeks { get; } = [];
}

/// <summary>
/// One recorded frame's sound-side state: the frame number, the entries of the block committed on
/// that frame (<c>Sound.BlockCount</c> — the raster's 5 008 or 3 507, never a remembered constant;
/// zero when the frame committed no block), the output samples the resampler produced for it, and
/// the peeks that fell on this frame's boundary.
/// </summary>
public sealed record SoundRecordFrame(
    int Frame,
    int Blocks,
    int Samples,
    ImmutableArray<ReplayPeekResult> Peeks);

/// <summary>
/// One <c>sound-record</c> run's result: the frame range and rate, the channel rule that wrote the
/// WAV, the sample and block totals, the resampler's drop count (zero when every block was drained),
/// the WAV's bytes and the per-frame log.
/// </summary>
public sealed record SoundRecordResult(
    int Frames,
    int FromFrame,
    int Rate,
    int Channels,
    int SampleFrames,
    int Blocks,
    long Drops,
    byte[] Wav,
    ImmutableArray<SoundRecordFrame> Log);

/// <summary>
/// <c>sound-record</c> (#516): the machine's PSG output recorded to a WAV, with a per-frame log of
/// the sound-side state. Boots the machine as <c>probe</c> boots, advances frame by frame with
/// <see cref="MachineDebugger.RunTo"/>, and after each frame whose <c>Sound.BlockCompletions</c>
/// advanced pushes the committed block through the Emulator's own <see cref="BlockResampler"/> —
/// the same branch the Host's page loop drains — and writes the resampled samples into a PCM WAV.
///
/// <para><b>The channel rule: stereo, the machine's own two channels.</b> <c>Sound.Block</c> is
/// 16-bit signed stereo interleaved (<see cref="BlockResampler.ChannelCount"/> = 2), so the WAV is
/// written with two channels exactly as the block carries them: nothing is summed, halved or
/// decimated, and the file says <c>channels = 2</c> in its own header. Reading every other entry
/// would be the left channel alone at half the power — a mono WAV that looks fine and is not the
/// machine's sound.</para>
///
/// <para><b>The block is the latest completed one, so only a new completion is pushed.</b>
/// <c>Sound.Block</c> read mid-frame answers the previous frame's block; comparing
/// <c>Sound.BlockCompletions</c> before each push is what keeps one block from being resampled
/// twice. The buffer's own span is the truth: the block's entry count is read from
/// <c>Sound.BlockCount</c> (the raster's 5 008 colour / 3 507 on the SM124), never assumed.</para>
/// </summary>
public static class SoundRecord
{
    /// <summary>The WAV's channel count: the block's own interleaved stereo pair, L then R.</summary>
    public const int ChannelCount = BlockResampler.ChannelCount;

    /// <summary>The channel rule the result and the documents quote.</summary>
    public const string ChannelRule = "stereo";

    /// <summary>The one WAV this run writes carries the machine's two channels, 16-bit samples.</summary>
    public const int BitsPerSample = 16;

    /// <summary>Run the recording and answer the WAV's bytes and the per-frame log.</summary>
    public static SoundRecordResult Run(SoundRecordOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.Frames <= 0)
        {
            throw new ArgumentException("sound-record needs a positive frame count");
        }

        if (options.FromFrame < 1 || options.FromFrame > options.Frames)
        {
            throw new ArgumentException($"--from-frame {options.FromFrame} is outside 1..{options.Frames}");
        }

        if (options.Rate <= 0 || options.Rate > 192_000)
        {
            throw new ArgumentException($"--rate {options.Rate} is not a sample rate in 1..192000 Hz");
        }

        if (string.IsNullOrEmpty(options.RomPath) || !File.Exists(options.RomPath))
        {
            throw new FileNotFoundException($"no ROM image at {options.RomPath}; pass --rom <file>");
        }

        byte[] rom = File.ReadAllBytes(options.RomPath);
        var machine = new MachineModel(options.Monitor == FrameMonitor.Mono ? TheST.Machine.Monitor.Mono : TheST.Machine.Monitor.Colour);
        machine.LoadRom(rom);

        if (options.FloppyPath is not null)
        {
            LoadedImage mounted = DiskImageLoader.Open(options.FloppyPath);
            machine.Disk.Drive(0).Insert(mounted.Media, 0);
        }

        machine.Start();
        var debugger = new MachineDebugger(machine.Engine, machine.View);

        var resampler = new BlockResampler(options.Rate);
        short[] pcm = new short[2_048 * ChannelCount];
        var samples = new List<short>();
        var log = ImmutableArray.CreateBuilder<SoundRecordFrame>();

        long completions = machine.Sound.BlockCompletions;
        int totalBlocks = 0;
        long frameTicks = Ticks.Frame;
        for (int frame = 1; frame <= options.Frames; frame++)
        {
            debugger.RunTo(frame * frameTicks);
            TheST.Machine.Chips.Sound sound = machine.Sound;

            if (frame < options.FromFrame)
            {
                // The run still advances (the boot, a loading screen, a tune's intro); only the
                // block's completion counter is kept in step so nothing from before the window is
                // pushed when the recording opens.
                completions = sound.BlockCompletions;
                continue;
            }

            int blocks = 0;
            int produced = 0;
            if (sound.BlockCompletions > completions)
            {
                // The block is state, so one completion is the block there is: push the latest and
                // take the counter to where the chip is. If a faster raster completed two blocks in
                // one harness frame the earlier one is gone — its count is reported, never a raw
                // buffer read twice.
                completions = sound.BlockCompletions;
                int entries = sound.BlockCount;
                if (entries > 0)
                {
                    resampler.Push(sound.BlockFirstTick, sound.Block, entries);
                    blocks = entries;
                    int taken;
                    while ((taken = resampler.Take(pcm)) > 0)
                    {
                        samples.AddRange(pcm.AsSpan(0, taken * ChannelCount));
                        produced += taken;
                    }
                }
            }

            totalBlocks += blocks;

            var peeks = ImmutableArray<ReplayPeekResult>.Empty;
            if (options.Peeks.Count > 0)
            {
                var builder = ImmutableArray.CreateBuilder<ReplayPeekResult>();
                foreach (ReplayPeekRequest peek in options.Peeks)
                {
                    if (peek.Frame != frame)
                    {
                        continue;
                    }

                    var bytes = new byte[peek.Length];
                    machine.PeekBytes(peek.Address, bytes);
                    builder.Add(new ReplayPeekResult(frame, peek.Address, bytes));
                }

                peeks = builder.ToImmutable();
            }

            log.Add(new SoundRecordFrame(frame, blocks, produced, peeks));
        }

        short[] all = samples.ToArray();
        byte[] wav = Wav.Write(options.Rate, ChannelCount, all);
        return new SoundRecordResult(
            Frames: options.Frames,
            FromFrame: options.FromFrame,
            Rate: options.Rate,
            Channels: ChannelCount,
            SampleFrames: all.Length / ChannelCount,
            Blocks: totalBlocks,
            Drops: resampler.Drops,
            Wav: wav,
            Log: log.ToImmutable());
    }
}
