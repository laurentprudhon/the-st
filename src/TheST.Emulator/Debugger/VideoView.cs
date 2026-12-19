using System.Collections.Immutable;
using TheST.Emulator.View;
using TheST.Machine;
using MachineVideoMode = TheST.Machine.Chips.VideoMode;

namespace TheST.Emulator.Debugger;

/// <summary>The three ST screen modes, restated for the debugger (no Machine type crosses this surface).</summary>
public enum ScreenMode
{
    /// <summary>320 × 200, four planes, sixteen colours.</summary>
    Low,

    /// <summary>640 × 200, two planes, four colours.</summary>
    Medium,

    /// <summary>640 × 400, one plane, two colours.</summary>
    Mono
}

/// <summary>
/// The planar frame decoded from the screen RAM at the video base: dimensions, colour indices per
/// pixel and the palette colours the latches carry.
/// </summary>
public sealed record DecodedFrame(
    uint ScreenBase,
    ScreenMode Mode,
    int Width,
    int Height,
    int ColourCount,
    ImmutableArray<byte> Indices,
    ImmutableArray<ushort> Colours)
{
    /// <summary>The colour index at a pixel (x from the left, y from the top).</summary>
    public byte IndexAt(int x, int y)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height)
        {
            throw new ArgumentOutOfRangeException(nameof(x));
        }

        return Indices[(y * Width) + x];
    }
}

/// <summary>
/// The debugger's live video view (design/analysis-toolchain.md §4.1): the committed frame, the
/// palette latches and the planar decode of the screen at the video base.
/// </summary>
public sealed class VideoView
{
    readonly MachineView _view;
    readonly FrameSnapshot? _committed;

    /// <summary>
    /// Create the view over a machine's live debug interface. <paramref name="committedFrame"/> is the
    /// Emulator's last committed frame snapshot when the caller has one — the tube's committed face
    /// is the machine's output and is not copied into the machine view; the view answers it unchanged
    /// when given, and <see langword="null"/> before the first commit.
    /// </summary>
    public VideoView(MachineView view, FrameSnapshot? committedFrame = null)
    {
        ArgumentNullException.ThrowIfNull(view);
        _view = view;
        _committed = committedFrame;
    }

    // ---- mode, raster and the Shifter's live state -----------------------------------------------

    public ScreenMode Mode => _view.Video.Mode switch
    {
        MachineVideoMode.Medium => ScreenMode.Medium,
        MachineVideoMode.Mono => ScreenMode.Mono,
        _ => ScreenMode.Low
    };

    public FrameRaster Raster => _view.Video.Raster == TheST.Machine.Chips.VideoRaster.Mono ? FrameRaster.Mono : FrameRaster.Colour;

    public bool Stopped => _view.Video.Stopped;
    public bool Prefetch => _view.Video.Prefetch;
    public int PixelOffset => _view.Video.PixelOffset;
    public int PlaneLatch => _view.Video.PlaneLatch;
    public int TicksPerPixel => _view.Video.TicksPerPixel;
    public long NextPixelTick => _view.Video.NextPixelTick;
    public bool ClockRunning => _view.Video.ClockRunning;
    public bool De => _view.Video.De;
    public int Line => _view.Video.Line;
    public long LineStart => _view.Video.LineStart;
    public int PixelCounter => _view.Video.PixelCounter;
    public int PixelBit => _view.Video.PixelBit;

    // ---- the committed frame and the palette ------------------------------------------------------

    /// <summary>The last committed frame snapshot the caller gave the view, or <see langword="null"/>.</summary>
    public FrameSnapshot? CommittedFrame => _committed;

    /// <summary>One palette latch's 12-bit stored value (0–15).</summary>
    public ushort Palette(int index) => _view.Video.Palette(index);

    /// <summary>The sixteen palette latches, in the Shifter's own 12-bit order.</summary>
    public ImmutableArray<ushort> Palettes
    {
        get
        {
            var latches = ImmutableArray.CreateBuilder<ushort>(16);
            for (int index = 0; index < 16; index++)
            {
                latches.Add(_view.Video.Palette(index));
            }

            return latches.MoveToImmutable();
        }
    }

    /// <summary>The palette as 0RGB words — the pins' rotation of each latch, 4 bits a channel.</summary>
    public ImmutableArray<ushort> Colours
    {
        get
        {
            var colours = ImmutableArray.CreateBuilder<ushort>(16);
            for (int index = 0; index < 16; index++)
            {
                colours.Add(Rotate(_view.Video.Palette(index)));
            }

            return colours.MoveToImmutable();
        }
    }

    // ---- the planar decode ------------------------------------------------------------------------

    /// <summary>
    /// Decode the ST screen at the video base (<c>_v_bas_ad</c>, $44E) in the mode the Shifter is
    /// driving: 4 planes interleaved per 16 pixels in low resolution, 2 in medium, 1 in mono. Plane 0's
    /// bit is the colour index's least significant bit (`research/st-disk-image-analysis.md` §6.1).
    /// </summary>
    public DecodedFrame DecodePlanar(uint? screenBase = null)
    {
        uint baseAddress = screenBase ?? _view.Memory.Long(MemoryView.VideoBaseAddress);
        ScreenMode mode = Mode;
        int width = mode == ScreenMode.Low ? 320 : 640;
        int height = mode == ScreenMode.Mono ? 400 : 200;
        int planes = mode == ScreenMode.Low ? 4 : mode == ScreenMode.Medium ? 2 : 1;
        int colourCount = 1 << planes;

        int groupsPerLine = width / 16;
        int bytesPerLine = groupsPerLine * planes * 2;
        int totalBytes = bytesPerLine * height;

        var indices = ImmutableArray.CreateBuilder<byte>(width * height);
        for (int y = 0; y < height; y++)
        {
            int lineStart = y * bytesPerLine;
            for (int group = 0; group < groupsPerLine; group++)
            {
                int groupOffset = lineStart + (group * planes * 2);
                for (int pixel = 0; pixel < 16; pixel++)
                {
                    int bit = 15 - pixel;
                    int index = 0;
                    for (int plane = 0; plane < planes; plane++)
                    {
                        int offset = groupOffset + (plane * 2);
                        byte high = _view.ReadByte(baseAddress + (uint)offset);
                        byte low = _view.ReadByte(baseAddress + (uint)(offset + 1));
                        ushort word = (ushort)((high << 8) | low);
                        if (((word >> bit) & 1) != 0)
                        {
                            index |= 1 << plane;
                        }
                    }

                    indices.Add((byte)index);
                }
            }
        }

        _ = totalBytes;
        var colours = ImmutableArray.CreateBuilder<ushort>(colourCount);
        for (int index = 0; index < colourCount; index++)
        {
            colours.Add(mode == ScreenMode.Mono
                ? index == 0 ? (ushort)0x0000 : (ushort)0x0FFF
                : Rotate(_view.Video.Palette(index)));
        }

        return new DecodedFrame(baseAddress, mode, width, height, colourCount, indices.MoveToImmutable(), colours.MoveToImmutable());
    }

    /// <summary>The Shifter's 0RGB rotation: each 4-bit channel nibble rotated left one bit.</summary>
    static ushort Rotate(ushort word) =>
        (ushort)((RotateNibble(word >> 12) << 12)
                 | (RotateNibble((word >> 8) & 0x0F) << 8)
                 | (RotateNibble((word >> 4) & 0x0F) << 4)
                 | RotateNibble(word & 0x0F));

    static int RotateNibble(int nibble) => ((nibble << 1) & 0x0F) | ((nibble >> 3) & 0x01);
}
